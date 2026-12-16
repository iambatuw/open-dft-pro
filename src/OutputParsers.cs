using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace OpenDFT
{
    public static class OutputParsers
    {
        // For command acknowledgements only. A logcat entry may describe an unrelated failure.
        internal static string CommandError(string output)
        {
            const string pattern = @"^(?:(?:adb|fastboot)(?:\.exe)?:\s*)?(?:error\b|failure\b|failed\b|exception\b|(?:java\.lang\.)?securityexception\b|permission (?:denial|denied)\b|unknown command\b|can't find service\b)|\bFAILED\s*\(";
            foreach (var line in (output ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string text = line.Trim();
                if (Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    return text;
            }
            return null;
        }

        public static List<AdbDevice> ParseAdbDevices(string output)
        {
            var list = new List<AdbDevice>();
            if (string.IsNullOrWhiteSpace(output)) return list;

            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase) || line.StartsWith("*"))
                    continue;

                var parts = Regex.Split(line, @"\s+");
                if (parts.Length < 2 || parts[0].EndsWith(":") ||
                    !Regex.IsMatch(parts[1], @"^(device|offline|unauthorized|authorizing|recovery|sideload|rescue|bootloader|connecting|detached)$"))
                    continue;

                var dev = new AdbDevice { Serial = parts[0], State = parts[1] };
                for (int i = 2; i < parts.Length; i++)
                {
                    int idx = parts[i].IndexOf(':');
                    if (idx <= 0) continue;
                    string key = parts[i].Substring(0, idx);
                    string val = parts[i].Substring(idx + 1);
                    if (key == "product") dev.Product = val;
                    else if (key == "model") dev.Model = val;
                    else if (key == "device") dev.Device = val;
                    else if (key == "transport_id") dev.TransportId = val;
                }
                list.Add(dev);
            }
            return list;
        }

        public static List<FastbootDevice> ParseFastbootDevices(string output)
        {
            var list = new List<FastbootDevice>();
            if (string.IsNullOrWhiteSpace(output)) return list;

            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (string.IsNullOrEmpty(line)) continue;
                var parts = Regex.Split(line, @"\s+");
                if (parts.Length >= 2 && !parts[0].EndsWith(":") && (parts[1] == "fastboot" || parts[1] == "fastbootd"))
                {
                    list.Add(new FastbootDevice
                    {
                        Serial = parts[0],
                        Mode = parts[1]
                    });
                }
            }
            return list;
        }

        public static string DetectChipHint(string name, string pnpId)
        {
            string hay = ((name ?? "") + " " + (pnpId ?? "")).ToUpperInvariant();
            if (hay.Contains("VID_2717")) return "Xiaomi USB";
            if (hay.Contains("VID_0E8D") || hay.Contains("MEDIATEK") || hay.Contains("PRELOADER") || hay.Contains("MTK")) return "MediaTek";
            if (hay.Contains("VID_05C6") || hay.Contains("QUALCOMM") || hay.Contains("9008") || hay.Contains("HS-USB")) return "Qualcomm";
            if (hay.Contains("VID_04E8") || hay.Contains("SAMSUNG")) return "Samsung";
            if (hay.Contains("VID_1782") || hay.Contains("SPREADTRUM") || hay.Contains("UNISOC")) return "Unisoc / SPD";
            if (hay.Contains("VID_18D1") || hay.Contains("ANDROID") || hay.Contains("ADB")) return "Android / ADB";
            return "USB / Seri";
        }

        public static Dictionary<string, string> ParseGetprop(string output)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(output)) return map;

            var regex = new Regex(@"^\[([^\]]+)\]:\s*\[(.*)\]$");
            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in lines)
            {
                var m = regex.Match(raw.Trim());
                if (!m.Success) continue;
                string key = m.Groups[1].Value;
                string value = m.Groups[2].Value;
                string previous;
                if ((key.StartsWith("ro.boot.", StringComparison.OrdinalIgnoreCase) ||
                     key.Equals("ro.secureboot.lockstate", StringComparison.OrdinalIgnoreCase) ||
                     key.Equals("ro.oem_unlock_supported", StringComparison.OrdinalIgnoreCase)) &&
                     map.TryGetValue(key, out previous) && !string.Equals(previous, value, StringComparison.OrdinalIgnoreCase))
                    value = "conflict";
                map[key] = value;
            }
            return map;
        }

        public static string DeduplicateBaseband(string rawBaseband)
        {
            if (string.IsNullOrWhiteSpace(rawBaseband) || rawBaseband == "-") return "-";
            var parts = rawBaseband.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                                   .Select(p => p.Trim())
                                   .Where(p => !string.IsNullOrEmpty(p))
                                   .Distinct(StringComparer.OrdinalIgnoreCase)
                                   .ToList();
            if (parts.Count == 0) return "-";
            return string.Join(" | ", parts);
        }

        public static string ParseBinderParcelString(string output)
        {
            if (string.IsNullOrWhiteSpace(output)) return null;
            if (output.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) >= 0 ||
                output.IndexOf("SecurityException", StringComparison.OrdinalIgnoreCase) >= 0 ||
                output.IndexOf("requires", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return null;
            }

            // Android `service call` outputs lines like:
            //   0x00000000: 00000000 0000000f 00350038 00320031 '........8.5.1.2.'
            var sb = new System.Text.StringBuilder();
            var matches = Regex.Matches(output, @"'([^']*)'");
            foreach (Match m in matches)
            {
                sb.Append(m.Groups[1].Value);
            }
            string raw = sb.ToString().Replace(".", "").Trim();
            var digits = new System.Text.StringBuilder();
            foreach (char ch in raw)
            {
                if (char.IsDigit(ch)) digits.Append(ch);
            }
            string s = digits.ToString();
            return s.Length >= 14 ? s : null;
        }

        internal static string ImeiInputError(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.Any(c => c < '0' || c > '9')) return "Use digits only.";
            if (value.Length < 15) return "";
            if (value.Length > 15) return "Expected 15 digits.";
            if (value.All(c => c == '0')) return "All zeros are invalid.";
            return IsValidImei(value) ? "" : "Invalid check digit.";
        }

        public static bool IsValidImei(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 15 || value.Any(c => c < '0' || c > '9') || value.All(c => c == '0')) return false;
            int sum = 0;
            for (int i = 0; i < 15; i++)
            {
                int digit = value[i] - '0';
                if ((i & 1) == 1) { digit *= 2; if (digit > 9) digit -= 9; }
                sum += digit;
            }
            return sum % 10 == 0;
        }

        public static List<string> ParseTelephonyRegistry(string dumpsysOutput)
        {
            var summary = new List<string>();
            var lines = (dumpsysOutput ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            bool explicitPhones = lines.Any(line => Regex.IsMatch(line, @"^\s*Phone Id\s*=", RegexOptions.IgnoreCase));
            int slot = 0;
            bool hasService = false;
            var seen = new HashSet<int>();
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                var phone = Regex.Match(line, @"^Phone Id\s*=\s*(\d+)(?:\s+|[,:]\s*|$)", RegexOptions.IgnoreCase);
                if (phone.Success)
                {
                    int phoneId;
                    slot = int.TryParse(phone.Groups[1].Value, out phoneId) && phoneId < 16 ? phoneId + 1 : 0;
                    hasService = false;
                    line = line.Substring(phone.Length).Trim();
                }
                else if (line.StartsWith("Phone Id", StringComparison.OrdinalIgnoreCase))
                {
                    slot = 0;
                    hasService = false;
                    continue;
                }

                if (line.StartsWith("mServiceState=", StringComparison.OrdinalIgnoreCase))
                {
                    hasService = false;
                    if (!explicitPhones) slot++;
                    if (slot < 1 || slot > 16 || seen.Contains(slot)) continue;
                    string voice = ExtractMatch(line, @"mVoiceRegState=\d+\(([A-Za-z_ ]{1,40})\)", "-");
                    string data = ExtractMatch(line, @"mDataRegState=\d+\(([A-Za-z_ ]{1,40})\)", "-");
                    if (voice == "-" && data == "-") continue;
                    seen.Add(slot);
                    hasService = true;
                    string op = ExtractMatch(line, @"mOperatorAlphaLong=([^,{}\[\]]{1,64})(?=[,}]|$)", "-").Trim();
                    if (op == "null" || op == "-" || op.Length == 0)
                        op = ExtractMatch(line, @"mOperatorAlphaShort=([^,{}\[\]]{1,64})(?=[,}]|$)", "-").Trim();
                    if (op == "null" || op.Length == 0 || op.Any(char.IsControl)) op = "-";
                    string voiceTech = ExtractMatch(line, @"getRilVoiceRadioTechnology=\d+\(([^(){}]{1,32})\)", "-");
                    string dataTech = ExtractMatch(line, @"getRilDataRadioTechnology=\d+\(([^(){}]{1,32})\)", "-");
                    string bw = ExtractMatch(line, @"mCellBandwidths=\[(\d+)(?:,|\])", "");
                    string numeric = ExtractMatch(line, @"mOperatorNumeric=(\d{5,6})\b", "");
                    var codes = Regex.Match(line, @"\bmMcc=(\d{3})[,\s]+mMnc=(\d{2,3})\b");
                    string network = numeric.Length >= 5 ? numeric.Substring(0, 3) + "-" + numeric.Substring(3) :
                        codes.Success ? codes.Groups[1].Value + "-" + codes.Groups[2].Value : "-";
                    int khz;
                    string width = int.TryParse(bw, out khz) && khz > 0 && khz <= 400000
                        ? string.Format(CultureInfo.InvariantCulture, " ({0} MHz)", khz / 1000.0) : "";
                    summary.Add(string.Format("SIM Slot {0}: Voice={1} | Data={2}", slot, voice, data));
                    if (op != "-" || network != "-" || voiceTech != "-" || dataTech != "-")
                        summary.Add(string.Format("Operator / RAT: {0} [{1}] | Voice={2} | Data={3}{4}", op, network, voiceTech, dataTech, width));
                    string vops = VopsLabel(line);
                    if (vops != null) summary.Add("VoPS: " + vops);
                }
                else if (hasService && line.StartsWith("mDataConnectionState=", StringComparison.OrdinalIgnoreCase))
                {
                    int state;
                    string[] labels = { "Disconnected", "Connecting", "Connected", "Suspended", "Disconnecting", "Handover" };
                    string value = line.Substring("mDataConnectionState=".Length).Trim();
                    string label = int.TryParse(value, out state) && state >= 0 && state < labels.Length ? labels[state] : "Unknown";
                    summary.Add(string.Format("Data Link {0}: {1}", slot, label));
                    hasService = false;
                }
            }
            return summary;
        }

        private static string VopsLabel(string line)
        {
            var states = new HashSet<string>();
            // Android uses different numeric VoPS enums for LTE and NR. Neither indicates a live VoLTE call.
            foreach (Match match in Regex.Matches(line, @"\b(Lte|Nr)VopsSupportInfo\s*[:{]\s*mVopsSupport\s*=\s*(\d+)\b", RegexOptions.IgnoreCase))
            {
                bool lte = match.Groups[1].Value.Equals("Lte", StringComparison.OrdinalIgnoreCase);
                string code = match.Groups[2].Value;
                if (code == "2" || (!lte && code == "1")) states.Add("Supported");
                else if (code == (lte ? "3" : "0")) states.Add("Not supported");
                else states.Add("Unknown");
            }
            if (states.Count > 0) return states.Count == 1 ? states.First() : "Unknown";
            string flag = ExtractMatch(line, @"\b(?:mVopsSupport|mVopsSupported|mVopsInfo)\s*=\s*([A-Za-z0-9_]+)\b", "");
            switch (flag.ToUpperInvariant())
            {
                case "TRUE": case "SUPPORTED": return "Supported";
                case "FALSE": case "NOT_SUPPORTED": return "Not supported";
                case "": return null;
                default: return "Unknown";
            }
        }

        private static string ExtractMatch(string input, string pattern, string fallback)
        {
            var m = Regex.Match(input, pattern);
            return m.Success ? m.Groups[1].Value : fallback;
        }

        public static void ParseDumpsysBattery(string output, out string level, out string status, out string temp)
        {
            string h, v;
            ParseDumpsysBatteryFull(output, out level, out status, out temp, out h, out v);
        }

        public static void ParseDumpsysBatteryFull(string output, out string level, out string status, out string temp, out string health, out string voltage)
        {
            level = "-";
            status = "-";
            temp = "-";
            health = "-";
            voltage = "-";
            if (string.IsNullOrWhiteSpace(output)) return;

            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.StartsWith("level:", StringComparison.OrdinalIgnoreCase))
                    level = line.Substring(6).Trim() + "%";
                else if (line.StartsWith("status:", StringComparison.OrdinalIgnoreCase))
                {
                    string code = line.Substring(7).Trim();
                    if (code == "2") status = "Charging";
                    else if (code == "3") status = "Discharging";
                    else if (code == "4") status = "Not charging";
                    else if (code == "5") status = "Full";
                    else status = code;
                }
                else if (line.StartsWith("health:", StringComparison.OrdinalIgnoreCase))
                {
                    string code = line.Substring(7).Trim();
                    if (code == "2") health = "Good";
                    else if (code == "3") health = "Overheat";
                    else if (code == "4") health = "Dead";
                    else if (code == "5") health = "Over Voltage";
                    else if (code == "7") health = "Cold";
                    else health = code;
                }
                else if (line.StartsWith("voltage:", StringComparison.OrdinalIgnoreCase))
                {
                    int mv;
                    if (int.TryParse(line.Substring(8).Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out mv))
                        voltage = (mv / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " V";
                }
                else if (line.StartsWith("temperature:", StringComparison.OrdinalIgnoreCase))
                {
                    int tenths;
                    if (int.TryParse(line.Substring(12).Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out tenths))
                        temp = (tenths / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " °C";
                }
            }
        }

        public static string ParseMemInfoTotal(string output)
        {
            if (string.IsNullOrWhiteSpace(output)) return "-";
            var m = Regex.Match(output, @"MemTotal:\s+(\d+)\s+kB", RegexOptions.IgnoreCase);
            if (!m.Success) return "-";
            double kb;
            if (double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out kb))
            {
                double gb = kb / (1024.0 * 1024.0);
                return gb.ToString("0.0", CultureInfo.InvariantCulture) + " GB";
            }
            return "-";
        }

        public static string ParseWmSize(string output)
        {
            if (string.IsNullOrWhiteSpace(output)) return "-";
            var m = Regex.Match(output, @"Physical size:\s*([0-9]+x[0-9]+)", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(output, @"([0-9]+x[0-9]+)");
            return m.Success ? m.Groups[1].Value : "-";
        }

        public static string ParseWmDensity(string output)
        {
            if (string.IsNullOrWhiteSpace(output)) return "-";
            var m = Regex.Match(output, @"(\d+)\s*$");
            return m.Success ? m.Groups[1].Value + " dpi" : "-";
        }

        public static FastbootInfo ParseFastbootGetvarAll(string serial, string output)
        {
            var info = new FastbootInfo { Serial = serial };
            if (string.IsNullOrWhiteSpace(output)) return info;

            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.StartsWith("(bootloader)", StringComparison.OrdinalIgnoreCase))
                    line = line.Substring(12).Trim();

                var match = Regex.Match(line, @"^([A-Za-z0-9_.-]+(?::[A-Za-z0-9_.-]+)?)\s*:\s*(\S.*)$");
                if (!match.Success) continue;

                string key = match.Groups[1].Value;
                string val = match.Groups[2].Value;
                if (string.IsNullOrEmpty(key) ||
                    key.Equals("all", StringComparison.OrdinalIgnoreCase) ||
                    Regex.IsMatch(key, @"^(?:error|warning|fastboot|failed|info)(?:$|:)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
                    key.Equals("finished", StringComparison.OrdinalIgnoreCase))
                    continue;
                string prior;
                if ((key.Equals("unlocked", StringComparison.OrdinalIgnoreCase) ||
                     key.Equals("is-userspace", StringComparison.OrdinalIgnoreCase) ||
                     key.Equals("serialno", StringComparison.OrdinalIgnoreCase)) &&
                    info.RawVars.TryGetValue(key, out prior) && !string.Equals(prior, val, StringComparison.OrdinalIgnoreCase))
                    val = "conflict";
                info.RawVars[key] = val;
            }

            string v;
            if (info.RawVars.TryGetValue("product", out v)) info.Product = v;
            if (info.RawVars.TryGetValue("variant", out v)) info.Variant = v;
            if (info.RawVars.TryGetValue("unlocked", out v)) info.BootloaderUnlocked = v;
            if (info.RawVars.TryGetValue("secure", out v)) info.Secure = v;
            if (info.RawVars.TryGetValue("current-slot", out v)) info.CurrentSlot = v;
            if (info.RawVars.TryGetValue("slot-count", out v)) info.SlotCount = v;
            if (info.RawVars.TryGetValue("anti", out v)) info.AntiVersion = v;
            return info;
        }

        internal static List<string[]> FastbootRows(FastbootInfo info, bool slots)
        {
            string[] fields = slots ? new[] { "slot-successful", "slot-unbootable", "slot-retry-count" }
                : new[] { "partition-size", "partition-type", "is-logical" };
            var rows = new SortedDictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in info.RawVars)
            {
                int split = pair.Key.IndexOf(':');
                if (split < 1) continue;
                string field = pair.Key.Substring(0, split);
                int column = Array.FindIndex(fields, f => f.Equals(field, StringComparison.OrdinalIgnoreCase));
                if (column < 0) continue;
                string name = pair.Key.Substring(split + 1);
                if (!rows.ContainsKey(name)) rows.Add(name, new[] { name, "-", "-", "-" });
                string value = pair.Value;
                ulong size;
                if (!slots && column == 0 && value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                    ulong.TryParse(value.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out size))
                    value = size.ToString("N0");
                rows[name][column + 1] = value;
            }
            return rows.Values.ToList();
        }

        public static List<PartitionInfo> ParseDfPartitions(string output)
        {
            var list = new List<PartitionInfo>();
            if (string.IsNullOrWhiteSpace(output)) return list;

            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.StartsWith("Filesystem", StringComparison.OrdinalIgnoreCase)) continue;
                var parts = Regex.Split(line, @"\s+");
                if (parts.Length < 6 || !Regex.IsMatch(parts[4], @"^\d+%$")) continue;
                list.Add(new PartitionInfo
                {
                    Filesystem = parts[0],
                    Size = parts[1],
                    Used = parts[2],
                    Available = parts[3],
                    UsePercent = parts[4],
                    MountedOn = parts[5]
                });
            }
            return list;
        }

        internal static string ForegroundPackage(string output)
        {
            var component = ForegroundComponent(output);
            return component == null ? null : component.Split('/')[0];
        }

        internal static string ForegroundComponent(string output)
        {
            foreach (string line in (output ?? "").Split('\n'))
            {
                var m = Regex.Match(line, @"^\s*(?:mResumedActivity|topResumedActivity|mCurrentFocus|mFocusedApp)\s*[:=].*?\s([a-zA-Z0-9_.]+)/([a-zA-Z0-9_.$]+)");
                if (!m.Success) continue;
                string package = m.Groups[1].Value, activity = m.Groups[2].Value;
                return package + "/" + (activity.StartsWith(".") ? package + activity : activity);
            }
            return null;
        }

        // Resolve only enabled, exported activities from MATCH_SYSTEM_ONLY queries.
        // ApplicationInfo may also contain a name, label and permission for the app itself.
        internal static string SmartTestLauncher(string output)
        {
            return PublicTestActivity(output, null);
        }

        internal static string PublicTestActivity(string output, string requiredPackage)
        {
            var targets = new HashSet<string>(StringComparer.Ordinal);
            foreach (var record in Regex.Split(output ?? "", @"(?m)^[ \t]*Activity #\d+:[ \t]*\r?$").Skip(1))
            {
                var info = Regex.Split(record, @"(?m)^[ \t]*ActivityInfo:[ \t]*\r?$");
                if (info.Length != 2) continue;
                string activity = Regex.Split(info[1], @"(?m)^[ \t]*ApplicationInfo:")[0];
                if (!Regex.IsMatch(activity, @"(?m)^[ \t]*enabled=true[ \t]+exported=true\b") ||
                    Regex.IsMatch(activity, @"(?m)^[ \t]*permission=[ \t]*\S+")) continue;
                var package = Regex.Match(activity, @"(?m)^[ \t]*packageName=([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)+)[ \t]*\r?$").Groups[1].Value;
                var name = Regex.Match(activity, @"(?m)^[ \t]*name=([A-Za-z0-9_.]+)[ \t]*\r?$").Groups[1].Value;
                if (package.Length == 0 || name.Length == 0 || !Regex.IsMatch(package, @"^[A-Za-z0-9_.]+$")) continue;
                if (name.StartsWith(".")) name = package + name;
                if (!name.StartsWith(package + ".", StringComparison.Ordinal)) continue;
                bool exactClass = Regex.IsMatch(name, @"\.SmartTestConfig(?:Activity)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                bool exactLabel = Regex.IsMatch(activity, @"\bnonLocalizedLabel=Smart Test Config(?:[ \t]+icon=|[ \t]*\r?$)", RegexOptions.Multiline);
                if (requiredPackage != null ? package == requiredPackage : exactClass || exactLabel)
                    targets.Add(package + "/" + name);
            }
            if (targets.Count > 1) throw new InvalidDataException("More than one matching test activity. No screen opened.");
            return targets.SingleOrDefault();
        }

        internal static bool ActivityOpened(ActionResult result)
        {
            if (result == null || !result.Success || result.ExitCode != 0 || !string.IsNullOrWhiteSpace(result.Error)) return false;
            string output = result.Stdout + "\n" + result.Stderr;
            return CommandError(output) == null && Regex.IsMatch(output, @"(?im)^\s*Status:\s*ok\s*$") &&
                !Regex.IsMatch(output, @"(?i)Error:|Exception|Permission Denial|unable to resolve|Error type", RegexOptions.CultureInvariant);
        }

        internal static System.IO.Compression.ZipArchiveEntry UniqueEntry(System.IO.Compression.ZipArchive zip, string name)
        {
            var matches = zip.Entries.Where(entry => entry.FullName == name).Take(2).ToArray();
            if (matches.Length > 1) throw new InvalidDataException("Duplicate ZIP entry: " + name);
            return matches.FirstOrDefault();
        }

        private static void CheckOtaPayload(System.IO.Compression.ZipArchiveEntry payload)
        {
            // Android update_engine v2. All integer fields in the 24-byte header are big-endian.
            const int headerSize = 24;
            if (payload.Length < headerSize) throw new InvalidDataException("Truncated OTA payload header.");
            using (var input = new BinaryReader(payload.Open()))
            {
                if (!input.ReadBytes(4).SequenceEqual(new byte[] { 67, 114, 65, 85 }))
                    throw new InvalidDataException("Invalid OTA payload header.");
                long version = System.Net.IPAddress.NetworkToHostOrder(input.ReadInt64());
                if (version != 2) throw new InvalidDataException("Unsupported OTA payload version.");
                long manifest = System.Net.IPAddress.NetworkToHostOrder(input.ReadInt64());
                uint signature = (uint)System.Net.IPAddress.NetworkToHostOrder(input.ReadInt32());
                if (manifest <= 0 || manifest > payload.Length - headerSize - signature)
                    throw new InvalidDataException("Invalid OTA manifest or metadata signature length.");
                if (input.BaseStream.ReadByte() < 0) throw new InvalidDataException("Missing OTA manifest.");
            }
        }

        internal static List<KeyValuePair<string, string>> InspectOta(string path)
        {
            var data = new List<KeyValuePair<string, string>>();
            using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
            {
                var payload = UniqueEntry(zip, "payload.bin");
                var script = UniqueEntry(zip, "META-INF/com/google/android/update-binary");
                var metadata = UniqueEntry(zip, "META-INF/com/android/metadata");
                if (payload != null)
                {
                    CheckOtaPayload(payload);
                    data.Add(new KeyValuePair<string, string>("Package", "A/B OTA"));
                }
                else if (script != null && script.Length > 0)
                {
                    using (var stream = script.Open())
                        if (stream.ReadByte() < 0) throw new InvalidDataException("Missing recovery updater.");
                    data.Add(new KeyValuePair<string, string>("Package", "Recovery ZIP"));
                }
                else throw new InvalidDataException("No OTA payload or recovery updater found.");
                if (metadata == null) return data;
                if (metadata.Length > 65536) throw new InvalidDataException("OTA metadata is too large.");
                using (var reader = new StreamReader(metadata.Open()))
                {
                    char[] buffer = new char[65537];
                    int length = reader.ReadBlock(buffer, 0, buffer.Length);
                    if (length == buffer.Length) throw new InvalidDataException("OTA metadata is too large.");
                    foreach (var line in new string(buffer, 0, length).Split('\n'))
                    {
                        var pair = line.Trim().Split(new[] { '=' }, 2);
                        if (pair.Length != 2 || pair[1].Length > 512) continue;
                        switch (pair[0])
                        {
                            case "pre-device": data.Add(new KeyValuePair<string,string>("Device", pair[1])); break;
                            case "post-build-incremental": data.Add(new KeyValuePair<string,string>("Build", pair[1])); break;
                            case "post-security-patch-level": data.Add(new KeyValuePair<string,string>("Security patch", pair[1])); break;
                            case "post-sdk-level": data.Add(new KeyValuePair<string,string>("SDK", pair[1])); break;
                        }
                    }
                }
            }
            return data;
        }

        public static List<PackageInfo> ParsePackageList(string output, bool isSystem, bool isDisabled)
        {
            var list = new List<PackageInfo>();
            if (string.IsNullOrWhiteSpace(output)) return list;

            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.StartsWith("package:", StringComparison.OrdinalIgnoreCase))
                {
                    string pkg = line.Substring(8).Trim();
                    if (!string.IsNullOrEmpty(pkg))
                    {
                        list.Add(new PackageInfo { PackageName = pkg, IsSystem = isSystem, IsDisabled = isDisabled });
                    }
                }
            }
            return list;
        }

        internal static List<FirmwarePartEntry> LoadPartitionTables(string[] paths, bool scatter)
        {
            var entries = new List<FirmwarePartEntry>();
            long total = 0;
            foreach (var path in paths)
            {
                total += new FileInfo(path).Length;
                if (total > 32 * 1024 * 1024) throw new InvalidDataException("Select at most 32 MB of partition tables.");
                string content = File.ReadAllText(path);
                var table = scatter ? ParseMtkScatterFile(content) : ParseQualcommRawprogramXml(content);
                if (table.Count == 0) throw new InvalidDataException("No partitions in " + Path.GetFileName(path));
                foreach (var item in table) item.Source = Path.GetFileName(path);
                entries.AddRange(table);
            }
            return entries;
        }

        public static List<FirmwarePartEntry> ParseQualcommRawprogramXml(string xmlContent)
        {
            var list = new List<FirmwarePartEntry>();
            if (string.IsNullOrWhiteSpace(xmlContent)) return list;

            XDocument doc;
            var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null };
            using (var reader = System.Xml.XmlReader.Create(new StringReader(xmlContent), settings)) doc = XDocument.Load(reader);
            foreach (var el in doc.Descendants("program"))
            {
                string label = (string)el.Attribute("label") ?? "-";
                string file = (string)el.Attribute("filename") ?? "";
                string sector = (string)el.Attribute("start_sector") ?? "-";
                string numSec = (string)el.Attribute("num_partition_sectors") ?? "-";
                list.Add(new FirmwarePartEntry
                {
                    PartitionName = label,
                    FileName = string.IsNullOrEmpty(file) ? "(none)" : file,
                    Lun = (string)el.Attribute("physical_partition_number") ?? "-",
                    TypeOrSector = sector,
                    SizeOrSectors = numSec
                });
            }
            return list;
        }

        public static List<FirmwarePartEntry> ParseMtkScatterFile(string scatterContent)
        {
            var list = new List<FirmwarePartEntry>();
            if (string.IsNullOrWhiteSpace(scatterContent)) return list;

            string curPart = null, curFile = null, curType = null, curSize = null;
            var lines = scatterContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.StartsWith("- partition_index:", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrEmpty(curPart))
                    {
                        list.Add(new FirmwarePartEntry { PartitionName = curPart, FileName = curFile ?? "NONE", TypeOrSector = curType ?? "-", SizeOrSectors = curSize ?? "-" });
                    }
                    curPart = curFile = curType = curSize = null;
                }
                else if (line.StartsWith("partition_name:", StringComparison.OrdinalIgnoreCase)) curPart = line.Substring(15).Trim();
                else if (line.StartsWith("file_name:", StringComparison.OrdinalIgnoreCase)) curFile = line.Substring(10).Trim();
                else if (line.StartsWith("operation_type:", StringComparison.OrdinalIgnoreCase)) curType = line.Substring(15).Trim();
                else if (line.StartsWith("partition_size:", StringComparison.OrdinalIgnoreCase)) curSize = line.Substring(15).Trim();
            }
            if (!string.IsNullOrEmpty(curPart))
            {
                list.Add(new FirmwarePartEntry { PartitionName = curPart, FileName = curFile ?? "NONE", TypeOrSector = curType ?? "-", SizeOrSectors = curSize ?? "-" });
            }
            return list;
        }
    }
}
