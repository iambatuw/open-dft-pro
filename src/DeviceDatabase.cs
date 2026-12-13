using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenDFT
{
    public static class DeviceDatabase
    {
        public static readonly List<DeviceModelSpec> Models = new List<DeviceModelSpec>
        {
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Auto Detect (Connected)", ModelCode = "AUTO", Codename = "auto", Chipset = "Qualcomm / MediaTek", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 14 Pro", ModelCode = "23116PN5BC", Codename = "shennong", Chipset = "Snapdragon 8 Gen 3 (SM8650)", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 14", ModelCode = "23127PN0CG", Codename = "houji", Chipset = "Snapdragon 8 Gen 3 (SM8650)", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 14 Ultra", ModelCode = "24030PN60G", Codename = "aurora", Chipset = "Snapdragon 8 Gen 3 (SM8650)", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 13", ModelCode = "2211133G", Codename = "fuxi", Chipset = "Snapdragon 8 Gen 2 (SM8550)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 13 Pro", ModelCode = "2210132G", Codename = "nuwa", Chipset = "Snapdragon 8 Gen 2 (SM8550)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "POCO F5 / Redmi Note 12 Turbo", ModelCode = "23049PCD8G", Codename = "marble", Chipset = "Snapdragon 7+ Gen 2 (SM7475)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 13 Pro 5G / POCO X6", ModelCode = "2312DRA50G", Codename = "garnet", Chipset = "Snapdragon 7s Gen 2 (SM7435)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 13 Pro+ 5G", ModelCode = "23090RA98G", Codename = "zircon", Chipset = "MediaTek Dimensity 7200-Ultra", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 12 4G", ModelCode = "23021RAAEG", Codename = "tapas", Chipset = "Snapdragon 685 (SM6225)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi 4X", ModelCode = "MAG138", Codename = "santoni", Chipset = "Snapdragon 435 (MSM8940)", BootloaderKeys = "Fastboot: Vol- + Power | EDL: Test Point" },
            new DeviceModelSpec { Brand = "Samsung", MarketingName = "Galaxy S24 Ultra", ModelCode = "SM-S928B", Codename = "e3q", Chipset = "Snapdragon 8 Gen 3", BootloaderKeys = "Download Mode: Vol+ + Vol- + USB" },
            new DeviceModelSpec { Brand = "Samsung", MarketingName = "Galaxy A54 5G", ModelCode = "SM-A546E", Codename = "a54x", Chipset = "Exynos 1380", BootloaderKeys = "Download Mode: Vol+ + Vol- + USB" },
            new DeviceModelSpec { Brand = "GooglePixel", MarketingName = "Google Pixel 8 Pro", ModelCode = "GC3VE", Codename = "husky", Chipset = "Google Tensor G3", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "MediaTek", MarketingName = "Generic MTK Preloader/BROM", ModelCode = "MTK-GEN", Codename = "mtk", Chipset = "MediaTek Helio / Dimensity", BootloaderKeys = "BROM: Power Off -> Hold Vol+ + Vol- -> Plug USB" },
            new DeviceModelSpec { Brand = "Qualcomm", MarketingName = "Generic Qualcomm EDL 9008", ModelCode = "QCOM-9008", Codename = "qcom", Chipset = "Qualcomm Snapdragon", BootloaderKeys = "EDL: adb reboot edl / Fastboot EDL Cable / TestPoint" }
        };

        public static readonly List<Tuple<string, string[]>> DiagPortCodes = new List<Tuple<string, string[]>>
        {
            Tuple.Create("Xiaomi Qualcomm", new[] { "*#*#717717#*#*  and  *#*#13491#*#*", "New Diag code: *#*#73694264#*#*" }),
            Tuple.Create("Vestel Qualcomm", new[] { "#*25001111#" }),
            Tuple.Create("One Plus Diag Code", new[] { "*#801#  and  *#8011#", "EngineerMode -> Rndis, diag switch -> ON" }),
            Tuple.Create("MEIZU Diag Code", new[] { "*#*#3646633#*#*" }),
            Tuple.Create("Huawei Diag Code", new[] { "*#*#2846579#*#*" }),
            Tuple.Create("Vivo Diag Code", new[] { "*#558# -> Quality Verification Test -> Debugging Port" }),
            Tuple.Create("Infinix / Tecno Diag", new[] { "*#9646633#  /  *#*#3646633#*#*" }),
            Tuple.Create("RedMagic Diag Code", new[] { "*#7678#" })
        };

        public static List<DeviceModelSpec> FilterModels(string brandFilter, string searchText)
        {
            IEnumerable<DeviceModelSpec> q = Models;
            if (!string.IsNullOrEmpty(brandFilter))
            {
                var exact = Models.Where(m => m.Brand.Equals(brandFilter, StringComparison.OrdinalIgnoreCase)).ToList();
                if (exact.Count > 0) q = exact;
            }
            if (!string.IsNullOrWhiteSpace(searchText))
            {
                string s = searchText.Trim();
                q = q.Where(m =>
                    m.MarketingName.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    m.Codename.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    m.ModelCode.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    m.Chipset.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            return q.ToList();
        }
    }
}
