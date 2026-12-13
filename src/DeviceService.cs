using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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

        private static string QuoteArg(string arg)
        {
            if (string.IsNullOrEmpty(arg)) return "\"\"";
            if (arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return arg;
            return "\"" + arg.Replace("\"", "\\\"") + "\"";
        }

        private static ActionResult RunProcess(string exePath, IEnumerable<string> args, int timeoutMs = 20000)
        {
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

            try
            {
                using (var proc = new Process { StartInfo = psi })
                {
                    proc.OutputDataReceived += (s, e) => { if (e.Data != null) stdout.AppendLine(e.Data); };
                    proc.ErrorDataReceived += (s, e) => { if (e.Data != null) stderr.AppendLine(e.Data); };
                    proc.Start();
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
            if (string.IsNullOrEmpty(_adbPath)) return new List<AdbDevice>();
            var res = RunProcess(_adbPath, new[] { "devices", "-l" }, 8000);
            return OutputParsers.ParseAdbDevices(res.Stdout);
        }

        public List<FastbootDevice> ListFastbootDevices()
        {
            if (string.IsNullOrEmpty(_fastbootPath)) return new List<FastbootDevice>();
            var res = RunProcess(_fastbootPath, new[] { "devices" }, 8000);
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
            catch
            {
            }

            return result;
        }

        public DeviceDetailedInfo ReadDeviceDetailedInfo(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            var propRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "getprop" }, 10000);
            var props = OutputParsers.ParseGetprop(propRes.Stdout);

            var batRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "dumpsys", "battery" }, 8000);
            string bLevel, bStatus, bTemp, bHealth, bVolt;
            OutputParsers.ParseDumpsysBatteryFull(batRes.Stdout, out bLevel, out bStatus, out bTemp, out bHealth, out bVolt);

            var memRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "head -n 3 /proc/meminfo" }, 5000);
            var wmSizeRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "wm size" }, 5000);
            var wmDenRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "wm density" }, 5000);
            var dfDataRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "df -h /data" }, 5000);
            var seRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "getenforce" }, 5000);
            var suRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "which su" }, 5000);

            var dfParts = OutputParsers.ParseDfPartitions(dfDataRes.Stdout);
            string dataSummary = dfParts.Count > 0
                ? string.Format("Total: {0} | Used: {1} ({2}) | Free: {3}", dfParts[0].Size, dfParts[0].Used, dfParts[0].UsePercent, dfParts[0].Available)
                : "-";

            string miOs = FirstProp(props, new[] { "ro.mi.os.version.name", "ro.miui.ui.version.name", "ro.build.display.id" }, "-");
            string market = FirstProp(props, new[] { "ro.product.marketname", "ro.product.vendor.marketname", "ro.product.odm.marketname" }, "-");
            string region = FirstProp(props, new[] { "ro.miui.region", "ro.boot.hwc", "ro.product.mod_device" }, "-");
            string flashLocked = FirstProp(props, new[] { "ro.boot.flash.locked", "ro.secureboot.lockstate" }, "-");
            string lockedLabel = flashLocked == "1" ? "Locked (1)" : (flashLocked == "0" ? "Unlocked (0)" : flashLocked);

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
                Hardware = FirstProp(props, new[] { "ro.hardware", "ro.boot.hardware" }, "-"),
                Board = FirstProp(props, new[] { "ro.board.platform", "ro.soc.model" }, "-"),
                CpuAbi = FirstProp(props, new[] { "ro.product.cpu.abi" }, "-"),
                Bootloader = FirstProp(props, new[] { "ro.bootloader" }, "-"),
                FlashLocked = lockedLabel,
                VerifiedBootState = FirstProp(props, new[] { "ro.boot.verifiedbootstate" }, "-"),
                VbmetaState = FirstProp(props, new[] { "ro.boot.vbmeta.device_state" }, "-"),
                Baseband = FirstProp(props, new[] { "gsm.version.baseband" }, "-"),
                SimState = FirstProp(props, new[] { "gsm.sim.state" }, "-"),
                OperatorName = FirstProp(props, new[] { "gsm.operator.alpha", "gsm.sim.operator.alpha" }, "-"),
                AbSlot = FirstProp(props, new[] { "ro.boot.slot_suffix" }, "A-Only"),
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
                RootStatus = (suRes.Success && !string.IsNullOrEmpty(suRes.Stdout)) ? "Root Present (su)" : "No Root (Stock)"
            };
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
            return OutputParsers.ParseFastbootGetvarAll(s, combined);
        }

        public List<PartitionInfo> ListPartitions(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            var res = RunProcess(_adbPath, new[] { "-s", s, "shell", "df", "-h" }, 8000);
            return OutputParsers.ParseDfPartitions(res.Stdout);
        }

        public ActionResult ReadRawShellDiagnostic(string serial, string shellCmd, int timeoutMs = 10000)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            return RunProcess(_adbPath, new[] { "-s", s, "shell", shellCmd }, timeoutMs);
        }

        public List<PackageInfo> ListPackages(string serial, bool includeSystem)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            var flag = includeSystem ? "-s" : "-3";
            var res = RunProcess(_adbPath, new[] { "-s", s, "shell", "pm", "list", "packages", flag }, 12000);
            var disRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "pm", "list", "packages", "-d" }, 8000);

            var disabledSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in OutputParsers.ParsePackageList(disRes.Stdout, includeSystem, true))
            {
                disabledSet.Add(d.PackageName);
            }

            var list = OutputParsers.ParsePackageList(res.Stdout, includeSystem, false);
            foreach (var item in list)
            {
                if (disabledSet.Contains(item.PackageName))
                    item.IsDisabled = true;
            }
            return list;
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
                .Select(l => l.Trim().Replace("package:", ""))
                .Where(l => l.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (remotePaths.Count == 0)
                return new ActionResult { Success = false, Error = "APK dosyası bulunamadı." };

            Directory.CreateDirectory(outputFolder);
            var saved = new List<string>();
            int idx = 0;
            foreach (var rp in remotePaths)
            {
                string fileName = remotePaths.Count == 1 ? pkg + ".apk" : pkg + "_split_" + idx + ".apk";
                string dst = Path.Combine(outputFolder, fileName);
                var pullRes = RunProcess(_adbPath, new[] { "-s", s, "pull", rp, dst }, 30000);
                if (!pullRes.Success) return pullRes;
                saved.Add(dst);
                idx++;
            }

            return new ActionResult
            {
                Success = true,
                Stdout = string.Join("\n", saved)
            };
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

            if (req.DryRun)
            {
                return new ActionResult
                {
                    Success = true,
                    DryRun = true,
                    ExitCode = 0,
                    Stdout = "[DRY-RUN] Çalıştırılacak komut: " + preview.DisplayCommand
                };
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
