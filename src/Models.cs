using System;
using System.Collections.Generic;

namespace OpenDFT
{
    public enum ActionRiskLevel
    {
        Low,
        Medium,
        High,
        Blocked
    }

    public enum ActionTargetMode
    {
        Adb,
        Fastboot
    }

    public enum BrandTab
    {
        Xiaomi,
        Qualcomm,
        Huawei,
        OppoRealme,
        MediaTek,
        Samsung,
        Vivo,
        Unisoc,
        Rockchip,
        GooglePixel
    }

    public sealed class ToolsStatus
    {
        public bool AdbFound { get; set; }
        public string AdbPath { get; set; }
        public string AdbVersion { get; set; }
        public bool FastbootFound { get; set; }
        public string FastbootPath { get; set; }
        public string FastbootVersion { get; set; }
    }

    public sealed class AdbDevice
    {
        public string Serial { get; set; }
        public string State { get; set; }
        public string Product { get; set; }
        public string Model { get; set; }
        public string Device { get; set; }
        public string TransportId { get; set; }

        public string DisplayLabel
        {
            get
            {
                if (!string.IsNullOrEmpty(Model) && !string.IsNullOrEmpty(Product))
                {
                    string baseLabel = string.Format("{0}[{1}]:{2}", Model, Product, Serial);
                    return string.Equals(State, "device", StringComparison.OrdinalIgnoreCase)
                        ? baseLabel
                        : string.Format("{0} ({1})", baseLabel, State);
                }
                string name = !string.IsNullOrEmpty(Model) ? Model : (!string.IsNullOrEmpty(Device) ? Device : Serial);
                return string.Format("{0} ({1})", name, State);
            }
        }
    }

    public sealed class FastbootDevice
    {
        public string Serial { get; set; }
        public string Mode { get; set; }

        public string DisplayLabel
        {
            get { return string.Format("{0}  ({1})", Serial, string.IsNullOrEmpty(Mode) ? "fastboot" : Mode); }
        }
    }

    public sealed class ComPortInfo
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public string Manufacturer { get; set; }
        public string PnpDeviceId { get; set; }
        public string ComPort { get; set; }
        public string ChipHint { get; set; }
        public string DisplayLabel
        {
            get
            {
                if (!string.IsNullOrEmpty(ComPort))
                    return string.Format("{0} - {1} ({2})", ComPort, ChipHint, Name);
                return string.Format("{0} - {1}", ChipHint, Name);
            }
        }
        public bool IsXiaomiMtpWithoutAdb
        {
            get
            {
                return !string.IsNullOrEmpty(PnpDeviceId) &&
                       PnpDeviceId.IndexOf("VID_2717", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }
    }

    public sealed class DeviceDetailedInfo
    {
        public string Serial { get; set; }
        public string Manufacturer { get; set; }
        public string Brand { get; set; }
        public string Model { get; set; }
        public string MarketName { get; set; }
        public string Codename { get; set; }
        public string AndroidVersion { get; set; }
        public string SdkVersion { get; set; }
        public string MiuiOrOsVersion { get; set; }
        public string BuildId { get; set; }
        public string IncrementalVersion { get; set; }
        public string SecurityPatch { get; set; }
        public string RegionSku { get; set; }
        public string Hardware { get; set; }
        public string Board { get; set; }
        public string CpuAbi { get; set; }
        public string Bootloader { get; set; }
        public string FlashLocked { get; set; }
        public string VerifiedBootState { get; set; }
        public string VbmetaState { get; set; }
        public string Baseband { get; set; }
        public string SimState { get; set; }
        public string OperatorName { get; set; }
        public string AbSlot { get; set; }
        public string DynamicPartitions { get; set; }
        public string EncryptionState { get; set; }
        public string Selinux { get; set; }
        public string DisplayResolution { get; set; }
        public string DisplayDensity { get; set; }
        public string RamTotal { get; set; }
        public string DataStorageSummary { get; set; }
        public string BatteryLevel { get; set; }
        public string BatteryStatus { get; set; }
        public string BatteryTemp { get; set; }
        public string BatteryHealth { get; set; }
        public string BatteryVoltage { get; set; }
        public string UsbConfig { get; set; }
        public string RootStatus { get; set; }
        public string SamsungCsc { get; set; }
        public string KnoxWarrantyBit { get; set; }
        public string OneUiVersion { get; set; }
        public string KernelVersion { get; set; }
        public string SocManufacturer { get; set; }
        public string SocModel { get; set; }
        public string HardwareInfo { get; set; }
        public string BusinessVersion { get; set; }
        public string TimeZone { get; set; }
        public string FrpPst { get; set; }
        public string BtMac { get; set; }
        public string WifiMac { get; set; }
        public string CpuId { get; set; }
        public string BootSerialNo { get; set; }
        public string Imei1ReadOnly { get; set; }
        public string Imei2ReadOnly { get; set; }
    }

    internal sealed class RootObservation
    {
        internal string Serial;
        internal string Product;
        internal Guid BootId;
        internal string Access;

        internal bool CanCompare
        {
            get { return BootId != Guid.Empty && !string.IsNullOrEmpty(Product) &&
                !string.Equals(Product, "unknown", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(Serial) && Serial.IndexOf(':') < 0 &&
                !Serial.EndsWith("._adb-tls-connect._tcp", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(Serial, "unknown", StringComparison.OrdinalIgnoreCase); }
        }

        internal string Compare(RootObservation previous)
        {
            if (previous == null || !previous.CanCompare || !CanCompare)
                throw new InvalidOperationException("No comparable boot IDs. Run Check Root on the connected device first.");
            if (Serial != previous.Serial || Product != previous.Product)
                throw new InvalidOperationException("Selected device differs from the previous root check.");
            if (BootId == previous.BootId)
                throw new InvalidOperationException("Same boot session. Reboot the phone normally before checking again.");
            if (previous.Access == "Granted" && Access == "Granted")
                return "Root access confirmed in both boot sessions.";
            return "Previous boot: " + previous.Access + " | Current boot: " + Access;
        }
    }

    public sealed class FastbootInfo
    {
        public string Serial { get; set; }
        public string Product { get; set; }
        public string Variant { get; set; }
        public string BootloaderUnlocked { get; set; }
        public string Secure { get; set; }
        public string CurrentSlot { get; set; }
        public string SlotCount { get; set; }
        public string AntiVersion { get; set; }
        public Dictionary<string, string> RawVars { get; set; }

        public FastbootInfo()
        {
            RawVars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public sealed class PartitionInfo
    {
        public string Filesystem { get; set; }
        public string Size { get; set; }
        public string Used { get; set; }
        public string Available { get; set; }
        public string UsePercent { get; set; }
        public string MountedOn { get; set; }
    }

    public sealed class PackageInfo
    {
        public string PackageName { get; set; }
        public bool IsSystem { get; set; }
        public bool IsDisabled { get; set; }
    }

    public sealed class DeviceModelSpec
    {
        public string Brand { get; set; }
        public string MarketingName { get; set; }
        public string ModelCode { get; set; }
        public string Codename { get; set; }
        public string Chipset { get; set; }
        public string BootloaderKeys { get; set; }
        public string DisplayText
        {
            get { return string.Format("{0} ({1})", MarketingName, Codename); }
        }
    }

    public sealed class SafeActionRequest
    {
        public string ActionId { get; set; }
        public string Title { get; set; }
        public ActionTargetMode Mode { get; set; }
        public string Serial { get; set; }
        public string PackageName { get; set; }
        public string Partition { get; set; }
        public string LocalFilePath { get; set; }
        public string TargetSlot { get; set; }
        public string ExtraArg { get; set; }
    }

    public sealed class CommandPreview
    {
        public string ActionId { get; set; }
        public string Title { get; set; }
        public ActionTargetMode Mode { get; set; }
        public string Executable { get; set; }
        public List<string> Args { get; set; }
        public string DisplayCommand { get; set; }
        public ActionRiskLevel Risk { get; set; }
        public string Warning { get; set; }
        public bool Blocked { get; set; }
        public string BlockReason { get; set; }

        public CommandPreview()
        {
            Args = new List<string>();
        }
    }

    public sealed class FirmwarePartEntry
    {
        public string Lun { get; set; }
        public string Source { get; set; }
        public string PartitionName { get; set; }
        public string FileName { get; set; }
        public string TypeOrSector { get; set; }
        public string SizeOrSectors { get; set; }
    }

    public sealed class ActionResult
    {
        public bool Success { get; set; }
        public int ExitCode { get; set; }
        public string Stdout { get; set; }
        public string Stderr { get; set; }
        public string Error { get; set; }
    }
}
