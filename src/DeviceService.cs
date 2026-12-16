using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace OpenDFT
{
    public sealed class DeviceService
    {
        private string _adbPath;
        private string _fastbootPath;
        private readonly object _processGate = new object();
        private Process _activeProcess;
        private volatile bool _cancelRequested;

        public bool IsCancelled { get { return _cancelRequested; } }

        public void BeginOperation() { _cancelRequested = false; }

        public void CancelCurrentOperation()
        {
            _cancelRequested = true;
            lock (_processGate)
            {
                if (_activeProcess != null)
                    try { if (!_activeProcess.HasExited) _activeProcess.Kill(); } catch { }
            }
        }

        private void ThrowIfCancelled()
        {
            if (_cancelRequested) throw new OperationCanceledException("Operation cancelled by user.");
        }

        public DeviceService()
        {
            RefreshToolPaths();
        }

        public void RefreshToolPaths()
        {
            _adbPath = FindExecutable("adb.exe");
            _fastbootPath = FindExecutable("fastboot.exe");
        }

        private static string FindExecutable(string exeName)
        {
            var candidates = new List<string>();
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(localAppData))
            {
                candidates.Add(Path.Combine(localAppData, "Android", "Sdk", "platform-tools", exeName));
            }
            candidates.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, exeName));
            candidates.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "platform-tools", exeName));
            candidates.Add(Path.Combine(@"C:\platform-tools", exeName));

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in pathEnv.Split(';'))
            {
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    string path = dir.Trim().Trim('"');
                    if (path.Length > 0 && path.IndexOfAny(Path.GetInvalidPathChars()) < 0)
                        candidates.Add(Path.Combine(path, exeName));
                }
            }

            foreach (var c in candidates)
            {
                if (File.Exists(c)) return c;
            }
            return null;
        }

        internal TwrpEfs RecoveryEfs(string serial)
        {
            return new TwrpEfs(serial, (args, timeout) => RunProcess(_adbPath, args, timeout), () => IsCancelled);
        }

        internal static string QuoteArg(string arg)
        {
            if (string.IsNullOrEmpty(arg)) return "\"\"";
            if (arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return arg;
            // Windows consumes paired backslashes immediately before a quote.
            var quoted = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') { slashes++; continue; }
                quoted.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
                slashes = 0;
            }
            return quoted.Append('\\', slashes * 2).Append('"').ToString();
        }

        private ActionResult RunProcess(string exePath, IEnumerable<string> args, int timeoutMs = 20000, Stream binaryOutput = null)
        {
            if (_cancelRequested) return new ActionResult { Success = false, ExitCode = -1, Error = "Operation cancelled by user." };
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                return new ActionResult
                {
                    Success = false,
                    ExitCode = -1,
                    Error = "Araç bulunamadı: " + (exePath ?? "null")
                };
            }

            var argList = new List<string>();
            if (args != null)
            {
                foreach (var a in args) argList.Add(QuoteArg(a));
            }

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = string.Join(" ", argList),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            Process running = null;

            try
            {
                using (var proc = new Process { StartInfo = psi })
                {
                    running = proc;
                    proc.Start();
                    lock (_processGate) _activeProcess = proc;
                    if (_cancelRequested) { try { proc.Kill(); } catch { } }
                    var stdout = binaryOutput == null ? proc.StandardOutput.ReadToEndAsync() : null;
                    Task readOutput = stdout == null ? proc.StandardOutput.BaseStream.CopyToAsync(binaryOutput) : stdout;
                    var stderr = proc.StandardError.ReadToEndAsync();

                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch { }
                        proc.WaitForExit(1500);
                        return new ActionResult
                        {
                            Success = false,
                            ExitCode = -1,
                            Error = "İşlem zaman aşımına uğradı (" + (timeoutMs / 1000) + "s)."
                        };
                    }

                    if (_cancelRequested)
                        return new ActionResult { Success = false, ExitCode = -1, Error = "Operation cancelled by user." };
                    // An inherited pipe can stay open after the tool itself exits.
                    if (!Task.WhenAll(readOutput, stderr).Wait(5000))
                        return new ActionResult { ExitCode = -1, Error = "Timed out reading the tool response." };
                    string output = stdout == null ? "" : stdout.Result.Trim();
                    string errors = stderr.Result.Trim();
                    return new ActionResult
                    {
                        Success = proc.ExitCode == 0,
                        ExitCode = proc.ExitCode,
                        Stdout = output,
                        Stderr = errors,
                        Error = proc.ExitCode == 0 ? null : errors.Length > 0 ? errors :
                            output.Length > 0 ? output : "Tool exited with code " + proc.ExitCode + "."
                    };
                }
            }
            catch (Exception ex)
            {
                return new ActionResult
                {
                    Success = false,
                    ExitCode = -1,
                    Error = ex.Message
                };
            }
            finally
            {
                lock (_processGate)
                    if (ReferenceEquals(_activeProcess, running)) _activeProcess = null;
            }
        }

        public ToolsStatus GetToolsStatus()
        {
            RefreshToolPaths();
            var status = new ToolsStatus
            {
                AdbFound = !string.IsNullOrEmpty(_adbPath),
                AdbPath = _adbPath,
                FastbootFound = !string.IsNullOrEmpty(_fastbootPath),
                FastbootPath = _fastbootPath
            };

            if (status.AdbFound)
            {
                var res = RunProcess(_adbPath, new[] { "version" }, 5000);
                if (res.Success && !string.IsNullOrEmpty(res.Stdout))
                    status.AdbVersion = res.Stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];
            }

            if (status.FastbootFound)
            {
                var res = RunProcess(_fastbootPath, new[] { "--version" }, 5000);
                string text = !string.IsNullOrEmpty(res.Stdout) ? res.Stdout : res.Stderr;
                if (!string.IsNullOrEmpty(text))
                    status.FastbootVersion = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];
            }

            return status;
        }

        public List<AdbDevice> ListAdbDevices()
        {
            var res = RunProcess(_adbPath, new[] { "devices", "-l" }, 8000);
            if (!res.Success) throw new IOException("ADB device scan failed: " + (res.Error ?? res.Stderr ?? "Unknown error"));
            return OutputParsers.ParseAdbDevices(res.Stdout);
        }

        public List<FastbootDevice> ListFastbootDevices()
        {
            var res = RunProcess(_fastbootPath, new[] { "devices" }, 8000);
            if (!res.Success) throw new IOException("Fastboot device scan failed: " + (res.Error ?? res.Stderr ?? "Unknown error"));
            return OutputParsers.ParseFastbootDevices(res.Stdout);
        }

        internal static bool IsUniqueDiagTarget(IEnumerable<ComPortInfo> devices, ComPortInfo selected)
        {
            if (!DiagPortProbe.IsCandidate(selected) || string.IsNullOrWhiteSpace(selected.PnpDeviceId)) return false;
            var matches = devices.Where(port => string.Equals(port.ComPort, selected.ComPort,
                StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            return matches.Count == 1 && DiagPortProbe.IsCandidate(matches[0]) &&
                string.Equals(matches[0].PnpDeviceId, selected.PnpDeviceId, StringComparison.OrdinalIgnoreCase);
        }

        public List<ComPortInfo> ListComPorts()
        {
            var result = new List<ComPortInfo>();
            var comRegex = new Regex(@"\((COM\d+)\)", RegexOptions.IgnoreCase);

            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name, Description, Manufacturer, PNPDeviceID FROM Win32_PnPEntity " +
                    "WHERE Name LIKE '%(COM%' OR PNPDeviceID LIKE '%VID_2717%' OR PNPDeviceID LIKE '%VID_0E8D%' " +
                    "OR PNPDeviceID LIKE '%VID_05C6%' OR PNPDeviceID LIKE '%VID_04E8%' OR PNPDeviceID LIKE '%VID_1782%' " +
                    "OR PNPDeviceID LIKE '%VID_18D1%'"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        string name = Convert.ToString(obj["Name"] ?? "");
                        string desc = Convert.ToString(obj["Description"] ?? "");
                        string mfg = Convert.ToString(obj["Manufacturer"] ?? "");
                        string pnp = Convert.ToString(obj["PNPDeviceID"] ?? "");

                        string comPort = null;
                        var m = comRegex.Match(name);
                        if (m.Success) comPort = m.Groups[1].Value;

                        result.Add(new ComPortInfo
                        {
                            Name = name,
                            Description = desc,
                            Manufacturer = mfg,
                            PnpDeviceId = pnp,
                            ComPort = comPort,
                            ChipHint = OutputParsers.DetectChipHint(name, pnp)
                        });
                    }
                }
            }
            catch (ManagementException ex)
            {
                throw new IOException("Windows USB scan failed: " + ex.Message, ex);
            }

            return result;
        }

        public DeviceDetailedInfo ReadDeviceDetailedInfo(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            var propRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "getprop" }, 10000);
            var props = OutputParsers.ParseGetprop(propRes.Stdout);
            if (!propRes.Success || props.Count == 0)
                throw new IOException("ADB getprop failed: " + (propRes.Error ?? "No device properties returned."));

            var batRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "dumpsys", "battery" }, 8000);
            string bLevel, bStatus, bTemp, bHealth, bVolt;
            OutputParsers.ParseDumpsysBatteryFull(batRes.Stdout, out bLevel, out bStatus, out bTemp, out bHealth, out bVolt);

            var memRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "head -n 3 /proc/meminfo" }, 5000);
            var wmSizeRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "wm size" }, 5000);
            var wmDenRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "wm density" }, 5000);
            var dfDataRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "df -h /data" }, 5000);
            var seRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "getenforce" }, 5000);
            var suRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "su -c 'id -u'" }, 5000);
            var unameRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "uname -r" }, 5000);

            var dfParts = OutputParsers.ParseDfPartitions(dfDataRes.Stdout);
            string dataSummary = dfParts.Count > 0
                ? string.Format("{0} Free / {1} Total ({2} Used)", dfParts[0].Available, dfParts[0].Size, dfParts[0].UsePercent)
                : "-";

            string miOs = FirstProp(props, new[] { "ro.mi.os.version.name", "ro.miui.ui.version.name", "ro.build.display.id" }, "-");
            string market = FirstProp(props, new[] { "ro.product.marketname", "ro.product.vendor.marketname", "ro.product.odm.marketname" }, "-");
            string region = FirstProp(props, new[] { "ro.miui.region", "ro.boot.hwc", "ro.product.mod_device" }, "-");
            string lockedLabel = BootLockState(props);
            string oneUiRaw = FirstProp(props, new[] { "ro.build.version.oneui" }, "");
            string oneUiLabel = string.IsNullOrEmpty(oneUiRaw) ? "-" : oneUiRaw;
            string slotClean = ActiveBootSlot(props);

            string imei1, imei2;
            ReadReadOnlyImeiViaAdb(s, props, RootAccessGranted(suRes), out imei1, out imei2);
            ThrowIfCancelled();

            return new DeviceDetailedInfo
            {
                Serial = s,
                Manufacturer = FirstProp(props, new[] { "ro.product.manufacturer" }, "-"),
                Brand = FirstProp(props, new[] { "ro.product.brand" }, "-"),
                Model = FirstProp(props, new[] { "ro.product.model" }, "-"),
                MarketName = market,
                Codename = FirstProp(props, new[] { "ro.product.device", "ro.product.name" }, "-"),
                AndroidVersion = FirstProp(props, new[] { "ro.build.version.release" }, "-"),
                SdkVersion = FirstProp(props, new[] { "ro.build.version.sdk" }, "-"),
                MiuiOrOsVersion = miOs,
                BuildId = FirstProp(props, new[] { "ro.build.id" }, "-"),
                IncrementalVersion = FirstProp(props, new[] { "ro.build.version.incremental" }, "-"),
                SecurityPatch = FirstProp(props, new[] { "ro.build.version.security_patch" }, "-"),
                RegionSku = region,
                Hardware = FirstProp(props, new[] { "ro.hardware", "ro.boot.hardware" }, "-").ToUpperInvariant(),
                Board = FirstProp(props, new[] { "ro.board.platform" }, "-").ToUpperInvariant(),
                CpuAbi = FirstProp(props, new[] { "ro.product.cpu.abi" }, "-"),
                Bootloader = FirstProp(props, new[] { "ro.bootloader" }, "-"),
                FlashLocked = lockedLabel,
                VerifiedBootState = FirstProp(props, new[] { "ro.boot.verifiedbootstate" }, "-"),
                VbmetaState = FirstProp(props, new[] { "ro.boot.vbmeta.device_state" }, "-"),
                Baseband = OutputParsers.DeduplicateBaseband(FirstProp(props, new[] { "gsm.version.baseband" }, "-")),
                SimState = FirstProp(props, new[] { "gsm.sim.state" }, "-"),
                OperatorName = FirstProp(props, new[] { "gsm.operator.alpha", "gsm.sim.operator.alpha" }, "-").Trim(','),
                AbSlot = slotClean,
                DynamicPartitions = FirstProp(props, new[] { "ro.boot.dynamic_partitions" }, "-"),
                EncryptionState = FirstProp(props, new[] { "ro.crypto.state" }, "-"),
                Selinux = !string.IsNullOrEmpty(seRes.Stdout) ? seRes.Stdout : "-",
                DisplayResolution = OutputParsers.ParseWmSize(wmSizeRes.Stdout),
                DisplayDensity = OutputParsers.ParseWmDensity(wmDenRes.Stdout),
                RamTotal = OutputParsers.ParseMemInfoTotal(memRes.Stdout),
                DataStorageSummary = dataSummary,
                BatteryLevel = bLevel,
                BatteryStatus = bStatus,
                BatteryTemp = bTemp,
                BatteryHealth = bHealth,
                BatteryVoltage = bVolt,
                UsbConfig = FirstProp(props, new[] { "sys.usb.config", "persist.sys.usb.config" }, "-"),
                RootStatus = RootAccessStatus(suRes),
                SamsungCsc = FirstProp(props, new[] { "ro.csc.sales_code", "ril.sales_code" }, "-"),
                KnoxWarrantyBit = FirstProp(props, new[] { "ro.boot.warranty_bit", "ro.warranty_bit" }, "-"),
                OneUiVersion = oneUiLabel,
                KernelVersion = string.IsNullOrWhiteSpace(unameRes.Stdout) ? "-" : unameRes.Stdout.Trim(),
                SocManufacturer = FirstProp(props, new[] { "ro.soc.manufacturer" }, "-"),
                SocModel = FirstProp(props, new[] { "ro.soc.model" }, "-").ToUpperInvariant(),
                HardwareInfo = FirstProp(props, new[] { "ro.boot.hardware.sku", "ro.boot.hwversion", "ro.boot.hwc" }, "-"),
                BusinessVersion = FirstProp(props, new[] { "ro.product.mod_device", "ro.build.display.id" }, "-"),
                TimeZone = FirstProp(props, new[] { "persist.sys.timezone" }, "-"),
                FrpPst = FirstProp(props, new[] { "ro.frp.pst" }, "-"),
                BtMac = FirstProp(props, new[] { "ro.boot.btmacaddr", "persist.vendor.service.bdroid.bdaddr" }, "-"),
                WifiMac = FirstProp(props, new[] { "ro.boot.wifimacaddr", "vendor.wifimac" }, "-"),
                CpuId = FirstProp(props, new[] { "ro.boot.cpuid" }, "-"),
                BootSerialNo = FirstProp(props, new[] { "ro.boot.serialno", "ro.serialno" }, s),
                Imei1ReadOnly = imei1,
                Imei2ReadOnly = imei2
            };
        }

        public static bool RootAccessGranted(ActionResult result)
        {
            return result != null && result.Success && result.ExitCode == 0 &&
                string.Equals((result.Stdout ?? "").Trim(), "0", StringComparison.Ordinal) &&
                !Regex.IsMatch(result.Stderr + "\n" + result.Error, @"(?i)\b(?:denied|rejected|failed|error)\b");
        }

        internal static string RootAccessStatus(ActionResult result)
        {
            if (RootAccessGranted(result)) return "Granted";
            if (result == null || result.ExitCode < 0) return "Unknown";
            if (result.Success && Regex.IsMatch((result.Stdout ?? "").Trim(), @"^[1-9][0-9]*$")) return "Not granted";
            string error = result.Stderr + "\n" + result.Error;
            if (Regex.IsMatch(error, @"(?i)\bsu\b.*(?:not found|inaccessible)")) return "su unavailable";
            if (Regex.IsMatch(error, @"(?i)\b(?:permission denied|access denied|request rejected)\b")) return "Denied";
            return "Unknown";
        }

        internal static RootObservation ObserveRoot(string serial, Func<string, ActionResult> shell)
        {
            var product = shell("getprop ro.product.device");
            if (!product.Success || !Regex.IsMatch((product.Stdout ?? "").Trim(), @"^[A-Za-z0-9._-]+$"))
                throw new IOException("Cannot confirm device product.");
            const string bootIdQuery = "cat /proc/sys/kernel/random/boot_id";
            var before = shell(bootIdQuery);
            var access = shell("su -c 'id -u'");
            var after = shell(bootIdQuery);
            Guid id = Guid.Empty, last = Guid.Empty;
            bool firstOk = before.Success && Guid.TryParseExact((before.Stdout ?? "").Trim(), "D", out id);
            bool lastOk = after.Success && Guid.TryParseExact((after.Stdout ?? "").Trim(), "D", out last);
            if (firstOk != lastOk || id != last) throw new IOException("Boot session changed during the root check.");
            return new RootObservation { Serial = serial, Product = product.Stdout.Trim(), BootId = id, Access = RootAccessStatus(access) };
        }

        internal RootObservation ReadRootObservation(string serial)
        {
            return ObserveRoot(serial, command =>
            {
                ThrowIfCancelled();
                return ReadRawShellDiagnostic(serial, command, command.StartsWith("su ") ? 15000 : 5000);
            });
        }

        private void ReadReadOnlyImeiViaAdb(string serial, Dictionary<string, string> props, bool hasRoot, out string imei1, out string imei2)
        {
            imei1 = FirstProp(props, new[] { "persist.radio.imei", "ro.ril.oem.imei" }, "");
            imei2 = FirstProp(props, new[] { "persist.radio.imei1", "ro.ril.oem.imei2" }, "");
            if (!OutputParsers.IsValidImei(imei1)) imei1 = "";
            if (!OutputParsers.IsValidImei(imei2)) imei2 = "";

            if (string.IsNullOrEmpty(imei1))
            {
                var r1 = RunProcess(_adbPath, new[] { "-s", serial, "shell", "service call iphonesubinfo 4 i32 0 s16 com.android.shell" }, 4000);
                imei1 = OutputParsers.ParseBinderParcelString(r1.Stdout) ?? "";
                if (!OutputParsers.IsValidImei(imei1)) imei1 = "";
                if (string.IsNullOrEmpty(imei1))
                {
                    var r1Alt = RunProcess(_adbPath, new[] { "-s", serial, "shell", "service call iphonesubinfo 1 s16 com.android.shell" }, 4000);
                    imei1 = OutputParsers.ParseBinderParcelString(r1Alt.Stdout) ?? "";
                    if (!OutputParsers.IsValidImei(imei1)) imei1 = "";
                }
            }

            if (string.IsNullOrEmpty(imei2))
            {
                var r2 = RunProcess(_adbPath, new[] { "-s", serial, "shell", "service call iphonesubinfo 4 i32 1 s16 com.android.shell" }, 4000);
                imei2 = OutputParsers.ParseBinderParcelString(r2.Stdout) ?? "";
                if (!OutputParsers.IsValidImei(imei2)) imei2 = "";
            }

            if (string.IsNullOrEmpty(imei1) && hasRoot)
            {
                var rr1 = RunProcess(_adbPath, new[] { "-s", serial, "shell", "su -c 'service call iphonesubinfo 4 i32 0 s16 com.android.shell'" }, 4000);
                imei1 = OutputParsers.ParseBinderParcelString(rr1.Stdout) ?? "";
                if (!OutputParsers.IsValidImei(imei1)) imei1 = "";
            }
            if (string.IsNullOrEmpty(imei2) && hasRoot)
            {
                var rr2 = RunProcess(_adbPath, new[] { "-s", serial, "shell", "su -c 'service call iphonesubinfo 4 i32 1 s16 com.android.shell'" }, 4000);
                imei2 = OutputParsers.ParseBinderParcelString(rr2.Stdout) ?? "";
                if (!OutputParsers.IsValidImei(imei2)) imei2 = "";
            }

            if (string.IsNullOrEmpty(imei1)) imei1 = "Protected (Needs Diag Port / Security Debugging)";
            if (string.IsNullOrEmpty(imei2)) imei2 = "Protected (Needs Diag Port / Security Debugging)";
        }

        private static string FirstProp(Dictionary<string, string> props, string[] keys, string fallback)
        {
            foreach (var k in keys)
            {
                string val;
                if (props.TryGetValue(k, out val) && !string.IsNullOrWhiteSpace(val))
                    return val;
            }
            return fallback;
        }

        public FastbootInfo ReadFastbootInfo(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            var res = RunProcess(_fastbootPath, new[] { "-s", s, "getvar", "all" }, 10000);
            string combined = (res.Stdout ?? "") + "\n" + (res.Stderr ?? "");
            var info = OutputParsers.ParseFastbootGetvarAll(s, res.Success ? combined : "");
            if (info.RawVars.Count == 0)
            {
                var sb = new StringBuilder();
                foreach (var key in new[] { "product", "variant", "unlocked", "secure", "current-slot", "slot-count", "anti", "is-userspace", "serialno" })
                {
                    ThrowIfCancelled();
                    var q = RunProcess(_fastbootPath, new[] { "-s", s, "getvar", key }, 4000);
                    string text = ((q.Stdout ?? "") + "\n" + (q.Stderr ?? "")).Trim();
                    if (q.Success && !string.IsNullOrEmpty(text)) sb.AppendLine(text);
                }
                info = OutputParsers.ParseFastbootGetvarAll(s, sb.ToString());
            }
            if (info.RawVars.Count == 0)
                throw new IOException("Fastboot getvar failed: " + (!string.IsNullOrEmpty(res.Error) ? res.Error : (!string.IsNullOrEmpty(res.Stderr) ? res.Stderr : "No variables returned.")));
            ThrowIfCancelled();
            return info;
        }

        public List<PartitionInfo> ListPartitions(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            var res = RunProcess(_adbPath, new[] { "-s", s, "shell", "df", "-h" }, 8000);
            if (!res.Success) throw new IOException("ADB partition scan failed: " + (res.Error ?? res.Stderr ?? "Unknown error"));
            var partitions = OutputParsers.ParseDfPartitions(res.Stdout);
            if (partitions.Count == 0) throw new IOException("No mounted filesystems reported.");
            return partitions;
        }

        public ActionResult ReadRawShellDiagnostic(string serial, string shellCmd, int timeoutMs = 10000)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            return RunProcess(_adbPath, new[] { "-s", s, "shell", shellCmd }, timeoutMs);
        }

        internal const string MtbMainScreen = "com.xiaomi.mtb/com.xiaomi.mtb.activity.ModemTestBoxMainActivity";
        private const string MainLauncher = "-a android.intent.action.MAIN -c android.intent.category.LAUNCHER";

        // Both Xiaomi screens can be public without having an app icon. Resolve the
        // registered action for the current user before launching its exact component.
        internal static string OpenSmartTest(Func<string, ActionResult> shell)
        {
            const string intent = "-a android.intent.action.MAIN";
            var panel = ResolveTestScreen(shell, intent, "com.xiaomi.mtb");
            if (panel == MtbMainScreen)
                return StartTestScreen(shell, intent, panel, "Xiaomi MTB");

            var shortcut = ResolveTestScreen(shell, MainLauncher, null);
            if (shortcut == null || shortcut.StartsWith("com.xiaomi.mtb/", StringComparison.Ordinal))
                throw new IOException("This ROM exposes neither the Xiaomi MTB main screen nor a Smart Test Config shortcut.");
            return StartTestScreen(shell, MainLauncher, shortcut, "Smart Test Config");
        }

        internal static string OpenHardwareTest(Func<string, ActionResult> shell)
        {
            const string cit = "com.miui.cit";
            foreach (var intent in new[] { "-a com.miui.cit.MAGIC_NUMBER", MainLauncher })
            {
                var component = ResolveTestScreen(shell, intent, cit);
                if (component != null) return StartTestScreen(shell, intent, component, "Xiaomi CIT");
            }
            throw new IOException("No public Xiaomi CIT entry found. For modem settings use Enable Diag.");
        }

        private static string ResolveTestScreen(Func<string, ActionResult> shell, string intent, string package)
        {
            // MATCH_SYSTEM_ONLY. Never send a broadcast or switch a USB setting here.
            var query = shell("cmd package query-activities --query-flags 1048576 --user current " +
                intent + (package == null ? "" : " -p " + package));
            if (!PackageCommandSucceeded(query) || string.IsNullOrWhiteSpace(query.Stdout))
                throw new IOException("Cannot query Android system activities. Check the ADB connection.");
            return OutputParsers.PublicTestActivity(query.Stdout, package);
        }

        private static string StartTestScreen(Func<string, ActionResult> shell, string intent, string component, string label)
        {
            var start = shell("am start -W --user current " + intent + " -n " + component);
            if (!OutputParsers.ActivityOpened(start))
                throw new IOException("Android did not confirm opening " + label + ".");
            foreach (var command in new[] { "dumpsys activity activities", "dumpsys window windows" })
            {
                var foreground = shell(command);
                if (foreground == null || !foreground.Success) continue;
                string current = OutputParsers.ForegroundComponent(foreground.Stdout);
                if (current == component) return current;
                if (current != null) break;
            }
            throw new IOException(label + " could not be verified in the foreground. Check the phone screen.");
        }

        public List<PackageInfo> ListPackages(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            Func<string, List<PackageInfo>> query = flag =>
            {
                var res = RunProcess(_adbPath, new[] { "-s", s, "shell", "pm", "list", "packages", "--user", "0", flag }, 12000);
                if (!ValidUserPackageList(res, true))
                    throw new IOException(DescribeFailure(res, "Android package query failed."));
                return OutputParsers.ParsePackageList(res.Stdout, flag == "-s", flag == "-d");
            };
            var list = query("-3");
            list.AddRange(query("-s"));
            if (list.Count == 0) throw new IOException("No packages returned by Android.");
            var disabled = new HashSet<string>(query("-d").Select(p => p.PackageName));
            foreach (var item in list) item.IsDisabled = disabled.Contains(item.PackageName);
            return list.OrderBy(p => p.PackageName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        internal static bool HasApkManifest(string path)
        {
            try
            {
                using (var archive = ZipFile.OpenRead(path))
                {
                    var manifest = OutputParsers.UniqueEntry(archive, "AndroidManifest.xml");
                    if (manifest == null || manifest.Length == 0) return false;
                    using (var stream = manifest.Open()) return stream.ReadByte() >= 0;
                }
            }
            catch (InvalidDataException) { return false; }
            catch (IOException) { return false; }
        }

        public ActionResult BackupPackageApk(string serial, string packageName, string outputFolder)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            string pkg = SafetyGuard.ValidatePackageName(packageName);
            var paths = RunProcess(_adbPath, new[] { "-s", s, "shell", "pm", "path", "--user", "0", pkg }, 8000);
            if (!paths.Success || !string.IsNullOrWhiteSpace(paths.Stderr))
                return new ActionResult { Error = DescribeFailure(paths, "Cannot read APK paths for " + pkg) };
            return SaveApkSet(pkg, paths.Stdout, outputFolder,
                (remote, local) => RunProcess(_adbPath, new[] { "-s", s, "pull", remote, local }, 300000),
                () => IsCancelled);
        }

        internal static ActionResult SaveApkSet(string packageName, string output, string folder,
            Func<string, string, ActionResult> pull, Func<bool> cancelled)
        {
            string pkg = SafetyGuard.ValidatePackageName(packageName);
            var rows = (output ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (rows.Length == 0 || rows.Any(r => !r.StartsWith("package:/", StringComparison.Ordinal) ||
                !r.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) || r.Any(char.IsControl)) ||
                rows.Distinct(StringComparer.Ordinal).Count() != rows.Length)
                return new ActionResult { Error = "Incomplete or ambiguous APK path list for " + pkg };
            string target = Path.Combine(folder, pkg);
            if (Directory.Exists(target) || File.Exists(target))
                return new ActionResult { Error = "APK backup already exists." };

            // Publish the folder only after every split has arrived and passed inspection.
            string stage = Directory.CreateDirectory(Path.Combine(folder, Guid.NewGuid().ToString("N") + ".partial")).FullName;
            var names = new List<string>();
            try
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    string name = pkg + (rows.Length == 1 ? "" : "_split_" + i) + ".apk";
                    names.Add(name);
                    string local = Path.Combine(stage, name);
                    var result = pull(rows[i].Substring("package:".Length), local);
                    if (!result.Success) return result;
                    if (!HasApkManifest(local))
                        return new ActionResult { Error = "Missing or invalid APK archive: " + name };
                }
                if (cancelled()) throw new OperationCanceledException();
                Directory.Move(stage, target);
                return new ActionResult { Success = true, Stdout = string.Join("\n", names.Select(name => Path.Combine(target, name))) };
            }
            finally
            {
                if (Directory.Exists(stage))
                {
                    foreach (string name in names) File.Delete(Path.Combine(stage, name));
                    Directory.Delete(stage);
                }
            }
        }

        internal static string ActiveBootSlot(Dictionary<string, string> props)
        {
            string slot = null;
            foreach (string key in new[] { "ro.boot.slot_suffix", "ro.boot.slot" })
            {
                string value;
                if (!props.TryGetValue(key, out value) || string.IsNullOrWhiteSpace(value)) continue;
                value = value.Trim().TrimStart('_').ToLowerInvariant();
                if ((value != "a" && value != "b") || (slot != null && slot != value)) return "Unknown";
                slot = value;
            }
            return slot ?? "Unknown";
        }

        internal static string BootLockState(Dictionary<string, string> props)
        {
            var states = new HashSet<string>();
            foreach (string key in new[] { "ro.boot.flash.locked", "ro.boot.vbmeta.device_state", "ro.secureboot.lockstate" })
            {
                string value;
                if (!props.TryGetValue(key, out value) || string.IsNullOrWhiteSpace(value)) continue;
                value = value.Trim().ToLowerInvariant();
                if (value == "conflict") return "Unknown (conflicting properties)";
                if (value == "locked" || value == "1") states.Add("locked");
                if (value == "unlocked" || value == "0") states.Add("unlocked");
            }
            if (states.Count > 1) return "Unknown (conflicting properties)";
            return states.Count == 1 ? states.First() : "Unknown";
        }

        internal static string BootStatusReport(Dictionary<string, string> props)
        {
            string oem = FirstProp(props, new[] { "ro.oem_unlock_supported" }, "");
            string brand = FirstProp(props, new[] { "ro.product.manufacturer", "ro.product.brand" }, "Unknown");
            string model = FirstProp(props, new[] { "ro.product.model", "ro.product.device" }, "Unknown");
            string state = BootLockState(props);
            var report = new StringBuilder();
            report.AppendLine("Device: " + brand + " " + model);
            report.AppendLine("Product: " + FirstProp(props, new[] { "ro.product.device", "ro.product.vendor.device" }, "Unknown"));
            report.AppendLine("Software: " + FirstProp(props, new[] { "ro.build.version.incremental", "ro.build.display.id" }, "Unknown"));
            report.AppendLine("Platform: " + FirstProp(props, new[] { "ro.soc.model", "ro.board.platform", "ro.hardware" }, "Unknown"));
            report.AppendLine("Bootloader: " + state);
            report.AppendLine("OEM unlock support: " + (oem == "1" ? "Reported by firmware" : oem == "0" ? "Not supported by firmware" : "Unknown"));
            report.AppendLine("Temp boot: " + (state == "unlocked" ? "Requires a separate Fastboot check" :
                state == "locked" ? "Blocked (locked bootloader)" : "Blocked (lock state unconfirmed)"));
            report.AppendLine("Verified Boot: " + FirstProp(props, new[] { "ro.boot.verifiedbootstate" }, "Unknown"));
            report.AppendLine("VBMeta: " + FirstProp(props, new[] { "ro.boot.vbmeta.device_state" }, "Unknown"));
            report.AppendLine("Active slot: " + ActiveBootSlot(props));
            if (oem == "1" && state == "locked")
                report.AppendLine("OEM permission: " + (Regex.IsMatch(brand, @"^(xiaomi|redmi|poco)$", RegexOptions.IgnoreCase)
                    ? "Check Mi Unlock status in Developer options." : "Check Developer options and manufacturer policy."));
            return report.ToString().TrimEnd();
        }

        internal static string VisibleBootImages(ActionResult listing, string slot)
        {
            if (listing == null || !listing.Success) return "Unknown";
            var images = (listing.Stdout ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim()).Where(name => Regex.IsMatch(name, @"^(?:init_)?boot(?:_[ab])?$"))
                .Where(name => !name.EndsWith("_a") && !name.EndsWith("_b") || slot == "Unknown" || name.EndsWith("_" + slot))
                .Distinct().OrderBy(name => name).ToArray();
            return images.Length == 0 ? "Unknown" : string.Join(", ", images);
        }

        private Dictionary<string, string> ReadBootProperties(string serial)
        {
            var propsRes = ReadRawShellDiagnostic(serial, "getprop", 8000);
            var props = OutputParsers.ParseGetprop(propsRes.Stdout);
            if (!propsRes.Success || props.Count == 0)
                throw new IOException("ADB getprop failed: " + (propsRes.Error ?? "No device properties returned."));
            return props;
        }

        public string ReadBootStatus(string serial)
        {
            return BootStatusReport(ReadBootProperties(serial));
        }

        public string ReadBootLayout(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            var props = ReadBootProperties(s);
            var unameRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "uname -r" }, 5000);
            var images = ReadRawShellDiagnostic(s, "ls -1 /dev/block/by-name", 5000);
            string kernel = !unameRes.Success || string.IsNullOrWhiteSpace(unameRes.Stdout) ? "Unknown" : unameRes.Stdout.Trim();
            var sb = new StringBuilder();
            sb.AppendLine(BootStatusReport(props));
            sb.AppendLine("Kernel: " + kernel);
            sb.AppendLine("Visible boot partitions: " + VisibleBootImages(images, ActiveBootSlot(props)));
            sb.AppendLine("First API: " + FirstProp(props, new[] { "ro.product.first_api_level" }, "Unknown"));
            sb.AppendLine("GKI: Compatibility unverified");
            ThrowIfCancelled();
            return sb.ToString().TrimEnd();
        }

        public List<string> DisableUpdatePackages(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            var logs = DisableUpdatePackagesWithRunner(args =>
            {
                ThrowIfCancelled();
                var full = new List<string> { "-s", s };
                full.AddRange(args);
                return RunProcess(_adbPath, full, 8000);
            });
            ThrowIfCancelled();
            return logs;
        }

        public static List<string> DisableUpdatePackagesWithRunner(Func<string[], ActionResult> runAdb)
        {
            const string pkg = "com.android.updater";
            var logs = new List<string>();
            var activeList = runAdb(new[] { "shell", "pm", "list", "packages", "--user", "0" });
            var disabledList = runAdb(new[] { "shell", "pm", "list", "packages", "-d", "--user", "0" });
            if (!ValidUserPackageList(activeList) || !ValidUserPackageList(disabledList, true))
                throw new IOException("Cannot verify the current Xiaomi updater state.");
            if (PackageListContains(disabledList.Stdout, pkg))
            {
                logs.Add(pkg + " -> already disabled for user 0");
                return logs;
            }

            bool activeForUser0 = PackageListContains(activeList.Stdout, pkg);
            if (!activeForUser0)
            {
                var allUsers = runAdb(new[] { "shell", "pm", "list", "packages", "-u", "--user", "0" });
                if (ValidUserPackageList(allUsers) && PackageListContains(allUsers.Stdout, pkg))
                {
                    logs.Add(pkg + " -> already uninstalled for user 0");
                    return logs;
                }
                var found = runAdb(new[] { "shell", "pm", "path", "--user", "0", pkg });
                if (!PackageCommandSucceeded(found) || !(found.Stdout ?? "").StartsWith("package:/", StringComparison.Ordinal))
                    throw new IOException("Xiaomi updater package " + pkg + " was not found on this device.");
            }

            var res = runAdb(new[] { "shell", "pm", "disable-user", "--user", "0", pkg });
            if (res != null && res.Success)
            {
                if (!PackageCommandSucceeded(res)) throw new IOException("Updater command returned an error. No uninstall attempted.");
                var check = runAdb(new[] { "shell", "pm", "list", "packages", "-d", "--user", "0" });
                if (ValidUserPackageList(check) && PackageListContains(check.Stdout, pkg))
                {
                    logs.Add(pkg + " -> disabled for user 0 (verified)");
                    return logs;
                }
                throw new IOException("Updater state could not be verified. No uninstall attempted.");
            }

            // MIUI / HyperOS may block disable-user with SecurityException; fall back to uninstall for user 0 (-k preserves data, reversible via install-existing).
            string disableErr = res == null ? "null result" : (!string.IsNullOrEmpty(res.Error) ? res.Error : (!string.IsNullOrEmpty(res.Stderr) ? res.Stderr : res.Stdout));
            if (res == null || !new[] { res.Error, res.Stderr, res.Stdout }.Any(text =>
                    (text ?? "").IndexOf("SecurityException", StringComparison.OrdinalIgnoreCase) >= 0))
                throw new IOException("Updater state unknown. No uninstall attempted. " + disableErr);
            var unRes = runAdb(new[] { "shell", "pm", "uninstall", "-k", "--user", "0", pkg });
            if (!PackageCommandSucceeded(unRes))
            {
                string unErr = unRes == null ? "null result" : (!string.IsNullOrEmpty(unRes.Error) ? unRes.Error : (!string.IsNullOrEmpty(unRes.Stderr) ? unRes.Stderr : unRes.Stdout));
                throw new IOException("Updater disable (" + disableErr + ") and user-0 uninstall (" + unErr + ") both failed.");
            }

            var checkActive = runAdb(new[] { "shell", "pm", "list", "packages", "--user", "0" });
            if (!ValidUserPackageList(checkActive) || PackageListContains(checkActive.Stdout, pkg))
                throw new IOException("Updater uninstall command ran, but removal for user 0 could not be verified.");

            logs.Add(pkg + " -> disable-user rejected (" + disableErr + "); uninstalled for user 0 (verified, reversible)");
            return logs;
        }

        private static string DescribeFailure(ActionResult result, string fallback)
        {
            if (result == null) return fallback;
            return new[] { result.Error, result.Stderr, result.Stdout }.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? fallback;
        }

        private static bool ValidUserPackageList(ActionResult result, bool allowEmpty = false)
        {
            if (result == null || !result.Success || result.ExitCode != 0 || !string.IsNullOrWhiteSpace(result.Error) ||
                !string.IsNullOrWhiteSpace(result.Stderr) || result.Stdout == null) return false;
            var lines = result.Stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return (allowEmpty || lines.Length > 0) &&
                lines.All(line => Regex.IsMatch(line.Trim(), @"\Apackage:[A-Za-z0-9_]+(?:\.[A-Za-z0-9_]+)*\z"));
        }

        private static bool PackageCommandSucceeded(ActionResult command)
        {
            return command != null && command.Success && command.ExitCode == 0 && string.IsNullOrWhiteSpace(command.Error) &&
                OutputParsers.CommandError(command.Stdout + "\n" + command.Stderr) == null;
        }

        internal static ActionResult VerifyPackageChange(string action, string packageName, ActionResult command,
            Func<string[], ActionResult> query)
        {
            bool removed = action == "adb_uninstall_user0";
            if (!removed && action != "adb_disable_package" && action != "adb_enable_package")
                throw new ArgumentException("Unexpected package action.");
            string pkg = SafetyGuard.ValidatePackageName(packageName);
            if (!PackageCommandSucceeded(command))
                return new ActionResult { Error = DescribeFailure(command, "Android package operation failed."), ExitCode = -1 };

            // A failed query must never count as proof that an app has been removed.
            var result = removed ? query(new[] { "shell", "pm", "list", "packages", "--user", "0" }) :
                query(new[] { "shell", "pm", "list", "packages", action == "adb_enable_package" ? "-e" : "-d", "--user", "0" });
            if (!ValidUserPackageList(result) || PackageListContains(result.Stdout, pkg) == removed)
                return new ActionResult { Error = "Could not verify the new state of " + pkg + " for user 0. Reload the package list.", ExitCode = -1 };
            string state = removed ? "removed" : action == "adb_enable_package" ? "enabled" : "disabled";
            return new ActionResult { Success = true, Stdout = pkg + " " + state + " for user 0 (verified)." };
        }

        public static bool PackageListContains(string output, string packageName)
        {
            return (output ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(line => string.Equals(line.Trim(), "package:" + packageName, StringComparison.Ordinal));
        }

        public List<string> RestoreUpdatePackages(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            var logs = RestoreUpdatePackagesWithRunner(args =>
            {
                ThrowIfCancelled();
                var full = new List<string> { "-s", s };
                full.AddRange(args);
                return RunProcess(_adbPath, full, 8000);
            });
            ThrowIfCancelled();
            return logs;
        }

        public static List<string> RestoreUpdatePackagesWithRunner(Func<string[], ActionResult> runAdb)
        {
            const string pkg = "com.android.updater";
            var activeList = runAdb(new[] { "shell", "pm", "list", "packages", "--user", "0" });
            if (!ValidUserPackageList(activeList)) throw new IOException("Cannot verify the current Xiaomi updater state.");
            bool activeForUser0 = PackageListContains(activeList.Stdout, pkg);
            if (!activeForUser0)
            {
                var allUsers = runAdb(new[] { "shell", "pm", "list", "packages", "-u", "--user", "0" });
                if (!ValidUserPackageList(allUsers) || !PackageListContains(allUsers.Stdout, pkg))
                {
                    var found = runAdb(new[] { "shell", "pm", "path", "--user", "0", pkg });
                    if (!PackageCommandSucceeded(found) || !(found.Stdout ?? "").StartsWith("package:/", StringComparison.Ordinal))
                        throw new IOException("Xiaomi updater package " + pkg + " was not found on this device.");
                }
                var inst = runAdb(new[] { "shell", "cmd", "package", "install-existing", "--user", "0", pkg });
                if (!PackageCommandSucceeded(inst))
                {
                    string err = inst == null ? "null result" : (!string.IsNullOrEmpty(inst.Error) ? inst.Error : (!string.IsNullOrEmpty(inst.Stderr) ? inst.Stderr : inst.Stdout));
                    throw new IOException("Updater install-existing failed: " + err);
                }
            }

            var res = runAdb(new[] { "shell", "pm", "enable", "--user", "0", pkg });
            if (!PackageCommandSucceeded(res))
            {
                string err = res == null ? "null result" : (!string.IsNullOrEmpty(res.Error) ? res.Error : (!string.IsNullOrEmpty(res.Stderr) ? res.Stderr : res.Stdout));
                throw new IOException("Updater restore failed: " + err);
            }
            var checkDis = runAdb(new[] { "shell", "pm", "list", "packages", "-d", "--user", "0" });
            var checkAct = runAdb(new[] { "shell", "pm", "list", "packages", "--user", "0" });
            if (!ValidUserPackageList(checkDis, true) || PackageListContains(checkDis.Stdout, pkg) ||
                !ValidUserPackageList(checkAct) || !PackageListContains(checkAct.Stdout, pkg))
                throw new IOException("Updater enable command ran, but enabled state could not be verified.");
            return new List<string> { pkg + " -> enabled for user 0 (verified)" };
        }

        internal List<string> ReadTelephonySummary(string serial)
        {
            const string command = "dumpsys telephony.registry | grep -E '^[[:space:]]*(Phone Id[[:space:]]*=|mServiceState=|mDataConnectionState=)'";
            var result = ReadRawShellDiagnostic(serial, command, 8000);
            ThrowIfCancelled();
            if (!result.Success || result.ExitCode != 0 || !string.IsNullOrWhiteSpace(result.Stderr))
                return new List<string>();
            return OutputParsers.ParseTelephonyRegistry(result.Stdout);
        }

        public string RefreshRadioDiagnostics(string serial)
        {
            var info = ReadDeviceDetailedInfo(serial);
            var report = new StringBuilder();
            report.AppendLine("IMEI 1: " + info.Imei1ReadOnly);
            report.AppendLine("IMEI 2: " + info.Imei2ReadOnly);
            report.AppendLine("Baseband: " + info.Baseband);
            report.AppendLine("SIM State: " + info.SimState);
            report.AppendLine("Operator: " + (string.IsNullOrEmpty(info.OperatorName) ? "-" : info.OperatorName));
            foreach (string line in ReadTelephonySummary(serial)) report.AppendLine(line);
            return report.ToString().TrimEnd();
        }

        public List<string> InspectOdinTarHeaders(string tarPath)
        {
            using (var fs = File.OpenRead(tarPath))
                return FirmwareInspector.InspectTar(fs, tarPath.EndsWith(".tar.md5", StringComparison.OrdinalIgnoreCase), () => IsCancelled);
        }

        internal static bool TempBootAccepted(ActionResult result)
        {
            if (result == null || !result.Success || result.ExitCode != 0) return false;
            string output = result.Stdout + "\n" + result.Stderr;
            if (Regex.IsMatch(output, @"(?i)\bFAILED\b|\berror:|\btimeout\b")) return false;
            return Regex.IsMatch(output, @"(?im)^\s*booting\b[^\r\n]*(?:\r?\n\s*)?\bOKAY\b");
        }

        internal static string TempBootBlockReason(FastbootInfo device)
        {
            string value;
            if (device.RawVars.TryGetValue("serialno", out value) &&
                !string.Equals(value, device.Serial, StringComparison.OrdinalIgnoreCase))
                return "Fastboot serial does not match the selected device.";
            if (device.RawVars.TryGetValue("is-userspace", out value) &&
                !Regex.IsMatch(value, @"^(no|false|0)$", RegexOptions.IgnoreCase))
                return "Bootloader Fastboot required. Cannot use fastbootd or an ambiguous mode.";
            if (!Regex.IsMatch(device.BootloaderUnlocked ?? "", @"^(yes|true|1)$", RegexOptions.IgnoreCase))
                return "Fastboot did not confirm an unlocked bootloader.";
            return null;
        }

        internal static string TempBootStatus(FastbootInfo device)
        {
            string reason = TempBootBlockReason(device);
            if (reason != null) return "Blocked. " + reason;
            if (!device.RawVars.ContainsKey("is-userspace"))
                return "Unlocked. Fastboot mode and image support unverified.";
            return "Unlocked. Device and image compatibility unverified.";
        }

        public ActionResult ExecuteSafeAction(SafeActionRequest req)
        {
            var preview = SafetyGuard.EvaluateActionSafety(req);
            if (preview.Blocked)
            {
                return new ActionResult
                {
                    Success = false,
                    ExitCode = -1,
                    Error = preview.BlockReason
                };
            }

            if (req.ActionId == "fastboot_boot_image")
            {
                FastbootInfo device;
                try { device = ReadFastbootInfo(req.Serial); }
                catch (Exception ex) { return new ActionResult { Success = false, ExitCode = -1, Error = ex.Message }; }
                string reason = TempBootBlockReason(device);
                if (reason != null) return new ActionResult { Success = false, ExitCode = -1, Error = "Temp boot blocked: " + reason };
            }

            string exe = req.Mode == ActionTargetMode.Fastboot ? _fastbootPath : _adbPath;
            int timeout = req.ActionId == "adb_sideload_zip" ? 300000 : 60000;
            var result = RunProcess(exe, preview.Args, timeout);
            if (!result.Success) return result;
            string rejection = OutputParsers.CommandError(result.Stdout + "\n" + result.Stderr);
            if (rejection != null)
            {
                result.Success = false;
                result.Error = rejection;
                return result;
            }
            if (req.ActionId == "adb_disable_package" || req.ActionId == "adb_enable_package" || req.ActionId == "adb_uninstall_user0")
                return VerifyPackageChange(req.ActionId, req.PackageName, result,
                    args => RunProcess(exe, new[] { "-s", preview.Args[1] }.Concat(args), 12000));
            if (req.ActionId == "fastboot_boot_image" && result.Success && !TempBootAccepted(result))
            {
                result.Success = false;
                result.Error = "Fastboot did not confirm boot. Check the device before retrying.";
            }
            return result;
        }

        public ActionResult CaptureScreenshot(string serial, string localSavePath)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            string target = Path.GetFullPath(localSavePath);
            string partial = Path.Combine(Path.GetDirectoryName(target), Guid.NewGuid().ToString("N") + ".partial");
            try
            {
                ActionResult capture;
                using (var file = new FileStream(partial, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    capture = RunProcess(_adbPath, new[] { "-s", s, "exec-out", "screencap", "-p" }, 25000, file);
                    if (!capture.Success) return capture;
                    if (!HasPngEnvelope(file))
                        return new ActionResult { ExitCode = -1, Error = "The device returned an incomplete PNG screenshot." };
                }
                ThrowIfCancelled();
                if (File.Exists(target)) File.Replace(partial, target, null);
                else File.Move(partial, target);
                return capture;
            }
            finally { if (File.Exists(partial)) File.Delete(partial); }
        }

        private static bool HasPngEnvelope(Stream input)
        {
            if (input.Length < 57) return false;
            input.Position = 0;
            var reader = new BinaryReader(input);
            if (!reader.ReadBytes(16).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82 }))
                return false;
            input.Position = 33;
            bool hasData = false;
            while (input.Length - input.Position >= 12)
            {
                long size = (uint)System.Net.IPAddress.NetworkToHostOrder(reader.ReadInt32());
                string type = Encoding.ASCII.GetString(reader.ReadBytes(4));
                if (size > input.Length - input.Position - 4) return false;
                if (type == "IDAT" && size > 0) hasData = true;
                if (type == "IEND") return hasData && size == 0 && input.Position + 4 == input.Length &&
                    reader.ReadUInt32() == 0x826042AE;
                input.Position += size + 4;
            }
            return false;
        }
    }
}
