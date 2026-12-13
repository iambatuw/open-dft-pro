using System;
using System.Collections.Generic;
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

            // Critical partition erase blocked
            var eraseEfs = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
            {
                ActionId = "fastboot_erase_partition",
                Mode = ActionTargetMode.Fastboot,
                Serial = "A51FB9C9",
                Partition = "efs"
            });
            Assert(eraseEfs.Blocked && eraseEfs.Risk == ActionRiskLevel.Blocked, "Blocks erase on efs");

            // Non-whitelisted erase blocked
            var eraseSystem = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
            {
                ActionId = "fastboot_erase_partition",
                Mode = ActionTargetMode.Fastboot,
                Serial = "A51FB9C9",
                Partition = "system"
            });
            Assert(eraseSystem.Blocked, "Blocks erase on non-whitelisted partition");

            // Safe cache erase allowed
            var eraseCache = SafetyGuard.EvaluateActionSafety(new SafeActionRequest
            {
                ActionId = "fastboot_erase_partition",
                Mode = ActionTargetMode.Fastboot,
                Serial = "A51FB9C9",
                Partition = "cache"
            });
            Assert(!eraseCache.Blocked && eraseCache.DisplayCommand == "fastboot -s A51FB9C9 erase cache", "Allows erase on cache");

            // Critical flash blocked
            string tmpImg = Path.GetTempFileName() + ".img";
            File.WriteAllText(tmpImg, "dummy");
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
            }
            finally
            {
                if (File.Exists(tmpImg)) File.Delete(tmpImg);
            }

            // A/B slot validation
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
                "A51FB9C9               device product:alioth model:M2012K11AG device:alioth transport_id:1\n");
            Assert(adbList.Count == 1 && adbList[0].Model == "M2012K11AG" && adbList[0].State == "device", "ParseAdbDevices parses model & state");

            var fbList = OutputParsers.ParseFastbootDevices("A51FB9C9\tfastboot\n");
            Assert(fbList.Count == 1 && fbList[0].Serial == "A51FB9C9", "ParseFastbootDevices parses serial");

            Assert(OutputParsers.DetectChipHint("MTP", @"USB\VID_2717&PID_FF40\A51FB9C9") == "Xiaomi USB", "DetectChipHint detects Xiaomi VID_2717");
            Assert(OutputParsers.DetectChipHint("Qualcomm HS-USB QDLoader 9008", @"USB\VID_05C6") == "Qualcomm", "DetectChipHint detects Qualcomm 9008");

            var props = OutputParsers.ParseGetprop("[ro.product.model]: [2201116TG]\n[gsm.version.baseband]: [MPSS.HI.4.3]\n");
            Assert(props["ro.product.model"] == "2201116TG" && props["gsm.version.baseband"] == "MPSS.HI.4.3", "ParseGetprop parses props");

            string bL, bS, bT;
            OutputParsers.ParseDumpsysBattery("  level: 85\n  status: 2\n  temperature: 315\n", out bL, out bS, out bT);
            Assert(bL == "85%" && bS == "Şarj Oluyor" && bT == "31.5 °C", "ParseDumpsysBattery parses battery info");

            var pkgs = OutputParsers.ParsePackageList("package:com.whatsapp\npackage:com.android.chrome\n", false, false);
            Assert(pkgs.Count == 2 && pkgs[0].PackageName == "com.whatsapp", "ParsePackageList parses packages");

            Console.WriteLine(string.Format("\nToplam: {0} geçti, {1} başarısız.", _passed, _failed));
            Environment.Exit(_failed == 0 ? 0 : 1);
        }
    }
}
