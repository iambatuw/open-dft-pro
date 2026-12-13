using System;
using System.IO;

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

        private static void Main()
        {
            // SafetyGuard tests
            Assert(SafetyGuard.SanitizeSerial("A51FB9C9") == "A51FB9C9", "SanitizeSerial valid");

            bool threwSerial = false;
            try { SafetyGuard.SanitizeSerial("1234 & calc"); } catch { threwSerial = true; }
            Assert(threwSerial, "SanitizeSerial rejects shell injection");

            Assert(SafetyGuard.ValidatePackageName("com.whatsapp") == "com.whatsapp", "ValidatePackageName valid");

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

            string tmpImg = Path.GetTempFileName() + ".img";
            string tmpZip = Path.GetTempFileName() + ".zip";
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

                var flashRecovery = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                {
                    ActionId = "fastboot_flash_partition",
                    Mode = ActionTargetMode.Fastboot,
                    Serial = "A51FB9C9",
                    Partition = "recovery",
                    LocalFilePath = tmpImg
                });
                Assert(!flashRecovery.Blocked, "Allows flash on recovery.img");

                var bootImg = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                {
                    ActionId = "fastboot_boot_image",
                    Mode = ActionTargetMode.Fastboot,
                    Serial = "A51FB9C9",
                    LocalFilePath = tmpImg
                });
                Assert(!bootImg.Blocked && bootImg.DisplayCommand.Contains(" boot "), "Allows temporary fastboot boot image");

                var sideload = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
                {
                    ActionId = "adb_sideload_zip",
                    Mode = ActionTargetMode.Adb,
                    Serial = "A51FB9C9",
                    LocalFilePath = tmpZip
                });
                Assert(!sideload.Blocked && sideload.DisplayCommand.Contains(" sideload "), "Allows adb sideload .zip");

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
                "A51FB9C9               device product:shennong model:23116PN5BC device:shennong transport_id:1\n");
            Assert(adbList.Count == 1 && adbList[0].Model == "23116PN5BC" && adbList[0].State == "device", "ParseAdbDevices parses model & state");

            var fbList = OutputParsers.ParseFastbootDevices("A51FB9C9\tfastboot\n");
            Assert(fbList.Count == 1 && fbList[0].Serial == "A51FB9C9", "ParseFastbootDevices parses serial");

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
            Assert(pixel9.Count == 1 && DeviceDatabase.Models.Count >= 55, "DeviceDatabase contains 55+ multi-brand models");

            var pkgs = OutputParsers.ParsePackageList("package:com.whatsapp\npackage:com.android.chrome\n", false, false);
            Assert(pkgs.Count == 2 && pkgs[0].PackageName == "com.whatsapp", "ParsePackageList parses packages");

            Console.WriteLine(string.Format("\nToplam: {0} geçti, {1} başarısız.", _passed, _failed));
            Environment.Exit(_failed == 0 ? 0 : 1);
        }
    }
}
