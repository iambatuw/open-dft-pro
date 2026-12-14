using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenDFT
{
    public static class DeviceDatabase
    {
        public static readonly List<DeviceModelSpec> Models = new List<DeviceModelSpec>
        {
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Auto Detect (Connected)", ModelCode = "AUTO", Codename = "auto", Chipset = "Qualcomm / MediaTek / Unisoc", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },

            // Xiaomi Flagships & T Series (from dftpro.com/news v6.x - v9.2)
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 18 Pro Max", ModelCode = "26xx", Codename = "madrid", Chipset = "Qualcomm Snapdragon", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 18 Pro", ModelCode = "26xx", Codename = "hongkong", Chipset = "Qualcomm Snapdragon", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 17 Ultra", ModelCode = "25xx", Codename = "nezha", Chipset = "Qualcomm SM8850-AC", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 17 Pro Max", ModelCode = "25xx", Codename = "popsicle", Chipset = "Qualcomm SM8850", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 17 Pro", ModelCode = "25xx", Codename = "pandora", Chipset = "Qualcomm SM8850", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 17", ModelCode = "25xx", Codename = "pudding", Chipset = "Qualcomm SM8850", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 17T Pro", ModelCode = "25xx", Codename = "warhol", Chipset = "MediaTek Dimensity", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 17T", ModelCode = "25xx", Codename = "chagall", Chipset = "MediaTek Dimensity", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 15 Ultra", ModelCode = "25010PN30G", Codename = "xuanyuan", Chipset = "Snapdragon 8 Elite (SM8750)", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 15 Pro", ModelCode = "24101PNB7C", Codename = "haotian", Chipset = "Snapdragon 8 Elite (SM8750)", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 15", ModelCode = "24129PN74G", Codename = "dada", Chipset = "Snapdragon 8 Elite (SM8750)", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 15T Pro", ModelCode = "25xx", Codename = "klimt", Chipset = "MediaTek Dimensity", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 15T", ModelCode = "25xx", Codename = "goya", Chipset = "MediaTek Dimensity", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 14 Ultra", ModelCode = "24030PN60G", Codename = "aurora", Chipset = "Snapdragon 8 Gen 3 (SM8650)", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 14 Pro", ModelCode = "23116PN5BC", Codename = "shennong", Chipset = "Snapdragon 8 Gen 3 (SM8650)", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 14", ModelCode = "23127PN0CG", Codename = "houji", Chipset = "Snapdragon 8 Gen 3 (SM8650)", BootloaderKeys = "Fastboot: Vol- + Power | Recovery: Vol+ + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 14T Pro", ModelCode = "2407FPN8EG", Codename = "rothko", Chipset = "Dimensity 9300+ (MT6989)", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 14T", ModelCode = "2406APNFAG", Codename = "degas", Chipset = "Dimensity 8300-Ultra", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 13 Ultra", ModelCode = "2304FPN6DG", Codename = "ishtar", Chipset = "Snapdragon 8 Gen 2 (SM8550)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 13 Pro", ModelCode = "2210132G", Codename = "nuwa", Chipset = "Snapdragon 8 Gen 2 (SM8550)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 13", ModelCode = "2211133G", Codename = "fuxi", Chipset = "Snapdragon 8 Gen 2 (SM8550)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 13T Pro", ModelCode = "23078PND5G", Codename = "corot", Chipset = "Dimensity 9200+", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 13T", ModelCode = "2306EPN60G", Codename = "aristotle", Chipset = "Dimensity 8200-Ultra", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 12T", ModelCode = "22071212AG", Codename = "plato", Chipset = "Dimensity 8100-Ultra", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi 12 / 12 Pro", ModelCode = "2201123G", Codename = "cupid / zeus", Chipset = "Snapdragon 8 Gen 1 (SM8450)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi MIX Flip / Fold 4", ModelCode = "2405CPX3DG", Codename = "ruyi / goku", Chipset = "Snapdragon 8 Gen 3 (SM8650)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Xiaomi Pad 7 / Pad 8 Pro", ModelCode = "2410CRP4CG", Codename = "uke / piano", Chipset = "Snapdragon", BootloaderKeys = "Fastboot: Vol- + Power" },

            // Redmi & POCO Series (from dftpro.com/news)
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 15 Pro+ 5G", ModelCode = "25xx", Codename = "flourite", Chipset = "MediaTek Dimensity", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 15 Pro 5G", ModelCode = "25xx", Codename = "lapis", Chipset = "MediaTek Dimensity", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 15 Pro 4G", ModelCode = "25xx", Codename = "charoite", Chipset = "MediaTek Helio", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 15 4G / 5G", ModelCode = "25xx", Codename = "spinel / kunzite", Chipset = "MediaTek / Snapdragon", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 14 Pro+ 5G", ModelCode = "24115RA8EG", Codename = "amethyst", Chipset = "Snapdragon 7s Gen 3", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 14 Pro 5G / POCO X7", ModelCode = "24090RA29G", Codename = "malachite", Chipset = "Dimensity 7300-Ultra", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 14 Pro 4G", ModelCode = "24116RACCG", Codename = "obsidian", Chipset = "Helio G100-Ultra", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 14 4G", ModelCode = "24117RN76G", Codename = "tanzanite", Chipset = "MediaTek Helio G99-Ultra", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 13 Pro+ 5G", ModelCode = "23090RA98G", Codename = "zircon", Chipset = "Dimensity 7200-Ultra", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 13 Pro 5G / POCO X6", ModelCode = "2312DRA50G", Codename = "garnet", Chipset = "Snapdragon 7s Gen 2 (SM7435)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 13 Pro 4G / POCO M6 Pro", ModelCode = "23117RA68G", Codename = "emerald", Chipset = "MediaTek Helio G99-Ultra", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 13 / NFC", ModelCode = "23129RA5FL", Codename = "sapphire / sapphiren", Chipset = "Snapdragon 685 (SM6225)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 13 5G", ModelCode = "2312DRAABG", Codename = "gold", Chipset = "Dimensity 6080", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 12 5G", ModelCode = "22111317G", Codename = "sunstone", Chipset = "Snapdragon 4 Gen 1", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi Note 12 4G / NFC", ModelCode = "23021RAAEG", Codename = "tapas / topaz", Chipset = "Snapdragon 685 (SM6225)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi 14C / POCO C75 / A3 Pro", ModelCode = "2409BRN2CA", Codename = "lake", Chipset = "MediaTek Helio G81-Ultra", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi 13 4G / POCO M6", ModelCode = "24049RN28L", Codename = "moon", Chipset = "MediaTek Helio G91-Ultra", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi 13C / POCO C65", ModelCode = "23100RN82L", Codename = "gale / gust", Chipset = "MediaTek Helio G85", BootloaderKeys = "Fastboot: Vol- + Power | BROM: Vol+ + Vol-" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi A3 / A3x / A5 4G", ModelCode = "23129RN51X", Codename = "blue / klein / serenity", Chipset = "Helio G36 / Unisoc", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "Redmi 4X", ModelCode = "MAG138", Codename = "santoni", Chipset = "Snapdragon 435 (MSM8940)", BootloaderKeys = "Fastboot: Vol- + Power | EDL: Test Point" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "POCO F8 Ultra / Redmi K90 Pro Max", ModelCode = "25xx", Codename = "myron", Chipset = "Qualcomm Snapdragon", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "POCO F7 Pro / Redmi K80", ModelCode = "24117RK2CG", Codename = "zorn", Chipset = "Snapdragon 8 Gen 3 (SM8650)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "POCO F6 Pro / Redmi K70", ModelCode = "23113RKC6G", Codename = "vermeer", Chipset = "Snapdragon 8 Gen 2 (SM8550)", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "POCO X8 Pro / Max", ModelCode = "25xx", Codename = "klee / dash", Chipset = "MediaTek Dimensity", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "POCO X7 Pro / Redmi Turbo 4", ModelCode = "2412DPC0AG", Codename = "rodin", Chipset = "Dimensity 8400-Ultra", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "POCO X6 Pro 5G", ModelCode = "2311DRK48G", Codename = "duchamp", Chipset = "Dimensity 8300-Ultra", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "Xiaomi", MarketingName = "POCO F5 / Redmi Note 12 Turbo", ModelCode = "23049PCD8G", Codename = "marble", Chipset = "Snapdragon 7+ Gen 2 (SM7475)", BootloaderKeys = "Fastboot: Vol- + Power" },

            // Samsung
            new DeviceModelSpec { Brand = "Samsung", MarketingName = "Galaxy S24 Ultra", ModelCode = "SM-S928B", Codename = "e3q", Chipset = "Snapdragon 8 Gen 3 (SM8650)", BootloaderKeys = "Download Mode: Vol+ + Vol- + USB" },
            new DeviceModelSpec { Brand = "Samsung", MarketingName = "Galaxy S23 Ultra", ModelCode = "SM-S918B", Codename = "dm3q", Chipset = "Snapdragon 8 Gen 2 (SM8550)", BootloaderKeys = "Download Mode: Vol+ + Vol- + USB | EDL" },
            new DeviceModelSpec { Brand = "Samsung", MarketingName = "Galaxy Z Flip4 / Fold / 5G", ModelCode = "SM-F721B / F707B", Codename = "b4q", Chipset = "Qualcomm Snapdragon", BootloaderKeys = "Download Mode: Vol+ + Vol- + USB" },
            new DeviceModelSpec { Brand = "Samsung", MarketingName = "Galaxy A73 5G / A72 / A23", ModelCode = "SM-A736B / A725F / A235F", Codename = "a73xq", Chipset = "Qualcomm Snapdragon", BootloaderKeys = "Download Mode: Vol+ + Vol- + USB | EDL" },
            new DeviceModelSpec { Brand = "Samsung", MarketingName = "Galaxy A54 5G / A55 / A35", ModelCode = "SM-A546E", Codename = "a54x", Chipset = "Exynos 1380 / 1480 / 1580", BootloaderKeys = "Download Mode: Vol+ + Vol- + USB" },
            new DeviceModelSpec { Brand = "Samsung", MarketingName = "Galaxy A15 / A16 / A24 (MTK)", ModelCode = "SM-A155F / A165F / A245F", Codename = "a15 / a16 / a24", Chipset = "MediaTek Helio G99 (MT6789)", BootloaderKeys = "Download Mode / MTK BROM" },
            new DeviceModelSpec { Brand = "Samsung", MarketingName = "Galaxy A15 5G / M14 / M15 (MTK)", ModelCode = "SM-A156B / M156B", Codename = "a15x", Chipset = "MediaTek Dimensity (MT6835)", BootloaderKeys = "Download Mode / MTK BROM" },
            new DeviceModelSpec { Brand = "Samsung", MarketingName = "Galaxy A05s", ModelCode = "SM-A057F / G", Codename = "a05s", Chipset = "Snapdragon 680", BootloaderKeys = "Download Mode / EDL 9008" },
            new DeviceModelSpec { Brand = "Samsung", MarketingName = "Galaxy Tab S9 FE / Tab A9 / A9+", ModelCode = "SM-X820F / X115 / X210", Codename = "gts9fewifi", Chipset = "MT6989 / MT6789 / SM6375", BootloaderKeys = "Download Mode: Vol+ + Vol- + USB" },

            // Oppo / Realme / OnePlus
            new DeviceModelSpec { Brand = "OppoRealme", MarketingName = "Oppo Reno 10 / 11 / 11F 5G", ModelCode = "CPH2531 / CPH2599 / CPH2603", Codename = "reno10/11", Chipset = "MediaTek Dimensity", BootloaderKeys = "Fastboot / MTK BROM / Diag *#801#" },
            new DeviceModelSpec { Brand = "OppoRealme", MarketingName = "Oppo A5 / A9 2020 / A52 / A72 / A92", ModelCode = "CPH1931 / CPH2061 / CPH2067", Codename = "oppo-sd665", Chipset = "Snapdragon 665 (SM6125)", BootloaderKeys = "EDL 9008: Vol+ + Vol- + USB" },
            new DeviceModelSpec { Brand = "OppoRealme", MarketingName = "Realme 11 Pro 5G / 12+ / P1 / Narzo 70", ModelCode = "RMX3771 / RMX3867 / RMX3870", Codename = "rmx-mtk", Chipset = "MediaTek Dimensity", BootloaderKeys = "BROM: Vol+ + Vol- + USB" },
            new DeviceModelSpec { Brand = "OppoRealme", MarketingName = "Realme 5 / 5i / 5s / Narzo 20A", ModelCode = "RMX1911 / RMX2030 / RMX2050", Codename = "r5", Chipset = "Snapdragon 665 (SM6125)", BootloaderKeys = "EDL 9008 / Fastboot" },
            new DeviceModelSpec { Brand = "OppoRealme", MarketingName = "OnePlus Diag Supported Series", ModelCode = "OP-ALL", Codename = "oneplus", Chipset = "Qualcomm Snapdragon", BootloaderKeys = "Fastboot: Vol+ + Vol- + Power | Diag: *#801#" },

            // Google Pixel (v6.2+)
            new DeviceModelSpec { Brand = "GooglePixel", MarketingName = "Google Pixel 9 / 9 Pro / 9a", ModelCode = "GUR25 / GEC77", Codename = "tokay / caiman / komodo", Chipset = "Google Tensor G4", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "GooglePixel", MarketingName = "Google Pixel 8 / 8 Pro / 8a", ModelCode = "GKWS6 / GC3VE", Codename = "shiba / husky / akita", Chipset = "Google Tensor G3", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "GooglePixel", MarketingName = "Google Pixel 7 / 7 Pro / 7a / Fold", ModelCode = "GVU6C / GE2AE", Codename = "panther / cheetah / lynx", Chipset = "Google Tensor G2", BootloaderKeys = "Fastboot: Vol- + Power" },
            new DeviceModelSpec { Brand = "GooglePixel", MarketingName = "Google Pixel 6 / 6 Pro / 6a", ModelCode = "GB7N6 / GLU0G", Codename = "oriole / raven / bluejay", Chipset = "Google Tensor G1", BootloaderKeys = "Fastboot: Vol- + Power" },

            // Vivo
            new DeviceModelSpec { Brand = "Vivo", MarketingName = "Vivo V21e / V23 Pro / X70 Pro (MTK)", ModelCode = "V2055 / V2132", Codename = "vivo-mt6833/93", Chipset = "MediaTek MT6833 / MT6893", BootloaderKeys = "Fastboot / BROM | Diag *#558#" },
            new DeviceModelSpec { Brand = "Vivo", MarketingName = "Vivo Y01 / Y12s / Y21 / Y30 / Y75", ModelCode = "V2111 / V2026", Codename = "vivo-mt6765", Chipset = "MediaTek MT6765 / MT6768", BootloaderKeys = "Fastboot / BROM | Diag *#558#" },

            // Qualcomm / MediaTek / Huawei / Unisoc / Rockchip generic & specific
            new DeviceModelSpec { Brand = "Qualcomm", MarketingName = "RedMagic 8 / 8 Pro / 8S Pro", ModelCode = "NX729J", Codename = "redmagic8", Chipset = "Snapdragon 8 Gen 2 (SM8550)", BootloaderKeys = "EDL 9008 | Diag: *#7678#" },
            new DeviceModelSpec { Brand = "Qualcomm", MarketingName = "Qualcomm Generic (SM8850/8750/8650/8550)", ModelCode = "QCOM-GEN", Codename = "qcom", Chipset = "Qualcomm Snapdragon", BootloaderKeys = "EDL 9008: adb reboot edl / Test Point" },
            new DeviceModelSpec { Brand = "MediaTek", MarketingName = "Infinix / Tecno / Itel (MTK Meta/BROM)", ModelCode = "INF-TEC-MTK", Codename = "mtk-sec3", Chipset = "MediaTek Helio / Dimensity", BootloaderKeys = "BROM: Vol+ + Vol- + USB | Diag: *#*#3646633#*#*" },
            new DeviceModelSpec { Brand = "MediaTek", MarketingName = "MediaTek Generic (MT6765-MT6989)", ModelCode = "MTK-GEN", Codename = "mtk", Chipset = "MediaTek Helio / Dimensity", BootloaderKeys = "BROM: Power Off -> Hold Vol+ + Vol- -> Plug USB" },
            new DeviceModelSpec { Brand = "Huawei", MarketingName = "Huawei / Honor (MTK / HiSilicon / EDL)", ModelCode = "HW-GEN", Codename = "huawei", Chipset = "HiSilicon Kirin / MTK / QCOM", BootloaderKeys = "Recovery: Vol+ + Power | Diag: *#*#2846579#*#*" },
            new DeviceModelSpec { Brand = "Unisoc", MarketingName = "Unisoc / Spreadtrum T760 / T820 / Generic", ModelCode = "SPD-T820", Codename = "ums9620", Chipset = "Unisoc T760 / T820 / SC9863A", BootloaderKeys = "Diag Mode: Hold Vol- + USB" },
            new DeviceModelSpec { Brand = "Rockchip", MarketingName = "Rockchip RK3566 / RK3588 Generic", ModelCode = "RK-GEN", Codename = "rk35xx", Chipset = "Rockchip RK Series", BootloaderKeys = "Loader Mode: Recovery Button + USB" }
        };

        public static readonly List<Tuple<string, string[]>> DiagPortCodes = new List<Tuple<string, string[]>>
        {
            Tuple.Create("Xiaomi Qualcomm", new[] { "*#*#717717#*#*  and  *#*#13491#*#*", "New Diag code: *#*#73694364#*#*" }),
            Tuple.Create("Vestel Qualcomm", new[] { "#*20081111#" }),
            Tuple.Create("One Plus Diag Code", new[] { "*#801#  and  *#8011#", "EngineerMode", "Rndis, diag switch = ON" }),
            Tuple.Create("MEIZU Diag Code", new[] { "*#*#88#*#*" }),
            Tuple.Create("Huawei Diag Code", new[] { "*#*# 2846579#*#*" }),
            Tuple.Create("Vivo Diag Code", new[] { "*#558# (Quality verification test / development / Debugging port)" }),
            Tuple.Create("Infinix Diag Code", new[] { "####7878#", "####8787#" }),
            Tuple.Create("Infinix Enable Usb Debug", new[] { "*#85# & *#*#49#*#*" }),
            Tuple.Create("RedMagic Diag Code", new[] { "*#7678#" })
        };

        internal static List<DeviceModelSpec> MediaTekModels(bool xiaomi, string search)
        {
            return FilterModels(xiaomi ? "Xiaomi" : null, search)
                .Where(m => m.ModelCode != "AUTO" && m.Chipset.IndexOf("Snapdragon", StringComparison.OrdinalIgnoreCase) < 0 &&
                    (m.Chipset.IndexOf("MediaTek", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     m.Chipset.IndexOf("Dimensity", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     m.Chipset.IndexOf("Helio", StringComparison.OrdinalIgnoreCase) >= 0))
                .ToList();
        }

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
