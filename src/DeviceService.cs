using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;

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
                    candidates.Add(Path.Combine(dir.Trim(), exeName));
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

        private static string QuoteArg(string arg)
        {
            if (string.IsNullOrEmpty(arg)) return "\"\"";
            if (arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return arg;
            return "\"" + arg.Replace("\"", "\\\"") + "\"";
        }

        private ActionResult RunProcess(string exePath, IEnumerable<string> args, int timeoutMs = 20000)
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

            var stdout = new StringBuilder();
            var stderr = new StringBuilder();
            Process running = null;

            try
            {
                using (var proc = new Process { StartInfo = psi })
                {
                    running = proc;
                    proc.OutputDataReceived += (s, e) => { if (e.Data != null) stdout.AppendLine(e.Data); };
                    proc.ErrorDataReceived += (s, e) => { if (e.Data != null) stderr.AppendLine(e.Data); };
                    proc.Start();
                    lock (_processGate) _activeProcess = proc;
                    if (_cancelRequested) { try { proc.Kill(); } catch { } }
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();

                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch { }
                        return new ActionResult
                        {
                            Success = false,
                            ExitCode = -1,
                            Stdout = stdout.ToString(),
                            Stderr = stderr.ToString(),
                            Error = "İşlem zaman aşımına uğradı (" + (timeoutMs / 1000) + "s)."
                        };
                    }

                    proc.WaitForExit();
                    if (_cancelRequested)
                        return new ActionResult { Success = false, ExitCode = -1, Error = "Operation cancelled by user." };
                    return new ActionResult
                    {
                        Success = proc.ExitCode == 0,
                        ExitCode = proc.ExitCode,
                        Stdout = stdout.ToString().Trim(),
                        Stderr = stderr.ToString().Trim(),
                        Error = proc.ExitCode == 0 ? null : stderr.ToString().Trim()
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
            string flashLocked = FirstProp(props, new[] { "ro.boot.flash.locked", "ro.secureboot.lockstate" }, "-");
            string lockedLabel = flashLocked == "1" ? "locked" : (flashLocked == "0" ? "unlocked" : flashLocked);
            string oneUiRaw = FirstProp(props, new[] { "ro.build.version.oneui" }, "");
            string oneUiLabel = string.IsNullOrEmpty(oneUiRaw) ? "-" : oneUiRaw;
            string slotClean = FirstProp(props, new[] { "ro.boot.slot_suffix" }, "").TrimStart('_');
            if (string.IsNullOrEmpty(slotClean)) slotClean = "A-Only";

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
                RootStatus = RootAccessGranted(suRes) ? "Granted" : "Denied",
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
            return result != null && result.Success && string.Equals((result.Stdout ?? "").Trim(), "0", StringComparison.Ordinal);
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

        internal static string OpenSmartTest(Func<string, ActionResult> shell)
        {
            const string launcher = "-a android.intent.action.MAIN -c android.intent.category.LAUNCHER";
            // MATCH_SYSTEM_ONLY. Do not attempt private activities or change USB settings.
            var query = shell("cmd package query-activities --query-flags 1048576 --user current " + launcher);
            if (!query.Success || string.IsNullOrWhiteSpace(query.Stdout) ||
                Regex.IsMatch(query.Stdout, @"(?m)^(?:Error:|Exception|Unknown command)"))
                throw new IOException("Cannot read the system launcher list.");
            var component = OutputParsers.SmartTestLauncher(query.Stdout);
            if (component == null)
                throw new IOException("No public Smart Test Config shortcut identified. No screen opened.");
            var start = shell("am start -W --user current " + launcher + " -n " + component);
            if (!OutputParsers.ActivityOpened(start)) throw new IOException("Android did not confirm the launch.");
            var foreground = shell("dumpsys activity activities");
            if (!foreground.Success || OutputParsers.ForegroundComponent(foreground.Stdout) != component)
                throw new IOException("Smart Test Config could not be verified in the foreground.");
            return component;
        }

        public List<PackageInfo> ListPackages(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            Func<string, List<PackageInfo>> query = flag =>
            {
                var res = RunProcess(_adbPath, new[] { "-s", s, "shell", "pm", "list", "packages", "--user", "0", flag }, 12000);
                if (!res.Success || Regex.IsMatch(res.Stdout ?? "", @"(?im)^\s*(Error:|Exception|SecurityException)"))
                    throw new IOException(res.Error ?? "Android package query failed.");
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
                    var manifest = archive.GetEntry("AndroidManifest.xml");
                    return manifest != null && manifest.Length > 0;
                }
            }
            catch (InvalidDataException) { return false; }
            catch (IOException) { return false; }
        }

        public ActionResult BackupPackageApk(string serial, string packageName, string outputFolder)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            string pkg = SafetyGuard.ValidatePackageName(packageName);
            var pathRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "pm", "path", pkg }, 8000);
            if (!pathRes.Success || string.IsNullOrWhiteSpace(pathRes.Stdout))
            {
                return new ActionResult { Success = false, Error = "Paket yolu bulunamadı: " + pkg };
            }

            var remotePaths = pathRes.Stdout
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(l => l.StartsWith("package:/", StringComparison.Ordinal))
                .Select(l => l.Trim().Substring("package:".Length))
                .Where(l => l.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (remotePaths.Count == 0)
                return new ActionResult { Success = false, Error = "APK dosyası bulunamadı." };

            string packageFolder = Directory.CreateDirectory(Path.Combine(outputFolder, pkg)).FullName;
            var saved = new List<string>();
            int idx = 0;
            foreach (var rp in remotePaths)
            {
                string fileName = remotePaths.Count == 1 ? pkg + ".apk" : pkg + "_split_" + idx + ".apk";
                string dst = Path.Combine(packageFolder, fileName);
                string partial = dst + ".partial";
                if (File.Exists(dst) || File.Exists(partial))
                    return new ActionResult { Success = false, Error = "APK backup already exists." };
                try
                {
                    var pullRes = RunProcess(_adbPath, new[] { "-s", s, "pull", rp, partial }, 300000);
                    if (!pullRes.Success) return pullRes;
                    if (!HasApkManifest(partial))
                        return new ActionResult { Success = false, Error = "Missing or invalid APK archive: " + fileName };
                    File.Move(partial, dst);
                }
                finally { if (File.Exists(partial)) File.Delete(partial); }
                saved.Add(dst);
                idx++;
            }

            return new ActionResult
            {
                Success = true,
                Stdout = string.Join("\n", saved)
            };
        }

        public string ReadTempRootAnalysis(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            var propsRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "getprop" }, 8000);
            var props = OutputParsers.ParseGetprop(propsRes.Stdout);
            if (!propsRes.Success || props.Count == 0)
                throw new IOException("ADB getprop failed: " + (propsRes.Error ?? "No device properties returned."));
            var unameRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "uname -r" }, 5000);
            var suRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "su -c 'id -u'" }, 5000);
            var magiskRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "magisk -v" }, 5000);
            var initBootRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "ls /dev/block/by-name/init_boot* 2>/dev/null || echo none" }, 5000);

            string locked = FirstProp(props, new[] { "ro.boot.flash.locked", "ro.secureboot.lockstate" }, "-");
            string sdk = FirstProp(props, new[] { "ro.build.version.sdk" }, "0");
            string firstApi = FirstProp(props, new[] { "ro.product.first_api_level" }, sdk);
            string slotSuffix = FirstProp(props, new[] { "ro.boot.slot_suffix" }, "none");
            bool usesInitBoot = initBootRes.Success && (initBootRes.Stdout ?? "").Contains("/init_boot");
            string kernel = string.IsNullOrWhiteSpace(unameRes.Stdout) ? "-" : unameRes.Stdout.Trim();
            string suState = RootAccessGranted(suRes) ? "Root Granted (uid 0)" : "Root Not Granted";
            string magiskVer = (magiskRes.Success && !string.IsNullOrWhiteSpace(magiskRes.Stdout)) ? magiskRes.Stdout.Trim() : "None detected";
            string targetPart = usesInitBoot ? "init_boot" : "boot (verify device layout)";
            bool sunstone = string.Equals(FirstProp(props, new[] { "ro.product.device", "ro.product.vendor.device" }, ""), "sunstone", StringComparison.OrdinalIgnoreCase);

            var sb = new StringBuilder();
            if (sunstone) sb.AppendLine("Model Profile    : Redmi Note 12 5G (sunstone / Snapdragon 4 Gen 1)");
            sb.AppendLine("Kernel Release   : " + kernel);
            sb.AppendLine("Bootloader State : " + (locked == "1" ? "LOCKED (Temp RAM boot blocked)" : (locked == "0" ? "UNLOCKED (check fastboot boot support)" : "Unknown (do not boot an image yet)")));
            sb.AppendLine("Current Root     : " + suState + " | Magisk: " + magiskVer);
            sb.AppendLine("Active A/B Slot  : " + slotSuffix);
            sb.AppendLine("Target Partition : " + targetPart + " (Android SDK " + sdk + " / First API " + firstApi + ")");
            sb.AppendLine("GKI Signal      : " + (System.Text.RegularExpressions.Regex.IsMatch(kernel, @"android(12|13|14|15)-")
                ? "Android GKI-style release; verify module support for this exact kernel."
                : "GKI compatibility cannot be inferred from this release."));
            sb.AppendLine("Temp Boot Note  : fastboot boot loads a compatible image into RAM only when the bootloader supports it; no flash write is requested.");
            if (sunstone && locked == "1") sb.AppendLine("Unlock Path     : Xiaomi account authorization is required before normal fastboot boot; no temporary unlock is available here.");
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
            if (disabledList != null && disabledList.Success && PackageListContains(disabledList.Stdout, pkg))
            {
                logs.Add(pkg + " -> already disabled for user 0");
                return logs;
            }

            bool activeForUser0 = activeList != null && activeList.Success && PackageListContains(activeList.Stdout, pkg);
            if (!activeForUser0)
            {
                var allUsers = runAdb(new[] { "shell", "pm", "list", "packages", "-u" });
                if (allUsers != null && allUsers.Success && PackageListContains(allUsers.Stdout, pkg))
                {
                    logs.Add(pkg + " -> already uninstalled for user 0");
                    return logs;
                }
                var found = runAdb(new[] { "shell", "pm", "path", pkg });
                if (found == null || !found.Success || !(found.Stdout ?? "").Contains("package:"))
                    throw new IOException("Xiaomi updater package " + pkg + " was not found on this device.");
            }

            var res = runAdb(new[] { "shell", "pm", "disable-user", "--user", "0", pkg });
            if (res != null && res.Success)
            {
                var check = runAdb(new[] { "shell", "pm", "list", "packages", "-d", "--user", "0" });
                if (check != null && check.Success && PackageListContains(check.Stdout, pkg))
                {
                    logs.Add(pkg + " -> disabled for user 0 (verified)");
                    return logs;
                }
            }

            // MIUI / HyperOS may block disable-user with SecurityException; fall back to uninstall for user 0 (-k preserves data, reversible via install-existing).
            string disableErr = res == null ? "null result" : (!string.IsNullOrEmpty(res.Error) ? res.Error : (!string.IsNullOrEmpty(res.Stderr) ? res.Stderr : res.Stdout));
            var unRes = runAdb(new[] { "shell", "pm", "uninstall", "-k", "--user", "0", pkg });
            bool unOk = unRes != null && unRes.Success && (unRes.Stdout ?? "").IndexOf("Failure", StringComparison.OrdinalIgnoreCase) < 0;
            if (!unOk)
            {
                string unErr = unRes == null ? "null result" : (!string.IsNullOrEmpty(unRes.Error) ? unRes.Error : (!string.IsNullOrEmpty(unRes.Stderr) ? unRes.Stderr : unRes.Stdout));
                throw new IOException("Updater disable (" + disableErr + ") and user-0 uninstall (" + unErr + ") both failed.");
            }

            var checkActive = runAdb(new[] { "shell", "pm", "list", "packages", "--user", "0" });
            if (checkActive == null || !checkActive.Success || PackageListContains(checkActive.Stdout, pkg))
                throw new IOException("Updater uninstall command ran, but removal for user 0 could not be verified.");

            logs.Add(pkg + " -> disable-user rejected (" + disableErr + "); uninstalled for user 0 (verified, reversible)");
            return logs;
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
            bool activeForUser0 = activeList != null && activeList.Success && PackageListContains(activeList.Stdout, pkg);
            if (!activeForUser0)
            {
                var allUsers = runAdb(new[] { "shell", "pm", "list", "packages", "-u" });
                if (allUsers == null || !allUsers.Success || !PackageListContains(allUsers.Stdout, pkg))
                {
                    var found = runAdb(new[] { "shell", "pm", "path", pkg });
                    if (found == null || !found.Success || !(found.Stdout ?? "").Contains("package:"))
                        throw new IOException("Xiaomi updater package " + pkg + " was not found on this device.");
                }
                var inst = runAdb(new[] { "shell", "cmd", "package", "install-existing", pkg });
                if (inst == null || !inst.Success || (inst.Stdout ?? "").IndexOf("Failure", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string err = inst == null ? "null result" : (!string.IsNullOrEmpty(inst.Error) ? inst.Error : (!string.IsNullOrEmpty(inst.Stderr) ? inst.Stderr : inst.Stdout));
                    throw new IOException("Updater install-existing failed: " + err);
                }
            }

            var res = runAdb(new[] { "shell", "pm", "enable", "--user", "0", pkg });
            if (res == null || !res.Success)
            {
                string err = res == null ? "null result" : (!string.IsNullOrEmpty(res.Error) ? res.Error : (!string.IsNullOrEmpty(res.Stderr) ? res.Stderr : res.Stdout));
                throw new IOException("Updater restore failed: " + err);
            }
            var checkDis = runAdb(new[] { "shell", "pm", "list", "packages", "-d", "--user", "0" });
            var checkAct = runAdb(new[] { "shell", "pm", "list", "packages", "--user", "0" });
            if (checkDis == null || !checkDis.Success || PackageListContains(checkDis.Stdout, pkg) ||
                checkAct == null || !checkAct.Success || !PackageListContains(checkAct.Stdout, pkg))
                throw new IOException("Updater enable command ran, but enabled state could not be verified.");
            return new List<string> { pkg + " -> enabled for user 0 (verified)" };
        }

        public string RefreshRadioDiagnostics(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            var info = ReadDeviceDetailedInfo(s);
            var telRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "dumpsys telephony.registry | grep -E 'mServiceState=|mDataConnectionState='" }, 8000);
            var parsedTel = OutputParsers.ParseTelephonyRegistry(telRes.Stdout);

            var sb = new StringBuilder();
            sb.AppendLine("IMEI 1           : " + info.Imei1ReadOnly);
            sb.AppendLine("IMEI 2           : " + info.Imei2ReadOnly);
            sb.AppendLine("Baseband         : " + info.Baseband);
            sb.AppendLine("SIM State        : " + info.SimState);
            sb.AppendLine("Operator         : " + (string.IsNullOrEmpty(info.OperatorName) ? "-" : info.OperatorName));
            foreach (var line in parsedTel)
            {
                sb.AppendLine(line);
            }
            ThrowIfCancelled();
            return sb.ToString().TrimEnd();
        }

        public List<string> InspectOdinTarHeaders(string tarPath)
        {
            var items = new List<string>();
            if (string.IsNullOrWhiteSpace(tarPath) || !File.Exists(tarPath))
                return items;

            using (var fs = File.OpenRead(tarPath))
            {
                byte[] header = new byte[512];
                while (fs.Read(header, 0, 512) == 512)
                {
                    bool allZero = true;
                    for (int i = 0; i < 512; i++) { if (header[i] != 0) { allZero = false; break; } }
                    if (allZero) break;

                    string name = Encoding.ASCII.GetString(header, 0, 100).TrimEnd('\0', ' ');
                    string sizeOctal = Encoding.ASCII.GetString(header, 124, 12).TrimEnd('\0', ' ');
                    long size = 0;
                    try { size = Convert.ToInt64(sizeOctal, 8); } catch { }

                    if (!string.IsNullOrEmpty(name))
                    {
                        double mb = size / (1024.0 * 1024.0);
                        items.Add(string.Format("{0,-30} ({1:0.0} MB)", name, mb));
                    }

                    long blocks = (size + 511) / 512;
                    fs.Seek(blocks * 512, SeekOrigin.Current);
                }
            }
            return items;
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
                if (!string.Equals(device.BootloaderUnlocked, "yes", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(device.BootloaderUnlocked, "true", StringComparison.OrdinalIgnoreCase) &&
                    device.BootloaderUnlocked != "1")
                {
                    return new ActionResult
                    {
                        Success = false,
                        ExitCode = -1,
                        Error = "Temp boot blocked: Fastboot did not confirm an unlocked bootloader."
                    };
                }
            }

            string exe = req.Mode == ActionTargetMode.Fastboot ? _fastbootPath : _adbPath;
            int timeout = req.ActionId == "adb_sideload_zip" ? 300000 : 60000;
            return RunProcess(exe, preview.Args, timeout);
        }

        public ActionResult CaptureScreenshot(string serial, string localSavePath)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            string remoteTmp = "/sdcard/opendft_cap.png";
            var r1 = RunProcess(_adbPath, new[] { "-s", s, "shell", "screencap", "-p", remoteTmp }, 10000);
            if (!r1.Success) return r1;

            var r2 = RunProcess(_adbPath, new[] { "-s", s, "pull", remoteTmp, localSavePath }, 15000);
            RunProcess(_adbPath, new[] { "-s", s, "shell", "rm", "-f", remoteTmp }, 5000);
            return r2;
        }
    }
}
