# OpenDFT v3.1

**OpenDFT**, Android cihazlar için geliştirilmiş **açık kaynaklı, virüssüz ve Native C# WPF** tabanlı masaüstü servis, tanılama ve yönetim aracıdır (**~181 KB** tek parça `.exe`).

---

## Öne Çıkan Özellikler

- **Birebir DFT Pro Arayüz ve Tipografi Uyumu**:
  - Üst koyu bar (`Screenshot`, `Install Drivers`, `Account`, `Changelog`, `DIAG Codes`, `Apk Manager` ve ortada turuncu `OpenDFT` başlığı).
  - Sol panelde `Scan ADB` / `STOP`, `Scan PORT` / `AUTO` otomatik cihaz tarama, `Dial DIAG PORT Code` referans tablosu ve canlı çok renkli `Operation Log` + alt ilerleme çubuğu.
  - Sağ panelde `Xiaomi`, `Qualcomm`, `Huawei`, `Oppo/Realme`, `MediaTek`, `Samsung`, `Vivo`, `Unisoc`, `Rockchip`, `Google(pixel)` sekmeleri, `Xiaomi Special` alt sekmeleri (`Security Tools`, `QCN Tool`, `Mi Asistan`, `Partition / Slot`, `Apk Manager`) ve `Tools` / `TWRP / Root & Service Mode` 2 sütunlu işlem butonları.
- **Kapsamlı `Read Info [adb]`, `Read Info [Diag]` & `Read Info [Fastboot]`**:
  - Model, Pazar Adı, Product/Codename, Platform/SoC, CPU ABI, Android/SDK, MIUI/HyperOS sürümü, Güvenlik Yaması, Build ID, Bölge/SKU, Baseband, SIM/Operatör, Bootloader & AVB (`flash.locked`, `verifiedbootstate`, `vbmeta`), A/B Slot, Şifreleme, SELinux, Ekran Çözünürlüğü/DPI, RAM, `/data` Depolama, Batarya Sağlık/Voltaj/Sıcaklık, USB Config ve Root bilgilerini satır satır döker.
- **DIAG Port, Temp Root & Gerçek Servis İşlemleri**:
  - `Enable Diag`, `Enable Diag(new)` (HyperOS/MIUI rootlu USB config), `Enable Diag(No Root)` (`*#*#717717#*#*` çağrı tetikleyici + WMI port izleme).
  - **Temp Root & Make Root Analizi**: Kernel (`uname -r`), GKI 2.0 (KernelSU/APatch) uyumu, `init_boot` / `boot` bölümü ve bootloader kilidini analiz eder; kalıcı yazım yapmadan **RAM üzerinden geçici boot (`fastboot boot`)** akışı sunar.
  - **Disable Update(adb)** (`com.android.updater` / analitik paketlerini User 0 için devre dışı bırakma), **Mi Assistant / ADB Sideload (.zip)**, **APK Yedekleme/Yükleme**, **Logcat `*:E`**, **DRM/Widevine** ve **65+ güncel cihaz veritabanı**.
- **Güvenlik Kalkanı (`SafetyGuard`)**: Kritik NV/Modem/Bootloader bölümlerine (`efs`, `nvram`, `persist`, `preloader`, `xbl`, `modem`, `vbmeta`, `boot`, `super`) yanlışlıkla silme veya flash yapılmasını engeller.

---

## Not (Baseband / IMEI)

IMEI ve şebeke kimliği düzenlemeleri ülkeden ülkeye farklı yasal düzenlemelere tabidir. **OpenDFT** IMEI yazma/değiştirme işlevi içermez; yalnızca Baseband/Modem/SIM ve DIAG portu durumunu salt okunur olarak denetler.

---

## Derleme ve Test (Windows)

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Çıktılar:
- `release\OpenDFT.exe` (Tek parça bağımsız Windows WPF uygulaması)
- `tests\OpenDFT.Tests.exe` (26 adet güvenlik, veritabanı ve çıktı ayrıştırma birim testi)
