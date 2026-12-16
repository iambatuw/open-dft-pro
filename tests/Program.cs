using System;
using System.IO;
using System.IO.Compression;

namespace OpenDFT.Tests
{
    internal static class Program
    {
        private static int _passed = 0;
        private static int _failed = 0;

        private static void Assert(bool condition, string name)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            else
            {
                _failed++;
                Console.Error.WriteLine("[FAIL] " + name);
            }
        }

        private static void TestSmartTestLauncher()
        {
            const string launcher = "1 activities found:\r\n  Activity #0:\r\n    priority=0\r\n    ActivityInfo:\r\n" +
                "      name=org.example.SmartTestConfigActivity\r\n      packageName=org.example\r\n" +
                "      enabled=true exported=true directBootAware=false\r\n      ApplicationInfo:\r\n      name=org.example.App\r\n";
            const string target = "org.example/org.example.SmartTestConfigActivity";
            Assert(OutputParsers.SmartTestLauncher(launcher) == target, "System launcher matches exact Smart Test class");
            Assert(OutputParsers.SmartTestLauncher(launcher.Replace("org.example.SmartTestConfigActivity", ".SmartTestConfigActivity")) == target, "Relative launcher names are expanded");
            Assert(OutputParsers.SmartTestLauncher(launcher.Replace("SmartTestConfigActivity", "Other").Replace("enabled=true", "nonLocalizedLabel=Smart Test Config icon=0x0\r\n      enabled=true")) == "org.example/org.example.Other", "Exact activity label identifies launcher");
            Assert(OutputParsers.SmartTestLauncher(launcher.Replace("exported=true", "exported=false")) == null, "Private activity rejected");
            Assert(OutputParsers.SmartTestLauncher(launcher.Replace("enabled=true", "enabled=false")) == null, "Disabled activity rejected");
            Assert(OutputParsers.SmartTestLauncher(launcher.Replace("ApplicationInfo:", "permission=org.example.PRIVATE\r\n      ApplicationInfo:")) == null, "Permission protected activity rejected");
            Assert(OutputParsers.SmartTestLauncher(launcher.Replace("org.example", "org.example;foo")) == null, "Invalid component characters rejected");
            Assert(OutputParsers.SmartTestLauncher(launcher.Replace("SmartTestConfigActivity", "SmartTestConfigActivityFake")) == null, "Partial class match rejected");
            bool refused = false;
            try { OutputParsers.SmartTestLauncher(launcher + launcher.Replace("org.example", "org.second")); }
            catch (InvalidDataException) { refused = true; }
            Assert(refused, "Ambiguous launchers rejected");
            string list = launcher;
            string current = "org.example/.SmartTestConfigActivity";
            int calls = 0;
            Func<string, ActionResult> shell = command =>
            {
                calls++;
                var result = new ActionResult { Success = true };
                if (command == "cmd package query-activities --query-flags 1048576 --user current -a android.intent.action.MAIN -p com.xiaomi.mtb")
                    result.Stdout = "No activities found";
                else if (command.StartsWith("cmd package query-activities --query-flags 1048576 ") && command.Contains("category.LAUNCHER")) result.Stdout = list;
                else if (command.StartsWith("am start -W ") && command.EndsWith(" -n " + target)) result.Stdout = "Status: ok";
                else if (command == "dumpsys activity activities") result.Stdout = "topResumedActivity=ActivityRecord{abc u0 " + current + " t5}";
                else throw new Exception("Unexpected launch route");
                return result;
            };
            Assert(DeviceService.OpenSmartTest(shell) == target && calls == 4, "Explicit public launcher fallback and foreground confirmation");
            current = "org.example/.Home";
            refused = false;
            try { DeviceService.OpenSmartTest(shell); } catch (IOException) { refused = true; }
            Assert(refused, "Redirect within the same package is not success");
            list = "No activities found";
            calls = 0;
            refused = false;
            try { DeviceService.OpenSmartTest(shell); } catch (IOException) { refused = true; }
            Assert(refused && calls == 2, "No launcher never opens About phone or another fallback");
            list = launcher.Replace("org.example", "com.xiaomi.mtb").Replace("SmartTestConfigActivity", "activity.MtbUserPanelActivity")
                .Replace("enabled=true", "nonLocalizedLabel=Smart Test Config icon=0x0\r\n      enabled=true");
            refused = false;
            try { DeviceService.OpenSmartTest(shell); } catch (IOException) { refused = true; }
            Assert(refused, "A Smart Test label cannot select the MTB user panel as fallback");
            TestXiaomiPanels();
        }

        private static void TestXiaomiPanels()
        {
            const string mtb = "com.xiaomi.mtb/com.xiaomi.mtb.activity.ModemTestBoxMainActivity";
            const string cit = "com.miui.cit/com.miui.cit.home.HomeActivity";
            const string query = "cmd package query-activities --query-flags 1048576 --user current -a ";
            const string panel = "android.intent.action.MAIN";
            const string hardware = "com.miui.cit.MAGIC_NUMBER";
            const string legacy = "android.intent.action.MAIN -c android.intent.category.LAUNCHER";
            const string start = "am start -W --user current -a ";
            const string result = "1 activities found:\n  Activity #0:\n    priority=0 preferredOrder=0 match=0x108000 specificIndex=-1 isDefault=true\n" +
                "    ActivityInfo:\n      name=com.xiaomi.mtb.activity.ModemTestBoxMainActivity\n      packageName=com.xiaomi.mtb\n" +
                "      labelRes=0x7f09020b nonLocalizedLabel=null icon=0x0 banner=0x0\n" +
                "      enabled=true exported=true directBootAware=true\n      ApplicationInfo:\n      name=com.xiaomi.mtb.MtbApp";
            string citResult = result.Replace("com.xiaomi.mtb", "com.miui.cit").Replace("activity.ModemTestBoxMainActivity", "home.HomeActivity");
            string response = result, current = "com.xiaomi.mtb/.activity.ModemTestBoxMainActivity";
            string expectedStart = start + panel + " -n " + mtb;
            string launchReply = "Starting: Intent\nStatus: ok\nComplete";
            bool oldCit = false, missingFocus = false;
            int starts = 0, calls = 0;
            Func<string, ActionResult> shell = command =>
            {
                calls++;
                var reply = new ActionResult { Success = true };
                if (command == query + panel + " -p com.xiaomi.mtb") reply.Stdout = response;
                else if (command == query + legacy) reply.Stdout = "No activities found";
                else if (command == query + hardware + " -p com.miui.cit") reply.Stdout = oldCit ? "No activities found" : response;
                else if (command == query + legacy + " -p com.miui.cit") reply.Stdout = oldCit ? response : "No activities found";
                else if (command == expectedStart) { starts++; reply.Stdout = launchReply; }
                else if (command == "dumpsys activity activities")
                    reply.Stdout = missingFocus ? "" : "topResumedActivity=ActivityRecord{abc u0 " + current + " t5}";
                else if (missingFocus && command == "dumpsys window windows") reply.Stdout = "mCurrentFocus=Window{abc u0 " + current + "}";
                else throw new Exception("Unexpected Xiaomi screen command: " + command);
                return reply;
            };
            Assert(DeviceService.OpenSmartTest(shell) == mtb && calls == 3 && starts == 1,
                "Xiaomi.eu opens the exact exported MTB main screen without a launcher icon or dialer");
            missingFocus = true;
            Assert(DeviceService.OpenSmartTest(shell) == mtb, "MTB confirmation falls back to the current foreground window");
            missingFocus = false;
            current = "com.xiaomi.mtb/.activity.MtbUserPanelActivity";
            bool rejected = false;
            try { DeviceService.OpenSmartTest(shell); } catch (IOException) { rejected = true; }
            Assert(rejected, "MTB user panel redirection is rejected");
            current = "com.xiaomi.mtb/.activity.ModemTestBoxMainActivity";
            launchReply = "Status: ok\nPermission Denial: protected";
            rejected = false;
            try { DeviceService.OpenSmartTest(shell); } catch (IOException) { rejected = true; }
            Assert(rejected, "Permission errors override an apparent MTB launch acknowledgement");
            launchReply = "Status: ok";
            foreach (var bad in new[] { result.Replace("exported=true", "exported=false"), result.Replace("enabled=true", "enabled=false"),
                result.Replace("ApplicationInfo:", "permission=android.permission.PRIVATE\n      ApplicationInfo:"),
                result.Replace("com.xiaomi.mtb", "com.example.fake"), result.Replace("ModemTestBoxMainActivity", "UnknownActivity"),
                result + "\n" + result.Replace("ModemTestBoxMainActivity", "OtherActivity"), "Error: device offline", "" })
            {
                response = bad;
                starts = 0;
                rejected = false;
                try { DeviceService.OpenSmartTest(shell); }
                catch (IOException) { rejected = true; }
                catch (InvalidDataException) { rejected = true; }
                Assert(rejected && starts == 0, "MTB rejects unsafe or unrecognized response before opening anything");
            }
            response = citResult;
            current = "com.miui.cit/.home.HomeActivity";
            expectedStart = start + hardware + " -n " + cit;
            calls = 0;
            Assert(DeviceService.OpenHardwareTest(shell) == cit && calls == 3, "Xiaomi CIT opens its registered hardware test action");
            oldCit = true;
            expectedStart = start + legacy + " -n " + cit;
            calls = 0;
            Assert(DeviceService.OpenHardwareTest(shell) == cit && calls == 4, "Older CIT launchers stay supported");
            oldCit = false;
            starts = 0;
            response = result;
            rejected = false;
            try { DeviceService.OpenHardwareTest(shell); } catch (IOException) { rejected = true; }
            Assert(rejected && starts == 0, "Hardware Test never opens MTB in place of CIT");
        }

        private static void Main(string[] args)
        {
            if (args.Length != 0)
            {
                Environment.ExitCode = PlatformToolFixture.Run(args);
                return;
            }
            TestSmartTestLauncher();
            FirmwareInspectorTests.Run(Assert);
            // SafetyGuard tests
            Assert(SafetyGuard.SanitizeSerial("A51FB9C9") == "A51FB9C9", "SanitizeSerial valid");

            bool threwSerial = false;
            try { SafetyGuard.SanitizeSerial("1234 & calc"); } catch { threwSerial = true; }
            Assert(threwSerial, "SanitizeSerial rejects shell injection");

            Assert(SafetyGuard.ValidatePackageName("com.whatsapp") == "com.whatsapp", "ValidatePackageName valid");
            var rebootSide = SafetyGuard.EvaluateActionSafety(new SafeActionRequest {
                Mode = ActionTargetMode.Adb, ActionId = "adb_reboot_sideload", Serial = "TEST" });
            Assert(!rebootSide.Blocked && string.Join(" ", rebootSide.Args) == "-s TEST reboot sideload", "Sideload reboot targets the selected device without an upload");
            Assert(OutputParsers.ForegroundPackage("topResumedActivity=ActivityRecord{0 u0 org.example/.Test t1}") == "org.example", "Foreground activity package");
            Assert(OutputParsers.ForegroundPackage("mCurrentFocus=Window{123 u0 org.example.alt/org.example.Main}") == "org.example.alt", "Foreground window fallback");
            Assert(OutputParsers.ForegroundPackage("Inactive: org.example/.Other") == null, "Ignore history entries");
            Assert(OutputParsers.ActivityOpened(new ActionResult { Success = true, Stdout = "Starting: Intent\nStatus: ok\nComplete" }), "Hardware test launch acknowledgement");
            Assert(!OutputParsers.ActivityOpened(new ActionResult { Success = true, Stdout = "Status: ok", Stderr = "Error: unable to resolve Intent" }), "Unresolved activity is not success");
            Assert(!OutputParsers.ActivityOpened(new ActionResult { Success = true, Stdout = "Status: timeout" }), "Activity timeout is not success");
            Assert(OutputParsers.ParseDfPartitions("df: /system devices failed to load data").Count == 0, "Partition scan ignores diagnostic text");
            var compactVars = OutputParsers.ParseFastbootGetvarAll("TEST", "(bootloader)product:example\n(bootloader)partition-size:boot_a:0x100\nfastboot: error: not found\nWARNING: slow device\n");
            Assert(compactVars.RawVars.Count == 2 && compactVars.Product == "example" && compactVars.RawVars["partition-size:boot_a"] == "0x100", "Compact getvar output and fastboot errors");

            bool threwPkg = false;
            try { SafetyGuard.ValidatePackageName("com.bad;rm"); } catch { threwPkg = true; }
            Assert(threwPkg, "ValidatePackageName rejects invalid chars");

            var eraseEfs = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
            {
                ActionId = "fastboot_erase_partition",
                Mode = ActionTargetMode.Fastboot,
                Serial = "A51FB9C9",
                Partition = "efs"
            });
            Assert(eraseEfs.Blocked && eraseEfs.Risk == ActionRiskLevel.Blocked, "Blocks erase on efs");

            var eraseSystem = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
            {
                ActionId = "fastboot_erase_partition",
                Mode = ActionTargetMode.Fastboot,
                Serial = "A51FB9C9",
                Partition = "system"
            });
            Assert(eraseSystem.Blocked, "Blocks erase on non-whitelisted partition");

            var eraseCache = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
            {
                ActionId = "fastboot_erase_partition",
                Mode = ActionTargetMode.Fastboot,
                Serial = "A51FB9C9",
                Partition = "cache"
            });
            Assert(!eraseCache.Blocked && eraseCache.DisplayCommand == "fastboot -s A51FB9C9 erase cache", "Allows erase on cache");

            string tempBase = Path.Combine(Path.GetTempPath(), "OpenDFT-" + Guid.NewGuid().ToString("N"));
            string tmpImg = tempBase + ".img";
            string tmpZip = tempBase + ".zip";
            File.WriteAllText(tmpImg, "dummy");
            File.WriteAllText(tmpZip, "dummy");
            try
            {
                var flashPreloader = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                {
                    ActionId = "fastboot_flash_partition",
                    Mode = ActionTargetMode.Fastboot,
                    Serial = "A51FB9C9",
                    Partition = "preloader",
                    LocalFilePath = tmpImg
                });
                Assert(flashPreloader.Blocked, "Blocks flash on preloader");

                var fbRecovery = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                {
                    ActionId = "fastboot_reboot_recovery",
                    Mode = ActionTargetMode.Fastboot,
                    Serial = "A51FB9C9"
                });
                Assert(!fbRecovery.Blocked && fbRecovery.DisplayCommand == "fastboot -s A51FB9C9 reboot recovery", "Allows fastboot_reboot_recovery");

                var eraseEfsSlotA = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                {
                    ActionId = "fastboot_erase_partition",
                    Mode = ActionTargetMode.Fastboot,
                    Serial = "A51FB9C9",
                    Partition = "efs_a"
                });
                Assert(eraseEfsSlotA.Blocked, "Blocks erase on A/B suffixed critical partition efs_a");

                foreach (string action in new[] { "fastboot_erase_partition", "fastboot_flash_partition" })
                {
                    foreach (string partition in new[] { "EFS", "efs_b", "modemst1", "modemst2", "fsg", "fsc", "nvram", "nvdata",
                        "init_boot", "init_boot_a", "VENDOR_BOOT_B", "vendor_kernel_boot", "vbmeta_system_a", "vbmeta_vendor",
                        "boot_ab", "xbl_ab", "ABL_AB", "-invalid" })
                    {
                        var preview = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                        {
                            ActionId = action, Mode = ActionTargetMode.Fastboot, Serial = "TEST",
                            Partition = partition, LocalFilePath = tmpImg
                        });
                        Assert(preview.Blocked && preview.Risk == ActionRiskLevel.Blocked,
                            "Protects " + partition + " from " + action);
                    }
                }

                var flashBootSlotB = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                {
                    ActionId = "fastboot_flash_partition",
                    Mode = ActionTargetMode.Fastboot,
                    Serial = "A51FB9C9",
                    Partition = "boot_b",
                    LocalFilePath = tmpImg
                });
                Assert(flashBootSlotB.Blocked, "Blocks flash on A/B suffixed critical partition boot_b");

                var flashRecovery = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                {
                    ActionId = "fastboot_flash_partition",
                    Mode = ActionTargetMode.Fastboot,
                    Serial = "A51FB9C9",
                    Partition = "recovery",
                    LocalFilePath = tmpImg
                });
                Assert(!flashRecovery.Blocked, "Allows flash on recovery.img");

                var bootRequest = new SafeActionRequest
                {
                    ActionId = "fastboot_boot_image",
                    Mode = ActionTargetMode.Fastboot,
                    Serial = "A51FB9C9",
                    LocalFilePath = tmpImg
                };
                Assert(SafetyGuard.EvaluateActionSafety(bootRequest).Blocked, "Temp Boot blocks renamed or incomplete images");
                var bytes = new byte[8192];
                System.Text.Encoding.ASCII.GetBytes("ANDROID!").CopyTo(bytes, 0);
                BitConverter.GetBytes(4).CopyTo(bytes, 40);
                BitConverter.GetBytes(1584).CopyTo(bytes, 20);
                BitConverter.GetBytes(4096).CopyTo(bytes, 12);
                File.WriteAllBytes(tmpImg, bytes);
                Assert(SafetyGuard.EvaluateActionSafety(bootRequest).Blocked, "Temp Boot refuses a standalone kernel-less init_boot");
                BitConverter.GetBytes(4096).CopyTo(bytes, 8);
                File.WriteAllBytes(tmpImg, bytes);
                Assert(SafetyGuard.EvaluateActionSafety(bootRequest).Blocked, "Temp Boot refuses a truncated ramdisk");
                BitConverter.GetBytes(0).CopyTo(bytes, 12);
                File.WriteAllBytes(tmpImg, bytes);
                var bootImg = SafetyGuard.EvaluateActionSafety(bootRequest);
                Assert(!bootImg.Blocked && bootImg.Risk == ActionRiskLevel.High && bootImg.DisplayCommand.Contains(" boot "),
                    "A bounded Android v4 kernel image still requires confirmation");
                BitConverter.GetBytes(2).CopyTo(bytes, 40);
                BitConverter.GetBytes(2048).CopyTo(bytes, 36);
                File.WriteAllBytes(tmpImg, bytes);
                Assert(!SafetyGuard.EvaluateActionSafety(bootRequest).Blocked, "Legacy Android boot image uses the header page size");

                var sideloadReq = new SafeActionRequest
                {
                    ActionId = "adb_sideload_zip",
                    Mode = ActionTargetMode.Adb,
                    Serial = "A51FB9C9",
                    LocalFilePath = tmpZip
                };
                Assert(SafetyGuard.EvaluateActionSafety(sideloadReq).Blocked, "Sideload rejects non-ZIP contents");
                File.Delete(tmpZip);
                using (var zip = ZipFile.Open(tmpZip, ZipArchiveMode.Create))
                using (var updater = zip.CreateEntry("META-INF/com/google/android/update-binary").Open())
                    updater.WriteByte(1);
                var sideload = SafetyGuard.EvaluateActionSafety(sideloadReq);
                Assert(!sideload.Blocked && sideload.DisplayCommand.Contains(" sideload ") && sideload.Warning.Contains("unverified"),
                    "Sideload distinguishes recovery archive structure from signature verification");
                using (var zip = ZipFile.Open(tmpZip, ZipArchiveMode.Update))
                    zip.CreateEntry("META-INF/com/google/android/update-binary");
                Assert(SafetyGuard.EvaluateActionSafety(sideloadReq).Blocked, "Sideload rejects duplicate recovery updaters");
                Assert(DeviceService.QuoteArg(@"C:\test folder\") == "\"C:\\test folder\\\\\"" &&
                    DeviceService.QuoteArg("a\"b") == "\"a\\\"b\"" && DeviceService.QuoteArg("") == "\"\"",
                    "Windows command preview quotes spaces, trailing separators, embedded quotes and empty arguments");

                var diagRoot = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                {
                    ActionId = "adb_enable_diag_root",
                    Mode = ActionTargetMode.Adb,
                    Serial = "A51FB9C9"
                });
                Assert(!diagRoot.Blocked && diagRoot.DisplayCommand.Contains("diag,adb"), "Allows adb_enable_diag_root");

                var diagDial = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                {
                    ActionId = "adb_enable_diag_dialer",
                    Mode = ActionTargetMode.Adb,
                    Serial = "A51FB9C9"
                });
                Assert(!diagDial.Blocked && diagDial.DisplayCommand.Contains("717717"), "Allows adb_enable_diag_dialer");

                var hyperDiag = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                {
                    ActionId = "adb_enable_diag_hyperos_dialer",
                    Mode = ActionTargetMode.Adb,
                    Serial = "A51FB9C9"
                });
                Assert(!hyperDiag.Blocked && hyperDiag.DisplayCommand.Contains("73694364"), "Allows HyperOS DIAG dialer code");

                var samDl = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                {
                    ActionId = "adb_reboot_download",
                    Mode = ActionTargetMode.Adb,
                    Serial = "A51FB9C9"
                });
                Assert(!samDl.Blocked && samDl.DisplayCommand.Contains("reboot download"), "Allows Samsung reboot download");
            }
            finally
            {
                if (File.Exists(tmpImg)) File.Delete(tmpImg);
                if (File.Exists(tmpZip)) File.Delete(tmpZip);
            }

            var badSlot = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
            {
                ActionId = "fastboot_set_active",
                Mode = ActionTargetMode.Fastboot,
                Serial = "A51FB9C9",
                TargetSlot = "c"
            });
            Assert(badSlot.Blocked, "Rejects invalid A/B slot 'c'");

            // OutputParsers tests
            var adbList = OutputParsers.ParseAdbDevices(
                "List of devices attached\n" +
                "21297202               device product:aurora_eea model:24030PN60G device:aurora transport_id:1\n");
            Assert(adbList.Count == 1 && adbList[0].Model == "24030PN60G" && adbList[0].State == "device" && adbList[0].DisplayLabel == "24030PN60G[aurora_eea]:21297202", "ParseAdbDevices parses model, state & DFT DisplayLabel");

            var fbList = OutputParsers.ParseFastbootDevices("A51FB9C9\tfastboot\n");
            Assert(fbList.Count == 1 && fbList[0].Serial == "A51FB9C9", "ParseFastbootDevices parses serial");
            var mixedFastboot = OutputParsers.ParseFastbootDevices("error: fastboot failed\n< waiting for any device >\nfailed\nabc fastboot usb:3\n");
            Assert(mixedFastboot.Count == 1 && mixedFastboot[0].Serial == "abc",
                "Fastboot skips warnings, errors and waiting messages");
            Assert(OutputParsers.ParseAdbDevices("error: device not found\n* daemon started successfully *\nabc recovery\ndef unauthorized\nother status").Count == 2,
                "ADB preserves recovery and unauthorized devices without counting error lines");
            Assert(SafetyGuard.EvaluateActionSafety(new SafeActionRequest { ActionId="adb_reboot_system", Serial="demo", Mode=ActionTargetMode.Fastboot }).Blocked &&
                   SafetyGuard.EvaluateActionSafety(new SafeActionRequest { ActionId="fastboot_reboot", Serial="demo", Mode=ActionTargetMode.Adb }).Blocked,
                "Reject action requests routed to the wrong transport");

            Assert(OutputParsers.DetectChipHint("MTP", @"USB\VID_2717&PID_FF40\A51FB9C9") == "Xiaomi USB", "DetectChipHint detects Xiaomi VID_2717");
            Assert(OutputParsers.DetectChipHint("Qualcomm HS-USB QDLoader 9008", @"USB\VID_05C6") == "Qualcomm", "DetectChipHint detects Qualcomm 9008");

            var props = OutputParsers.ParseGetprop("[ro.product.model]: [23116PN5BC]\n[gsm.version.baseband]: [MPSS.DE.5.0]\n");
            Assert(props["ro.product.model"] == "23116PN5BC" && props["gsm.version.baseband"] == "MPSS.DE.5.0", "ParseGetprop parses props");

            string bL, bS, bT, bH, bV;
            OutputParsers.ParseDumpsysBatteryFull("  level: 66\n  status: 3\n  health: 2\n  voltage: 3980\n  temperature: 296\n", out bL, out bS, out bT, out bH, out bV);
            Assert(bL == "66%" && bS == "Discharging" && bT == "29.6 °C" && bH == "Good" && bV == "3.98 V", "ParseDumpsysBatteryFull parses full battery telemetry");

            Assert(OutputParsers.ParseMemInfoTotal("MemTotal:       16384000 kB\n") == "15.6 GB", "ParseMemInfoTotal parses RAM size");
            Assert(OutputParsers.ParseWmSize("Physical size: 1440x3200") == "1440x3200", "ParseWmSize parses display size");
            Assert(OutputParsers.ParseWmDensity("Physical density: 560") == "560 dpi", "ParseWmDensity parses DPI");

            var shennong = DeviceDatabase.FilterModels("Xiaomi", "shennong");
            Assert(shennong.Count == 1 && shennong[0].ModelCode == "23116PN5BC", "DeviceDatabase filters shennong");
            var pixel9 = DeviceDatabase.FilterModels("GooglePixel", "tokay");
            Assert(DeviceDatabase.FilterModels("NoSuchBrand", "").Count == 0, "Unknown brand never falls back to unrelated models");
            Assert(DeviceDatabase.FilterModels(null, "tokay").Count > 0, "Unfiltered search can still find models by codename");
            Assert(pixel9.Count == 1 && DeviceDatabase.Models.Count >= 55, "DeviceDatabase contains 55+ multi-brand models");

            var pkgs = OutputParsers.ParsePackageList("package:com.whatsapp\npackage:com.android.chrome\n", false, false);
            Assert(pkgs.Count == 2 && pkgs[0].PackageName == "com.whatsapp", "ParsePackageList parses packages");

            Assert(OutputParsers.DeduplicateBaseband("MPSS.DE.5.0,MPSS.DE.5.0") == "MPSS.DE.5.0", "DeduplicateBaseband collapses identical dual-SIM strings");

            var telLines = OutputParsers.ParseTelephonyRegistry(
                "  mServiceState={mVoiceRegState=1(OUT_OF_SERVICE), mDataRegState=1(OUT_OF_SERVICE), mOperatorAlphaLong=null}\n" +
                "  mDataConnectionState=-1\n" +
                "  mServiceState={mVoiceRegState=0(IN_SERVICE), mDataRegState=0(IN_SERVICE), mCellBandwidths=[20000], mOperatorAlphaLong=Netgsm, getRilVoiceRadioTechnology=14(LTE), getRilDataRadioTechnology=14(LTE), mMcc=286 mMnc=01}\n" +
                "  mDataConnectionState=0\n");
            string joinedTel = string.Join("\n", telLines);
            Assert(joinedTel.Contains("Voice=OUT_OF_SERVICE") && !joinedTel.Contains("ABSENT") && joinedTel.Contains("Netgsm [286-01]") && joinedTel.Contains("Voice=LTE"), "Out of service does not imply a missing SIM");
            Assert(joinedTel.Contains("20 MHz") && !joinedTel.Contains("mServiceState={") && joinedTel.Contains("Data Link 2: Disconnected"), "Telephony summary uses MHz, hides raw objects and maps data link");

            var numericTel = OutputParsers.ParseTelephonyRegistry("mServiceState={mVoiceRegState=0(IN_SERVICE), mDataRegState=0(IN_SERVICE), mOperatorAlphaLong=Netgsm, mOperatorNumeric=28601, mVopsSupport=SUPPORTED, mCellBandwidths=[20000,10000]}\n");
            Assert(string.Join("\n", numericTel).Contains("Netgsm [286-01]") && string.Join("\n", numericTel).Contains("VoPS: Supported"), "Telephony summary reads operator numeric and VoPS");
            const string state = "mServiceState={mVoiceRegState=0(IN_SERVICE), mDataRegState=0(IN_SERVICE), ";
            Func<string,string> summary = input => string.Join("\n", OutputParsers.ParseTelephonyRegistry(input));
            Assert(summary("Phone Id=0\nmServiceState={mVoiceRegState=0(IN_SERVICE), mOperatorAlphaLong=null, mOperatorAlphaShort=Demo}").Contains("Demo"),
                "Telephony falls back to the short operator name if no long name is available");
            var second = summary("Phone Id=1\n" + state + "mOperatorAlphaLong=Demo, mOperatorNumeric=310260, LteVopsSupportInfo :  mVopsSupport = 2}\n" +
                "mDataConnectionState=5\nPhone Id=0\nmServiceState=null\nmDataConnectionState=2\n");
            Assert(second.Contains("SIM Slot 2") && second.Contains("Data Link 2: Handover") && !second.Contains("Slot 1") &&
                !second.Contains("Data Link 1") && second.Contains("Demo [310-260]"), "Sparse telephony registry retains actual phone index");
            Assert(second.Contains("VoPS: Supported") && !second.Contains("VoLTE"), "LTE VoPS does not imply active VoLTE");
            Assert(summary(state + "LteVopsSupportInfo : mVopsSupport = 1}").Contains("VoPS: Unknown") &&
                summary(state + "NrVopsSupportInfo : mVopsSupport = 1}").Contains("VoPS: Supported"), "LTE and NR VoPS numeric codes differ");
            Assert(summary(state + "LteVopsSupportInfo : mVopsSupport = 3}").Contains("VoPS: Not supported") &&
                summary(state + "NrVopsSupportInfo : mVopsSupport = 0}").Contains("VoPS: Not supported"), "Explicit lack of VoPS support is reported");
            Assert(summary("Phone Id=1 " + state + "mOperatorAlphaLong=" + new string('Z', 3500) + "}\n" +
                "mDataConnectionState=2 data from history\ncall log: " + state + "mOperatorAlphaLong=History}").Length < 150,
                "Malformed operator, link and history lines do not leak object dumps");
            Assert(summary("Permission Denial: telephony.registry") == "" && summary("mServiceState=null") == "", "Empty or denied registry is not success");

            var rawXml = OutputParsers.ParseQualcommRawprogramXml("<data><program label=\"modem\" filename=\"NON-HLOS.bin\" start_sector=\"100\" num_partition_sectors=\"2048\" /></data>");
            Assert(rawXml.Count == 1 && rawXml[0].PartitionName == "modem" && rawXml[0].FileName == "NON-HLOS.bin", "ParseQualcommRawprogramXml parses XML");

            var scatter = OutputParsers.ParseMtkScatterFile("- partition_index: SYS0\n  partition_name: preloader\n  file_name: preloader.bin\n  operation_type: BOOTLOADERS\n  partition_size: 0x40000\n");
            Assert(scatter.Count == 1 && scatter[0].PartitionName == "preloader" && scatter[0].FileName == "preloader.bin", "ParseMtkScatterFile parses scatter");

            string sampleParcel =
                "Result: Parcel(\n" +
                "  0x00000000: 00000000 0000000f 00360038 00320031 '........8.6.1.2.'\n" +
                "  0x00000010: 00340033 00360035 00380037 00300039 '3.4.5.6.7.8.9.0.'\n" +
                "  0x00000020: 00320031 00000033                   '1.2.3...'        )";
            Assert(OutputParsers.ParseBinderParcelString(sampleParcel) == "861234567890123", "ParseBinderParcelString decodes 15-digit IMEI");
            Assert(OutputParsers.ParseBinderParcelString("Result: Parcel(00000000 SecurityException: requires READ_PRIVILEGED_PHONE_STATE)") == null, "ParseBinderParcelString handles SecurityException");
            Assert(OutputParsers.IsValidImei("490154203237518") && !OutputParsers.IsValidImei("490154203237519") && !OutputParsers.IsValidImei("00000000000000"), "IMEI checksum validation rejects corrupt identifiers");
            Assert(OutputParsers.ImeiInputError("111111111111111") == "Invalid check digit." &&
                OutputParsers.ImeiInputError("122222222222222") == "Invalid check digit.", "Both 15-digit test entries fail the check digit");
            Assert(OutputParsers.ImeiInputError("1234") == "" && !OutputParsers.IsValidImei("1234") &&
                OutputParsers.ImeiInputError("490154203237518") == "", "Incomplete IMEI remains blocked without an error while typing");
            Assert(OutputParsers.ImeiInputError("000000000000000") == "All zeros are invalid." &&
                OutputParsers.ImeiInputError("123a") == "Use digits only.", "IMEI field distinguishes empty identifiers and non-digits");

            Assert(DiagPortProbe.Crc16(System.Text.Encoding.ASCII.GetBytes("123456789")) == 0x906E, "Qualcomm DIAG uses CRC-16/X25");
            var diagFrame = DiagPortProbe.Encode(new byte[] { 0x00, 0x7d, 0x7e, 0x42 });
            var diagDecoded = DiagPortProbe.Decode(diagFrame);
            Assert(diagDecoded != null && diagDecoded.Length == 4 && diagDecoded[1] == 0x7d && diagDecoded[2] == 0x7e, "Qualcomm DIAG frame escapes and decodes payload");

            Assert(DeviceService.RootAccessGranted(new ActionResult { Success = true, Stdout = "0\r\n" }), "Root probe accepts uid 0");
            Assert(!DeviceService.RootAccessGranted(new ActionResult { Success = true, Stdout = "/system/xbin/su" }) &&
                   !DeviceService.RootAccessGranted(new ActionResult { Success = false, Stdout = "0" }), "Root probe rejects binary presence and failed commands");
            Assert(DiagPortProbe.IsCandidate(new ComPortInfo { Name = "Qualcomm HS-USB Diagnostics 9091 (COM4)", ChipHint = "Xiaomi USB", ComPort = "COM4" }),
                "Xiaomi USB diagnostics interface is recognized");
            Assert(!DiagPortProbe.IsCandidate(new ComPortInfo { Name = "Diagnostics", ChipHint = "Qualcomm", PnpDeviceId = "USB\\VID_05C6&PID_9008", ComPort = "COM5" }) &&
                !DiagPortProbe.IsCandidate(new ComPortInfo { Name = "Qualcomm modem", ChipHint = "Qualcomm", ComPort = "COM6" }), "EDL and modem ports are excluded");
            var target = new ComPortInfo { Name = "Diagnostics", ChipHint = "Qualcomm", PnpDeviceId = @"USB\A", ComPort = "COM7" };
            var another = new ComPortInfo { Name = "Diagnostics", ChipHint = "Qualcomm", PnpDeviceId = @"USB\B", ComPort = "com7" };
            Assert(DeviceService.IsUniqueDiagTarget(new[] { target }, target), "Single matching COM and hardware ID");
            Assert(!DeviceService.IsUniqueDiagTarget(new[] { another }, target), "COM reuse cannot target a different device");
            Assert(!DeviceService.IsUniqueDiagTarget(new[] { target, another }, target), "Duplicate COM numbers are ambiguous even with different hardware IDs");
            another.Name = "Modem";
            Assert(!DeviceService.IsUniqueDiagTarget(new[] { target, another }, target), "A conflicting non-DIAG device also blocks the port");
            target.PnpDeviceId = "";
            Assert(!DeviceService.IsUniqueDiagTarget(new[] { target }, target), "Reject COM without hardware ID");
            Assert(DiagPortProbe.InstallConfirmed(new ActionResult { Success = true, Stdout = "Performing Streamed Install\r\nSuccess\r\n" }) &&
                !DiagPortProbe.InstallConfirmed(new ActionResult { Success = true, Stdout = "Failure [INSTALL_FAILED_INVALID_APK]" }) &&
                !DiagPortProbe.InstallConfirmed(new ActionResult { Success = false, Stdout = "Success" }), "ADB must confirm APK installation");
            string sharedUidErr = DiagPortProbe.FormatInstallFailure(new ActionResult
            {
                Success = false,
                Error = "Failure [INSTALL_PARSE_FAILED_BAD_SHARED_USER_ID: Non-preload app joining shared uid: android.uid.system]",
                Stderr = "Failure [INSTALL_PARSE_FAILED_BAD_SHARED_USER_ID: Non-preload app joining shared uid: android.uid.system]"
            });
            Assert(sharedUidErr.Contains("android.uid.system") && sharedUidErr.IndexOf("Non-preload app", StringComparison.Ordinal) == sharedUidErr.LastIndexOf("Non-preload app", StringComparison.Ordinal),
                "FormatInstallFailure deduplicates error output and explains shared system UID rejection");
            var cancelService = new DeviceService();
            cancelService.CancelCurrentOperation();
            bool cancelSet = cancelService.IsCancelled;
            cancelService.BeginOperation();
            Assert(cancelSet && !cancelService.IsCancelled, "Operation cancellation state resets for next action");

            var sunstone = DeviceDatabase.FilterModels("Xiaomi", "sunstone");
            Assert(sunstone.Count == 1 && sunstone[0].ModelCode == "22111317G", "Redmi Note 12 5G sunstone is in the device catalog");

            var sideloadList = OutputParsers.ParseAdbDevices("A51FB9C9\tsideload product:sunstone model:22111317G device:sunstone\n");
            Assert(sideloadList.Count == 1 && sideloadList[0].DisplayLabel == "22111317G[sunstone]:A51FB9C9 (sideload)", "DisplayLabel shows sideload state when not device");

            var fbVars = OutputParsers.ParseFastbootGetvarAll("A51FB9C9", "(bootloader) product: sunstone\n(bootloader) unlocked: no\nall:\nFinished. Total time: 0.012s\n");
            Assert(fbVars.Product == "sunstone" && fbVars.BootloaderUnlocked == "no" && !fbVars.RawVars.ContainsKey("all") && !fbVars.RawVars.ContainsKey("Finished. Total time"),
                "ParseFastbootGetvarAll filters fastboot summary lines");
            var partitionVars = OutputParsers.ParseFastbootGetvarAll("TEST", "(bootloader) partition-size:boot_a: 0x1000\n(bootloader) partition-type:system_a: ext4\n(bootloader) has-slot:boot: yes\n(bootloader) slot-successful:a: yes\nFAILED (remote: 'unknown command')\nerror: device disconnected\nFinished. Total time: 0.1s\n");
            Assert(partitionVars.RawVars.Count == 4 && partitionVars.RawVars["partition-size:boot_a"] == "0x1000" && partitionVars.RawVars["partition-type:system_a"] == "ext4" && partitionVars.RawVars["has-slot:boot"] == "yes" && partitionVars.RawVars["slot-successful:a"] == "yes", "Fastboot variables retain compound keys and reject errors");
            Assert(OutputParsers.ParseFastbootGetvarAll("TEST", "FAILED (remote: 'unknown command')\nerror: device disconnected\n").RawVars.Count == 0, "Fastboot errors are not variables");
            partitionVars.RawVars["partition-type:boot_a"] = "raw";
            partitionVars.RawVars["is-logical:system_a"] = "yes";
            partitionVars.RawVars["slot-retry-count:a"] = "3";
            var partitions = OutputParsers.FastbootRows(partitionVars, false);
            var health = OutputParsers.FastbootRows(partitionVars, true);
            Assert(partitions.Count == 2 && partitions[0][0] == "boot_a" && partitions[0][1] == 4096.ToString("N0") &&
                partitions[0][2] == "raw" && partitions[1][3] == "yes", "Merge Fastboot partition values and convert hexadecimal size");
            Assert(health.Count == 1 && string.Join(" ", health[0]) == "a yes - 3", "Only reported Fastboot slot fields are shown");

            Assert(DeviceService.PackageListContains("package:com.android.updater\r\n", "com.android.updater") &&
                   !DeviceService.PackageListContains("package:com.android.updater.evil\r\n", "com.android.updater") &&
                   !DeviceService.PackageListContains("Error: unavailable", "com.android.updater"),
                   "Updater state check matches the exact package name");

            TestUpdaterControl();
            TestBootReports();
            TestRootObservations();
            TestDriverService();
            var lake = DeviceDatabase.MediaTekModels(true, "14c");
            Assert(lake.Exists(m => m.Codename == "lake") &&
                DeviceDatabase.MediaTekModels(true, "POCO C75").Exists(m => m.Codename == "lake") &&
                DeviceDatabase.MediaTekModels(true, "LAKE").Exists(m => m.Codename == "lake"),
                "MediaTek model search matches aliases and codenames");
            Assert(!DeviceDatabase.MediaTekModels(true, "").Exists(m => m.Brand != "Xiaomi" || m.ModelCode == "AUTO") &&
                DeviceDatabase.MediaTekModels(false, "").Exists(m => m.Brand == "Samsung") &&
                DeviceDatabase.MediaTekModels(false, "no_match_999").Count == 0,
                "MediaTek search scopes brands and excludes duplicate Auto");
            QcnFileTests.Run(Assert);
            ReferenceQcnTests.Run(Assert);
            TwrpEfsTests.Run(Assert);
            DiagProbeTests.Run(Assert);
            TestDiagRepair();
            Console.WriteLine(string.Format("\nToplam: {0} geçti, {1} başarısız.", _passed, _failed));
            Environment.Exit(_failed == 0 ? 0 : 1);
        }

        private static void TestRootObservations()
        {
            string id = Guid.NewGuid().ToString();
            Func<string, ActionResult> mock = command =>
            {
                if (command == "getprop ro.product.device") return new ActionResult { Success = true, Stdout = "example" };
                if (command == "cat /proc/sys/kernel/random/boot_id") return new ActionResult { Success = true, Stdout = id };
                if (command == "su -c 'id -u'") return new ActionResult { Success = true, Stdout = "0\n" };
                throw new Exception("Unexpected command in root check");
            };
            var baseline = DeviceService.ObserveRoot("TEST-A", mock);
            Assert(baseline.Access == "Granted" && baseline.CanCompare, "Root status and boot ID captured separately");
            bool blocked = false;
            try { DeviceService.ObserveRoot("TEST-A", mock).Compare(baseline); }
            catch (InvalidOperationException) { blocked = true; }
            Assert(blocked, "Two checks on the same boot do not prove persistence");
            id = Guid.NewGuid().ToString();
            var next = DeviceService.ObserveRoot("TEST-A", mock);
            Assert(next.Compare(baseline).Contains("both boot sessions"), "Same device with different boot ID can be compared");
            next.Access = "Denied";
            Assert(next.Compare(baseline).Contains("Current boot: Denied"), "Denied access on second boot remains visible");
            blocked = false;
            try { DeviceService.ObserveRoot("TEST-B", mock).Compare(baseline); }
            catch (InvalidOperationException) { blocked = true; }
            Assert(blocked, "Another phone cannot reuse a root baseline");
            Assert(!DeviceService.ObserveRoot("192.0.2.1:5555", mock).CanCompare, "A network address is not a stable phone identity");
            id = "Permission denied";
            Assert(!DeviceService.ObserveRoot("TEST-A", mock).CanCompare, "Inaccessible boot ID prevents reboot comparison");
            blocked = false;
            try
            {
                DeviceService.ObserveRoot("TEST-A", command =>
                {
                    if (command.EndsWith("boot_id")) id = Guid.NewGuid().ToString();
                    return mock(command);
                });
            }
            catch (IOException) { blocked = true; }
            Assert(blocked, "Reboot during status check invalidates observation");
            Assert(DeviceService.RootAccessStatus(new ActionResult { ExitCode = -1, Error = "timeout" }) == "Unknown" &&
                DeviceService.RootAccessStatus(new ActionResult { ExitCode = 1, Stderr = "Permission denied" }) == "Denied" &&
                DeviceService.RootAccessStatus(new ActionResult { ExitCode = 127, Stderr = "su: not found" }) == "su unavailable",
                "Timeout, permission refusal and missing su are distinct results");
            Func<string, string> blockReason = text => DeviceService.TempBootBlockReason(OutputParsers.ParseFastbootGetvarAll("TEST-A", text));
            Assert(blockReason("unlocked: no\nunlocked: yes") != null && blockReason("unlocked: yes\nunlocked: no") != null,
                "Conflicting lock reports block temporary boot regardless of order");
            Assert(blockReason("secure: no") != null && blockReason("unlocked: no") != null,
                "Missing and locked bootloader state block temporary boot");
            Assert(blockReason("unlocked: yes\nis-userspace: yes") != null, "Fastbootd is not bootloader Fastboot");
            Assert(blockReason("unlocked: yes\nserialno: TEST-B") != null, "Reported serial must match target");
            Assert(blockReason("unlocked: yes\nis-userspace: no\nserialno: TEST-A") == null, "Consistent unlocked bootloader passes status check");
            Assert(!DeviceService.RootAccessGranted(new ActionResult { Success = true, Stdout = "0", Stderr = "Permission denied" }),
                "Contradictory root probe cannot report granted access");
            Assert(DeviceService.TempBootAccepted(new ActionResult { Success = true, Stderr = "Sending 'boot.img' OKAY\nBooting    OKAY [  0.5s]\nFinished." }) &&
                   DeviceService.TempBootAccepted(new ActionResult { Success = true, Stdout = "booting...\r\nOKAY [ 1.0s]" }),
                "Temporary boot requires a confirmed boot stage, including split-line output");
            Assert(!DeviceService.TempBootAccepted(new ActionResult { Success = true, Stderr = "Sending 'boot.img' OKAY\nBooting FAILED (remote: rejected)" }) &&
                   !DeviceService.TempBootAccepted(new ActionResult { Success = true, Stderr = "Sending 'boot.img' OKAY\nFinished." }) &&
                   !DeviceService.TempBootAccepted(new ActionResult { Success = true, Stdout = "Booting OKAY\nfastboot: error: lost device" }),
                "Transfer only, errors and remote refusal are not temporary boot confirmation");
        }

        private static void TestBootReports()
        {
            var conflicts = OutputParsers.ParseGetprop("[ro.boot.flash.locked]: [1]\n[ro.boot.flash.locked]: [0]\n" +
                "[ro.boot.vbmeta.device_state]: [unlocked]\n[ro.boot.flash.locked]: [0]\n" +
                "[ro.boot.slot_suffix]: [_a]\n[ro.boot.slot]: [b]\n[ro.oem_unlock_supported]: [0]\n[ro.oem_unlock_supported]: [1]");
            Assert(DeviceService.BootLockState(conflicts).StartsWith("Unknown") &&
                DeviceService.BootStatusReport(conflicts).Contains("Blocked (lock state unconfirmed)"),
                "Conflicting duplicate lock values cannot become an unlocked report");
            Assert(DeviceService.ActiveBootSlot(conflicts) == "Unknown", "Inconsistent slot and suffix cannot select a slot");
            Assert(DeviceService.BootStatusReport(conflicts).Contains("OEM unlock support: Unknown"),
                "Ambiguous OEM support is not authorization");
            var duplicates = OutputParsers.ParseGetprop("[ro.boot.flash.locked]: [1]\n[ro.boot.flash.locked]: [1]\n" +
                "[ro.boot.slot_suffix]: [_a]\n[ro.boot.slot]: [a]\n[ro.oem_unlock_supported]: [1]");
            Assert(DeviceService.ActiveBootSlot(duplicates) == "a" &&
                DeviceService.BootStatusReport(duplicates).Contains("Blocked (locked bootloader)"),
                "A locked phone with OEM support remains blocked for temporary boot");
            Func<string,string> status = text => DeviceService.TempBootStatus(OutputParsers.ParseFastbootGetvarAll("demo",text));
            Assert(status("unlocked: yes\nis-userspace: yes").StartsWith("Blocked") &&
                status("unlocked: no").StartsWith("Blocked") && status("secure: yes").StartsWith("Blocked"),
                "Read-only Fastboot checks explain blocked outcomes");
            Assert(status("unlocked: yes").Contains("mode and image support unverified") &&
                status("unlocked: yes\nis-userspace: no").Contains("compatibility unverified"),
                "An unlocked report alone never confirms boot image support");
            var props = OutputParsers.ParseGetprop("[ro.product.manufacturer]: [Xiaomi]\n[ro.boot.flash.locked]: [1]\n" +
                "[ro.oem_unlock_supported]: [1]\n[ro.boot.slot_suffix]: [_b]\n[ro.board.platform]: [test_soc]");
            string report = DeviceService.BootStatusReport(props);
            Assert(report.Contains("Bootloader: locked") && report.Contains("Mi Unlock status") &&
                report.Contains("OEM unlock support: Reported by firmware") && report.Contains("Platform: test_soc"),
                "Xiaomi OEM support does not imply an unlocked device");
            Assert(DeviceService.ActiveBootSlot(props) == "b", "Slot suffix normalized");
            props["ro.boot.vbmeta.device_state"] = "unlocked";
            Assert(DeviceService.BootLockState(props).StartsWith("Unknown"), "Conflicting boot properties remain unknown");
            props.Clear();
            props["ro.product.manufacturer"] = "Other";
            props["ro.boot.slot"] = "a";
            props["ro.oem_unlock_supported"] = "0";
            report = DeviceService.BootStatusReport(props);
            Assert(report.Contains("Not supported by firmware") && !report.Contains("Mi Unlock") &&
                report.Contains("Bootloader: Unknown") && report.Contains("Active slot: a"), "Non-Xiaomi support and slot are device specific");
            props.Clear();
            props["ro.build.version.sdk"] = "35";
            report = DeviceService.BootStatusReport(props);
            Assert(report.Contains("Active slot: Unknown") && report.Contains("OEM unlock support: Unknown"),
                "Current Android version cannot establish boot features");
            var listing = new ActionResult { Success = true, Stdout = "boot_a\nboot_b\ninit_boot_b\ninit_boot_backup\nvendor_boot_a\n" };
            Assert(DeviceService.VisibleBootImages(listing, "a") == "boot_a" &&
                DeviceService.VisibleBootImages(listing, "b") == "boot_b, init_boot_b", "Only exact boot names from the current slot are shown");
            listing.Success = false;
            Assert(DeviceService.VisibleBootImages(listing, "a") == "Unknown", "A failed partition query must not imply a boot target");
            Assert(DeviceService.VisibleBootImages(new ActionResult { Success = true, Stdout = "Permission denied" }, "Unknown") == "Unknown",
                "Inaccessible boot layout stays unknown");
        }

        private static void TestDriverCache(string dir)
        {
            string folder = Path.Combine(dir, "Drivers");
            string target = Path.Combine(folder, GoogleUsbDriver.FileName);
            const string hash = "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD";
            Func<string, Stream> sample = s => new MemoryStream(System.Text.Encoding.ASCII.GetBytes(s));
            using (var input = sample("abc"))
                GoogleUsbDriver.SaveVerified(input, target, 3, hash, () => false);
            Assert(File.ReadAllText(target) == "abc", "Driver cache publishes verified bytes");
            foreach (string content in new[] { "ab", "abd", "abcd" })
            {
                bool rejected = false;
                try
                {
                    using (var input = sample(content))
                        GoogleUsbDriver.SaveVerified(input, target, 3, hash, () => false);
                }
                catch (InvalidDataException) { rejected = true; }
                Assert(rejected && File.ReadAllText(target) == "abc" && Directory.GetFiles(folder, "*.part").Length == 0,
                    "Driver cache preserves previous file after invalid input of length " + content.Length);
            }
            bool stopped = false;
            try
            {
                using (var input = sample("abc"))
                    GoogleUsbDriver.SaveVerified(input, target, 3, hash, () => true);
            }
            catch (OperationCanceledException) { stopped = true; }
            Assert(stopped && Directory.GetFiles(folder, "*.part").Length == 0, "Cancelled driver cache write removes temporary data");
            File.WriteAllText(Path.Combine(dir, "1-4 " + GoogleUsbDriver.FileName), "invalid");
            Assert(GoogleUsbDriver.ImportLocal(dir, folder, () => false) == null, "Reject unverified cached and prefixed driver ZIPs");
            File.WriteAllText(target, "old");
            using (var input = sample("abc"))
                GoogleUsbDriver.SaveVerified(input, target, 3, hash, () => false);
            Assert(File.ReadAllText(target) == "abc", "Verified download replaces stale cache");

            string localPackage = Environment.GetEnvironmentVariable("OPENDFT_TEST_DRIVER_DIR");
            if (string.IsNullOrWhiteSpace(localPackage)) return;
            string imported = GoogleUsbDriver.ImportLocal(localPackage, folder, () => false);
            Assert(imported == target && GoogleUsbDriver.ImportLocal(dir, folder, () => false) == target,
                "Google USB r13 imports and reopens from cache offline");
            using (var locked = File.OpenRead(target))
            {
                GoogleUsbDriver.Verify(locked);
                var infs = DriverService.ExtractDriverZipSafely(target, Path.Combine(dir, "google"));
                var metadata = DriverService.ParseInfMetadata(infs[0]);
                Assert(infs.Count == 1 && metadata.HardwareVids == "VID_18D1" && metadata.HasCatalog,
                    "Google USB r13 verifies and extracts a Google INF with catalog");
            }
        }

        private static void TestDriverService()
        {
            string dir = Path.Combine(Path.GetTempPath(), "opendft-drv-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                TestDriverCache(dir);
                string srcDir = Path.Combine(dir, "src");
                Directory.CreateDirectory(srcDir);
                string table0 = Path.Combine(dir, "rawprogram0.xml");
                string table1 = Path.Combine(dir, "rawprogram1.xml");
                File.WriteAllText(table0, "<data><program label='system' physical_partition_number='0'/></data>");
                File.WriteAllText(table1, "<data><program label='boot' physical_partition_number='1'/></data>");
                var tables = OutputParsers.LoadPartitionTables(new[] { table0, table1 }, false);
                Assert(tables.Count == 2 && tables[0].Lun == "0" && tables[1].Lun == "1" && tables[1].Source == "rawprogram1.xml", "EDL combines partition files and preserves LUN and source");
                File.WriteAllText(table1, "<data/>");
                bool invalid = false;
                try { OutputParsers.LoadPartitionTables(new[] { table0, table1 }, false); }
                catch (InvalidDataException) { invalid = true; }
                Assert(invalid, "Empty XML aborts entire selection");
                invalid = false;
                try { OutputParsers.ParseQualcommRawprogramXml("<!DOCTYPE data [<!ENTITY e 'demo'>]><data/>"); }
                catch (System.Xml.XmlException) { invalid = true; }
                Assert(invalid, "Reject rawprogram DTD");
                string ota = Path.Combine(dir, "test-ota.zip");
                var otaAction = new SafeActionRequest { Mode = ActionTargetMode.Adb, Serial = "TEST",
                    ActionId = "adb_sideload_zip", LocalFilePath = ota };
                byte[] samplePayload = {
                    67, 114, 65, 85, 0, 0, 0, 0, 0, 0, 0, 2,
                    0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0x18, 0x80, 0x20
                };
                foreach (var broken in new[] { "truncated", "bad magic", "unsupported version", "missing manifest", "oversize manifest", "oversize signature" })
                {
                    var bytes = (byte[])samplePayload.Clone();
                    switch (broken)
                    {
                        case "truncated": Array.Resize(ref bytes, 5); break;
                        case "bad magic": bytes[0] = 0; break;
                        case "unsupported version": bytes[11] = 42; break;
                        case "missing manifest": bytes[19] = 0; break;
                        case "oversize manifest": bytes[12] = 0xff; break;
                        case "oversize signature": bytes[20] = 0xff; break;
                    }
                    using (var zip = ZipFile.Open(ota, ZipArchiveMode.Create))
                    using (var payload = new BinaryWriter(zip.CreateEntry("payload.bin").Open()))
                        payload.Write(bytes);
                    Assert(SafetyGuard.EvaluateActionSafety(otaAction).Blocked, "OTA guard rejects " + broken);
                    File.Delete(ota);
                }
                using (var zip = ZipFile.Open(ota, ZipArchiveMode.Create))
                {
                    using (var payload = new BinaryWriter(zip.CreateEntry("payload.bin").Open()))
                        payload.Write(samplePayload);
                    using (var metadata = new StreamWriter(zip.CreateEntry("META-INF/com/android/metadata").Open()))
                        metadata.Write("pre-device=test\npost-build-incremental=123\npost-security-patch-level=2026-01-01\nother=hidden");
                }
                var fields = OutputParsers.InspectOta(ota);
                Assert(!SafetyGuard.EvaluateActionSafety(otaAction).Blocked, "Bounded OTA v2 payload can proceed to confirmation");
                Assert(fields.Count == 4 && fields[1].Value == "test" && fields[2].Value == "123", "OTA metadata fields");
                using (var zip = ZipFile.Open(ota, ZipArchiveMode.Update)) zip.GetEntry("payload.bin").Delete();
                invalid = false;
                try { OutputParsers.InspectOta(ota); }
                catch (InvalidDataException) { invalid = true; }
                Assert(invalid, "Metadata alone is not an OTA package");
                string testApk = Path.Combine(dir, "sample split.apk");
                var installReq = new SafeActionRequest { Mode = ActionTargetMode.Adb, Serial = "TEST",
                    ActionId = "adb_install_apk", LocalFilePath = testApk };
                File.WriteAllText(testApk, "incomplete");
                Assert(SafetyGuard.EvaluateActionSafety(installReq).Blocked, "Install APK rejects a renamed text file");
                Assert(!DeviceService.HasApkManifest(testApk), "APK backup rejects broken archive");
                File.Delete(testApk);
                using (var archive = ZipFile.Open(testApk, ZipArchiveMode.Create))
                    archive.CreateEntry("classes.dex");
                Assert(!DeviceService.HasApkManifest(testApk), "APK backup rejects missing manifest");
                using (var archive = ZipFile.Open(testApk, ZipArchiveMode.Update))
                using (var manifest = archive.CreateEntry("AndroidManifest.xml").Open())
                    manifest.WriteByte(1);
                Assert(DeviceService.HasApkManifest(testApk), "APK backup checks for nonempty manifest");
                var install = SafetyGuard.EvaluateActionSafety(installReq);
                Assert(!install.Blocked && install.DisplayCommand.EndsWith("\"" + testApk + "\""), "Install APK shows the quoted file path");
                TestApkSet(dir, testApk);
                using (var archive = ZipFile.Open(testApk, ZipArchiveMode.Update)) archive.CreateEntry("AndroidManifest.xml");
                Assert(SafetyGuard.EvaluateActionSafety(installReq).Blocked, "Install APK rejects duplicate manifests");
                string infPath = Path.Combine(srcDir, "android_winusb.inf");
                File.WriteAllText(infPath,
                    "[Version]\r\nClass=AndroidUsbDeviceClass\r\nProvider=%ProviderName%\r\nDriverVer=08/28/2014,11.0.0000.0000\r\n" +
                    "[Google.NTamd64]\r\n%SingleAdbInterface%=USB_Install, USB\\VID_18D1&PID_4EE7\r\n" +
                    "[Strings]\r\nProviderName=\"Google, Inc.\"\r\n");
                File.WriteAllText(Path.Combine(srcDir, "androidwinusba64.cat"), "dummy");

                var meta = DriverService.ParseInfMetadata(infPath);
                Assert(meta.Provider == "Google, Inc." && meta.ClassName == "AndroidUsbDeviceClass" &&
                       meta.HardwareVids == "VID_18D1" && meta.HasCatalog,
                       "ParseInfMetadata resolves strings, VIDs and catalog presence");

                string goodZip = Path.Combine(dir, "drv.zip");
                using (var archive = ZipFile.Open(goodZip, ZipArchiveMode.Create))
                {
                    archive.CreateEntryFromFile(infPath, "usb_driver/android_winusb.inf");
                }
                string extractDir = Path.Combine(dir, "out");
                var infs = DriverService.ExtractDriverZipSafely(goodZip, extractDir);
                Assert(infs.Count == 1 && infs[0].EndsWith("android_winusb.inf", StringComparison.OrdinalIgnoreCase),
                    "ExtractDriverZipSafely extracts INF files from driver zip");
                bool refusedExisting = false;
                File.WriteAllText(infs[0], "keep");
                try { DriverService.ExtractDriverZipSafely(goodZip, extractDir); }
                catch (IOException) { refusedExisting = true; }
                Assert(refusedExisting && File.ReadAllText(infs[0]) == "keep", "Driver ZIP never replaces an existing folder");
                bool cancelledZip = false;
                int checks = 0;
                try { DriverService.ExtractDriverZipSafely(goodZip, Path.Combine(dir, "cancel"), () => ++checks == 2); }
                catch (OperationCanceledException) { cancelledZip = true; }
                Assert(cancelledZip, "Driver extraction can stop during a file");
                string duplicates = Path.Combine(dir, "duplicate.zip");
                using (var archive = ZipFile.Open(duplicates, ZipArchiveMode.Create))
                {
                    archive.CreateEntryFromFile(infPath, "same.inf");
                    archive.CreateEntryFromFile(infPath, "same.inf");
                }
                bool refusedDuplicate = false;
                try { DriverService.ExtractDriverZipSafely(duplicates, Path.Combine(dir, "duplicate")); }
                catch (IOException) { refusedDuplicate = true; }
                Assert(refusedDuplicate, "Duplicate driver entries cannot overwrite extracted files");
                Assert(DriverService.InstallSucceeded(0) && DriverService.InstallSucceeded(3010) &&
                    DriverService.InstallSucceeded(1641) && !DriverService.InstallSucceeded(259) &&
                    !DriverService.InstallSucceeded(1223) && !DriverService.InstallSucceeded(1),
                    "PnPUtil cancellation, no match and errors are not successful installations");

                string badZip = Path.Combine(dir, "evil.zip");
                using (var archive = ZipFile.Open(badZip, ZipArchiveMode.Create))
                {
                    var e = archive.CreateEntry("../../escape.inf");
                    using (var w = new StreamWriter(e.Open())) w.Write("bad");
                }
                bool blockedTraversal = false;
                try { DriverService.ExtractDriverZipSafely(badZip, Path.Combine(dir, "out2")); }
                catch (InvalidDataException) { blockedTraversal = true; }
                Assert(blockedTraversal, "ExtractDriverZipSafely blocks zip-slip path traversal");
            }
            finally { Directory.Delete(dir, true); }
        }

        private static void TestUpdaterControl()
        {
            bool disabledState = false;
            bool uninstalledState = false;
            bool blockDisableUser = true;
            Func<string[], ActionResult> fakeAdb = args =>
            {
                string cmd = string.Join(" ", args);
                if (cmd == "shell pm list packages --user 0")
                    return new ActionResult { Success = true, Stdout = uninstalledState ? "package:com.android.settings\n" : "package:com.android.updater\n" };
                if (cmd == "shell pm list packages -d --user 0")
                    return new ActionResult { Success = true, Stdout = disabledState ? "package:com.android.updater\n" : "" };
                if (cmd == "shell pm list packages -u --user 0")
                    return new ActionResult { Success = true, Stdout = "package:com.android.updater\n" };
                if (cmd == "shell pm disable-user --user 0 com.android.updater")
                {
                    if (blockDisableUser) return new ActionResult { Success = false, Stderr = "SecurityException: protected package" };
                    disabledState = true;
                    return new ActionResult { Success = true, Stdout = "Package com.android.updater new state: disabled-user" };
                }
                if (cmd == "shell pm uninstall -k --user 0 com.android.updater")
                {
                    uninstalledState = true;
                    return new ActionResult { Success = true, Stdout = "Success" };
                }
                if (cmd == "shell cmd package install-existing --user 0 com.android.updater")
                {
                    uninstalledState = false;
                    return new ActionResult { Success = true, Stdout = "Package com.android.updater installed for user: 0" };
                }
                if (cmd == "shell pm enable --user 0 com.android.updater")
                {
                    disabledState = false;
                    return new ActionResult { Success = true, Stdout = "Package com.android.updater new state: enabled" };
                }
                return new ActionResult { Success = false, Error = "Unexpected command: " + cmd };
            };

            var resFallback = DeviceService.DisableUpdatePackagesWithRunner(fakeAdb);
            Assert(uninstalledState && resFallback[0].Contains("uninstalled for user 0"), "DisableUpdatePackages falls back to uninstall for user 0 when disable-user is blocked");

            var resRestore = DeviceService.RestoreUpdatePackagesWithRunner(fakeAdb);
            Assert(!uninstalledState && !disabledState && resRestore[0].Contains("enabled for user 0"), "RestoreUpdatePackages reinstalls and enables user-0 uninstalled updater");

            blockDisableUser = false;
            var resDirect = DeviceService.DisableUpdatePackagesWithRunner(fakeAdb);
            Assert(disabledState && !uninstalledState && resDirect[0].Contains("disabled for user 0"), "DisableUpdatePackages disables updater directly when allowed");
            disabledState = false;
            bool rejected = false;
            try
            {
                DeviceService.DisableUpdatePackagesWithRunner(args => disabledState && Array.IndexOf(args, "-d") >= 0
                    ? new ActionResult { Success = false } : fakeAdb(args));
            }
            catch (IOException) { rejected = true; }
            Assert(rejected && disabledState && !uninstalledState, "Updater verification failure never triggers uninstall");
            disabledState = false;
            rejected = false;
            try
            {
                DeviceService.DisableUpdatePackagesWithRunner(args => Array.IndexOf(args, "disable-user") >= 0
                    ? new ActionResult { Success = false, Error = "timeout" } : fakeAdb(args));
            }
            catch (IOException) { rejected = true; }
            Assert(rejected && !uninstalledState, "Updater timeout never triggers uninstall");
            rejected = false;
            try
            {
                DeviceService.RestoreUpdatePackagesWithRunner(args => Array.IndexOf(args, "-d") >= 0
                    ? new ActionResult { Success = true, Stdout = "Error: android service unavailable" } : fakeAdb(args));
            }
            catch (IOException) { rejected = true; }
            Assert(rejected, "Updater does not confuse a service error with an empty disabled list");
            rejected = false;
            try
            {
                DeviceService.RestoreUpdatePackagesWithRunner(args => Array.IndexOf(args, "enable") >= 0
                    ? new ActionResult { Success = true, Stderr = "Error: package service unavailable" } : fakeAdb(args));
            }
            catch (IOException) { rejected = true; }
            Assert(rejected, "An already enabled updater cannot hide a failed enable command");
            TestPackageChanges();
        }

        private static void TestApkSet(string dir, string apk)
        {
            const string paths = "package:/data/app/base.apk\npackage:/data/app/split.apk";
            const string package = "org.fixture";
            string folder = Directory.CreateDirectory(Path.Combine(dir, "APK Test")).FullName;
            string target = Path.Combine(folder, package);
            int calls = 0;
            Func<string, string, ActionResult> copy = (source, dest) =>
            {
                calls++;
                File.Copy(apk, dest);
                return new ActionResult { Success = true };
            };
            var bad = DeviceService.SaveApkSet(package, paths + "\nError: interrupted", folder, copy, () => false);
            Assert(!bad.Success && calls == 0, "APK backup rejects incomplete package output before copying");
            var partial = DeviceService.SaveApkSet(package, paths, folder, (source, dest) =>
            {
                if (source.EndsWith("base.apk")) return copy(source, dest);
                File.WriteAllText(dest, "incomplete split");
                return new ActionResult { Success = true };
            }, () => false);
            Assert(!partial.Success && Directory.GetFileSystemEntries(folder).Length == 0,
                "Invalid second APK split leaves no partial backup");
            calls = 0;
            bool stopped = false;
            try { DeviceService.SaveApkSet(package, paths, folder, copy, () => calls == 2); }
            catch (OperationCanceledException) { stopped = true; }
            Assert(stopped && Directory.GetFileSystemEntries(folder).Length == 0, "STOP before APK publication cleans all splits");
            var complete = DeviceService.SaveApkSet(package, paths, folder, copy, () => false);
            Assert(complete.Success && Directory.GetFiles(target).Length == 2, "APK publishes both splits together");
            calls = 0;
            Assert(!DeviceService.SaveApkSet(package, paths, folder, copy, () => false).Success &&
                calls == 0 && Directory.GetFiles(target).Length == 2, "APK backup never replaces an existing backup");
        }

        private static void TestPackageChanges()
        {
            const string pkg = "org.example.app";
            const string uninstall = "adb_uninstall_user0";
            var command = new ActionResult { Success = true, Stdout = "Success" };
            var installed = new ActionResult { Success = true, Stdout = "package:android\npackage:" + pkg };
            var others = new ActionResult { Success = true, Stdout = "package:android\npackage:" + pkg + ".extra" };
            foreach (var action in new[] { "adb_enable_package", "adb_disable_package", uninstall })
            {
                var preview = SafetyGuard.EvaluateActionSafety(new SafeActionRequest {
                    ActionId = action, Serial = "TEST", Mode = ActionTargetMode.Adb, PackageName = pkg });
                Assert(!preview.Blocked && string.Join(" ", preview.Args).EndsWith("--user 0 " + pkg), action + " targets user 0");
                string filter = action == uninstall ? "" : action == "adb_enable_package" ? "-e " : "-d ";
                var verified = DeviceService.VerifyPackageChange(action, pkg, command, args =>
                {
                    if (string.Join(" ", args) != "shell pm list packages " + filter + "--user 0") throw new Exception("Wrong package query");
                    return action == uninstall ? others : installed;
                });
                Assert(verified.Success && verified.Stdout.Contains("verified"), action + " confirms the exact package state");
                Assert(!DeviceService.VerifyPackageChange(action, pkg, command, args => action == uninstall ? installed : others).Success,
                    action + " rejects unchanged state after command success");
                var failure = new ActionResult { Success = true, Stdout = "Failure [not permitted]" };
                Assert(!DeviceService.VerifyPackageChange(action, pkg, failure, args => { throw new Exception("Unexpected query"); }).Success,
                    action + " rejects Android failure with zero exit code");
            }
            foreach (string content in new[] { "", "package:android\nError: query interrupted", "package:" })
                Assert(!DeviceService.VerifyPackageChange(uninstall, pkg, command,
                    args => new ActionResult { Success = true, Stdout = content }).Success, "Uninstall rejects incomplete package list");
            Assert(!DeviceService.VerifyPackageChange(uninstall, pkg, command,
                args => new ActionResult { Success = true, Stdout = "package:android", Stderr = "Permission denied" }).Success,
                "Uninstall rejects failed read-back on stderr");
        }

        private static void TestDiagRepair()
        {
            string originalImei = "490154203237518";
            byte[] encodedBytes = DiagImeiRepair.EncodeImei(originalImei);
            Assert(BitConverter.ToString(encodedBytes) == "08-4A-09-51-24-30-32-57-81", "IMEI encoded to expected Qualcomm BCD bytes");
            Assert(DiagImeiRepair.DecodeImei(encodedBytes) == originalImei, "DecodeImei round-trips Qualcomm BCD bytes");
            var identityInfo = new DiagDeviceInfo();
            var legacyOnly = new byte[128];
            encodedBytes.CopyTo(legacyOnly, 0);
            DiagPortProbe.ReadIdentityArrays(identityInfo, sub => sub == -1 ? legacyOnly : sub == 0 ? null : new byte[128]);
            Assert(identityInfo.LegacyImei == originalImei &&
                identityInfo.Imei1 == "Unavailable" && identityInfo.Imei2 == "Empty" && identityInfo.UnavailableFields == 1,
                "DIAG shows the full default value and distinguishes unavailable and empty records");
            DiagPortProbe.ReadIdentityArrays(identityInfo, sub => sub == 1 ? legacyOnly : new byte[] { 0 });
            Assert(identityInfo.LegacyImei == "Unavailable" && identityInfo.Imei1 == "Unavailable" &&
                identityInfo.Imei2 == originalImei, "Only the responding array can report its full identity");
            DiagPortProbe.ReadIdentityArrays(identityInfo, sub => sub == 0 ? legacyOnly : null);
            Assert(identityInfo.Imei1 == originalImei && identityInfo.Imei2 == "Unavailable", "Full first identity never substitutes for an unavailable second one");
            bool invalidChecksum = false;
            try { DiagImeiRepair.EncodeImei("490154203237519"); } catch (ArgumentException) { invalidChecksum = true; }
            Assert(invalidChecksum, "Rejects wrong IMEI checksum before transport");
            bool shortRejected = false;
            try { DiagImeiRepair.EncodeImei("12345"); } catch (ArgumentException) { shortRejected = true; }
            Assert(shortRejected, "Rejects non-15-digit IMEI before transport");

            var verPacket = new byte[55];
            System.Text.Encoding.ASCII.GetBytes("Apr 20 2021").CopyTo(verPacket, 1);
            System.Text.Encoding.ASCII.GetBytes("23:36:31").CopyTo(verPacket, 12);
            System.Text.Encoding.ASCII.GetBytes("sm7150.g").CopyTo(verPacket, 39);
            verPacket[49] = 255;
            verPacket[53] = 17;
            var diagVer = DiagPortProbe.ParseVersionResponse("COM4", verPacket);
            Assert(diagVer != null && diagVer.CompileDate == "Apr 20 2021" && diagVer.CompileTime == "23:36:31" &&
                   diagVer.ModemModel == "sm7150.g" && diagVer.MsmVersion == "17" && diagVer.MobileModel == "255",
                   "ParseVersionResponse distinguishes modem model, MSM version and mobile model");
            Assert(DiagPortProbe.FormatMac(new byte[] { 0x4C, 0xF2, 0x02, 0x83, 0x27, 0x6C }, false) == "4CF20283276C" &&
                   DiagPortProbe.FormatMac(new byte[] { 0x14, 0x89, 0x83, 0x02, 0xF2, 0x4C }, true) == "4CF202838914",
                   "FormatMac handles normal and reversed BD_ADDR order");
            bool rejected = false;
            try { DiagImeiRepair.EncodeImei("000000000000000"); } catch (ArgumentException) { rejected = true; }
            Assert(rejected, "Rejects zero IMEI before transport");
            var record = new byte[128]; record[100] = 0x91;
            int writes = 0, reads = 0;
            bool backedUp = false;
            Func<byte[], byte[]> modem = request =>
            {
                if (request[0] == 0x27)
                {
                    if (!backedUp) throw new Exception("Write before backup");
                    writes++;
                    Array.Copy(request, 3, record, 0, 128);
                }
                else reads++;
                var response = new byte[133];
                response[0] = request[0]; response[1] = 0x26; response[2] = 2;
                Array.Copy(record, 0, response, 3, 128);
                return response;
            };
            DiagImeiRepair.Repair(modem, originalImei, data => { backedUp = data[100] == 0x91 && data[0] == 0; }, () => false);
            Assert(writes == 1 && reads == 3 && backedUp && record[100] == 0x91, "Repair backs up before one write and preserves unrelated NV bytes");
            writes = 0;
            rejected = false;
            try { DiagImeiRepair.Repair(modem, originalImei, data => { throw new IOException("disk full"); }, () => false); }
            catch (IOException) { rejected = true; }
            Assert(rejected && writes == 0, "Backup failure prevents writing");
            bool cancel = false;
            rejected = false;
            try { DiagImeiRepair.Repair(modem, originalImei, data => cancel = true, () => cancel); }
            catch (OperationCanceledException) { rejected = true; }
            Assert(rejected && writes == 0, "STOP before write prevents mutation");
            var bad = modem(DiagImeiRepair.Request(false, null));
            bad[131] = 7;
            rejected = false;
            try { DiagImeiRepair.ParseResponse(bad, false); } catch (IOException) { rejected = true; }
            Assert(rejected, "NV permission failure is not success");
            bad[131] = 0; bad[1] = 0;
            rejected = false;
            try { DiagImeiRepair.ParseResponse(bad, false); } catch (IOException) { rejected = true; }
            Assert(rejected, "Wrong NV item response is rejected");
            DiagImeiRepair.Repair(modem, originalImei, data => { }, () => false);
            Assert(writes == 0, "Matching factory record is not rewritten");
            record[2] ^= 1;
            rejected = false;
            try { DiagImeiRepair.Repair(modem, originalImei, data => { }, () => false); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected && writes == 0, "Existing different identity is protected");
            Array.Clear(record, 0, 9);
            reads = 0; writes = 0;
            rejected = false;
            try
            {
                DiagImeiRepair.Repair(request =>
                {
                    var result = modem(request);
                    if (request[0] == 0x26 && reads == 3) result[3] ^= 1;
                    return result;
                }, originalImei, data => { }, () => false);
            }
            catch (IOException ex) { rejected = ex.Message.Contains("state may have changed"); }
            Assert(rejected && writes == 1, "Read-back mismatch reports uncertain device state without retry");
            reads = 0; writes = 0;
            rejected = false;
            try
            {
                DiagImeiRepair.Repair(request =>
                {
                    var result = modem(request);
                    if (request[0] == 0x26 && reads == 2) result[4] ^= 1;
                    return result;
                }, originalImei, data => { }, () => false);
            }
            catch (IOException) { rejected = true; }
            Assert(rejected && writes == 0, "Concurrent NV change prevents writing");
        }
    }
}
