using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace OpenDFT
{
    public static class SafetyGuard
    {
        public static readonly HashSet<string> CriticalPartitions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "efs", "nvram", "nvdata", "nvcfg", "protect1", "protect2", "persist",
            "preloader", "xbl", "xbl_config", "abl", "modem", "modemst1", "modemst2",
            "fsg", "fsc", "boot", "vbmeta", "dtbo", "super"
        };

        private static readonly Regex SerialRegex = new Regex(@"^[A-Za-z0-9._:\-]+$", RegexOptions.Compiled);
        private static readonly Regex PackageRegex = new Regex(@"^[a-zA-Z][a-zA-Z0-9_]*(\.[a-zA-Z0-9_]+)+$", RegexOptions.Compiled);
        private static readonly Regex PartitionRegex = new Regex(@"^[a-zA-Z0-9_\-]+$", RegexOptions.Compiled);

        public static string SanitizeSerial(string serial)
        {
            if (string.IsNullOrWhiteSpace(serial))
                throw new ArgumentException("Cihaz seri numarası boş olamaz.");
            string trimmed = serial.Trim();
            if (!SerialRegex.IsMatch(trimmed))
                throw new ArgumentException("Geçersiz cihaz seri numarası formatı.");
            return trimmed;
        }

        public static string ValidatePackageName(string packageName)
        {
            if (string.IsNullOrWhiteSpace(packageName))
                throw new ArgumentException("Paket adı boş olamaz.");
            string trimmed = packageName.Trim();
            if (!PackageRegex.IsMatch(trimmed))
                throw new ArgumentException("Geçersiz Android paket adı: " + trimmed);
            return trimmed;
        }

        public static string ValidatePartitionName(string partition)
        {
            if (string.IsNullOrWhiteSpace(partition))
                throw new ArgumentException("Partition adı boş olamaz.");
            string trimmed = partition.Trim().ToLowerInvariant();
            if (!PartitionRegex.IsMatch(trimmed))
                throw new ArgumentException("Geçersiz partition adı: " + trimmed);
            return trimmed;
        }

        public static string ValidateLocalFilePath(string path, string expectedExt)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Dosya yolu boş olamaz.");
            string trimmed = path.Trim().Trim('"');
            if (!File.Exists(trimmed))
                throw new ArgumentException("Dosya bulunamadı: " + trimmed);
            if (!string.IsNullOrEmpty(expectedExt))
            {
                string ext = Path.GetExtension(trimmed);
                if (!string.Equals(ext, expectedExt, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Beklenen dosya uzantısı: " + expectedExt);
            }
            return trimmed;
        }

        public static CommandPreview EvaluateActionSafety(SafeActionRequest req)
        {
            if (req == null)
                throw new ArgumentNullException("req");

            var preview = new CommandPreview
            {
                ActionId = req.ActionId,
                Title = req.Title ?? req.ActionId,
                Mode = req.Mode,
                Executable = req.Mode == ActionTargetMode.Fastboot ? "fastboot" : "adb",
                Risk = ActionRiskLevel.Low
            };

            try
            {
                string serial = SanitizeSerial(req.Serial);
                preview.Args.Add("-s");
                preview.Args.Add(serial);

                switch (req.ActionId)
                {
                    case "adb_reboot_system":
                        preview.Args.Add("reboot");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Cihaz normal sistem modunda yeniden başlatılacak.";
                        break;

                    case "adb_reboot_recovery":
                        preview.Args.Add("reboot");
                        preview.Args.Add("recovery");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Cihaz Recovery / Mi Assistant modunda yeniden başlatılacak.";
                        break;

                    case "adb_reboot_bootloader":
                        preview.Args.Add("reboot");
                        preview.Args.Add("bootloader");
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Cihaz Fastboot / Bootloader moduna alınacak.";
                        break;

                    case "adb_reboot_fastbootd":
                        preview.Args.Add("reboot");
                        preview.Args.Add("fastboot");
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Cihaz userspace fastbootd moduna alınacak.";
                        break;

                    case "adb_reboot_edl":
                        preview.Args.Add("reboot");
                        preview.Args.Add("edl");
                        preview.Risk = ActionRiskLevel.High;
                        preview.Warning = "Qualcomm EDL (9008) moduna geçiş istenecek. Çıkmak için Güç tuşuna 10-15 sn basılı tutmanız gerekebilir.";
                        break;

                    case "adb_tcpip_5555":
                        preview.Args.Add("tcpip");
                        preview.Args.Add("5555");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "ADB TCP/IP (port 5555) dinlemeye açılacak.";
                        break;

                    case "adb_sideload_zip":
                        string zipPath = ValidateLocalFilePath(req.LocalFilePath, ".zip");
                        preview.Args.Add("sideload");
                        preview.Args.Add(zipPath);
                        preview.Risk = ActionRiskLevel.High;
                        preview.Warning = "Resmî OTA / Recovery paketi cihazdaki ADB Sideload (Mi Assistant) arayüzüne gönderilecek. Cihazın aynı ağ/bölge imzasına sahip resmî paketi beklediğinden emin olun.";
                        break;

                    case "adb_install_apk":
                        string apkPath = ValidateLocalFilePath(req.LocalFilePath, ".apk");
                        preview.Args.Add("install");
                        preview.Args.Add("-r");
                        preview.Args.Add(apkPath);
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Seçilen APK dosyası cihaza yüklenecek / güncellenecek.";
                        break;

                    case "adb_disable_package":
                        string disPkg = ValidatePackageName(req.PackageName);
                        preview.Args.Add("shell");
                        preview.Args.Add("pm");
                        preview.Args.Add("disable-user");
                        preview.Args.Add("--user");
                        preview.Args.Add("0");
                        preview.Args.Add(disPkg);
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Uygulama kullanıcı 0 için devre dışı bırakılacak (kalıcı silinmez, geri açılabilir).";
                        break;

                    case "adb_enable_package":
                        string enPkg = ValidatePackageName(req.PackageName);
                        preview.Args.Add("shell");
                        preview.Args.Add("pm");
                        preview.Args.Add("enable");
                        preview.Args.Add(enPkg);
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Devre dışı uygulama yeniden etkinleştirilecek.";
                        break;

                    case "adb_uninstall_user0":
                        string unPkg = ValidatePackageName(req.PackageName);
                        preview.Args.Add("shell");
                        preview.Args.Add("pm");
                        preview.Args.Add("uninstall");
                        preview.Args.Add("-k");
                        preview.Args.Add("--user");
                        preview.Args.Add("0");
                        preview.Args.Add(unPkg);
                        preview.Risk = ActionRiskLevel.High;
                        preview.Warning = "Paket kullanıcı 0 için kaldırılacak (-k ile veri korunur). Kritik sistem paketlerini kaldırmayın!";
                        break;

                    case "fastboot_reboot":
                        preview.Args.Add("reboot");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Cihaz Fastboot modundan normal sisteme yeniden başlatılacak.";
                        break;

                    case "fastboot_reboot_bootloader":
                        preview.Args.Add("reboot-bootloader");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Bootloader yeniden başlatılacak.";
                        break;

                    case "fastboot_reboot_fastbootd":
                        preview.Args.Add("reboot");
                        preview.Args.Add("fastboot");
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Kullanıcı alanı fastbootd moduna geçilecek.";
                        break;

                    case "fastboot_boot_image":
                        string bootImgPath = ValidateLocalFilePath(req.LocalFilePath, ".img");
                        preview.Args.Add("boot");
                        preview.Args.Add(bootImgPath);
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Seçilen imaj geçici olarak RAM'den başlatılacak (kalıcı olarak flashlanmaz, yeniden başlatınca normale döner).";
                        break;

                    case "fastboot_set_active":
                        string slot = (req.TargetSlot ?? "").Trim().ToLowerInvariant();
                        if (slot != "a" && slot != "b")
                            throw new ArgumentException("Geçersiz A/B slot değeri (yalnızca 'a' veya 'b').");
                        preview.Args.Add("--set-active=" + slot);
                        preview.Risk = ActionRiskLevel.High;
                        preview.Warning = "Aktif A/B boot slotu '" + slot + "' olarak değiştirilecek. Hedef slotta sağlam sistem yoksa cihaz boot etmeyebilir!";
                        break;

                    case "fastboot_erase_partition":
                        string part = ValidatePartitionName(req.Partition);
                        preview.Args.Add("erase");
                        preview.Args.Add(part);
                        if (CriticalPartitions.Contains(part))
                        {
                            preview.Risk = ActionRiskLevel.Blocked;
                            preview.Blocked = true;
                            preview.BlockReason = string.Format("GÜVENLİK ENGELİ: '{0}' kritik bir sistem/NV/IMEI bölümüdür. Silme işlemi brick veya kalıcı şebeke kaybına yol açabileceği için engellendi.", part);
                        }
                        else if (part != "cache" && part != "userdata" && part != "metadata")
                        {
                            preview.Risk = ActionRiskLevel.Blocked;
                            preview.Blocked = true;
                            preview.BlockReason = string.Format("GÜVENLİK ENGELİ: '{0}' bölümü güvenli silme listesinde değil. Yalnızca cache / metadata / userdata desteklenir.", part);
                        }
                        else
                        {
                            preview.Risk = ActionRiskLevel.High;
                            preview.Warning = string.Format("'{0}' bölümü silinecek. İşlem geri alınamaz!", part);
                        }
                        break;

                    case "fastboot_flash_partition":
                        string flashPart = ValidatePartitionName(req.Partition);
                        string imgPath = ValidateLocalFilePath(req.LocalFilePath, ".img");
                        preview.Args.Add("flash");
                        preview.Args.Add(flashPart);
                        preview.Args.Add(imgPath);
                        if (CriticalPartitions.Contains(flashPart))
                        {
                            preview.Risk = ActionRiskLevel.Blocked;
                            preview.Blocked = true;
                            preview.BlockReason = string.Format("GÜVENLİK ENGELİ: '{0}' kritik bir bootloader/modem/NV bölümüdür. OpenDFT güvenlik politikası gereği flash engellendi.", flashPart);
                        }
                        else
                        {
                            preview.Risk = ActionRiskLevel.High;
                            preview.Warning = string.Format("'{0}' bölümüne '{1}' yazılacak.", flashPart, Path.GetFileName(imgPath));
                        }
                        break;

                    default:
                        preview.Risk = ActionRiskLevel.Blocked;
                        preview.Blocked = true;
                        preview.BlockReason = "Bilinmeyen veya desteklenmeyen işlem: " + req.ActionId;
                        break;
                }
            }
            catch (Exception ex)
            {
                preview.Risk = ActionRiskLevel.Blocked;
                preview.Blocked = true;
                preview.BlockReason = ex.Message;
            }

            preview.DisplayCommand = preview.Executable + " " + string.Join(" ", preview.Args);
            return preview;
        }
    }
}
