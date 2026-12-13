# OpenDFT v4.0

**OpenDFT**, Android cihazlar için geliştirilmiş **açık kaynaklı, virüssüz ve Native C# WPF** tabanlı çoklu marka servis, tanılama ve yazılım inceleme aracıdır (**~215 KB** tek parça `.exe`).

---

## v4.0 Yenilikleri (DFT Pro Arayüz ve İşlev Analizi Sonrası)

- **10 Markanın Tamamı İçin Özgün Alt Sekmeler**:
  - **Xiaomi**: `Xiaomi Special` (`Tools` + `TWRP Mode / Root & Backup` + `Security Tools` / `QCN Tool` / `Mi Asistan` / `Partition / Slot` / `Apk Manager`), `Adb Services`, `MediaTek`, `Flash EDL`, `Service EDL`, `Make Root`, `Fastboot`.
  - **Samsung**: `Flash (Odin .tar/.tar.md5 Inspector)`, `Download / CSC` (Knox Warranty Bit, CSC, OneUI), `Service EDL`, `Adb Tools / MTP` (`*#0*#` test menüsü, `adb reboot download`).
  - **Qualcomm**: `EDL Mode (9008)`, `DIAG & Radio`, `XML Partition Reader` (`rawprogram*.xml` okuyucu), `ADB / Fastboot`.
  - **MediaTek**: `Services` (`Settings`: `USB DK`, `Comport`, `Set Custom DA`), `Flash (Scatter .txt Parser)`, `BROM / Preloader Port` (`VID_0E8D`), `ADB / Fastboot`.
  - **Huawei**: `MediaTek`, `HiSilicon`, `Service EDL` (`Services` / `Flash` alt görünümü).
  - **Oppo/Realme**, **Vivo**, **Unisoc (.pac & T760/T820)**, **Rockchip**, **Google(pixel)** (`init_boot` / Tensor G1–G4): Her birine özgü model listesi, Diag tetikleyici ve servis menüleri.
- **Temizlenmiş `Read Info [adb]` & `Read Info [Diag]` Çıktısı**:
  - `dumpsys telephony.registry` içerisindeki uzun Java nesnesi blokları `ParseTelephonyRegistry` ile okunaklı `SIM Slot / Operator [MCC-MNC] / LTE / Voice-Data` özetine dönüştürülür.
  - Çift SIM aynı Baseband dizesini bildiriyorsa tekilleştirilir ve gerçek DFT Pro biçiminde hizalı olarak loglanır.
- **Temp Root & Make Root Analizi (`Auto with adb`)**:
  - Kernel sürümü (`uname -r`), GKI 2.0 uyumu (`KernelSU` / `APatch` / `Magisk`), `init_boot` / `boot` / `vendor_boot` bölümü ve Bootloader kilit durumunu analiz eder; açık bootloader üzerinde kalıcı yazım yapmadan RAM üzerinden `fastboot boot <.img>` akışını başlatır.

---

## Sınırlar ve Güvenlik

- **IMEI Yazma / QCN IMEI Değiştirme**: Güvenlik ve politika gereği OpenDFT içerisinde yer almaz (yalnızca salt okunur Baseband, SIM, Telephony ve COM/Diag portu tanılaması sunulur).
- **Güvenlik Kalkanı (`SafetyGuard`)**: Kritik NV/Modem/Bootloader bölümlerine (`efs`, `nvram`, `persist`, `preloader`, `xbl`, `modem`, `vbmeta`, `boot`, `super`) silme veya flash yapılmasını engeller.

---

## Derleme ve Test (Windows)

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

- `release\OpenDFT.exe` (Tek parça Native C# WPF uygulaması)
- `tests\OpenDFT.Tests.exe` (31 adet güvenlik, ayrıştırıcı ve veritabanı birim testi)
