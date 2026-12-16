# OpenDFT işlem denetimi (2026-12-16)

Bu dosya, düğme adlarının gerçekte yaptığı işlemi ve doğrulanmamış alanları açıkça kaydeder. Uygulamanın derlenmesi veya örnek ayrıştırıcı testlerinin geçmesi, belirli bir telefondaki modem yazımını doğrulamaz.

## 16 Aralık denetimi

Windows'ta standart derlemede **510 test**, yerel Google USB r13 arşiviyle **512 test** geçti. Son karşılaştırmada testler çevrimdışı çalıştı. Daha önceki bir ADB oturumunda Xiaomi.eu üzerinde CIT ve eski MTB kullanıcı paneli açıldı. Yeni MTB ana ekranı çevrimdışı sınandı. USB ayarı değiştirilmedi. APK veya sürücü kurulmadı.

| Denetim | Sonuç |
| --- | --- |
| WPF yerleşimi ve gezinme | 10 marka ve 39 alt sekmede tıklama olayları denendi. 49 görünümün her biri 780, 980 ve 1200 birim genişlikte ölçüldü. 147 yerleşim kontrolü geçti. |
| Kontrol listesi | 223 düğme, 91 menü öğesi ve 386 radyo seçeneği görünümü kaydedildi. 700 satıra farklı ekranlarda tekrar eden kontroller de dahil. İki EFS silme düğmesi beş görünümde devre dışı. |
| İşlem seçimi | 51 hizmet anahtarı eşleştirildi. 194 doğrudan tıklama ve 44 farklı hizmette 332 `Start` tıklaması cihaz yokken denendi. Meşgulken 350 `Start`, 17 düğme veya menü tıklaması sınandı. Ayrıca iki kurtarma görünümünde 20 seçenek ve toplam 38 dosya iptali denendi. Kapsamlar örtüşür. |
| Komut önizlemeleri | 29 işlem için arayüzdeki çağrı ile `SafetyGuard` eşleştirildi. Eksik seri numarası, yanlış bağlantı türü ve gerekli dosyanın yokluğu denetlendi. |
| Süreç ve kullanıcı arayüzü | Yerel test programı ADB ve Fastboot yanıtlarını taklit etti. 26 WPF senaryosunda günlük, ilerleme, STOP, sonraki işlem ve dosya sonuçları denetlendi. Üç ayrı senaryo boş başarı yanıtını ve sıfır çıkış koduyla bildirilen ADB/Fastboot hatalarını sınadı. |
| Hedef değişimi | Liste sırası değiştiğinde geçerli hedef korundu. Bağlantı değiştiğinde önceki uygulama listesi, dosya seçimleri ve onaylar temizlendi. Aynı COM numarasını kullanan farklı aygıtlar reddedildi. |
| `Repair [Diag]` | İki alanda hatalı, eksik ve yinelenen girişler ile onaysız tıklama engellendi. Simüle modemle yedekleme hatası, değişmiş kayıt, kesinti ve geri okuma uyuşmazlığı sınandı. Kontrol basamağı ve kullanıcı onayı fabrika kaydının hangi telefona ait olduğunu ispatlamaz. |

### Kaynaklarla karşılaştırma

- Şebeke özetinde [TelephonyRegistry](https://github.com/aosp-mirror/platform_frameworks_base/blob/main/services/core/java/com/android/server/TelephonyRegistry.java#L3775-L3794) ve [ServiceState](https://github.com/aosp-mirror/platform_frameworks_base/blob/main/telephony/java/android/telephony/ServiceState.java#L1124-L1159) alanları esas alındı. [LTE](https://github.com/aosp-mirror/platform_frameworks_base/blob/main/telephony/java/android/telephony/LteVopsSupportInfo.java#L45-L54) ve [NR](https://github.com/aosp-mirror/platform_frameworks_base/blob/main/telephony/java/android/telephony/NrVopsSupportInfo.java#L37-L46) için VoPS değerleri ayrı yorumlanır. VoPS desteği aktif VoLTE görüşmesi anlamına gelmez.
- [ADB paket yöneticisi](https://developer.android.com/tools/adb#pm) ile kullanıcı 0'a yapılan değişiklikler aynı hedefte tekrar sorgulanır. [Ekran görüntüsü](https://developer.android.com/tools/adb#screencap) ikili akışla geçici dosyaya alınır. PNG başlığı, parça sınırları ve bitişi kontrol edilir. Tüm piksel verisi veya tüm CRC'ler doğrulanmaz.
- [Android OTA kayıt düzeni](https://android.googlesource.com/platform/system/update_engine/+/refs/heads/main/update_metadata.proto#28) ve [başlık denetimi](https://android.googlesource.com/platform/system/update_engine/+/refs/heads/main/payload_consumer/payload_metadata.cc#85) ile karşılaştırıldı. A/B v2 başlığı ve boyut sınırları sınandı. Paket imzası, manifest içeriği ve cihaz uyumluluğu ayrıca doğrulanmalıdır.
- Yeniden başlatma seçenekleri [ADB komutları](https://android.googlesource.com/platform/packages/modules/adb/+/refs/heads/main/docs/user/adb.1.md#198) ve [Fastboot hedefleri](https://android.googlesource.com/platform/system/core/+/refs/heads/main/fastboot/task.cpp#90) ile karşılaştırıldı. Üreticiye özgü modların belirli bir cihazda çalıştığı doğrulanmadı.

## Özelliklere göre kapsam

| Görünüm / işlem | Mevcut uygulama | Canlı cihazla doğrulama |
| --- | --- | --- |
| `Read Info [adb]` | `getprop`, pil, depolama ve diğer ADB okumalarını özetler | Gerekli |
| `Hardware Test (CIT)` | Önce Xiaomi CIT donanım testi girişini, ardından gerekirse uygulama simgesini arar. | Xiaomi.eu üzerinde CIT ana ekranı açıldı. |
| Xiaomi ve Qualcomm `Enable Diag` | [Sistem uygulamaları](https://developer.android.com/reference/android/content/pm/PackageManager#MATCH_SYSTEM_ONLY) arasından dışarıya açık MTB ana ekranını arar. İkinci seçenek Smart Test Config kısayoludur. | Xiaomi.eu üzerinde ana ekranın dışarıya açık olduğu doğrulandı. Açılış ve User Panel yönlendirmesinin reddi çevrimdışı sınandı. |
| `EDL Service` | Windows 9008 aygıtlarını listeler ve yerel XML dosyalarından aranabilir bölüm tablosu oluşturur. | Çoklu XML, LUN ve hatalı dosya örnekleriyle test edildi. EDL bellek erişimi uygulanmadı. |
| `Fastboot Toolkit` | [Fastboot ve fastbootd](https://source.android.com/docs/core/architecture/bootloader/fastbootd) yanıtları ayrıştırılır. Bölüm ve slot bilgileri ayrı gösterilir. | Örnek çıktı, hata ve eksik alan senaryoları çevrimdışı test edildi. |
| `Sideload Toolkit` | [ADB sideload](https://android.googlesource.com/platform/packages/modules/adb/+/ef5ecc5ae3b084748ee82fa322a23239e864cba8/docs/user/adb.1.md) durumunu denetler. [OTA paket bilgileri](https://source.android.com/docs/core/ota/tools) yerel ZIP dosyasından okunur. | Sentetik paketlerle başlık ve alan ayrıştırma test edildi. Cihaza paket gönderilmedi. |
| `Operation Mode → Read Info` | ADB ve DIAG okumaları bağımsızdır. Seçim yalnız bu düğme için geçerlidir. Seçili bağlantı yoksa diğerine geçilmez. | Üç ekranda mod geçişi, seçim koruması ve bağlantı eksikliği test edildi. |
| `Enable Diag (Root)` / `Enable Diag(new)` | Root ile `sys.usb.config` değişikliği ister. İlk seçenek Xiaomi ve Qualcomm'da sağ tıklama menüsündedir. | Üretici USB yapılandırması izin vermeyebilir. |
| `Enable Diag(No Root)` / `Install MiDiag.apk...` | Menüden arama kodu seçilebilir. Yerel APK için ADB kurulum yanıtı kontrol edilir ve Diagnostics portları 30 saniye taranır. | APK sağlanmaz. Portun hangi telefona bağlı olduğu otomatik doğrulanmaz. |
| `Disable MI Update` / `Enable MI Update` | Xiaomi güncelleyicisinin kullanıcı 0 durumunu kontrol eder. Devre dışı bırakma açıkça reddedilirse onay kapsamında kullanıcı 0 için kaldırma denenebilir. | Zaman aşımı ve sonuç doğrulama hatasında kaldırma yapılmadığı simülasyonda test edildi. |
| `Verify EFS Backup` | Mevcut Windows kullanıcısının korumalı kaydındaki SHA-256 ile yerel arşivi karşılaştırır. | Cihaz gerektirmez. Telefonla eşleşme ve kurtarma uyumluluğu bu kontrolde sınanmaz. |
| `QCN Tool` | `Read by reference` önceki yedeğin kayıt listesini kullanır. Tek dizi taraması ayrıca seçilebilir. Aralık taramasında NV durum 6 veya eşleşen DIAG 0x14 ile reddedilen kayıtlar ayrı listelenir ve yedek kısmi olarak işaretlenir. | Simüle modem ve dosya testleri geçti. Gerçek cihazdan alınmış EFS içeren QCN örneği yapısal olarak incelendi. `WRITE QCN` EFS veya yapılandırma dosyalarını geri yüklemez. |
| `Backup EFS` / `Restore EFS` | Root yetkili TWRP kurtarma ortamında [v3 akışını](https://github.com/TeamWin/android_bootable_recovery/blob/android-12.1/adbbu/twadbstream.h) ve [uyumlu bölüm düzenini](https://github.com/TeamWin/android_device_xiaomi_dipper/blob/android-9.0/recovery.fstab) denetler. Geri yükleme aynı cihaza bağlı OpenDFT arşivi gerektirir. | Sentetik akış ve ADB simülasyonu kullanıldı. Gerçek TWRP sürümleri ve telefonlar doğrulanmadı. |
| `Backup NVRAM` / `Restore NVRAM` | [TWRP ADB akışında](https://github.com/TeamWin/android_bootable_recovery/blob/android-12.1/adbbu/twrpback.cpp) tek NVRAM imajı, aynı cihaz ve aynı bölüm düzeni aranır. Yazma öncesi kopya ve yazma sonrası imaj karşılaştırması zorunludur. | Simülasyonda farklı cihaz, değiştirilmiş yedek, eksik kayıt, boyut farkı, iptal, yazma sonrası uyuşmazlık ve önceki kopyaya dönüş sınandı. Fiziksel cihaz testi yapılmadı. |
| `Backup NVDATA` / `Restore NVDATA` / `Verify NVDATA Backup` | [TeamWin bölüm tanımı örneğindeki](https://github.com/TeamWin/android_device_infinix_X6532/blob/android-12.1/recovery/root/system/etc/twrp.flags) bağımsız NVDATA imajı desteklenir. TWRP bölüm tablosu ve varsa `/etc/twrp.flags` okunur. Geri yükleme cihaz ve bölüm eşleşmesi, bağlama denetimi, önceki içeriğin yedeği ve yazma sonrası karşılaştırma gerektirir. | Farklı cihaz, karışan NVRAM kaydı, bozuk imaj, değişen bölüm tanımı, bağlı dosya sistemi, geri dönüş ve başarısız yazma simüle edildi. Fiziksel cihaz testi yapılmadı. |
| `NVDATA EXT4` | [TWRP ADB dosya akışındaki](https://github.com/TeamWin/android_bootable_recovery/blob/android-12.1/adbbu/twrpback.cpp#L274-L385) sıkıştırılmamış TAR kayıtları bellekte bloklar halinde okunur. [Bölüm araması](https://github.com/TeamWin/android_bootable_recovery/blob/android-12.1/partitionmanager.cpp#L862-L874) [ilk dizini kullandığı için](https://github.com/TeamWin/android_bootable_recovery/blob/android-12.1/twrp-functions.cpp#L432-L445) yalnızca bağımsız ve yedeklemeye açık `/nvdata` kabul edilir. | Simüle edilmiş ADB ile diskteki test dosyası geri yüklenip yeniden okundu. İçeriği değiştirmeyen başarılı yanıt, farklı cihaz, yanlış bağlama, bozuk arşiv ve desteklenmeyen TAR kayıtları reddedildi. Fiziksel cihaz veya SIM kimliği testi yapılmadı. |
| `NVRAM + NVDATA` | [TWRP yedekleme akışında](https://github.com/TeamWin/android_bootable_recovery/blob/android-12.1/partitionmanager.cpp) iki ayrı bölüm aranır. NVDATA dosya yedeği veya ham imaj olabilir. Birleşik arşiv her iki bölüm tanımına ve cihaza bağlıdır. Tekil yedeklerin biçimi korunur. | Simülasyonda tek yedekleme isteği, tek geri yükleme, eksik ve yinelenen imajlar, cihaz uyuşmazlığı, aynı blok aygıtı, ikinci imajın boyut farkı ve kısmi yazma denendi. Karma EXT4 ve ham imaj arşivi ayrıştırıldı. Fiziksel cihazda doğrulanmadı. |
| `Wipe EFS` / `Wipe EFS(adb) New` | Devre dışı. [TWRP komut işleyicisinde](https://github.com/TeamWin/android_bootable_recovery/blob/android-12.1/openrecoveryscript.cpp) genel bir EFS sıfırlama işlemi yok. | Bölüm silme denenmedi. |
| `Backup Mass App` | Uygulamanın ana ve ek APK dosyalarını ayrı bir geçici klasörde toplar. Tüm dosyalar denetimden geçince uygulama klasörü yayımlanır. | Çoklu seçim, bozuk ikinci dosya, iptal ve eski yedeği koruma yerel olarak test edildi. Fiziksel cihaz testi gerekli. |
| `Repair [Diag]` | `Default` veya ayrı ayrı seçilebilen `NV 1` ve `NV 2` için giriş, işlem öncesi yedek ve geri okuma karşılaştırması. | Fiziksel modem, SIM eşlemesi ve yeniden başlatma sonrası kalıcılık doğrulanmadı. |
| `Install Drivers` | Yerel INF/ZIP içinden Windows `pnputil` ile kurulum, USB aygıt hatası taraması | Gerçek UAC/sürücü yükleme canlı sistemde denenmedi. |
| Xiaomi `Fastboot Flash` | Firmware dosyalarını listeler; tek `.img` mevcut bölüm korumasından ve onaydan geçerse flash eder | Çoklu dosyalı fabrika ROM yürütücüsü değildir |
| `Root / Boot` | ADB root kontrolü, açılışlar arası karşılaştırma, kilit durumu ve geçici başlatma ayrı işlemlerdir. | Sentetik ADB ve Fastboot yanıtlarıyla sınandı. Fiziksel açılış veya kalıcı root kurulumu yapılmadı. |
| `STOP` | Etkin ADB/Fastboot sürecini durdurur ve aynı işlemde kalan komutları iptal eder | Çoklu cihazla canlı deneme gerekli |

## TR Tools PRO ile karşılaştırma

### 2.0.6.1 sürümünde DIAG ve Repair

TR Tools kurulumunda kaynak kodu veya eşleşen hata ayıklama simgeleri bulunmadı. REA ile incelenen yerel EXE'nin 22 normal ve 640 gecikmeli içe aktarım kaydı arasında USB işlevleri var. Bu kayıtlar hangi işlevin hangi düğmeden çağrıldığını göstermiyor. Karşılaştırmanın TR Tools tarafı Windows kontrollerine, OpenDFT tarafı C# kaynak koduna, derlenmiş .NET çağrılarına ve çevrimdışı testlere dayanıyor. İki programın seri port trafiği karşılaştırılmadı.

| TR Tools içinde görülen kontrol | OpenDFT'de doğrulanan akış | Açık kalan nokta |
| --- | --- | --- |
| `Read Info (Diag)` | [MainWindow](src/MainWindow.cs) seçilen portu okuma öncesinde ve sonrasında denetler. [DiagPortProbe](src/DiagPortProbe.cs) sürüm ve beş NV alanını ayrı işler. Alana özgü ret veya yanıt zaman aşımı `Partial` sonucunu verir. Kopma, hatalı eşleşme ve belirsiz ret işlemi durdurur. | TR Tools'un eksik veriyi nasıl yorumladığı bilinmiyor. |
| `Imei Repair` | Xiaomi Special içindeki `Repair [Diag]` dosya seçtirmez. [DiagImeiRepair](src/DiagImeiRepair.cs) seçimi doğrular. [NvBackupService](src/NvBackupService.cs) değişiklikten önce tüm kayıtları okur. Farklı veya tanınmayan dolu kimlikte işlemi durdurur. Aynı değer eşleşirse yazmayı atlar. | Adı aynı olan işlem, aynı fiziksel SIM eşleşmesini veya aynı izinleri garanti etmez. |
| `Diag Mode` ve `Adb Mode` | OpenDFT'de bu seçim yalnızca bitişik `Read Info` düğmesini etkiler. Onarım ve QCN için seçilen Diagnostics portu kullanılır. | TR Tools'taki yöntem seçiminin hangi işlemleri etkilediği doğrulanamadı. |
| `Read Qcn` ve `Write Qcn` | Referansla okuma birden fazla dizi içerebilir. Geri yükleme seçilen dizinin numaralı kayıtlarıyla sınırlıdır. `Repair [Diag]` ham kayıtları, `WRITE QCN` ise işlemden önceki hedef kayıtları QCN veya XQCN olarak saklar. | TR Tools'un dosya ve cihaz kapsamıyla eşdeğerlik doğrulanmadı. |

[Sürüm yanıtındaki](https://github.com/linux-mobile-broadband/ModemManager/blob/main/libqcdm/src/dm-commands.h#L262-L277) metin model adı ile sayısal MSM sürümü ayrı alanlardır. [ModemManager'ın ayrıştırıcısı](https://github.com/linux-mobile-broadband/ModemManager/blob/main/libqcdm/src/commands.c#L301-L331) da metni model olarak okur. [NV durumları](https://github.com/linux-mobile-broadband/ModemManager/blob/main/libqcdm/src/nv-items.h#L22-L29) ve [qfenix tanımları](https://github.com/iamromulan/qfenix/blob/master/diag.h#L94-L102) esas alındı. Okuma sırasında her erişilemeyen alanın korumalı olduğu varsayılmaz.

[Yapay DIAG yanıtları](tests/DiagProbeTests.cs), [diskte geri dönüş yedekleri](tests/QcnFileTests.cs) ve [WPF olayları](tests/WorkspaceSmoke.ps1) ayrı sınandı. İkinci yedek dosyasının oluşturulamadığı durumda var olan dosya korundu ve tamamlanmış yedek listesi oluşmadı. Gerçek bir cihazda kimlik yazma, yeniden başlatma veya şebeke kaydı denemesi yapılmadı.

### 2.0.6.1 incelemesi ve QCN kapsamı

REA, diskteki 32 bit Windows uygulamasında dokuz PE kaynağı ve sıfır dışa aktarım buldu. Windows'un pencere ağacında 899 alt kontrol vardı. Düğme ve seçim türündeki 411 kontrolün 409'unda başlık okunabildi. Bu sayılara gizli sekmeler ve tekrarlar dahildir. Xiaomi Qualcomm sayfası QCN, EFS ve Critical Data işlemlerini ayrı gösteriyor. Model listesinin içeriği ve düğmelerin dahili çağrıları doğrulanamadı. TR Tools kodu, cihaz verisi ve yerel inceleme dosyaları depoya eklenmedi.

OpenDFT'nin yeni okuma yolu, kullanıcının seçtiği aynı cihaza ait referansın profil ve dizin bilgilerini kullanır. Geçerli kimlik kayıtlarını ilk ve son okumada karşılaştırır. Beklenen NV kaydı, radyo dosyası veya yapılandırma çifti okunamazsa çıktı yayımlanmaz. Yalnızca referansın içerdiği kayıtlar kapsanır. Önceki yedekte olmayan dosyalar, fiziksel SIM sırası ve modem erişim izinleri bu yöntemle belirlenemez.

Dosya hizmeti için [qfenix protokol tanımları](https://github.com/iamromulan/qfenix/blob/master/diag.h), [okuma yanıtları](https://github.com/iamromulan/qfenix/blob/master/diag.c) ve [QCSuper okuma yapısı](https://github.com/P1sec/QCSuper/blob/master/src/qcsuper/modules/efs_shell_commands/cat.py) incelendi. Standart EFS2 sürüm 1, desteklenen radyo dizinleri ve tek profil ile sınırlıdır. Erişim reddinde işlem durur. Dosya hizmeti için farklı bir yetkilendirme veya kilit açma mekanizması denenmez.

Sentetik örnekte üç NV dizisi, 338 kayıt, 63 EFS çifti ve 785 yapılandırma çifti iki dosya biçiminde kaydedilip yeniden okundu. Boş akışlar, hatalı yanıt uzunluğu, yanlış dosya tanıtıcısı, kimlik uyuşmazlığı, iptal ve bağlantı kesilmesi sınandı. Windows arayüzünde iki okuma seçeneği ve dosya seçiminin iptali denendi. Fiziksel DIAG aktarımı ve farklı üreticilerle birlikte çalışabilirlik doğrulanmadı.

### 2.0.6.0 incelemesi

REA ile TR Tools PRO 2.0.6.0 için Windows PE kaynakları ve içe aktarımları incelendi. Dokuz kaynağın tamamı simge, simge grubu, sürüm veya manifest verisiydi. Açık pencerede Windows UI Automation ile Xiaomi Qualcomm General sayfasının kontrol adları okundu. Diğer ekranlar kullanıcının paylaştığı görüntülerden karşılaştırıldı. TR Tools üzerinde işlem başlatılmadı. Bu bulgular bir düğmenin telefona hangi komutu gönderdiğini göstermez.

| Karşılaştırılan ekran | OpenDFT karşılığı ve sınırı |
| --- | --- |
| General | Qualcomm altında Operation Mode, Read Info ve iki sütunlu 10 işlem bulunur. Güncelleyici yönetimi, EFS yedekleme, doğrulama ve geri yükleme buradan başlatılır. Tek tık Root, UnRoot ve hesap kilidi atlatma eşdeğerleri yok. |
| IMEI / DIAG | Xiaomi Special ve Qualcomm altında DIAG ve QCN araçları var. Smart Test Config için üreticinin erişime açık bir giriş sunması gerekiyor. TR Tools ile aynı açılış yöntemi doğrulanmadı. Critical Data ve Store EFS için eşdeğer bir aktarım doğrulanmadı. |
| EDL Service | Qualcomm, Huawei, Samsung ve Xiaomi aynı port ve XML görünümünü kullanır. XML bilgileri cihazdan okunan bölüm tablosu yerine geçmez. |
| ADB ve Fastboot Toolkit | Bilgi, bölüm, slot ve yeniden başlatma seçenekleri bağlantı türüne göre ayrılır. Bazı markaların Services sekmeleri ortak ADB işlemlerini tekrarlar. |
| Sideload Toolkit | Mi Asistan ile aynı görünüm kullanılır. Sideload üzerinden EFS silme ve fabrika ayarlarına döndürme yok. |

### Repair ekranı ve bağlantı türü

| Görseldeki kontrol | OpenDFT karşılığı | Doğrulama sınırı |
| --- | --- | --- |
| Diag Mode ve Adb Mode | ADB ve PORT seçimleri bağımsızdır. ADB bilgileri ile DIAG portu ayrı kaynaklardır. | Aynı bilgisayarda görünmeleri aynı telefona ait olduklarını kanıtlamaz. |
| İki kimlik alanı ve onay | Xiaomi Special ekranındaki alanlar ve onay, port veya yöntem değiştiğinde temizlenir. | Sentetik girişle bağlantı kaybı, aynı COM numarasının yeniden kullanılması, yöntem değişimi ve geri alma geçmişi sınandı. |
| Patch Setting | TR Tools ekranında yöntem adları görünüyor. OpenDFT'de bu seçeneklerin tümüne karşılık gelen bir çalışma modu bulunmuyor. | Görsel ve sürüm notlarından yama davranışı veya iki ürünün eşdeğerliği çıkarılamaz. |
| WiFi Mac, BT Mac ve Meid | Bazı adresler bilgi ekranlarında görüntülenebilir. | Görseldeki düzenleme işlevlerinin karşılığı doğrulanmadı. |

TR Tools PRO 2.0.6.0 dosyasının SHA-256 değeri önceki incelemeyle eşleşti. REA ile PE ek veri alanı, yükleme yapılandırması ve sertifika tablosu ayrıca incelendi. EXE yanında aynı adlı PDB bulunmadı. [Microsoft PE belgelerinde](https://learn.microsoft.com/en-us/windows/win32/debug/pe-format) belirtilen dışa aktarım ve kaynak tabloları özel işlevlerin kaynak kodunu vermez. [2.0.5.1 sürüm duyurusu](https://news.halabtech.com/tr-tools-pro-v2-0-5-1-has-been-released-en-2026-08-05/) başka bir sürümü anlatıyor. Yerel sürümün Repair işleminin içeride nasıl yürütüldüğü belirlenemedi. TR Tools kodu aktarılmadı.

### ADB Toolkit ve cihaz desteği

TR Tools PRO 2.0.6.0'ın açık Windows ekranında Temp Root, Bootloader Unlock (Temp) ve Bootloader Unlock (Permanent) seçenekleri etkin, MediaTek seçeneği pasif görünüyordu. Windows UI Automation yalnızca ekrandaki durumu doğruladı. REA ile `Read Info` düğmesini koda bağlama denemesinde yerel analiz sağlayıcısı bulunamadı. Hiçbir düğme çalıştırılmadı. Üreticiye özgü kilit açma veya root kodu çıkarılmadı.

[TR Tools 2.0.5.1 duyurusunda](https://news.halabtech.com/tr-tools-pro-v2-0-5-1-has-been-released-en-2026-08-05/) geçici root desteği belirli modellerle sınırlı anlatılıyor. 2.0.6.0 için tüm cihazları kapsayan bir uyumluluk listesi doğrulanamadı. Geçici root, geçici kilit açma ve bir imajı RAM üzerinden başlatma farklı işlemlerdir. [Xiaomi'nin küresel HyperOS açıklaması](https://www.mi.com/global/support/faq/details/KA-07238/) resmi kilit açma yetkisinin hesap, bölge, süre ve başvuru değerlendirmesine bağlı olduğunu bildiriyor. Bu yetki süresi, kilidin yeniden başlatmada geri gelmesi anlamına gelmez.

| OpenDFT kontrolü | Sonucun anlamı |
| --- | --- |
| OEM Unlock Check | Yazılımın bildirdiği destek, geçerli kilit durumu ve cihazın yazılım sürümü ayrı gösterilir. Aynı alanda çelişen iki değer varsa son değer doğru kabul edilmez. |
| Check Fastboot | İmaj göndermeden bağlantı modunu ve kilit durumunu okur. Hedef seçimi değiştiğinde sonuç kullanılmaz. |
| Check Root | Var olan erişimi sorgular. Yöntem veya cihaz uyumluluğu hakkında çıkarım yapmaz. |
| Verify After Reboot | Aynı cihazın iki farklı açılış oturumundaki erişimi karşılaştırır. |

OpenDFT'de iki ölçüm aynı açılışa aitse, cihaz bilgileri farklıysa veya açılış kimliği okunamıyorsa yeniden başlatma sonrası karşılaştırma yapılamaz. Root yetkisi bir oturumda gözlenmiş olsa bile bunun hangi yöntemle sağlandığı bilinmez. Fastboot'un başlatma aşamasındaki olumlu yanıtı yalnızca komutun kabul edildiğini gösterir.

- [Android kilit durumu ve OEM desteği](https://source.android.com/docs/core/architecture/bootloader/locking_unlocking) ayrı değerlendirilir. Yazılımın kilit açmayı desteklemesi kullanıcı veya üretici onayı anlamına gelmez. Xiaomi yönlendirmesi sadece cihaz üreticisi eşleştiğinde gösterilir. [Developer Options](https://developer.android.com/reference/android/provider/Settings#ACTION_APPLICATION_DEVELOPMENT_SETTINGS) açılmazsa işlem hata bildirir.
- [Android boot mimarisi](https://source.android.com/docs/core/architecture/partitions/generic-boot) ilk çıkış sürümüne ve donanıma göre değişebilir. Mevcut Android sürümünden bölüm düzeni türetilmez. Çekirdek, slot ve bölüm görünürlüğü ayrı raporlanır. Bu kontrollerin hiçbiri kalıcı veya geçici kilit açma işlemi yapmaz.
- [Android boot imaj başlığı](https://source.android.com/docs/core/architecture/bootloader/boot-image-header) v0–v4 için temel sınırlar kontrol edilir. Sentetik v2 ve v4 örnekleriyle denendi. Başlık denetimi üretici imzası veya cihaz uyumluluğu denetimi sağlamaz.

## Önceki inceleme ve test kayıtları

REA, OpenDFT derlemesinde 10 marka, ADB ve Fastboot hedefleri ile 1.380 metot gördü. Çözümlenemeyen metot sayısı sıfırdı. Statik envanterin kapsamı araç tarafından kısmi olarak bildirildi. REA'nın dosya özeti yerel EXE'nin SHA-256 değeriyle eşleşti.

REA çağrı kayıtlarında hem `TempBootStatus` hem de `ExecuteSafeAction` aynı `TempBootBlockReason` kontrolüne bağlı. Başlatma akışında kontrol çağrısı, Fastboot işleminin başlatılmasından önce yer alıyor. Statik inceleme ve sentetik yanıt testleri gerçek telefon davranışını kanıtlamaz.

| İnceleme | Kanıt | Sonuç ve kapsam |
| --- | --- | --- |
| TR Tools PRO | `inspect-native-exports` ve `inspect-pe-resources` | Dışa aktarılan işlev sayısı sıfır. Dokuz kaynakta uygulama kodu görülmedi. IMEI veya EFS işlem kodu elde edilmedi. Dahili işlevlerin davranışı belirlenemedi. |
| OpenDFT | `inspect-managed-members` | MainWindow, TwrpEfs, DiagImeiRepair, DiagPortProbe, NvBackupService, DeviceService ve DriverService için üye taraması tamamlandı. Seçilen yedi sınıfta 387 metot kaydı bulundu. Bu bulgu telefon testi yerine geçmez. |
| Yedek bütünlüğü | Sentetik TWRP arşivleri ve ADB yanıtları | Yedek alırken cihaz değiştiğinde arşiv yayımlanmadı. Eksik, bozuk veya aşırı büyük kayıt ve değiştirilmiş arşiv reddedildi. Doğrulama sırasında durdurma sınandı. |

- [ADB hedef seçimi](https://developer.android.com/tools/adb) için bağlantı sırası, aynı seri numarasıyla gelen yeni bağlantı ve birden çok aynı seri numarası denendi. Fastboot ve USB seçimlerinde bağlantı kaybı ve port sırası değişimi de sınandı. Başka bir cihaz otomatik seçilmedi.
- Sürücü ZIP testleri mevcut klasörü koruma, yinelenen dosya, işlem iptali ve dizin dışına çıkmayı kapsar. [PnPUtil dönüş kodlarına](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-return-values) göre 259 kurulum başarısı sayılmaz. UAC iptali ve hata sonuçları da başarıdan ayrılır.
- ADB ve Fastboot hata satırlarının cihaz sayılması ve yanlış bağlantı türüyle işlem başlatılması için regresyon testleri eklendi. APK kurulumu açık başarı yanıtı gerektirir. Cihaz özellikleri yedeği benzersiz bir klasöre kaydedilir ve kişisel bilgiler içerebilir.
- Unisoc için [PacTool](https://github.com/ofsgit/PacTool) ve [PAC ayrıştırıcısı](https://github.com/pentestpartners/firmwareparsers/blob/main/unisoc_pac_parser.py) ile karşılaştırılan düzende dosya boyutu, kayıt sınırları ve iki CRC denetlenir. Testler sentetik paketlerle yapıldı.
- Samsung için [TAR.MD5 biçimi](https://fileinfo.com/extension/tar.md5) ve [paket oluşturma örneği](https://github.com/minhmc2007/Samsung-Firmware-Maker) incelendi. TAR başlıkları, dosya sınırları, bitiş blokları ve varsa desteklenen MD5 eki denetlenir. Windows tar ile oluşturulan bir arşiv, MD5 ekiyle ve eksiz olarak ayrıca okundu. Üretici imzası, gerçek cihaz uyumu ve tüm paket türleri doğrulanmadı.

## Redmi Note 12 5G (`sunstone`)

Xiaomi'nin [ürün sayfası](https://www.mi.com/in/product/redmi-note-12-5g/specs/) Snapdragon 4 Gen 1 yongasını, [kılavuzu](https://alsgp0.fds.api.xiaomi.com/gl123/Redmi/Redmi%20Note%2012%205G/%E9%87%8F%E4%BA%A7/_M17_%E5%85%A5%E9%97%A8%E6%8C%87%E5%8D%97_en%20ar%20HK_A_20221117.pdf) 22111317G modelini doğrular. `sunstone` aygıt kataloğuna eklendi. `init_boot` hedefi mevcut Android sürümünden tahmin edilmez; cihazın bölüm tablosundan okunur. [AOSP](https://source.android.com/docs/core/architecture/partitions/generic-boot) bu bölümün Android 13 ile **piyasaya çıkan** cihazlarda kullanıldığını belirtir.

Kilitli bootloader için genel bir “temp unlock” Fastboot komutu yoktur. [Xiaomi'nin resmî açıklaması](https://www.mi.com/uk/support/faq/details/KA-07238/) hesap ve cihaz yetkilendirme akışını tarif eder. OpenDFT kilit atlatma veya çekirdek istismarı çalıştırmaz; kilitliyken `fastboot boot` engellenir.

## DIAG APK ve NV/QCN

`Enable Diag(No Root)` menüsündeki yerel APK kurulumunu kullanıcı seçer. APK otomatik indirilmez veya otomatik başlatılmaz.

[QFenix DIAG uygulamasındaki](https://github.com/iamromulan/qfenix/blob/master/diag.c) paket alanları incelendi. Önceki sürümdeki SIM adlandırması fiziksel yuva sırasını kanıtlamıyordu. OpenDFT kayıtları `Default`, `NV 1` ve `NV 2` olarak gösterir. Erişim reddedilince farklı bir diziye otomatik geçilmez. Otomatik erişim açma veya EFS silme uygulanmaz.

DFT Pro ile ilişkilendirilen `midiag.apk` hakkındaki kamuya açık açıklamalar ağırlıkla Android 11–12 / eski MIUI sürümlerinden söz eder; [HyperOS 2 hakkındaki saha raporu](https://www.ceptelefonutamirkursu.com/cep_tamir_kursu/hyper-os-2-0-android-14-15-cihazlarda-midiag-apk-calismiyor.html) uyumluluğun genel olmadığını bildirir. Bu yüzden OpenDFT üçüncü taraf APK'yı paketlemez veya internetten indirmez. Kullanıcının seçtiği yerel APK, mevcut ADB kurulum onayından geçer.

[Qualcomm DIAG protokolü](https://github.com/P1sec/QCSuper/blob/master/docs/The%20Diag%20protocol.md) NV/EFS komutları içerir. OpenDFT'nin QCN yedeği numaralı NV kayıtlarıyla sınırlıdır. Repair yedeği 128 baytlık ham NV 550 kaydıdır. MediaTek NVRAM ve NVDATA desteği aynı cihazdan alınmış uyumlu OpenDFT TWRP arşivleriyle sınırlıdır.

## Sonraki teknik kapılar

1. Gerçek cihaz ve **aynı cihazdan alınmış** QCN veya NVRAM yedeği ile cihaz kimliği eşleştirmesi.
2. Format ayrıştırıcısı için sahici test dosyaları ve değişiklik sonrası tekrar okuma doğrulaması.
3. DIAG, EFS ve MediaTek BROM/Meta yazma işlemlerinin her model/OS sürümünde ayrı doğrulanması.
4. `STOP` iptalinin uzun ADB/Fastboot işlemleri üzerinde canlı cihazla doğrulanması.
