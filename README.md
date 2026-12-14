# OpenDFT v4.0

**OpenDFT**, Android cihazlar için geliştirilmiş açık kaynaklı, Native C# WPF tabanlı çoklu marka servis, tanılama ve yazılım inceleme aracıdır. Desteklenen işlemler ve sınırları için [işlem denetimine](AUDIT.md) bakın.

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
  - Qualcomm DIAG COM portunda sürüm sorgusu yerel C# HDLC/CRC-16 koduyla yapılır; ADB radyo özeti ayrıca gösterilir.
- **Xiaomi Fastboot**: `Services` (`Read Information`, `Set Active Slot A/B`, `Reboot Device/Bootloader/Fastbootd/Recovery`, `Safe Erase Cache/Userdata`, `Scan USB Ports`) ve `Fastboot Flash` görünümünde firmware klasöründeki (ve `images/` alt klasöründeki) `.img/.bin/.elf` dosyaları listelenir. Tek `.img` dosyası, mevcut bölüm güvenliği ve kullanıcı onayından sonra flash edilebilir.
- **QCN / XQCN yedekleme ve geri yükleme (`QCN Tool`)**: Qualcomm DIAG portu üzerinden numaralı NV kayıtları (`0..maxId`) taranarak `.qcn` / `.xqcn` formatında `Documents\OpenDFT\Backups` altına otomatik kaydedilir ve yedek klasörü açılır. Geri yüklemede (`WRITE QCN`) yazmadan önce geri alma (rollback) yedeği ve günlük dosyası oluşturulur; `Skip IMEI Restore (NV 550)` varsayılan olarak etkindir. QCN içi IMEI düzenleme ve EFS dosya bölümü yazma uygulanmaz.
- **Gerçek QCN yapı denetimi**: `Inspect QCN / XQCN`, EFS içeren bileşik dosyalarda NV dizi uzunluklarını ve EFS kayıt sayısını içerikleri açmadan gösterir. Böyle bir dosya `WRITE QCN` için reddedilir; EFS geri yükleme desteği bulunmaz.
- **Redmi Note 12 5G (`sunstone`)**: Cihaz kataloğuna eklendi; root erişimi `su` dosyasının varlığına göre değil `uid 0` sonucuna göre gösterilir. ADB/Fastboot okuma hataları başarı olarak raporlanmaz.
- **Xiaomi DIAG** — `Enable Diag(No Root)` yerel MiDiag APK seçimini ve ADB kurulumunu başlatır. Yayıncı kimliğini doğrulamaz. Kullanıcı uygulamayı telefonda açarken OpenDFT 30 saniye port tarar ve bulduğu Diagnostics portunu seçer. Sağ tık menüsündeki `Auto` sürüme göre arama ekranını açar.
- **Xiaomi güncelleyici kontrolü**: `Disable Update(adb)` önce `com.android.updater` paketini kullanıcı 0 için devre dışı bırakmayı dener; sistem engellerse (`SecurityException`) kullanıcı 0 için kaldırır (`pm uninstall -k --user 0`) ve sonucu doğrular. `Enable Update(adb)` aynı paketi yeniden kurar/etkinleştirir.
- **Windows USB Sürücü Kurulumu (`Install Drivers ▾`)**: Yerel `.inf` veya `.zip` sürücü paketlerini (`usb_driver_r13-windows.zip` gibi) güvenli biçimde ayıklayıp `pnputil.exe /add-driver ... /install` (UAC onayı ile) kurar ve WMI üzerinden sürücüsü eksik (`ConfigManagerErrorCode != 0`) USB aygıtlarını tarar. Üçüncü taraf sürücü ikili dosyaları depoya gömülmez.
- **Temp Root & Make Root Analizi (`Auto with adb`)**:
  - Kernel sürümü (`uname -r`), Android GKI sürüm işareti, mevcut `init_boot` bölümü, aktif slot ve Bootloader kilit durumunu gösterir. Android sürümünden tek başına `init_boot` varlığı veya KernelSU/APatch/Magisk uyumluluğu çıkarılmaz. Kullanıcının seçtiği uyumlu `.img` dosyası için, cihaz destekliyorsa, `fastboot boot <.img>` ile RAM üzerinden geçici başlatma yapılabilir.

---

## Sınırlar ve Güvenlik

- **Repair [Diag]** — Xiaomi Special içinden orijinal fabrika IMEI'si Legacy, SIM 1 veya SIM 2 abonelik seçimiyle Qualcomm NV 550 kaydına yazılabilir. Seçili Diagnostics COM portu kullanılır. Yazmadan önce 128 baytlık kayıt `Belgeler/OpenDFT/Backups` altında saklanır ve klasörü açılır. Yazma yanıtı ve geri okuma doğrulanır. QCN içi IMEI düzenleme ve modem erişim kilidi açma uygulanmamıştır. Fiziksel cihaz uyumluluğu ve yeniden başlatma sonrası kalıcılık henüz doğrulanmamıştır.
- **Güvenlik Kalkanı (`SafetyGuard`)**: Kritik NV/Modem/Bootloader bölümlerine (`efs`, `nvram`, `persist`, `preloader`, `xbl`, `modem`, `vbmeta`, `boot`, `super` ve `_a`/`_b` slot ekleri) silme veya flash yapılmasını engeller.

---

## Derleme ve Test (Windows)

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

- `release\OpenDFT.exe` (Tek parça Native C# WPF uygulaması)
- `tests\OpenDFT.Tests.exe` (85 birim testi)

## Güvenlik araştırması referansları

Bu bağlantılar araştırma ve risk değerlendirmesi içindir; depoya istismar veya bootloader kilidi atlatma kodu alınmaz. Kernel sürümü tek başına bir cihazın CVE-2026-43499'a açık olduğunu kanıtlamaz; üretici yamaları ve derleme farkları ayrıca incelenmelidir.

| Kaynak | Konu | OpenDFT kapsamı |
| --- | --- | --- |
| [Red Hat GhostLock bülteni](https://access.redhat.com/security/vulnerabilities/RHSB-2026-010) | `rtmutex` / futex PI yolundaki yerel yetki yükseltme açığı | Bilgi kaynağı |
| [LSPosed/LSPrivilege](https://github.com/LSPosed/LSPrivilege) (eski `YuKongA/ghostlock-app` adresi buraya yönleniyor) | Android üzerinde geçici yetki araştırması | Entegrasyon yok |
| [x-spy/CVE-2026-43499-popsicle](https://github.com/x-spy/CVE-2026-43499-popsicle) | Cihaza özgü PoC | Entegrasyon yok |
| [Linuxoid-cn/Mi8E5-Unlocker-by-CVE-2026-43499](https://github.com/Linuxoid-cn/Mi8E5-Unlocker-by-CVE-2026-43499) | Bootloader kilit açma araştırması | Entegrasyon yok |
| [atlas4381/qualcomm_avb_exploit_poc](https://github.com/atlas4381/qualcomm_avb_exploit_poc) | Qualcomm AVB/bootloader PoC | Entegrasyon yok |
| [NebuSec/CyberMeowfia](https://github.com/NebuSec/CyberMeowfia) | CVE PoC arşivi | Salt okunur referans |
