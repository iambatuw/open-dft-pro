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
            "fsg", "fsc", "boot", "init_boot", "vendor_boot", "vendor_kernel_boot",
            "vbmeta", "vbmeta_system", "vbmeta_vendor", "dtbo", "super"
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

        public static bool IsCriticalPartition(string partition)
        {
            string normalized = (partition ?? "").Trim().ToLowerInvariant();
            if (CriticalPartitions.Contains(normalized)) return true;
            if (normalized.EndsWith("_ab", StringComparison.Ordinal))
                return CriticalPartitions.Contains(normalized.Substring(0, normalized.Length - 3));
            if (normalized.EndsWith("_a", StringComparison.Ordinal) || normalized.EndsWith("_b", StringComparison.Ordinal))
            {
                string baseName = normalized.Substring(0, normalized.Length - 2);
                return CriticalPartitions.Contains(baseName);
            }
            return false;
        }

        public static string ValidatePartitionName(string partition)
        {
            if (string.IsNullOrWhiteSpace(partition))
                throw new ArgumentException("Partition adı boş olamaz.");
            string trimmed = partition.Trim().ToLowerInvariant();
            if (trimmed.StartsWith("-", StringComparison.Ordinal) || !PartitionRegex.IsMatch(trimmed))
                throw new ArgumentException("Geçersiz partition adı: " + trimmed);
            return trimmed;
        }

        public static string ValidateLocalFilePath(string path, string expectedExt)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Dosya yolu boş olamaz.");
            string trimmed = Path.GetFullPath(path.Trim().Trim('"'));
            if (!File.Exists(trimmed))
                throw new ArgumentException("Dosya bulunamadı: " + trimmed);
            if (new FileInfo(trimmed).Length == 0)
                throw new InvalidDataException("The selected file is empty.");
            if (!string.IsNullOrEmpty(expectedExt))
            {
                string ext = Path.GetExtension(trimmed);
                if (!string.Equals(ext, expectedExt, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Beklenen dosya uzantısı: " + expectedExt);
            }
            return trimmed;
        }

        // A standalone init_boot has a ramdisk but no kernel. It cannot serve as a boot image.
        // Only check the basic Android header and payload bounds, not device compatibility.
        internal static void CheckBootImage(string path)
        {
            using (var input = new BinaryReader(File.OpenRead(path)))
            {
                byte[] header = input.ReadBytes(48);
                if (header.Length < 48 || System.Text.Encoding.ASCII.GetString(header, 0, 8) != "ANDROID!")
                    throw new InvalidDataException("Expected an Android boot image with a kernel.");
                uint version = BitConverter.ToUInt32(header, 40);
                uint kernel = BitConverter.ToUInt32(header, 8);
                if (version > 4) throw new InvalidDataException("Unsupported Android boot header version.");
                if (kernel == 0) throw new InvalidDataException("No kernel in image. A standalone init_boot cannot be used for Temp Boot.");
                long page = version >= 3 ? 4096L : BitConverter.ToUInt32(header, 36);
                if (page < 2048 || page > 65536 || (page & (page - 1)) != 0)
                    throw new InvalidDataException("Invalid boot image page size.");
                uint ramdisk = BitConverter.ToUInt32(header, version >= 3 ? 12 : 16);
                long end = page + kernel;
                if (ramdisk > 0) end = ((end + page - 1) / page) * page + ramdisk;
                if (end > input.BaseStream.Length) throw new InvalidDataException("Truncated boot image.");
            }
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
                if (string.IsNullOrEmpty(req.ActionId) ||
                    !(req.Mode == ActionTargetMode.Adb && req.ActionId.StartsWith("adb_", StringComparison.Ordinal) ||
                      req.Mode == ActionTargetMode.Fastboot && req.ActionId.StartsWith("fastboot_", StringComparison.Ordinal)))
                    throw new ArgumentException("Action and device mode do not match.");
                string serial = SanitizeSerial(req.Serial);
                preview.Args.Add("-s");
                preview.Args.Add(serial);

                switch (req.ActionId)
                {
                    case "adb_reboot_system":
                        preview.Args.Add("reboot");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Device will reboot to normal Android system.";
                        break;

                    case "adb_reboot_recovery":
                        preview.Args.Add("reboot");
                        preview.Args.Add("recovery");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Device will reboot to Recovery / Mi Assistant mode.";
                        break;

                    case "adb_reboot_bootloader":
                        preview.Args.Add("reboot");
                        preview.Args.Add("bootloader");
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Device will reboot into Fastboot / Bootloader mode.";
                        break;

                    case "adb_reboot_sideload":
                        preview.Args.Add("reboot");
                        preview.Args.Add("sideload");
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Reboot into recovery sideload mode. No package will be sent.";
                        break;

                    case "adb_reboot_fastbootd":
                        preview.Args.Add("reboot");
                        preview.Args.Add("fastboot");
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Device will reboot into userspace fastbootd mode.";
                        break;

                    case "adb_reboot_edl":
                        preview.Args.Add("reboot");
                        preview.Args.Add("edl");
                        preview.Risk = ActionRiskLevel.High;
                        preview.Warning = "Requesting Qualcomm EDL (9008) emergency download mode.";
                        break;

                    case "adb_tcpip_5555":
                        preview.Args.Add("tcpip");
                        preview.Args.Add("5555");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "ADB daemon will listen over TCP/IP port 5555 for wireless connections.";
                        break;

                    case "adb_enable_diag_root":
                        preview.Args.Add("shell");
                        preview.Args.Add("su -c 'setprop sys.usb.config diag,adb'");
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Requests Qualcomm Diagnostic (DIAG) USB interface via root shell.";
                        break;

                    case "adb_enable_diag_new":
                        preview.Args.Add("shell");
                        preview.Args.Add("su -c 'setprop sys.usb.config diag,diag_mdm,adb'");
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Requests modern HyperOS/MIUI dual DIAG+ADB USB configuration via root.";
                        break;

                    case "adb_enable_diag_dialer":
                        preview.Args.Add("shell");
                        preview.Args.Add("am start -a android.intent.action.DIAL -d \"tel:*%23*%23717717%23*%23*\"");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Opens Xiaomi Qualcomm Diag dialer trigger (*#*#717717#*#*) without root.";
                        break;

                    case "adb_enable_diag_hyperos_dialer":
                        preview.Args.Add("shell");
                        preview.Args.Add("am start -a android.intent.action.DIAL -d \"tel:*%23*%2373694364%23*%23*\"");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Opens the reported HyperOS DIAG service code (*#*#73694364#*#*) in the dialer. Device support is not guaranteed.";
                        break;

                    case "adb_enable_diag_oppo":
                        preview.Args.Add("shell");
                        preview.Args.Add("am start -a android.intent.action.DIAL -d \"tel:*%23801%23\"");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Opens Oppo/OnePlus EngineerMode Diag dialer trigger (*#801#).";
                        break;

                    case "adb_enable_diag_vivo":
                        preview.Args.Add("shell");
                        preview.Args.Add("am start -a android.intent.action.DIAL -d \"tel:*%23558%23\"");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Opens Vivo Quality Verification / Debugging Port menu (*#558#).";
                        break;

                    case "adb_enable_diag_huawei":
                        preview.Args.Add("shell");
                        preview.Args.Add("am start -a android.intent.action.DIAL -d \"tel:*%23*%232846579%23*%23*\"");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Opens Huawei ProjectMenu Diag dialer trigger (*#*#2846579#*#*).";
                        break;

                    case "adb_samsung_test_menu":
                        preview.Args.Add("shell");
                        preview.Args.Add("am start -a android.intent.action.DIAL -d \"tel:*%230*%23\"");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Opens Samsung Service / Hardware Test Menu (*#0*#).";
                        break;

                    case "adb_reboot_download":
                        preview.Args.Add("reboot");
                        preview.Args.Add("download");
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Reboots Samsung device into Odin Download Mode.";
                        break;

                    case "adb_sideload_zip":
                        string zipPath = ValidateLocalFilePath(req.LocalFilePath, ".zip");
                        OutputParsers.InspectOta(zipPath);
                        preview.Args.Add("sideload");
                        preview.Args.Add(zipPath);
                        preview.Risk = ActionRiskLevel.High;
                        preview.Warning = "Sends the ZIP to recovery. OpenDFT checked the package structure only. Signature and device compatibility are unverified.";
                        break;

                    case "adb_install_apk":
                        string apkPath = ValidateLocalFilePath(req.LocalFilePath, ".apk");
                        if (!DeviceService.HasApkManifest(apkPath))
                            throw new InvalidDataException("Expected an APK archive with a single readable AndroidManifest.xml.");
                        preview.Args.Add("install");
                        preview.Args.Add("-r");
                        preview.Args.Add(apkPath);
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Installs or updates the selected APK on the connected device.";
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
                        preview.Warning = "Disables package for user 0 (reversible with Enable).";
                        break;

                    case "adb_enable_package":
                        string enPkg = ValidatePackageName(req.PackageName);
                        preview.Args.Add("shell");
                        preview.Args.Add("pm");
                        preview.Args.Add("enable");
                        preview.Args.Add("--user");
                        preview.Args.Add("0");
                        preview.Args.Add(enPkg);
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Re-enables the selected package for user 0.";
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
                        preview.Warning = "Uninstalls package for user 0 (-k preserves app data).";
                        break;

                    case "fastboot_reboot":
                        preview.Args.Add("reboot");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Reboots device from Fastboot into normal Android.";
                        break;

                    case "fastboot_reboot_bootloader":
                        preview.Args.Add("reboot-bootloader");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Reboots bootloader.";
                        break;

                    case "fastboot_reboot_fastbootd":
                        preview.Args.Add("reboot");
                        preview.Args.Add("fastboot");
                        preview.Risk = ActionRiskLevel.Medium;
                        preview.Warning = "Switches from bootloader into userspace fastbootd.";
                        break;

                    case "fastboot_reboot_recovery":
                        preview.Args.Add("reboot");
                        preview.Args.Add("recovery");
                        preview.Risk = ActionRiskLevel.Low;
                        preview.Warning = "Reboots device from Fastboot into Recovery / Mi Assistant.";
                        break;

                    case "fastboot_boot_image":
                        string bootImgPath = ValidateLocalFilePath(req.LocalFilePath, ".img");
                        CheckBootImage(bootImgPath);
                        preview.Args.Add("boot");
                        preview.Args.Add(bootImgPath);
                        preview.Risk = ActionRiskLevel.High;
                        preview.Warning = "Boot a local image on the selected device. Only the header and basic sizes were checked. An incompatible image can fail to boot. Code in the image can modify your data.";
                        break;

                    case "fastboot_set_active":
                        string slot = (req.TargetSlot ?? "").Trim().ToLowerInvariant();
                        if (slot != "a" && slot != "b")
                            throw new ArgumentException("Geçersiz A/B slot değeri (yalnızca 'a' veya 'b').");
                        preview.Args.Add("--set-active=" + slot);
                        preview.Risk = ActionRiskLevel.High;
                        preview.Warning = "Switches active A/B slot to '" + slot + "'.";
                        break;

                    case "fastboot_erase_partition":
                        string part = ValidatePartitionName(req.Partition);
                        preview.Args.Add("erase");
                        preview.Args.Add(part);
                        if (IsCriticalPartition(part))
                        {
                            preview.Risk = ActionRiskLevel.Blocked;
                            preview.Blocked = true;
                            preview.BlockReason = string.Format("SECURITY BLOCK: '{0}' is a critical NV/modem/bootloader partition. Erasing is blocked to prevent brick or permanent radio loss.", part);
                        }
                        else if (part != "cache" && part != "userdata" && part != "metadata")
                        {
                            preview.Risk = ActionRiskLevel.Blocked;
                            preview.Blocked = true;
                            preview.BlockReason = string.Format("SECURITY BLOCK: Only cache / metadata / userdata are allowed for safe erase (blocked '{0}').", part);
                        }
                        else
                        {
                            preview.Risk = ActionRiskLevel.High;
                            preview.Warning = string.Format("Erases '{0}' partition permanently.", part);
                        }
                        break;

                    case "fastboot_flash_partition":
                        string flashPart = ValidatePartitionName(req.Partition);
                        string imgPath = ValidateLocalFilePath(req.LocalFilePath, ".img");
                        preview.Args.Add("flash");
                        preview.Args.Add(flashPart);
                        preview.Args.Add(imgPath);
                        if (IsCriticalPartition(flashPart))
                        {
                            preview.Risk = ActionRiskLevel.Blocked;
                            preview.Blocked = true;
                            preview.BlockReason = string.Format("SECURITY BLOCK: '{0}' is a critical NV/modem/bootloader partition.", flashPart);
                        }
                        else
                        {
                            preview.Risk = ActionRiskLevel.High;
                            preview.Warning = string.Format("Writes '{1}' to '{0}'.", flashPart, Path.GetFileName(imgPath));
                        }
                        break;

                    default:
                        preview.Risk = ActionRiskLevel.Blocked;
                        preview.Blocked = true;
                        preview.BlockReason = "Unknown or unsupported action: " + req.ActionId;
                        break;
                }
            }
            catch (Exception ex)
            {
                preview.Risk = ActionRiskLevel.Blocked;
                preview.Blocked = true;
                preview.BlockReason = ex.Message;
            }

            preview.DisplayCommand = preview.Executable + " " + string.Join(" ", preview.Args.ConvertAll(DeviceService.QuoteArg));
            return preview;
        }
    }
}
