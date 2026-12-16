# OpenDFT v4.0

**OpenDFT**, Android cihazlar için geliştirilmiş açık kaynaklı, Native C# WPF tabanlı çoklu marka servis, tanılama ve yazılım inceleme aracıdır. Desteklenen işlemler ve sınırları için [işlem denetimine](AUDIT.md) bakın.

---

## v4.0 Yenilikleri (DFT Pro Arayüz ve İşlev Analizi Sonrası)

**AUTO tarama** arka planda çalışır. Eski tarama sonuçları başlatılan işlemin hedefini değiştirmez. Tarama sırasında seçilen cihaz kaybolursa listeden yeni hedefi seçin. ADB ve PORT bağlantıları bağımsızdır. Aynı seri numarasıyla birden fazla ADB veya Fastboot cihazı göründüğünde komut gönderilmez. Port veya yöntem değiştiğinde Xiaomi Special formundaki kimlik alanları ve onay temizlenir.

- **10 Markanın Tamamı İçin Özgün Alt Sekmeler**:
  - **Xiaomi** — `Xiaomi Special`, `Adb Services`, `MediaTek`, `Flash EDL`, `Service EDL`, `Root / Boot` ve `Fastboot`. Xiaomi Special içinde `Tools` ile `TWRP Mode` grupları dar pencerede girişlerin altına geçer. Alt sekmeler `Security Tools`, `QCN Tool` ve `Mi Asistan`. Üst menüde `Apk Manager` ve `Settings → Partition / Slot` bulunur. Tahoma yazı tipi ve renkler ekran görüntülerine göre seçildi.
  - **Samsung**: `Flash (Odin .tar/.tar.md5 Inspector)`, `Download / CSC` (Knox Warranty Bit, CSC, OneUI), `Service EDL`, `Adb Tools / MTP` (`*#0*#` test menüsü, `adb reboot download`).
  - **Qualcomm** — `General`, `Diag & QCN`, `EDL Service`, `Adb Toolkit`, `Fastboot Toolkit` ve `Sideload Toolkit`. `General` sekmesinde iki sütunlu `Process` listesinden bir işlem seçip `Start` düğmesine basın. QCN okuma ve geri yükleme seçenekleri `Diag & QCN` sekmesindedir.
  - **EDL Service** 9008 bağlantısını Windows üzerinden tarar. Birden fazla rawprogram XML seçebilir, bölüm veya dosya adıyla arayabilirsiniz. LUN, sektör ve kaynak dosya bilgileri seçilen XML dosyalarından gelir. Cihazın bölüm tablosu EDL üzerinden okunmaz.
  - **MediaTek → Services** altında pazarlama adı, model kodu, kod adı veya yonga ile arama yapabilirsiniz. Xiaomi → MediaTek listesi Xiaomi modelleriyle sınırlıdır. Genel MediaTek sekmesinde Xiaomi güncelleme seçenekleri yalnızca bir Xiaomi modeli seçildiğinde açılır. Fastboot bölüm ve slot tabloları, PORT listesindeki seçili aygıttan okunur. Model seçimi bağlı cihazı değiştirmez.
  - **Xiaomi → MediaTek → Services** ve **MediaTek → Services** ekranlarında NVRAM ve NVDATA birlikte veya ayrı ayrı yedeklenebilir. TWRP'de root yetkili ADB oturumu ve her bölüm için bağımsız bir yedekleme tanımı gerekir. NVRAM için `emmc`, NVDATA için `emmc` veya `ext4` desteklenir. Fiziksel cihaz testi yapılmadı.
  - **Backup NVRAM + NVDATA** iki bölümü tek `nvram_nvdata.ab` arşivine kaydeder. Yanındaki `nvram_nvdata.ab.binding` dosyasını da saklayın. **Verify NVRAM + NVDATA** arşiv bütünlüğünü telefon olmadan denetler. **Restore NVRAM + NVDATA** için aynı Windows hesabında, aynı telefon bağlıyken birleşik arşivi seçin. İki ayrı yedek bu işlemde birleştirilemez.
  - Birleşik işlem için TWRP'nin çoklu bölüm akışını desteklemesi gerekir. Geri yükleme tek komutla başlar. Kesinti halinde yalnızca bir bölüm güncellenmiş kalabilir. OpenDFT her iki bölümü ayrı ayrı karşılaştırır. SIM 1 ve SIM 2 için IMEI yazmaz veya fabrika kayıtlarıyla eşleşmeyi doğrulamaz.
  - **Backup NVDATA (TWRP)** ile oluşan `nvdata.ab` ve `nvdata.ab.binding` dosyalarını birlikte saklayın. **Restore NVDATA (TWRP)** için yedeği aldığınız Windows hesabında aynı telefonu bağlayıp `nvdata.ab` dosyasını seçin. Ham NVDATA imajı için bölüm bağlı olmamalıdır.
  - **EXT4** için TWRP'nin doğrudan `/nvdata` hedefinde yedeklemeyi etkinleştirmesi ve sıkıştırılmamış `nvdata.ext4.win` dosyasını ADB arşivinde göndermesi gerekir. Yalnızca `/mnt/vendor/nvdata` tanımı, gruplu bölümler, bağlantı dosyaları ve harici `.img` dosyaları desteklenmez. **TWRP geri yüklemeden önce mevcut NVDATA dosyalarını silebilir.** OpenDFT yeniden aldığı yedekte dosya yollarını, içerikleri, izinleri, sahipliği ve varsa desteklenen SELinux etiketlerini karşılaştırır. Dosya sırası ve zaman damgaları dikkate alınmaz.
  - **Backup NVRAM (TWRP)** ve **Restore NVRAM (TWRP)** kendi `nvram.ab` ve `nvram.ab.binding` dosyalarını kullanır. **Verify NVRAM Backup** ve **Verify NVDATA Backup** çevrimdışı bütünlük kontrolü yapar. Geri yüklemede ayrıca cihaz kimliği, bölüm tanımı, imaj türü ve boyutu denetlenir.
  - Geri yüklemeden önce mevcut veriler `before.ab` olarak saklanır. İçerik aynıysa yazma atlanır. Yazma sonrasında OpenDFT yeni bir `after.ab` yedeği alıp içeriği karşılaştırır. Doğrulama bitene kadar bağlantıyı kesmeyin. Doğrulama başarısız olursa otomatik tekrar yapılmaz. `before.ab` ve `before.ab.binding` dosyalarını saklayın. Arşivler şifrelenmemiştir ve cihazınıza özel veriler içerir.
  - **Huawei** altında `MediaTek` ve `HiSilicon` ortak servis görünümünü kullanır. `Service EDL` 9008 portunu tarar ve yerel rawprogram XML dosyalarını listeler.
  - **Unisoc** altında USB port taraması ve PAC başlığı, dosya tablosu ve CRC kontrolleri bulunur. Samsung paketleri için TAR yapısı ve desteklenen `.tar.md5` son ekleri denetlenir. Bu kontroller imzayı veya model uyumunu doğrulamaz.
  - **Oppo/Realme**, **Vivo**, **Rockchip** ve **Google(pixel)** ortak ADB ve Fastboot araçlarını kullanır. Kullanılabilir işlemler sekmeye göre değişir.
- **Operation Mode** — Xiaomi Special, Qualcomm General ve Qualcomm Diag & QCN ekranlarında `ADB` veya `DIAG` seçip `Read Info` düğmesine basın. Varsayılan ADB'dir. Seçim oturum içinde bu üç ekran arasında korunur. Yalnızca yanındaki okuma düğmesini etkiler. QCN, EFS ve diğer işlemler kendi bağlantı koşullarını kullanır.
- `Read Info [adb]` ve `Network & SIM`, Android'in bildirdiği telefon sırasını ve şebeke kayıtlarını özetler. Operatör, MCC-MNC, radyo teknolojisi ve VoPS bilgileri varsa gösterilir. Aynı modem sürümü bir kez yazılır. Servis dışı olmak SIM kartın çıkarıldığı anlamına gelmez.
- `Screenshot`, PNG dosyasını önce geçici bir konuma alır. Eksik aktarım algılanırsa önceki dosyayı korur. `Save Log` ile kaydedilen metin cihaz kimliklerini içerebilir.
  - DIAG seçilince yalnızca seçili Diagnostics COM portu sorgulanır. Port bulunamazsa ADB'ye geçilmez. ADB radyo özetini `Network & SIM` ile okuyabilirsiniz.
- **Xiaomi Fastboot** — `Services` ekranından bilgi okuma, yeniden başlatma, slot seçimi ve ayrı recovery bölümü olan cihazlarda recovery imajı seçimi yapılır. `Factory reset` kullanıcı verilerini siler. `Fastboot Flash` ana klasör ve `images/` içeriğini birlikte listeler. Tek bir desteklenen `.img` seçilip onaylanabilir. PORT listesinden Fastboot cihazı seçilmelidir.
- **Adb Toolkit** — Android açıkken yetkilendirilmiş ADB cihazından ağ, pil, ön plandaki uygulama ve bağlı dosya sistemleri okunabilir. Yeniden başlatma hedefleri arasında recovery, bootloader, fastbootd ve sideload bulunur.
- **Fastboot Toolkit** — PORT listesinden Fastboot cihazını seçin. `Partition Manager` ve `Slot Status` yalnızca cihazın bildirdiği bölüm boyutlarını, türlerini ve slot durumlarını gösterir. Eksik bilgiler tahmin edilmez.
- **Mi Asistan ve Sideload Toolkit** — `Reboot Sideload` yalnızca yeniden başlatma ister. `ADB Sideload (.zip)` için seçili cihazın sideload durumunda olması gerekir. `Inspect OTA ZIP` çevrimdışı paket yapısını ve varsa güncelleme bilgilerini gösterir. İmza ve model uyumluluğu doğrulanmaz. `Inspect QCN / EFS` yerel yedeği inceler.
- **QCN / XQCN yedekleme** — `READ QCN` seçilen DIAG dizisindeki numaralı NV kayıtlarını belirtilen aralıkta tarar. OpenDFT dosyayı yeniden açar, her kayıt anahtarını ve 128 baytın tamamını doğrular, ardından `Documents\OpenDFT\Backups` altındaki klasörü açar. Yedekler kişisel veri içerir. Modem bir kaydı [durum 6](https://github.com/linux-mobile-broadband/ModemManager/blob/main/libqcdm/src/nv-items.h#L28) ile reddederse tarama devam eder. Okunabilen kayıtlar `qcn_partial_` ön ekiyle kaydedilir. `manifest.txt` atlanan kayıt numaralarını gösterir. Hiç veri okunamazsa yedek oluşturulmaz.
- **QCN Tool** — `Inspect QCN / XQCN` desteklenen tek profilli dosyalarda NV dizilerini, IMEI kaydının kontrol basamağını ve eşleşen EFS ile yapılandırma dosyalarının sayılarını gösterir. Dizi numaralarından fiziksel SIM sırası belirlenemez. `Compare with phone` seçili filtrelerle karşılaştırma yapar ve cihaza yazmaz.
- **DIAG kontrolü** — `Read Info [Diag]` Legacy, indeks 1 ve indeks 2 kayıtlarını ayrı gösterir. Geçerli IMEI değerleri ekranda ve kaydedilen günlükte 15 hanesiyle görünür. Paylaşmadan önce kişisel verileri gizleyin. Boş kayıt ile okunamayan kayıt ayrı gösterilir. Erişim reddedilirse işlem başka bir indekste denenmez.
- **Geri yükleme** — `WRITE QCN` yalnızca seçilen dizinin numaralı NV kayıtlarını işler. `Skip IMEI Restore` başlangıçta açıktır. `Original IMEI only` yalnızca NV 550 kaydını seçer. Yedeğin aynı cihaza ait olduğunu kullanıcı doğrular. Başka bir diziden otomatik kayıt alınmaz. İlk yazmadan önce geri alma yedeği doğrulanır. Eşleşen kayıtlar atlanır. Birden fazla kaydın yazılması sırasında bağlantı kesilirse kısmi değişiklik kalabilir.
- **QCN içindeki EFS dosyaları** — `Export EFS from QCN` ham dizin ve veri çiftlerini şifresiz ZIP olarak kaydeder. Özel bir klasör seçin. Bu arşiv tam bölüm imajı içermez. OpenDFT, QCN veya ZIP içindeki EFS dosyalarını telefona yazmaz.
- **TWRP Mode** — `Backup EFS` ve `Restore EFS` deneysel özelliklerdir. ADB listesinde `recovery` durumunda, root yetkili ADB oturumu olan uyumlu bir TWRP gerekir. Android'de yalnızca `su` bulunması yeterli olmaz. OpenDFT, TWRP v3 ADB akışındaki `emmc` imajlarını ve kurtarma tablosunda açıkça tanımlanmış `/efs` veya `/efs1` grubunu denetler. `Wipe EFS` ve `Wipe EFS(adb) New` devre dışıdır.
  - Yedek klasörü `Belgeler\OpenDFT\Backups` altında açılır. **`efs.ab` şifresizdir.** Bulut eşitlemesi ve klasör erişimine dikkat edin. Arşivi ve `efs.ab.binding` dosyasını birlikte saklayın. Geri yükleme aynı Windows kullanıcı profili, aynı telefon ve aynı bölüm düzenini gerektirir.
  - Geri yüklemeden önce `before.ab` oluşturulur. Mevcut imajlar aynıysa yazma atlanır. İşlem sonrasında `after.ab` içindeki imajlar kaynakla karşılaştırılır. Kesinti halinde otomatik geri alma yoktur. Hücresel bağlantı kaybolabilir. Fiziksel cihaz testi yapılmadı.
- **Apk Manager** — Kullanıcı 0 için `All`, `User`, `System` ve `Disabled` filtreleri bulunur. Etkinleştirme, devre dışı bırakma ve kaldırma sonrasında paket durumu aynı cihazda tekrar sorgulanır. `Foreground App` ön plandaki paketi gösterir. Ctrl veya Shift ile çoklu seçim yaptığınızda `Backup Mass App` görünür. Ana APK ve ek APK'lar tek bir uygulama klasörüne kaydedilir. Bir parça eksikse veya manifest denetiminden geçmezse o uygulama için yarım yedek bırakılmaz. Uygulama verileri yedeklenmez.
- **Redmi Note 12 5G (`sunstone`)**: Cihaz kataloğuna eklendi; root erişimi `su` dosyasının varlığına göre değil `uid 0` sonucuna göre gösterilir. ADB/Fastboot okuma hataları başarı olarak raporlanmaz.
- **Xiaomi ve Qualcomm → Enable Diag** — Xiaomi.eu üzerindeki yerleşik MTB ana ekranını açar. `Smart Test Config` ve `Auto (MIUI / HyperOS)` aynı yolu kullanır. MTB bulunmazsa sistemin sunduğu Smart Test Config kısayolunu arar. OpenDFT açılan ekranı doğrular. APK kurmaz ve USB ayarını değiştirmez. Menüde seçiminizi yaptıktan sonra `Scan PORT` ile `DIAG` sayısını kontrol edin. `USB/COM` sayısına normal USB arayüzleri de dahildir.
  - Sağ tıklama mevcut `Enable Diag (Root)` seçeneğini açar. `Hardware Test (CIT)` ayrı bir kısayoldur. İki işlem de Telefon hakkında ekranına yönlendirmez.
  - `Apk Manager → Foreground App` ön plandaki paket ve ekran adını gösterir. `Enable Diag(No Root)` menüsünde yerel MiDiag APK seçimi de bulunur. APK yayıncısı doğrulanmaz ve kurulum onay gerektirir.
- **Verify EFS Backup** seçeneği Qualcomm General, Qualcomm Adb Toolkit ve Xiaomi Adb Services ekranlarında bulunur. Yedeği oluşturan Windows hesabında `.ab` dosyasını seçin. Aynı dizindeki `.ab.binding` kaydıyla SHA-256 karşılaştırması yapılır. Bu kontrol telefon gerektirmez. Arşivin bağlı telefona uygunluğu ayrıca geri yükleme sırasında denetlenir.
- **Xiaomi güncelleyici kontrolü** — `Disable MI Update` ve `Disable Update(adb)` onaydan sonra `com.android.updater` paketini kullanıcı 0 için devre dışı bırakmayı dener. Sistem işlemi `SecurityException` ile reddederse kullanıcı 0 için kaldırmayı deneyebilir. Zaman aşımı veya durum doğrulama hatasında kaldırma yapılmaz. Güncelleyici kapalıyken güvenlik güncellemeleri kaçırılabilir. `Enable MI Update` ve `Enable Update(adb)` paketi yeniden etkinleştirir.
- **Install Drivers → Google USB Driver (ADB / Fastboot)** önce `%LOCALAPPDATA%\OpenDFT\Drivers`, EXE'nin bulunduğu klasör ve yanındaki `drivers` klasöründe r13 ZIP'ini arar. Dosya adında `1-4 ` gibi bir ön ek olabilir. Boyutu ve SHA-256 değeri eşleşirse paketi çevrimdışı kullanır. Geçerli kopya yoksa [Google lisansını](https://developer.android.com/studio/run/win-usb) kabul ettiğinizde doğrudan Google'dan indirir. **Open Drivers Folder** doğrulanmış ZIP'in saklandığı klasörü açar.
- Google paketi `VID_18D1` içindir. Qualcomm DIAG için üreticinin uygun sürücüsünü **Install Driver (.inf / .zip)** ile seçin. Windows kurulumu için ayrıca onay ve UAC gerekir. Depo üçüncü taraf sürücü dosyalarını içermez.
- IMEI alanındaki sayaç girilen hane sayısını gösterir. 15 haneye ulaşınca kontrol basamağı hatası ilgili satırda gösterilir. Eksik girişler yazma işlemini etkinleştirmez.
- **Adb Toolkit → Bootloader & Root** — `OEM Unlock Check` seçili cihazın bildirdiği desteği, kilit durumunu ve Verified Boot bilgilerini gösterir. Destek bilgisi kullanıcı iznini veya üretici onayını doğrulamaz. `Developer Options` telefonun geliştirici seçeneklerini açmayı dener. Hiçbir ayarı değiştirmez.
- **Root / Boot → Check Root** — Seçili telefondaki mevcut root iznini kontrol eder. İzin sorusu çıkabilir. `Granted` erişimi, `Denied` açık ret yanıtını, `Unknown` ise belirsiz sonucu gösterir.
- **Verify After Reboot** — İlk kontrolden sonra OpenDFT açıkken aynı telefonu normal biçimde yeniden başlatıp tekrar seçin. Bu düğme cihazı yeniden başlatmaz. Seri numarası, ürün ve açılış kimliğiyle karşılaştırma yapar. İki farklı açılışta izin görülmesi gelecekteki tüm açılışlarda kalıcı root garantisi vermez. İlk kontrol yalnızca uygulama belleğinde tutulur.
- **Check Boot Layout** — Çekirdeği, slotu ve görülebilen boot bölümlerini okur. Bu işlem root izni istemez.
- **Root / Boot → Check Fastboot** — Seçili Fastboot cihazının bildirdiği kilit durumunu ve olası engelleri imaj yüklemeden gösterir. Kilidin açık olması, modelin geçici başlatmayı desteklediği anlamına gelmez. ADB üzerinden alınan OEM destek bilgisi de hesap yetkisini doğrulamaz.
- **Root / Boot → Temp Boot (RAM)** — Açık bootloader ve uyumlu, çekirdek içeren bir Android boot imajı gerekir. fastbootd, çelişkili kilit bilgisi ve eşleşmeyen seri numarası işlemi engeller. Dosyanın aktarıldığı mesajı tek başına yeterli değildir. Fastboot başlatmayı kabul etse bile Android'in açıldığı ve root izni alındığı ayrıca doğrulanmalıdır. OpenDFT imajın model uyumunu doğrulamaz, kalıcı root kurmaz ve kilit açmaz.

---

## Sınırlar ve Güvenlik

- **Repair [Diag]** — Xiaomi Special içinden aynı cihazın boş fabrika kaydı için Legacy veya indeksli DIAG erişimi kullanılır. Yazılımdaki kontrol basamağı denetimi IMEI'nin cihaza ait olduğunu kanıtlamaz. İlk yazmadan önce seçili tüm kayıtlar okunur ve yedeklenir. Farklı veya tanınmayan dolu kimliğin üzerine yazılmaz. Modemin izin verdiği değişiklikler geri okunup doğrulanır. Cihaz uyumluluğu, fiziksel SIM eşleşmesi ve yeniden başlatma sonrası kalıcılık gerçek cihazda henüz doğrulanmadı.
- **Fastboot bölüm koruması** — `SafetyGuard`, kritik bölümlere yönelik silme ve yazma isteklerini engeller. Kapsamda `efs`, `nvram`, `nvdata`, `persist`, `preloader`, `xbl`, `modem`, `boot`, `init_boot`, `vendor_boot`, `vendor_kernel_boot`, `vbmeta`, `vbmeta_system`, `vbmeta_vendor`, `super` ve bu adların `_a`, `_b` ve `_ab` ekli biçimleri bulunur.
- **Hedef seçimi** — İşlem süresince cihaz ve port seçimleri kilitlenir. Otomatik taramada sırası değişen cihazın seçimi korunur. Hedef değiştiğinde önceki onayı ve dosya seçimini tekrar yapın. Çakışan COM numaralarıyla DIAG işlemi başlatılmaz.

---

## Derleme ve Test (Windows)

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
powershell -Sta -ExecutionPolicy Bypass -File .\tests\WorkspaceSmoke.ps1
```

- `release\OpenDFT.exe` (Tek parça Native C# WPF uygulaması)
- `tests\OpenDFT.Tests.exe` derleme sırasında çalışır. Yerel Google USB r13 arşivini ayrıca kontrol etmek için derlemeden önce `OPENDFT_TEST_DRIVER_DIR` ortam değişkenini arşivin bulunduğu klasöre ayarlayabilirsiniz. Bu test sürücü kurmaz.
- İkinci komut, gizli bir WPF penceresinde düğmeleri sınar ve `release\OpenDFT-feature-audit.csv` üretir. ADB ve Fastboot yanıtları için yerel test programını kullanır. Telefon bağlantısı gerekmez.
- CSV'de aynı kontrol farklı görünümlerde tekrar edebilir. `State` sütununda `Wired` tıklama bağlantısını, `Unavailable` desteklenmeyen düğmeyi gösterir. `Test` sütununda `No device` cihaz yokken alınan sonucu, `Busy` meşgulken engellemeyi, `Picker cancel` dosya iptalini, `Destination only` açılacak hedefin doğrulanmasını, `Disabled` ilk açılışta pasif durumu belirtir. Sonuçların kapsamı [işlem denetiminde](AUDIT.md) yer alır.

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
