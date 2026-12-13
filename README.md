# OpenDFT v3.0

**OpenDFT**, Android cihazlar için geliştirilmiş **açık kaynaklı, virüssüz ve Native C# WPF** tabanlı masaüstü servis, tanılama ve yönetim aracıdır (**~153 KB** tek parça `.exe`).

---

## Öne Çıkan Özellikler

- **DFT Pro Arayüz ve Renk Düzeni**:
  - Üst yardımcı araç çubuğu (`#5A5E63` koyu bar, turuncu başlık, tek tıkla `Screenshot`, `Install Drivers`, `Diagnostics`, `DIAG Codes`, `Apk Manager` ve `Dry-Run` anahtarı).
  - Sol panelde `Scan ADB` + `STOP`, `Scan PORT` + `AUTO` otomatik algılama, `Dial DIAG PORT Code` referans ekranı ve canlı çok renkli **Operation Log** + alt ilerleme çubuğu.
  - Sağ panelde 10 marka/çipset sekmesi (`Xiaomi`, `Qualcomm`, `Huawei`, `Oppo/Realme`, `MediaTek`, `Samsung`, `Vivo`, `Unisoc`, `Rockchip`, `Google(pixel)`), alt protokol sekmeleri ve 2 sütunlu servis/radyo işlem grupları.
- **Kapsamlı `Read Info [adb]` & `Read Info [Fastboot]` Raporu**:
  - Model, Pazar Adı, Kod Adı, SoC/Board, CPU ABI, Android/SDK, MIUI/HyperOS sürümü, Güvenlik Yaması, Bölge/SKU, Baseband, SIM/Operatör, Bootloader Kilit & AVB (`verifiedbootstate`, `vbmeta`), A/B Slot, Dinamik Bölümler, Şifreleme, SELinux, Ekran Çözünürlüğü/DPI, RAM, `/data` Depolama, Batarya Sağlık/Voltaj/Sıcaklık ve Root durumunu düzenli tablo halinde loglar.
- **Gerçek Çalışan Servis Araçları**:
  - **Tanılama**: Canlı `getprop` arama/filtreleme, Bootloader/AVB denetimi, DRM/Widevine sorgulama, Logcat hata kaydı (`*:E`), Windows WMI üzerinden COM/USB port taraması (`VID_2717` Xiaomi MTP uyarısı dahil).
  - **Mi Assistant / ADB Sideload**: Resmî kurtarma `.zip` paketlerini (`adb sideload`) gönderme.
  - **APK / Debloat Yöneticisi**: 3. parti ve sistem uygulamalarını listeleme, filtreleme, `.apk` kurma, PC'ye APK yedekleme, `User 0` devre dışı bırakma/etkinleştirme.
  - **Güvenli Bölüm & Slot Yönetimi**: Fastboot A/B slot değiştirme, geçici `.img` önyükleme (`fastboot boot`), `cache`/`metadata` güvenli silme.
- **Güvenlik Kalkanı (`SafetyGuard`)**: Kritik sistem/modem/NV bölümlerine (`efs`, `nvram`, `persist`, `preloader`, `xbl`, `modem`, `vbmeta`, `boot`, `super`) yanlışlıkla silme veya flash yapılmasını engeller; tüm yazma işlemlerinde komut önizleme onayı ister.

---

## Not (Baseband / IMEI)

IMEI ve şebeke kimliği düzenlemeleri ülkeden ülkeye farklı yasal düzenlemelere tabidir. **OpenDFT** IMEI yazma/değiştirme işlevi içermez; yalnızca Baseband/Modem/SIM durumunu salt okunur olarak kontrol eder.

---

## Derleme ve Test (Windows)

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Çıktılar:
- `release\OpenDFT.exe` (Tek parça bağımsız Windows WPF uygulaması)
- `tests\OpenDFT.Tests.exe` (23 adet güvenlik ve çıktı ayrıştırma birim testi)
