using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
                // WMI query failed or unsupported environment; return partial/empty list gracefully
            }

            return result;
        }

        public DeviceDetailedInfo ReadDeviceDetailedInfo(string serial)
        {
            string s = SafetyGuard.SanitizeSerial(serial);
            var propRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "getprop" }, 10000);
            var props = OutputParsers.ParseGetprop(propRes.Stdout);

            var batRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "dumpsys", "battery" }, 8000);
            string bLevel, bStatus, bTemp;
            OutputParsers.ParseDumpsysBattery(batRes.Stdout, out bLevel, out bStatus, out bTemp);

            var seRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "getenforce" }, 5000);
            var suRes = RunProcess(_adbPath, new[] { "-s", s, "shell", "which", "su" }, 5000);

            string baseband = GetProp(props, "gsm.version.baseband", "");
            string imeiState = string.IsNullOrEmpty(baseband)
                ? "Baseband okunamadı (Modem/EFS kontrolü gerekebilir)"
                : "Baseband aktif (" + baseband + ") - Salt okunur";

            return new DeviceDetailedInfo
            {
                Serial = s,
                Manufacturer = GetProp(props, "ro.product.manufacturer", "-"),
                Brand = GetProp(props, "ro.product.brand", "-"),
                Model = GetProp(props, "ro.product.model", "-"),
                MarketName = GetProp(props, "ro.product.marketname", GetProp(props, "ro.product.vendor.marketname", "-")),
                Codename = GetProp(props, "ro.product.device", "-"),
                AndroidVersion = GetProp(props, "ro.build.version.release", "-"),
                SdkVersion = GetProp(props, "ro.build.version.sdk", "-"),
                SecurityPatch = GetProp(props, "ro.build.version.security_patch", "-"),
                BuildFingerprint = GetProp(props, "ro.build.fingerprint", "-"),
                Hardware = GetProp(props, "ro.hardware", "-"),
                Board = GetProp(props, "ro.board.platform", "-"),
                Bootloader = GetProp(props, "ro.bootloader", "-"),
                Baseband = string.IsNullOrEmpty(baseband) ? "-" : baseband,
                AbSlot = GetProp(props, "ro.boot.slot_suffix", "A-Only"),
                Selinux = !string.IsNullOrEmpty(seRes.Stdout) ? seRes.Stdout : "-",
                BatteryLevel = bLevel,
                BatteryStatus = bStatus,
                BatteryTemp = bTemp,
                RootStatus = (suRes.Success && !string.IsNullOrEmpty(suRes.Stdout)) ? "Root Mevcut (su)" : "Root Yok / Stock",
                ImeiStatus = imeiState
            };
        }

        private static string GetProp(Dictionary<string, string> props, string key, string fallback)
        {
            string val;
            if (props.TryGetValue(key, out val) && !string.IsNullOrWhiteSpace(val))
                return val;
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
            return RunProcess(exe, preview.Args, 60000);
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
