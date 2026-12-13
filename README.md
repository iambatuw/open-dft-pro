# OpenDFT

**OpenDFT**, Android cihazlar için sıfırdan geliştirilmiş, **%100 açık kaynaklı, virüssüz ve güvenlik korumalı** bir servis, teşhis ve ADB/Fastboot yönetim aracıdır.

> **Yasal Uyarı:** IMEI değiştirme, klonlama veya şebeke kimliği manipülasyonu Türkiye Cumhuriyeti (5809 sayılı Elektronik Haberleşme Kanunu) ve pek çok ülkede yasaktır. OpenDFT içerisinde IMEI yazma/değiştirme özelliği **bulunmaz**; yalnızca cihazın mevcut Baseband/Modem sağlığını okuma ve güvenli servis işlemleri sunulur.

---

## Öne Çıkan Özellikler

- **Güvenli Varsayılanlar (Safe Dry-Run Mode):** Uygulama açılışta `DRY-RUN: ON` modunda başlar; cihazınıza dokunmadan tüm komutları simüle edip doğrulayabilirsiniz.
- **Safety Guard (Kritik Bölüm Koruması):** `efs`, `nvram`, `persist`, `preloader`, `xbl`, `modem` gibi IMEI/baseband/bootloader bölümlerine yanlışlıkla `erase` veya `flash` atılmasını engeller.
- **Komut Önizleme ve Onay Penceresi:** Her kritik işlemden önce çalıştırılacak tam `adb` / `fastboot` komutunu ve risk uyarılarını gösterir.
- **Akıllı USB & Port Tanıma:**
  - `ADB` ve `Fastboot` cihazlarını otomatik tarar.
  - Windows PnP COM / USB portlarını (`VID_2717` Xiaomi, `VID_05C6` Qualcomm EDL 9008, `VID_0E8D` MediaTek BROM/Preloader, `VID_04E8` Samsung, `VID_1782` Unisoc) anlık algılar.
  - Xiaomi telefon MTP modunda (`PID_FF40`) takıldığında USB Hata Ayıklama açılması için rehber uyarısı verir.
- **Modüller:**
  - **Xiaomi:** ADB/Fastboot servis, Anti-Rollback ve Fastboot değişken okuma, A/B slot değiştirme, güvenli `.img` flash, Baseband/IMEI sağlık kontrolü.
  - **Samsung & Android Genel:** Cihaz bilgisi okuma, ekran görüntüsü alma, APK kurma, güvenli yeniden başlatma modları (Normal, Recovery, Bootloader, Download, EDL).
  - **App Manager:** Sistem/Kullanıcı/Devre Dışı paketleri filtreleme, User 0 için geri alınabilir `Disable` / `Enable` / `Uninstall`.
  - **Partitions:** Salt-okunur bölüm listesi ve korumalı bölüm kilidi.

---

## Kurulum ve Çalıştırma

### Gereksinimler
- Windows 10 / 11 (x64)
- Resmi **Android SDK Platform-Tools** (`adb.exe` ve `fastboot.exe` — `PATH` üzerinde veya `%LOCALAPPDATA%\Android\Sdk\platform-tools\` altında otomatik bulunur)

### Geliştirme & Test
```bash
npm install
npm test          # Safety Guard ve Parser birim testleri
npm run typecheck # TypeScript tip kontrolü
npm run build     # Üretim derlemesi
npm run dev       # Geliştirme modunda başlatma
npm run build:exe # Windows taşınabilir .exe paketleme
```

## Lisans
[MIT](LICENSE)
