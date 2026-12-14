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
                if (parts.Length < 2) continue;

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
                if (parts.Length >= 1)
                {
                    list.Add(new FastbootDevice
                    {
                        Serial = parts[0],
                        Mode = parts.Length >= 2 ? parts[1] : "fastboot"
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
                if (m.Success) map[m.Groups[1].Value] = m.Groups[2].Value;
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
            if (string.IsNullOrWhiteSpace(dumpsysOutput))
            {
                summary.Add("Telephony Registry : No data available");
                return summary;
            }

            var lines = dumpsysOutput.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int simIndex = 0;

            foreach (var raw in lines)
            {
                string line = raw.Trim();
                // Some Android releases prefix each phone's fields with "Phone Id=X".
                // Never print the raw ServiceState object: it can span thousands of characters.
                int stateOffset = line.IndexOf("mServiceState=", StringComparison.OrdinalIgnoreCase);
                if (stateOffset > 0) line = line.Substring(stateOffset);
                if (line.StartsWith("mServiceState=", StringComparison.OrdinalIgnoreCase))
                {
                    simIndex++;
                    string voice = ExtractMatch(line, @"mVoiceRegState=\d+\(([^)]+)\)", "-");
                    string data = ExtractMatch(line, @"mDataRegState=\d+\(([^)]+)\)", "-");
                    string op = ExtractMatch(line, @"mOperatorAlphaLong=([^,}]+)", "-").Trim();
                    string voiceTech = ExtractMatch(line, @"getRilVoiceRadioTechnology=\d+\(([^)]+)\)", "-");
                    string dataTech = ExtractMatch(line, @"getRilDataRadioTechnology=\d+\(([^)]+)\)", "-");
                    string bw = ExtractMatch(line, @"mCellBandwidths=\[(\d+)(?:,|\])", "");
                    string mcc = ExtractMatch(line, @"mMcc=([^,\s}]+)", "");
                    string mnc = ExtractMatch(line, @"mMnc=([^,\s}]+)", "");
                    if (mcc.Length == 0 || mnc.Length == 0)
                    {
                        string numeric = ExtractMatch(line, @"mOperatorNumeric=(\d{5,6})", "");
                        if (numeric.Length >= 5) { mcc = numeric.Substring(0, 3); mnc = numeric.Substring(3); }
                    }
                    string mccMnc = (!string.IsNullOrEmpty(mcc) && !string.IsNullOrEmpty(mnc)) ? (mcc + "-" + mnc) : "-";

                    if ((voice == "OUT_OF_SERVICE" || voice == "POWER_OFF") && (op == "null" || op == "-"))
                    {
                        summary.Add(string.Format("SIM Slot {0}       : ABSENT / OUT_OF_SERVICE", simIndex));
                    }
                    else
                    {
                        int bwKhz;
                        string bwText = int.TryParse(bw, out bwKhz) && bwKhz > 0 ? string.Format(" ({0} MHz)", bwKhz / 1000.0) : "";
                        summary.Add(string.Format("SIM Slot {0}       : Voice={1} | Data={2}", simIndex, voice, data));
                        summary.Add(string.Format("  Operator / RAT : {0} [{1}] | Voice={2} | Data={3}{4}", op, mccMnc, voiceTech, dataTech, bwText));
                        string vops = ExtractMatch(line, @"(?:mVopsSupport|mVopsSupported|mVopsInfo)=([^,}]+)", "");
                        if (vops.Length > 0) summary.Add("  VoPS / VoLTE   : " + (vops.Equals("SUPPORTED", StringComparison.OrdinalIgnoreCase) || vops.Equals("true", StringComparison.OrdinalIgnoreCase) ? "Supported" : "Unknown"));
                    }
                }
                else if (line.StartsWith("mDataConnectionState=", StringComparison.OrdinalIgnoreCase) && simIndex > 0)
                {
                    string dc = line.Substring("mDataConnectionState=".Length).Trim();
                    string dcLabel = dc == "2" ? "Connected" : (dc == "0" ? "Disconnected" : (dc == "-1" ? "Absent/Idle" : dc));
                    summary.Add(string.Format("  Data Link {0}    : {1}", simIndex, dcLabel));
                }
            }

            if (summary.Count == 0)
                summary.Add("Telephony Registry : No active phone slots parsed");

            return summary;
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

                int idx = line.IndexOf(':');
                if (idx <= 0) continue;

                string key = line.Substring(0, idx).Trim();
                string val = line.Substring(idx + 1).Trim();
                if (string.IsNullOrEmpty(key) ||
                    key.Equals("all", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("Finished. Total time", StringComparison.OrdinalIgnoreCase))
                    continue;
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
                if (parts.Length < 6) continue;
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

        public static List<FirmwarePartEntry> ParseQualcommRawprogramXml(string xmlContent)
        {
            var list = new List<FirmwarePartEntry>();
            if (string.IsNullOrWhiteSpace(xmlContent)) return list;

            var doc = XDocument.Parse(xmlContent);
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
                    TypeOrSector = "Sector " + sector,
                    SizeOrSectors = numSec + " sectors"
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
