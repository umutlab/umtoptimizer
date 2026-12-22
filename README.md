<div align="center">

<img src="src/UMToptimizer/Assets/UMToptimizer.svg" alt="UMToptimizer simgesi" width="88">

# UMToptimizer

**Windows ve Android (ADB) için açık kaynak optimizasyon kontrol merkezi.**

[![Sürüm](https://img.shields.io/github/v/release/umutlab/umtoptimizer?label=s%C3%BCr%C3%BCm)](https://github.com/umutlab/umtoptimizer/releases/latest)
[![Derleme](https://github.com/umutlab/umtoptimizer/actions/workflows/build.yml/badge.svg)](https://github.com/umutlab/umtoptimizer/actions/workflows/build.yml)
[![Lisans: MIT](https://img.shields.io/badge/lisans-MIT-blue)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D4)

[**İndir**](https://github.com/umutlab/umtoptimizer/releases/latest) · [Web sitesi](https://umtoptimizer.vercel.app/) · [Sürüm geçmişi](#sürüm-geçmişi)

</div>

> [!WARNING]
> Bu araç sistem ayarlarını değiştirir. Her uygulamadan önce otomatik yedek alır ve tek tıkla geri yükleme sunar; yine de **Agresif** Windows profili bazı uygulamaları kaldırır (geri yükleme bunları winget/Microsoft Store ile yeniden kurar). Uygulamadan önce profil açıklamalarını okuyun.

<p align="center">
  <img src="docs/screenshots/01-genel-bakis.png" alt="Genel bakış sayfası: Windows, Android ve Yedekler kartları" width="860">
</p>

| Windows profilleri | Android (ADB) profilleri |
|---|---|
| ![Windows sayfası: Standart ve Agresif profiller, riskler ve seçenekler](docs/screenshots/02-windows.png) | ![Android sayfası: cihaz seçimi ve ADB profilleri](docs/screenshots/03-android.png) |
| **Debloat (Android)** | **Geri yükleme** |
| ![Debloat sayfası: paket tarama ve güvenlik düzeyleri](docs/screenshots/04-debloat.png) | ![Geri yükleme sayfası: Windows ve Android yedekleri](docs/screenshots/05-geri-yukleme.png) |

## İçindekiler

- [Kurulum](#kurulum)
- [Özellikler](#özellikler)
- [Kullanım](#kullanım)
- [Windows profilleri](#windows-profilleri)
- [Android profilleri](#android-profilleri)
- [Debloat (Android)](#debloat-android)
- [Geri yükleme](#geri-yükleme)
- [Güvenlik](#güvenlik)
- [Sürüm geçmişi](#sürüm-geçmişi)
- [Bilinen sınırlamalar](#bilinen-sınırlamalar)
- [Yol haritası](#yol-haritası)
- [Geliştirme](#geliştirme)
- [Lisans](#lisans)

## Kurulum

[**Releases**](https://github.com/umutlab/umtoptimizer/releases/latest) sayfasından iki dosyadan birini indirin:

| Dosya | Açıklama |
|---|---|
| `UMToptimizer-Setup-4.3.2.exe` | Kurulum sihirbazı. "Yalnızca benim için" seçilirse yönetici izni istemez. İsteğe bağlı olarak ADB'yi de indirir. |
| `UMToptimizer-4.3.2-portable.exe` | Kurulum gerektirmeyen tek dosya. |

- **Gereksinim:** Windows 10 1809 veya üzeri, x64. .NET kurulu olması gerekmez (self-contained).
- **SmartScreen:** Dosyalar imzalı değildir; "bilinmeyen yayımcı" uyarısında **Ek bilgi → Yine de çalıştır** seçin.
- **Doğrulama:** Sürüm dosyaları bu depodaki kaynaktan GitHub Actions ile derlenir ([release.yml](.github/workflows/release.yml)). İndirdiğiniz dosyanın özetini sürüm notlarındaki SHA-256 değeriyle karşılaştırabilirsiniz:

  ```powershell
  Get-FileHash .\UMToptimizer-4.3.2-portable.exe
  ```

## Özellikler

| Alan | Ne yapar? |
|---|---|
| **Windows** | Gizlilik, telemetri, hizmet ve arayüz ayarlarını iki profille düzenler: **Standart** (önerilen) ve **Agresif**. |
| **Android (ADB)** | Root gerektirmeden 8 hazır profil uygular: Balanced, Extra Boost, Hardware, Lite PS, Power Saving, Qualcomm only, Vulkan, Compile. |
| **Debloat (Android)** | Telefonla gelen gereksiz sistem uygulamalarını kaldırır ve tek tıkla geri getirir; 5.399 paket için güvenlik düzeyi ve açıklama gösterir. |
| **Yedek ve geri yükleme** | Her uygulamadan önce değişecek ayarların **ilk** değerlerini kaydeder; art arda profil uygulansa da tek tıkla ilk hâline döner. |
| **Komut satırı** | Tüm işlemler arayüz olmadan da çalıştırılabilir ([Komut satırı](#komut-satırı)). |

**Arayüz:** Windows 11 Fluent tasarımı, açık/koyu tema ve yüksek karşıtlık desteği, klavye kısayolları (Ctrl+1…5), iptal edilebilir işlemler ve canlı işlem günlüğü.

## Kullanım

1. **Profil seç:** Windows ya da Android sayfasında bir profil seçin. Açıklama, riskler ve Android'de uygulanacak komutların tamamı görünür.
2. **Uygula:** **Profili uygula** düğmesine basın.
   - Windows için yönetici izni (UAC) istenir. İsterseniz önce Sistem Geri Yükleme noktası oluşturulur.
   - Android için telefonda **USB hata ayıklama** açık olmalı ve bilgisayara izin verilmelidir.
3. **Geri al:** Beğenmezseniz **Geri yükleme** sayfasından tek tıkla eski hâline dönün.

## Windows profilleri

| Profil | İçerik | Dikkat |
|---|---|---|
| **Standart** (önerilen) | Chris Titus **WinUtil "Standard"** ön ayarının tamamı: etkinlik geçmişi, tüketici özellikleri, otomatik klasör türü algılama, WPBT, konum, telemetri, Teslim İyileştirme, Disk Temizleme, geçici dosyalar, görev çubuğunda "Görevi sonlandır", geri yükleme noktası sıklığı. Hizmetler (DiagTrack, WerSvc, lfsvc, MapsBroker…) WinUtil değerlerine alınır. | Geçici dosyalar, Disk Temizleme'nin sildikleri (Geri Dönüşüm Kutusu, önceki Windows kurulumu) ve Windows bileşen önbelleği geri getirilemez. DISM, WinUtil'den farklı olarak `/ResetBase` olmadan çalışır (yüklü güncellemeler kaldırılabilir kalır). BitLocker yalnızca ayrıca izin verirseniz kapatılır. |
| **Agresif** | Standart + **WinUtil "Advanced"** ön ayarı (Mağaza araması, klasik sağ tık menüsü, Pencere öğeleri, OneDrive, Windows AI/Recall) + hazırda bekletme, IPv6/Teredo, ayrılmış depolama, Edge/Brave politikaları, isteğe bağlı uygulamalar, Adobe hosts engelleme listesi. | Kaldırılan uygulamalar geri yüklemede winget/Microsoft Store ile, geri yüklemeyi yapan kullanıcı için yeniden kurulur (internet gerekir). Edge kaldırılırken profil (yer imleri, parolalar) silinmez. |

**O&O ShutUp10++:** Windows sayfasındaki **"O&O ShutUp10++ indir ve çalıştır"** düğmesi aracı `https://dl5.oo-software.com/files/ooshutup10/OOSU10.exe` adresinden arka planda indirir, Authenticode imzasının **O&O Software GmbH**'ye ait olduğunu doğrular ve açar. İmza doğrulanamazsa dosya çalıştırılmaz.

**Geri alma (tersine mühendislik):** Uygulamadan önce her kayıt defteri değerinin ilk hâli (yoksa "yoktu" bilgisi), hizmet başlangıç türleri, klasör görünümü veritabanı (`Bags`/`BagMRU`, `.reg` olarak), IPv6 bağlamaları, ayrılmış depolama, Recall ve Defender durumu kaydedilir. Kişisel (HKCU) ayarlar kullanıcıya özel `user-<SID>.json` dosyasında tutulur. Geri yükleme bir adımda bile başarısız olursa yedek silinmez; tekrar denenebilir.

Uzun süren adımlar süre sınırıyla çalışır: Recall kapatma en çok 5, OneDrive/Edge kaldırma 3/5, DISM bileşen temizliği 30 dakika. Süresi dolan adım günlüğe ✗ olarak yazılır ve profil sıradaki adımla devam eder.

## Android profilleri

| Profil | Amaç | Komut |
|---|---|---|
| **Balanced** | Günlük kullanım: pil, uygulama ve performans dengesi | 700 |
| **Extra Boost** | Yüksek performans | 141 |
| **Hardware** | Donanım hızlandırma | 14 |
| **Lite PS** | Hafif güç tasarrufu | 54 |
| **Power Saving** | Güç tasarrufu | 93 |
| **Qualcomm only** | Qualcomm işlemcili cihazlar | 7 |
| **Vulkan** | Vulkan çizim yolu | 11 |
| **Compile** | Uygulamaları önceden derleme (geri yüklemede kurulum hâline sıfırlanır) | 2 |

- Bir profil tek bir ADB oturumunda çalışır. Telefon belirli bir süre hiç yanıt vermezse (normal komutlarda 2 dakika, `pm compile` ile 90 dakika) işlem durdurulur ve uyarı gösterilir; arayüz "meşgul" kalmaz.
- `setprop` ile yazılan ayarlar (`debug.*`) root olmadan **geçicidir**: telefon yeniden başlatılınca sıfırlanır. Uygulama yeniden başlatmayı önerirken bunu ayrıca belirtir.
- Profillerdeki komutların **tamamı** yedeklenir ve geri alınabilir:
  - `settings`, `setprop`, `device_config`: uygulama öncesi değerleri okunup aynen geri yazılır.
  - `cmd power set-mode` (pil tasarrufu) ve `dumpsys deviceidle force-idle`: önceki durum okunur, geri yüklemede o duruma dönülür (`unforce` vb.).
  - `cmd connectivity set-chain3-enabled`: önceki durum `get-chain3-enabled` ile okunur.
  - `cmd looper_stats` ve sabit performans modu: Android bu durumları okumaya izin vermediği için AOSP varsayılanına (açık / kapalı) döndürülür.
  - `pm compile` / `bg-dexopt-job`: geri yüklemede `pm compile --reset -a` ile kurulum hâline döner (uzun sürer, öğrenilmiş derleme profilleri sıfırlanır).
- Okuma eksik dönerse (ayar bölümü boş ya da okunamazsa) hiçbir değişiklik yapılmaz.

**Cihaz algılama:** Telefon takılınca otomatik algılanır. Uygulama `adb track-devices` akışını dinler ve listeyi ayrıca 10 saniyede bir yeniden sorar. Telefon yine de görünmezse **Cihazı bağla** düğmesi listeyi yeniler, gerekirse ADB sunucusunu yeniden başlatır ve sonucu söyler (bağlandı / telefonda izin bekliyor / bulunamadı).

## Debloat (Android)

Kenar çubuğundaki **Debloat (Android)** girişinden (Ctrl+5) ya da Android sayfasındaki **Debloat** düğmesinden açılır.

1. **Paketleri tara:** Cihazdaki sistem uygulamalarını listeler; hiçbir şeyi değiştirmez.
2. **Süz ve seç:** Her paketin bir güvenlik düzeyi vardır. Arama kutusu paket adında ve açıklamada arar.
3. **Seçilenleri kaldır:** Onaydan sonra paketler tek bir ADB oturumunda kaldırılır.
4. **Geri getir:** "Kaldırılmış" görünümü kaldırılmış paketleri listeler. Bu uygulamayla kaldırılanlar tarihleriyle en üstte durur.

| Düzey | Anlamı |
|---|---|
| **Önerilen** | Kaldırılması güvenli, çoğu kullanıcının ihtiyaç duymadığı paketler |
| **Gelişmiş** | Kaldırılabilir ama bazı özellikler çalışmayabilir |
| **Uzman** | Önemli işlevleri bozabilir |
| **Güvensiz** | Telefonun açılmamasına (bootloop) yol açabilir |
| **Listede yok** | Listede bulunmayan, ne işe yaradığı bilinmeyen paket |

**Nasıl çalışır?** Kaldırma `pm uninstall --user 0 <paket>`, geri getirme `cmd package install-existing --user 0 <paket>` komutunu kullanır. Paket yalnızca ana kullanıcıdan kaldırılır; APK sistem bölümünde kaldığı için geri getirilebilir. **Uygulamanın verileri silinir ve geri gelmez.**

**Güvenlik önlemleri**

- Yalnızca sistem paketleri listelenir. Kullanıcının kendi kurduğu uygulamalar kaldırılınca APK da silindiği için geri getirilemez; bu yüzden listeye alınmaz.
- "Görünenleri seç", **Güvensiz** ve **Listede yok** düzeyindeki paketleri toplu seçime almaz; bunlar tek tek işaretlenmelidir.
- Seçimde Uzman, Güvensiz ya da listede olmayan paket varsa onay penceresi telefonun açılmayabileceğini ayrıca uyarır.
- Paket adları cihaza gönderilmeden önce doğrulanır (yalnızca harf, rakam, nokta, alt çizgi). Listede tanınmayan bir düzey en temkinli hâliyle (Güvensiz) kabul edilir.
- Tarama eksik dönerse hiçbir şey gösterilmez; aksi hâlde her paket "kaldırılmış" görünürdü.
- İşlem iptal edilse ya da kablo çıksa bile o ana kadar kaldırılanlar kayda geçer ve liste cihazın gerçek durumundan yeniden okunur.

Paket açıklamaları ve güvenlik düzeyleri [Universal Android Debloater Next Generation](https://github.com/Universal-Debloater-Alliance/universal-android-debloater-next-generation) topluluk listesinden gelir (`uad_lists.json`, 5.399 paket, İngilizce).

## Geri yükleme

- **Windows:** Yedek yalnızca betikteki ayar tablosunda tanımlı kayıt defteri değerlerini ve hizmetleri geri yükleyebilir. Yedekte bulunan başka bir anahtar yazılmaz, atlanır ve günlüğe kaydedilir.
- **Android:** Her cihaz için ayrı yedek tutulur. Geri yükleme için cihaz bağlı ve yetkili olmalıdır. Geri yüklenemeyen ayarlar yedekte kalır (tekrar denenebilir); izin listesine uymayan (kurcalanmış) girdiler günlüğe yazılıp yedekten çıkarılır; güvenle geri yazılamayan gerçek değerler yedekte saklanır.
- **BitLocker:** Profil BitLocker'ı kapattıysa geri yükleme isteğe bağlı olarak yeniden açar. Önce TPM koruyucusu, sonra yeni bir kurtarma anahtarı eklenir. Anahtarın kimliği günlüğe yazılır; anahtarı hemen **Ayarlar → Gizlilik ve güvenlik → Cihaz şifreleme** üzerinden yedekleyin.
- **Geri alınamayanlar:** Silinen geçici dosyalar ve Disk Temizleme'nin sildikleri, Debloat ile silinen uygulama verileri ve O&O ShutUp10++'ın kendi değişiklikleri (onları aracın kendi menüsünden geri alın). Kaldırılan uygulamalar yeniden kurulur; Explorer klasör görünümleri `.reg` yedeğinden geri gelir.
- **Kısmi hatalar:** Profilde bir adım başarısız olursa uygulama sonunda uyarı gösterir (adımlar günlükte ✗ ile işaretlidir). Geri yükleme noktası istenip oluşturulamazsa profil hiç uygulanmaz. Önceki yedek okunamıyorsa da hiçbir ayar değiştirilmez.
- **Önceki sürümlerden yükseltme:** Mevcut yedeğe, bu sürümle tabloya eklenen ayarların (henüz değiştirilmemiş) ilk değerleri eklenir; böylece yeni ayarlar da geri alınabilir.

## Güvenlik

UMToptimizer yönetici yetkisiyle sistem ayarlarına dokunduğu için güvenlik, tasarımın merkezindedir.

| Önlem | Ne sağlar? |
|---|---|
| **Özet doğrulamalı yükseltme** | Yönetici olarak çalışan PowerShell betiği diskten değil **bellekten** çalışır. SHA-256 özeti UAC komut satırına gömülüdür; arada değiştirilmiş betik reddedilir. |
| **Enjeksiyona kapalı argümanlar** | Yol, kullanıcı ve mod değerleri Base64 olarak geçirilir; PowerShell'in Unicode tırnak karakterleriyle komut sokulamaz. Süreçler `ArgumentList` ile başlatılır. |
| **Kullanıcı klasörlerine dokunmayan yönetici** | Yönetici betiği `%TEMP%`, `%LOCALAPPDATA%` gibi kullanıcının yazabildiği klasörlerde dosya işlemi yapmaz. Geçici dosya temizliği kullanıcının kendi yetkisiyle yapılır ve bağlantıları (junction/symlink) takip etmez. |
| **Korunan veri klasörü** | `%ProgramData%\UMToptimizer` klasörünün izinleri her çalıştırmada sıfırlanır. Güvenilmeyen bir sahibe ait yedek "orijinal değer" sayılmaz, karantinaya alınır. |
| **Beyaz listeli geri yükleme** | Kurcalanmış bir yedek bile tablo dışındaki bir kayıt defteri değerini (ör. hizmet `ImagePath`) yazamaz. |
| **Atomik yedek** | Yedek önce geçici dosyaya yazılır, geri okunup doğrulanır, sonra yerine taşınır. Yedek alınamazsa hiçbir ayar değişmez. |
| **Doğrulanan cihaz girdileri** | Cihaz seri numaraları ve paket adları cihaza gitmeden önce doğrulanır; `adb.exe` yalnızca tam yoldan çalıştırılır. |
| **Sınırlı hosts listesi** | Adobe engelleme listesinden yalnızca `0.0.0.0` / `127.0.0.1` satırları ve adında "adobe" geçen alan adları alınır (en çok 5.000 satır); liste ele geçirilse bile ilgisiz siteler engellenemez ya da yönlendirilemez. |
| **Güvenli derleme hattı** | Derleme iş akışı yalnızca okuma yetkisiyle çalışır. Sürüm iş akışı etiketi ortam değişkeni olarak alır. Kullanılan GitHub Actions eylemleri tam commit SHA'sına sabitlenmiştir. |

**Kalan riskler**

- Sürüm dosyaları kod imzalı değildir. `platform-tools` paketi için Google sabit bir özet yayımlamaz (güven HTTPS'e dayanır).
- Adobe engelleme listesi üçüncü taraf bir depodan, sabit bir commit'ten alınır; hosts dosyası sistem ANSI kod sayfasıyla yeniden yazılır.
- O&O ShutUp10++ ve ADB imza denetimi iptal edilmiş sertifikaları reddeder; ancak iptal sunucusuna ulaşılamazsa (çevrimdışı) imza iptal denetimi olmadan kabul edilir.
- Uygulamayı "Yönetici olarak çalıştır" ile açmayın; gerek yoktur. Uygulama yükseltilmiş açılırsa kullanıcının değiştirebildiği dosyalar (ör. `adb.exe` yanındaki DLL'ler, winget) da yönetici yetkisiyle çalışır.
- `%ProgramData%\UMToptimizer` altındaki yedekler bu bilgisayardaki diğer kullanıcılar tarafından okunabilir (değiştirilemez).
- Başka bir yönetici hesabıyla yükseltmede betik kullanıcının kayıt defteri kovanına (`HKEY_USERS\<SID>`) yönetici olarak yazar.
- Aynı kullanıcının yükseltilmemiş ve yükseltilmiş süreçleri arasındaki sınır (UAC) güvenlik sınırı sayılmaz.

Güvenlik açığı bildirmek için [SECURITY.md](SECURITY.md) dosyasına bakın. Katkı için: [CONTRIBUTING.md](CONTRIBUTING.md).

## Sürüm geçmişi

### 4.3.2

Güvenlik ve kararlılık sürümü. Ayrıntılı liste: [docs/release-notes/v4.3.2.md](docs/release-notes/v4.3.2.md).

| Konu | Değişiklik |
|---|---|
| Güvenlik | Yönetici betiği artık ilk iş olarak PowerShell modül yolunu yalnızca Windows'un kendi klasörüne sabitler. Önceden, kullanıcının `Belgeler\WindowsPowerShell\Modules` klasörüne bırakılmış `Split-Path` gibi yerleşik adlı bir modül, UAC onayından sonra yönetici olarak çalışabiliyordu. O&O ShutUp10++ artık kilitlenen dosyanın gerçek yolundan başlatılır; üst klasör bağlantısı değiştirilerek başka bir klasöre yönlendirilemez. |
| Windows geri yükleme | Uygulamalar yeniden kurulurken pencere kapatılırsa ya da internet yoksa kalan uygulamaların listesi artık kaybolmaz; **Geri yükleme** yalnızca kalanları kurmayı yeniden dener. BitLocker zaten açıksa yeniden etkinleştirme denenmez. |
| Android profilleri | Telefon komutların çoğunu reddederse artık yeşil "başarılı" yerine uyarı gösterilir ve yeniden başlatma sorulmaz. |
| ADB indirme | Sunucu yanıt vermeyi bırakırsa 60 saniye sonra durur. |
| Komut satırı | `windows restore` için `--reenable-bitlocker` eklendi; BitLocker önceden açıksa uyarı yazılır. |

### 4.3.1

O&O ShutUp10++ düğmesinin "indirilemedi" hatası düzeltildi. Ayrıntılı liste: [docs/release-notes/v4.3.1.md](docs/release-notes/v4.3.1.md).

| Konu | Değişiklik |
|---|---|
| O&O ShutUp10++ | O&O'nun 75,8 MB'lık yeni sürümü 32 MB indirme sınırına takılıyor ve "İnternet bağlantını kontrol et" diye yanlış hata veriyordu. Sınır 256 MB oldu; dosya yine yalnızca imzası doğrulanırsa çalıştırılır. Sınır aşılırsa artık "dosya beklenenden büyük" yazar. |
| Takılan indirme | Sunucu yanıt vermeyi bırakırsa indirme 60 saniye sonra durur; düğme süresiz takılı kalmaz. |

### 4.3.0

Kararlılık ve güvenlik sürümü; güncelleme bildirimi eklendi. Ayrıntılı liste: [docs/release-notes/v4.3.0.md](docs/release-notes/v4.3.0.md).

| Konu | Değişiklik |
|---|---|
| Android profilleri | Etkisi olmayan satırlar çıkarıldı: sistem özelliği adlarını (`persist.*`, `dalvik.vm.*`…) ayar veritabanına yazan 888 `settings put` satırı (Android bunları okumaz), root olmadan her cihazda reddedilen 3 `setprop persist.*` satırı ve 4 profilde geçen yazım hatalı `debug.sf.gpu_freq_indeks`. Aynı ayara art arda farklı değer yazan satırlardan yalnızca etkili olan (sonuncusu) bırakıldı. Wi-Fi ülke kodunu JP ve operatör kodunu 9999 yapan 9 satır kaldırıldı. Balanced 1.439 yerine 700 komut içerir. |
| Eski yedekler | Profillerden çıkarılan ayarlar eski yedeklerde varsa geri yükleme bunları yine ilk değerine döndürür (`legacy_targets.txt`). |
| Takılan cihaz | Bütün ADB komutlarında sessizlik süresi var; yanıt vermeyen telefon arayüzü süresiz meşgul bırakmaz. Geri yükleme her adımda ilerleme işareti basar. |
| Yeniden başlatma | Android profilinden sonra çıkan yeniden başlatma sorusu, `setprop` ayarlarının sıfırlanacağını söyler. |
| Pencere kapatma | İşlem sürerken pencere kapatılırsa önce sorulur; onaylanırsa işlem düzgünce iptal edilir. |
| Dosyalar | Yedekler diske boşaltılarak ve benzersiz geçici dosyayla yazılır (elektrik kesintisinde boş yedek kalmaz). Bozuk Debloat geçmişi silinmez, `.corrupt-` adıyla kenara alınır. `errors.log` 1 MB'ta döner. |
| Güncelleme bildirimi | Yeni sürüm çıktığında sayfanın üstünde bir şerit çıkar: "İndirme sayfasını aç", "Bu sürümü atla" ya da kapat. Kenar çubuğunda **Güncellemeleri denetle** düğmesi ve **Açılışta denetle** seçeneği var. Uygulama yalnızca GitHub'a tek bir istek gönderir (kişisel bilgi gönderilmez), hiçbir şey indirip çalıştırmaz; yalnızca projenin GitHub sürüm sayfası açılabilir. Bağlantı yarıda koparsa açılışta uyarı çıkmaz; elle denetimde kısa bir hata yazısı görünür. Açılış denetimi sürerken düğmeye basılırsa o denetimin sonucu gösterilir. |
| Güvenlik | O&O ShutUp10++ yönetici olarak açılmadan önce çalıştığı klasör kilitlenir; aynı kullanıcıdaki bir zararlının klasöre DLL bırakıp yönetici hakkı kazanması engellendi. İmzalayan, Windows'un doğruladığı sertifika zincirinden okunur ve iptal edilmiş sertifikalar reddedilir. Zincirin kökü yalnızca yöneticinin değiştirebildiği makine sertifika deposunda olmalıdır: kullanıcının kendi kök deposuna eklenmiş sahte bir kökle imzalanan program çalıştırılmaz. Program, imzası denetlendiği anda kilitlenir; çalıştırılana kadar klasörü başka bir klasörle değiştirilemez. Uygulama yönetici olarak açılmışsa yalnızca Google imzalı `adb.exe` kullanılır. Yönetici olarak çalışan DISM ve Disk Temizleme, kullanıcının `%TEMP%` klasörü yerine korumalı bir geçici klasör kullanır. Yönetici olarak başlatılan süreçlere kod yükletebilen ortam değişkenleri (`COR_*`, `DOTNET_*`, PowerShell modül yolu) aktarılmaz. Durmadan çıktı veren bir cihaz/süreç durdurulur; ProgramData'daki yedek dosyaları boyut sınırıyla okunur. |
| Android / Debloat | İkinci telefon takılınca ya da ADB bir anlığına yanıt vermeyince taranmış paket listesi ve seçimler artık silinmiyor. Güvenlik düzeyi değiştirilince gizlenen seçimler bırakılır (görünmeyen riskli paketler kaldırılmaz). İptal edilen kaldırmadan sonra uzun tarama başlamaz. adb'nin "server version doesn't match" uyarısı listede sahte cihaz olarak görünmez. Çok uzun çıktıda bitiş işaretleri kaybolmaz. Seri numarası `NUL`, `CON`, `COM1` gibi Windows aygıt adı olan bir cihazın yedeği de yazılabilir. Betik `backup.json` dosyasını yazarken uygulama bir anlığına "yedek yok" göstermez. |
| Derleme hattı | Inno Setup 6.7.1'e sabitlendi. Dependabot ve CodeQL eklendi. Derleme hattına uçtan uca test eklendi: Windows profilleri GitHub'ın Windows makinesinde gerçekten uygulanıp geri yüklenir ve tablodaki her değerin ilk hâline döndüğü denetlenir. |

### 4.2.0

Windows profilleri WinUtil ön ayarlarına göre yeniden kuruldu, her değişiklik geri alınabilir oldu, O&O ShutUp10++ düğmesi eklendi ve tam güvenlik / sessiz hata denetimi yapıldı. Ayrıntılı liste: [docs/release-notes/v4.2.0.md](docs/release-notes/v4.2.0.md).

| Konu | Değişiklik |
|---|---|
| Windows profilleri | Standart = WinUtil "Standard" ön ayarının tamamı; Agresif = Standart + WinUtil "Advanced" ve ek ayarlar. |
| Yedek | Kişisel ayarlar kullanıcıya özel dosyada; klasör görünümleri `.reg` (SHA-256 denetimli); Sistem Koruması, geri yükleme noktası sıklığı ve hazırda bekletme de geri alınır. Eski yedeklere yeni ayarların ilk değerleri eklenir. |
| Uygulamalar | Kaldırılanlar geri yüklemede winget / Microsoft Store ile yeniden kurulur; liste kaldırmadan önce yedeğe yazılır. Edge kaldırılırken profil silinmez. |
| Hata bildirimi | Kısmi hatalı uygulama uyarıyla biter (çıkış kodu 5). Bozuk yedek, oluşturulamayan geri yükleme noktası ya da okunamayan ayar varsa hiçbir şey değiştirilmez. Dış programların çıkış kodları denetlenir. |
| O&O ShutUp10++ | Resmî adresten sessiz indirme, Authenticode + yayıncı adı doğrulaması, kilitli dosyadan ve boş klasörden başlatma. |
| Android | Profillerdeki tüm komutlar yedeklenir ve geri alınır; `device_config` okunamazsa profil uygulanmaz; kurcalanmış girdiler yedekten çıkarılır. |
| Güvenlik | Yollar ortam değişkenlerinden alınmaz; veri klasörü yarışsız korunur; `Windows\Temp` temizliği özyinelemesiz; ADB paketindeki tüm dosyalar imza denetimli; `\z` ile satır sonu enjeksiyonu kapatıldı; terminal çıktısı arındırılır. |
| Testler | 196 C# testi, 24 grupluk PowerShell testi; test betiği beklenmeyen hatada başarı bildirmez. |
| Sürüm notları | GitHub sürüm açıklamasındaki Türkçe karakter bozulması giderildi. |

### 4.1.2

Güvenlik ve güvenilirlik sürümü.

| Konu | Değişiklik |
|---|---|
| BitLocker geri yükleme | Önceden yeniden etkinleştirmede üretilen kurtarma parolası kaydedilmeden atılıyordu. Artık TPM koruyucusu ve ayrı bir kurtarma anahtarı eklenir; anahtar kimliği günlüğe yazılır, parolanın kendisi yazılmaz. |
| Balanced profili | Geri alınamayan ya da güvenliği zayıflatan 8 komut çıkarıldı: termal durumu sahte "normal" gösterme, cihaz genelinde Veri Tasarrufu, Samsung GOS verisini silme, uygulama yükleme doğrulamasını kapatma (2), işitme güvenliği ses uyarısını kapatma (2), 5G'yi kapatma. Profil 1.447 yerine 1.439 komut içerir. |
| Pil modu | `cmd power set-mode` değerleri düzeltildi: Extra Boost pil tasarrufunu yanlışlıkla açıyordu (artık `0`), Lite PS ve Power Saving geçersiz `2` değerini kullanıyordu (artık `1`). |
| Agresif profil | Yedekteki Agresif işareti artık adımlardan önce yazılır; profil yarıda kalsa da Teredo geri yüklenir. Eski sürümden kalan yedeklerde hata vermez. |
| Derleme hattı | GitHub Actions eylemleri tam commit SHA'sına sabitlendi. |
| Kaynak kod | Kaynaktaki açıklama yorumları kaldırıldı; önemli tasarım kararları README'deki [Tasarım notları](#tasarım-notları) bölümüne taşındı. |

### 4.1.1

Windows **Agresif** profili bazı bilgisayarlarda "Ayrılmış depolama" adımından sonra ilerlemiyordu.

| Konu | 4.1.0 | 4.1.1 |
|---|---|---|
| Recall kapatma (DISM) | Bekleyen bir Windows güncellemesi varken süresiz bekleyebiliyordu | En çok 5 dakika; bitmezse durdurulur ve sıradaki adıma geçilir |
| OneDrive / Edge kaldırma | Kaldırıcının arkada bıraktığı süreçler de bekleniyordu | Yalnızca kaldırıcının kendisi beklenir; en çok 3 / 5 dakika |
| DISM bileşen temizliği | Süre sınırı yoktu | En çok 30 dakika |
| Günlük | Uzun adımda ekranda bir önceki satır kalıyordu | Uzun adımlar başlamadan önce "… kaldırılıyor" satırı yazılır |
| `DoSvc` hizmeti | Başlangıç türü değiştiği hâlde hata gösteriliyordu | Hizmetin gerçek durumuna bakılır |

### 4.1.0

| Konu | 4.0.0 | 4.1.0 |
|---|---|---|
| Gereksiz sistem uygulamaları | Kaldırılamıyordu | **Debloat (Android)** sayfası |
| Kaldırılan uygulamayı geri getirme | Yoktu | "Kaldırılmış" görünümünden tek tıkla |
| Paket bilgisi | Yoktu | 5.399 paket için açıklama ve güvenlik düzeyi |
| Cihaz algılama | Akış sessiz kalırsa cihaz görünmüyordu | Akışa ek olarak 10 saniyede bir yoklama |
| Cihaz görünmezse | Uygulamayı yeniden açmak gerekiyordu | **Cihazı bağla** düğmesi |
| Testler | 91 xUnit testi | 120 xUnit testi |

### 4.0.0

Sürüm 3'te her işlem başlar başlamaz **"Object reference not set to an instance of an object"** hatasıyla düşüyordu. Sürüm 4'te arayüz ve çekirdek, kullanıcının karşısına ham hata çıkmaması hedefiyle baştan yazıldı.

| Konu | Sürüm 3 | Sürüm 4 |
|---|---|---|
| Hata gösterimi | Ham .NET iletisiyle `MessageBox` | Sayfa içinde sade bildirim; ayrıntı `errors.log`'a |
| Onay | `MessageBox` | Pencere içi onay katmanı; odak "Vazgeç"te, Esc vazgeçer |
| Çalışan işlem | Durdurulamaz | Android ve ADB indirme için **İptal et** |
| Mimari | Code-behind | MVVM; görünüm modeli testlerle doğrulanır |
| Günlük akışı | Satır başına bir arayüz güncellemesi | Saniyede en çok 10 toplu güncelleme |
| `--serial` | Çalışmıyordu | Çalışır; değer doğrulanır |
| ADB güncelleme | İndirme yarıda kalırsa ADB kayboluyordu | Yeni sürüm doğrulandıktan sonra yer değiştirir |
| Açılış | Ölçülmemişti | İlk açılış ~4 sn, sonrakiler ~1 sn |

Sürüm 4'te ayrıca yönetici betiğinin kullanıcı klasörlerinde dosya silmesi, tırnak karakterleriyle komut enjeksiyonu, veri klasörüne önceden eklenmiş izin kuralları, yarım kalan yedekler ve doğrulanmayan cihaz seri numaraları gibi güvenlik sorunları giderildi (ayrıntı: [Güvenlik](#güvenlik)).

## Bilinen sınırlamalar

- **Android profilleri** gerçek telefonda uçtan uca denenmedi; ayrıştırma, komut üretimi ve arayüz akışı testlerle doğrulandı.
- **Debloat** yalnızca tek bir telefonda (OPPO/ColorOS) elle denendi. Geri getirme Android 8 ve üzerini gerektirir.
- **Güvensiz** düzeydeki bir paketi kaldırmak telefonu açılmaz hâle getirebilir; bu durumda geri getirme yapılamaz.
- **Paket açıklamaları İngilizcedir** ve topluluk listesinden gelir; eksik ya da hatalı olabilir.
- **Windows profillerinin** tam yönetici çalışması ev kullanıcısının Windows 10/11 kurulumunda baştan sona denenmedi. Yedek/uygula/geri yükle mantığı test anahtarlarıyla doğrulanır; ayrıca derleme hattındaki uçtan uca test (`WindowsE2E.Tests.ps1`) profilleri GitHub'ın Windows Server makinesinde uygulayıp geri yükler.
- **Kurulum sihirbazı** derleniyor ancak kurulup elle denenmedi; taşınabilir exe denendi.
- Çalışan bir **Windows** profili arayüzden iptal edilemez (yükseltilmiş süreç yükseltilmemiş uygulamadan durdurulamaz).

## Yol haritası

| Öncelik | İyileştirme |
|---|---|
| Orta | Sürüm dosyalarını imzala (ör. SignPath açık kaynak programı). |
| Orta | Cihaz listesi güncellemelerini sıraya koy; eski liste yenisinin üzerine yazmasın. |
| Orta | Kaldırılan uygulamaları tüm kullanıcılar için yeniden hazırla (şu an yalnızca geri yüklemeyi yapan kullanıcıya kurulur). |

## Geliştirme

### Derleme

```powershell
winget install Microsoft.DotNet.SDK.10 JRSoftware.InnoSetup
.\build.ps1
.\build.ps1 -NoSetup
```

- `.\build.ps1`: test → publish → `dist\UMToptimizer-Setup-4.3.2.exe` + `.sha256`
- `.\build.ps1 -NoSetup`: Inno Setup olmadan test → `publish\UMToptimizer.exe`
- `v1.2.3` biçiminde bir etiket gönderildiğinde GitHub Actions test eder, derler ve sürümü otomatik yayımlar.

### Testler

```powershell
dotnet test tests\UMToptimizer.Tests
powershell -NoProfile -ExecutionPolicy Bypass -File tests\WindowsScript.Tests.ps1
```

| Dosya | Kapsam |
|---|---|
| `CoreTests.cs` | Profil yükleme, `adb devices` ayrıştırma, seri ve paket adı doğrulama, geri alınabilir komut tanıma, ayar çıktısı ayrıştırma, enjeksiyon reddi, bozuk yedek dosyaları, komut satırı, geçici dosya temizliği (junction dahil), betik özeti sabitlemesi, Debloat listesi ve geçmişi |
| `ViewModelTests.cs` | Hata ve uyarı gösterimi, UAC reddi, onay akışı, cihaz yokken düğme durumu, toplu günlük güncellemesi, iptal, geri yükleme koşulları, gerçek pencereyle uçtan uca "Profili uygula" akışı, Debloat süzme/seçim/kaldır/geri getir |
| `WindowsE2E.Tests.ps1` | **Yalnızca CI'da** (sistemi gerçekten değiştirir): Standart ve Agresif profili uygular, geri yükler, tablodaki her kayıt defteri değerini ve hizmeti ilk hâliyle karşılaştırır |
| `WindowsScript.Tests.ps1` | Betiği gerçek sisteme dokunmadan, test anahtarı ve geçici klasörle çalıştırır: yedek → uygula → geri yükle, kurcalanmış yedek, hosts filtresi, günlük yolu, HKCU yönlendirmesi, bağlantı güvenliği, izin sıfırlama, atomik yedek, sahiplik denetimi, süre sınırları |

### Mimari

```
src/UMToptimizer/
  Program.cs                  Argüman yoksa arayüzü, varsa komut satırını başlatır
  App.xaml(.cs)               Fluent tema, ortak stiller, yakalanmamış istisna ağı
  UI/
    MainViewModel.cs          Tüm durum ve eylemler; Backend sınıfı dış dünyaya açılan tek kapı
    MainViewModel.Debloat.cs  Debloat sayfası: tarama, süzme, seçim, kaldırma, geri getirme
    MainWindow.xaml(.cs)      Görünüm
    Mvvm.cs                   Observable, Command, dönüştürücüler
  Core/
    Infra.cs                  Yollar, atomik JSON, hata günlüğü, süreç çalıştırıcı, UserException
    Profiles.cs               Profil kataloğu; Android komutları ilk erişimde yüklenir
    Adb.cs                    adb.exe bulma/kurma, cihaz izleme, yeniden bağlanma
    Android.cs                Tek oturumda uygulama, ilk-değer yedeği, geri yükleme
    Debloat.cs                Paket taraması, kaldırma/geri getirme, cihaz başına geçmiş
    WindowsTweaks.cs          Özet doğrulamalı yükseltilmiş çalıştırma, günlüğü canlı izleme
    AppReinstall.cs           Geri yüklemede kaldırılan uygulamaları winget ile yeniden kurma
    ShutUp10.cs               O&O ShutUp10++ indirme, imza doğrulama, başlatma
    Authenticode.cs           WinVerifyTrust + yayıncı adı denetimi (OOSU10, adb.exe)
    Cli.cs                    Komut satırı
  Resources/
    Windows/UMToptimizer-Windows.ps1   Tablo tabanlı Windows profilleri
    Android/*.bat                      Android profilleri
    Android/uad_lists.json             Debloat paket listesi
tests/                        xUnit ve PowerShell testleri
installer/UMToptimizer.iss    Inno Setup betiği
docs/screenshots/             README ekran görüntüleri
build.ps1                     Test → publish → setup → SHA-256
```

**Hata kuralı:** Kullanıcıya gösterilebilecek beklenen durumlar (cihaz yok, internet yok, izin reddedildi) `UserException` fırlatır ve iletisi olduğu gibi gösterilir. Diğer her istisna beklenmeyendir: ayrıntısı `errors.log`'a yazılır, kullanıcı tek satırlık sade bir bildirim görür.

### Tasarım notları

- **Tek tablo, üç işlem.** Her kayıt defteri ayarı ve hizmet Windows betiğindeki tablolarda bir kez tanımlanır; uygulama, yedek ve geri yükleme aynı tablodan türetilir. Sütunlar: `Seviye (S=Standart, A=Agresif) | Yol | Ad | Değer`. Tür değerden çıkarılır: `[int]` → DWord, `[string]` → String, `[byte[]]` → Binary.
- **Betik parametreleri:** `-Mode Standard|Aggressive|Restore -Yes [-RestorePoint] [-AllowBitLocker] [-ReenableBitLocker] -LogPath … -UserSid …`. Yönetici PowerShell'de parametresiz çalıştırılırsa menü açılır. Testler betiği nokta ile yükler (`. .\UMToptimizer-Windows.ps1`); bu durumda yalnızca fonksiyonlar tanımlanır.
- **`-LogPath`** yalnızca `%ProgramData%\UMToptimizer\logs` altını kabul eder. **`-UserSid`**, yükseltme başka bir yönetici hesabıyla yapıldığında kullanıcı ayarlarının uygulamayı açan kullanıcıya yazılmasını sağlar.
- **Veri klasörü kilitleme:** Bağlantılar hedeflerine dokunmadan kaldırılır; izinler tamamen değiştirilir (SYSTEM ve Administrators tam denetim, Users okuma, kalıtım kapalı). `icacls /grant:r` kullanılmaz, çünkü yalnızca adı geçen hesapları değiştirir ve başkasının eklediği kurallar kalırdı.
- **`Start-Process -Wait` kullanılmaz:** Bu komut programın başlattığı tüm alt süreçleri de bekler. OneDrive/Edge kaldırıcıları arka planda süreç bırakır, DISM ise bekleyen güncelleme varken süresiz bekleyebilir. Dış programlar süre sınırıyla çalıştırılır; süre dolunca süreç ağacı durdurulur.
- **PowerShell değişken adları büyük/küçük harf duyarsızdır:** `$backup` yazmak `$Backup` (dosya yolu) değişkenini ezer; betikte bilinçli olarak farklı adlar kullanılır.
- **Hizmetler:** `sc.exe` önce başlangıç türünü, sonra "gecikmeli başlatma" bayrağını yazar. Korumalı hizmetlerde (DoSvc) ikincisi reddedilse de tür değişmiştir; bu yüzden sonuç hizmetin gerçek durumundan okunur.
- **Sıra önemlidir:** Klasör görünümü önbelleği `FolderType` ayarından önce sıfırlanır. Temizlik en sonda çalışır. Recall için DISM çıkış kodları `0`, `3010` (yeniden başlatma gerekli) ve `0x800F080C` (özellik yok) başarı sayılır.
- **Hosts dosyası** sistem ANSI kod sayfasıyla yazılır ki dosyadaki mevcut Türkçe satırlar bozulmasın.
- **Satır sonları:** `.bat`, `.ps1` ve `.iss` dosyaları CRLF kalmalıdır (cmd ve PowerShell 5.1); `.gitattributes` bunu zorlar.

### Komut satırı

```
UMToptimizer profiles
UMToptimizer windows apply <standard|aggressive> --yes [--restore-point] [--allow-bitlocker]
UMToptimizer windows restore --yes [--reenable-bitlocker]
UMToptimizer android devices
UMToptimizer android preview <profil>
UMToptimizer android apply <profil> [--serial ID] --yes
UMToptimizer android restore [--serial ID] --yes
UMToptimizer android install-adb
```

Sistemi değiştiren her komut `--yes` olmadan çalışmaz; yalnızca ne yapacağını gösterir.

### Veriler nerede tutulur?

| Ne | Nerede |
|---|---|
| Android ilk-değer yedekleri | `%LOCALAPPDATA%\UMToptimizer\android\<seri>.json` |
| Debloat geçmişi | `%LOCALAPPDATA%\UMToptimizer\debloat\<seri>-<özet>.json` |
| Yeniden kurulmayı bekleyen uygulamalar | `%LOCALAPPDATA%\UMToptimizer\pending-reinstall.json` |
| İndirilen ADB | `%LOCALAPPDATA%\UMToptimizer\platform-tools` |
| Android günlükleri, `errors.log` | `%LOCALAPPDATA%\UMToptimizer\logs` |
| Windows yedeği ve günlükleri | `%ProgramData%\UMToptimizer` (yalnızca yöneticiler yazabilir) |

Program kaldırıldığında bu veriler bilerek silinmez; yeniden kurup geri yükleme yapabilirsiniz.

## Lisans

UMToptimizer'ın kendi kodu MIT lisanslıdır; ayrıntılar için [LICENSE](LICENSE).

Debloat paket listesi (`uad_lists.json`) Universal Android Debloater Next Generation projesinden alınmıştır ve **GPL-3.0** lisanslıdır; derlenmiş exe bu listeyi içerir. Kaynak, telif ve dağıtım notu için [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
