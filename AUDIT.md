# OpenDFT işlem denetimi (2026-12-14)

Bu dosya, düğme adlarının gerçekte yaptığı işlemi ve doğrulanmamış alanları açıkça kaydeder. Uygulamanın derlenmesi veya örnek ayrıştırıcı testlerinin geçmesi, belirli bir telefondaki modem yazımını doğrulamaz.

| Görünüm / işlem | Mevcut uygulama | Canlı cihazla doğrulama |
| --- | --- | --- |
| `Read Info [adb]` | `getprop`, pil, depolama ve diğer ADB okumalarını özetler | Gerekli |
| `Hardware Test (CIT)` | Xiaomi sistem paketinin normal uygulama girişini dener. Başka bir ekrana yönlendirme yapılmaz. | Fiziksel cihazda doğrulanmadı. |
| Xiaomi ve Qualcomm `Enable Diag` | Android [sistem uygulaması filtresi](https://developer.android.com/reference/android/content/pm/PackageManager#MATCH_SYSTEM_ONLY) ile başlatıcı girişlerini sorgular. Smart Test Config için tam sınıf veya açık etiket eşleşmesi ve ön plan doğrulaması ister. | Sentetik ADB yanıtlarıyla test edildi. Xiaomi 14 Pro'da uygun bir giriş bulunduğu ya da başka bir servis aracının bu yöntemi kullandığı doğrulanmadı. |
| `EDL Service` | Windows 9008 aygıtlarını listeler ve yerel XML dosyalarından aranabilir bölüm tablosu oluşturur. | Çoklu XML, LUN ve hatalı dosya örnekleriyle test edildi. EDL bellek erişimi uygulanmadı. |
| `Fastboot Toolkit` | [Fastboot ve fastbootd](https://source.android.com/docs/core/architecture/bootloader/fastbootd) yanıtları ayrıştırılır. Bölüm ve slot bilgileri ayrı gösterilir. | Örnek çıktı, hata ve eksik alan senaryoları çevrimdışı test edildi. |
| `Sideload Toolkit` | [ADB sideload](https://android.googlesource.com/platform/packages/modules/adb/+/ef5ecc5ae3b084748ee82fa322a23239e864cba8/docs/user/adb.1.md) durumunu denetler. [OTA paket bilgileri](https://source.android.com/docs/core/ota/tools) yerel ZIP dosyasından okunur. | Sentetik paketlerle başlık ve alan ayrıştırma test edildi. Cihaza paket gönderilmedi. |
| `Read Info [Diag]` | Qualcomm COM portuna DIAG sürüm isteği gönderir; ADB varsa radyo özetini ayrıca okur | Gerekli; tam DIAG NV okuması değildir |
| `Enable Diag (Root)` / `Enable Diag(new)` | Root ile `sys.usb.config` değişikliği ister. İlk seçenek Xiaomi ve Qualcomm'da sağ tıklama menüsündedir. | Üretici USB yapılandırması izin vermeyebilir. |
| `Enable Diag(No Root)` / `Install MiDiag.apk...` | Menüden arama kodu seçilebilir. Yerel APK için ADB kurulum yanıtı kontrol edilir ve Diagnostics portları 30 saniye taranır. | APK sağlanmaz. Portun hangi telefona bağlı olduğu otomatik doğrulanmaz. |
| `Disable Update(adb)` / `Enable Update(adb)` | Yalnızca `com.android.updater` paketini kullanıcı 0 için kapatır/açar; paket durumunu ikinci ADB sorgusuyla doğrular | Gerekli; üretici sürümüne göre paket adı değişebilir |
| `QCN Tool` | Numaralı NV kayıtlarını seçilen abonelik ve ID aralığında tarar. Geri yüklemede önce okunabilen hedef kayıtları yedekler, sonra sırayla yazar ve geri okur. Bileşik dosyanın yapısını içerikleri göstermeden özetler. | Simüle modem ve dosya testleri geçti. Gerçek cihazdan alınmış EFS içeren QCN örneği yapısal olarak incelendi. `WRITE QCN` bu örnekteki EFS içeriğini geri yükleyemez. |
| `Backup EFS` / `Restore EFS` | Root yetkili TWRP kurtarma ortamında [v3 akışını](https://github.com/TeamWin/android_bootable_recovery/blob/android-12.1/adbbu/twadbstream.h) ve [uyumlu bölüm düzenini](https://github.com/TeamWin/android_device_xiaomi_dipper/blob/android-9.0/recovery.fstab) denetler. Geri yükleme aynı cihaza bağlı OpenDFT arşivi gerektirir. | Sentetik akış ve ADB simülasyonu kullanıldı. Gerçek TWRP sürümleri ve telefonlar doğrulanmadı. |
| `Wipe EFS` / `Wipe EFS(adb) New` | Devre dışı. [TWRP komut işleyicisinde](https://github.com/TeamWin/android_bootable_recovery/blob/android-12.1/openrecoveryscript.cpp) genel bir EFS sıfırlama işlemi yok. | Bölüm silme denenmedi. |
| `Backup Mass App` | Birden fazla uygulamanın APK dosyalarını ayrı klasörlere kaydeder. | Çoklu seçim ve manifest denetimi yerel olarak test edildi. Fiziksel cihaz testi gerekli. |
| `Repair [Diag]` | Eski NV 550 ve SIM 1/2 indeksli NV 550 için ayrı girdi ve yedek; yazma yanıtı ve geri okuma karşılaştırması. | Fiziksel modem, SIM eşlemesi ve yeniden başlatma sonrası kalıcılık doğrulanmadı. |
| `Install Drivers` | Yerel INF/ZIP içinden Windows `pnputil` ile kurulum, USB aygıt hatası taraması | Gerçek UAC/sürücü yükleme canlı sistemde denenmedi. |
| Xiaomi `Fastboot Flash` | Firmware dosyalarını listeler; tek `.img` mevcut bölüm korumasından ve onaydan geçerse flash eder | Çoklu dosyalı fabrika ROM yürütücüsü değildir |
| `Make Root` | Kernel, gerçek `init_boot` varlığı, slot, root ve kilit durumunu analiz eder; `fastboot boot` yalnızca Fastboot kilidi açık raporlarsa çalışır | Uyumlu imaj ve cihaz desteği gerekir |
| `STOP` | Etkin ADB/Fastboot sürecini durdurur ve aynı işlemde kalan komutları iptal eder | Çoklu cihazla canlı deneme gerekli |

## Redmi Note 12 5G (`sunstone`)

Xiaomi'nin [ürün sayfası](https://www.mi.com/in/product/redmi-note-12-5g/specs/) Snapdragon 4 Gen 1 yongasını, [kılavuzu](https://alsgp0.fds.api.xiaomi.com/gl123/Redmi/Redmi%20Note%2012%205G/%E9%87%8F%E4%BA%A7/_M17_%E5%85%A5%E9%97%A8%E6%8C%87%E5%8D%97_en%20ar%20HK_A_20221117.pdf) 22111317G modelini doğrular. `sunstone` aygıt kataloğuna eklendi. `init_boot` hedefi mevcut Android sürümünden tahmin edilmez; cihazın bölüm tablosundan okunur. [AOSP](https://source.android.com/docs/core/architecture/partitions/generic-boot) bu bölümün Android 13 ile **piyasaya çıkan** cihazlarda kullanıldığını belirtir.

Kilitli bootloader için genel bir “temp unlock” Fastboot komutu yoktur. [Xiaomi'nin resmî açıklaması](https://www.mi.com/uk/support/faq/details/KA-07238/) hesap ve cihaz yetkilendirme akışını tarif eder. OpenDFT kilit atlatma veya çekirdek istismarı çalıştırmaz; kilitliyken `fastboot boot` engellenir.

## DIAG APK ve NV/QCN

`Enable Diag(No Root)` menüsündeki yerel APK kurulumunu kullanıcı seçer. APK otomatik indirilmez veya otomatik başlatılmaz.

[QFenix DIAG uygulamasındaki](https://github.com/lukejenkins/qfenix/blob/master/diag.c) paket alanları standart ve indeksli NV okuma/yazma protokolü için incelendi. Açık kaynak uygulamanın SIM 1 için indeks 1 kullanması dikkate alındı; OpenDFT SIM 2 için indeks 2 gönderir. Modem izin hatalarında işlem durur. Geri okuma yapılır. Otomatik erişim açma veya EFS silme uygulanmaz.

DFT Pro ile ilişkilendirilen `midiag.apk` hakkındaki kamuya açık açıklamalar ağırlıkla Android 11–12 / eski MIUI sürümlerinden söz eder; [HyperOS 2 hakkındaki saha raporu](https://www.ceptelefonutamirkursu.com/cep_tamir_kursu/hyper-os-2-0-android-14-15-cihazlarda-midiag-apk-calismiyor.html) uyumluluğun genel olmadığını bildirir. Bu yüzden OpenDFT üçüncü taraf APK'yı paketlemez veya internetten indirmez. Kullanıcının seçtiği yerel APK, mevcut ADB kurulum onayından geçer.

[Qualcomm DIAG protokolü](https://github.com/P1sec/QCSuper/blob/master/docs/The%20Diag%20protocol.md) NV/EFS komutları içerir. OpenDFT'nin QCN yedeği numaralı NV kayıtlarıyla sınırlıdır. Repair yedeği 128 baytlık ham NV 550 kaydıdır. MediaTek NVRAM/NVDATA desteği uygulanmamıştır.

## Sonraki teknik kapılar

1. Gerçek cihaz ve **aynı cihazdan alınmış** QCN veya NVRAM yedeği ile cihaz kimliği eşleştirmesi.
2. Format ayrıştırıcısı için sahici test dosyaları ve değişiklik sonrası tekrar okuma doğrulaması.
3. DIAG, EFS ve MediaTek BROM/Meta yazma işlemlerinin her model/OS sürümünde ayrı doğrulanması.
4. `STOP` iptalinin uzun ADB/Fastboot işlemleri üzerinde canlı cihazla doğrulanması.
