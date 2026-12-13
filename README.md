# OpenDFT

**OpenDFT**, Android cihazlar için geliştirilmiş, tamamen **açık kaynaklı, virüssüz ve güvenli** bir **Native C# WPF** masaüstü servis ve tanılama aracıdır.

> **Neden Native C# WPF?**
> Electron/TypeScript sürümü yerine sıfır harici bağımlılıklı **Native Windows C# WPF** mimarisine geçildi. Uygulama tek bir **~98 KB** boyutunda `OpenDFT.exe` dosyası olarak anında açılır, siyah/boş ekran sorunu yaşatmaz ve Windows WMI (`Win32_PnPEntity`) üzerinden USB/COM portlarını doğrudan tarar.

---

## Öne Çıkan Özellikler

- **DFT Pro Tarzı Koyu Tema Arayüzü**: Sol marka/durum çubuğu, üst modül sekmeleri (`Xiaomi`, `Samsung`, `MediaTek`, `Qualcomm`, `Unisoc`, `Android / ADB`, `App Manager`, `Partitions`, `Ports / USB`), akıllı cihaz çubuğu ve sağda tam boy canlı `OPERATION LOG` + ilerleme çubuğu.
- **Akıllı Xiaomi USB (`VID_2717`) Algılama**: Telefon MTP modunda bağlı ancak USB Hata Ayıklama (ADB) kapalıysa otomatik uyarı bandı gösterir ve adım adım nasıl açılacağını tarif eder.
- **Güvenlik Kalkanı (`SafetyGuard`)**:
  - `efs`, `nvram`, `nvdata`, `nvcfg`, `protect1`, `protect2`, `persist`, `preloader`, `xbl`, `xbl_config`, `abl`, `modem`, `modemst1`, `modemst2`, `fsg`, `fsc`, `boot`, `vbmeta`, `dtbo`, `super` gibi kritik bölümlere `erase` / `flash` işlemlerini **kesin olarak engeller**.
  - Her yazma/yeniden başlatma işlemi öncesi komut önizleme ve risk seviyesi (`DÜŞÜK`, `ORTA`, `YÜKSEK`, `ENGELLENDİ`) onay penceresi açar.
  - Sol alttaki `LIVE` / `DRY` anahtarı ile **Güvenli Simülasyon (Dry-Run)** modunda komutları cihaza dokunmadan test edebilirsiniz.
- **Resmî Araçlar & Sıfır Şüpheli Sürücü**: Yalnızca sisteminizdeki resmî Android SDK `adb.exe` / `fastboot.exe` araçlarını kullanır; güvensiz/imzasız sürücü veya crackli binary içermez.

---

## Yasal Uyarı (IMEI / Baseband)

**5809 Sayılı Elektronik Haberleşme Kanunu** ve ilgili uluslararası mevzuat gereği IMEI değiştirme, klonlama veya yazma işlemleri yasa dışıdır. **OpenDFT** hiçbir şekilde IMEI yazma/değiştirme özelliği içermez; `Baseband / IMEI (Yasal)` sekmesi yalnızca cihazın baseband/modem sağlığını **salt okunur** olarak denetler.

---

## Derleme ve Test (Windows)

Windows üzerinde dahili `.NET Framework 4.x (csc.exe)` ile hiçbir ek SDK kurmadan tek komutta derlenir ve test edilir:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Çıktılar:
- `release\OpenDFT.exe` (Tek parça bağımsız Windows uygulaması)
- `tests\OpenDFT.Tests.exe` (`SafetyGuard` ve `OutputParsers` birim testleri)
