# PC Manager v0.6.3

Altı modüllü, 64 bit Windows aracı. Arayüz WPF, uygulama ve arka plan işlemleri C#/.NET Framework 4.8. Rust, ayrı arka uç EXE’si ve çalışma zamanında PowerShell gerektirmez.

## Kurulum

- **Setup:** ZIP’i çıkar, **PC-Manager-v0.6.3-Setup-x64.exe** dosyasını aç. Kurulum Program Files’a yazar ve Başlat menüsüne kısayol ekler. Önce mevcut PC Manager’ı ve Keysight sunucusunu kapat. Güncelleme eski arka uç EXE’sini kaldırır, kullanıcı ayarlarını ve mevcut yedekleri silmez.
- **Taşınabilir:** Portable ZIP’ini yazılabilir bir klasöre çıkar ve **portable/PCManager.exe** dosyasını aç. Aynı EXE, gerektiğinde yönetici işlemini veya Keysight arka plan işçisini başlatır. Ayarlar taşınabilir klasörde ya da kurulu sürümde kullanıcıya ait Yerel Uygulama Verileri altında.
- x64 Windows ve .NET Framework 4.8+ gereklidir. Kurulum imzasızdır. Windows 7 SP1/8.1 eski Windows hedefleri olarak kalır; bu sürümlerde çalışma doğrulanmadı. Adaptör sürücüsü ve bağlantı türü bazı işlemleri kısıtlayabilir.

| Bölüm | Davranış |
| --- | --- |
| **Ethernet** | DHCP, manuel tekli ve manuel çoklu IPv4 modları var. Windows’a kayıtlı IPv4/maskeler ve varsayılan ağ geçidi, anlık etkin adreslerden ayrı gösterilir. Yeni statik adresin alt ağ maskesi varsayılan olarak **255.255.255.0**’dır. Özel DNS ayarı kaldırıldı; uygulama DNS yazmaz. Bağlantı hızı/dupleks seçenekleri sürücüden okunur. Ağ değişikliği bağlantıyı geçici olarak kesebilir ve yönetici izni gerektirir. |
| **Cihaz izleme** | Her cihazın yanında işlem için bir kutu var. **Hepsini seç** ve **Seçimi kaldır** bu kutuları değiştirir. Dört ping, sürekli izleme ve liste silme işaretli cihazlarda çalışır. Ping yanıtının olmaması, cihazın kapalı olduğunu kanıtlamaz. |
| **USB Portları** | Yalnızca bağlı aygıtlar, kısa Hub - Port değeri ve Windows aygıt adıyla listelenir. Güvenle eşleşen video/görüntüleme ve yazıcı aygıtları devre dışı bırakılıp tekrar etkinleştirilebilir. Bu, port elektriğini kesmez. Uygun video aygıtları sıfırlanabilir; depolama, giriş aygıtları, hub’lar ve belirlenemeyen aygıtlar korunur. |
| **COM Portları** | Windows’un gördüğü fiziksel veya sanal seri portları ve bağlanma/ayrılma olaylarını gösterir. Seri porta bağlanmaz ve bayt okumaz. Uzak donanımın fiziksel bağlantısını bazı sürücüler Windows’a bildirmez; olaylar Windows’un port durumunu yansıtır. NPort için Administrator’da COM Mapping → Export COM Mapping ile aldığın metni, COM ekranındaki **NPort eşlemesini aç…** ile aç. Yalnızca aynı satırda doğrulanabilen COM/IP çiftleri bu oturumda gösterilir; eksik veya çelişkili kayıtlarda IP boş kalır. |
| **Keysight simülatörü** | 21 model arasından farklı IP:port çiftleriyle birden fazla profil oluştur. Her satırı ayrı başlat/durdur; seçili sunucunun gelen SCPI komutları ve giden yanıtlarını, istemci ve simülatör adresleriyle canlı izle. *IDN? testi ve IP:Port ve VISA kopyalama var. Sunucular pencere kapanınca devam eder; oturum kapanışı veya yeniden başlatmadan sonra yeniden başlatılmaları gerekir. |
| **Karşılaştırma** | Klasör görünümünde tarih biçimi **gg.aa.yyyy - ss:dd**. Eşleşen bir dosya çifti seçilip tablo üstündeki düğmeyle Beyond Compare 4/3 açılır; bulunamazsa iç karşılaştırıcı kullanılır. İç araçta eşit satırlar da gösterilir, yalnızca farklara odaklanmak isteğe bağlıdır. Dosyaların kendisi değiştirilmez. |

## Arayüz

Sağ üstte **Açık tema** ve **Koyu tema** var. Sol menü her ikisinde de aynı. Yüksek karşıtlık açıkken sistem renklerine öncelik verilir.

## Yönetici izni

Temanın yanındaki **Yönetici izni iste** düğmesi Windows’un normal UAC onayını açar. Onaydan sonra, bu pencere kapanana kadar Ethernet ve USB yönetim düğmeleri için tekrar UAC istenmez. **(Yönetici)** etiketi bu işlemleri gösterir; her işlemin kendi onayı korunur. Yalnızca gerekli işlemleri yapan PC Manager yardımcı süreci yükseltilir. Ana pencere, Keysight ve harici karşılaştırma uygulamaları bununla birlikte yönetici olarak başlatılmaz. Düğmeyi kullanmazsan Windows gereken işlemlerde ayrı ayrı izin ister.

Hız/dupleks değeri seçilen adaptörün kimliği doğrulandıktan sonra uygulanır. Adaptör geçici olarak devre dışı bırakılırsa Windows’tan tekrar bulunur. İşlem bağlantıyı kısa süre kesebilir.

## Karşılaştırma

Klasörlerde göreli yol ve değişiklik tarihi karşılaştırılır; eşit tarih eşit içerik demek değildir. Beyond Compare araması önce Windows kaydı ve kurulum konumlarını, ardından yerel sabit diskleri dener. Hızlı aramada sonuç yoksa iç karşılaştırıcı açılır ve yerel arama arka planda devam eder; ağ sürücüleri ve bağlantı hedefleri otomatik taranmaz. Korumasız konumlar veya eski doğrulanamayan kurulumlar çalıştırılmadan önce onay ister. Bir dosya çiftini seçerek içeriği karşılaştırabilir veya **Dosyalar / Hex** sayfasından iki dosyayı tek tek açabilirsin. Metinde eşit, eklenen ve silinen satırlar; ikili dosyalarda hex adresleri ve bayt farkları görülür. Büyük dosyalar sayfalı görüntülenebilir. Klasör karşılaştırması sembolik bağlantı/junction hedeflerini gezmez.

## Keysight SCPI

**Yeni sunucu** ile model/IP/port kaydet, ardından satırdaki **Başlat** düğmesini kullan. Aynı IP’de birden fazla model için her profile farklı TCP portu ver (ör. 5025 ve 5026). Varsayılan adres **127.0.0.1:5025** (yalnızca bu bilgisayar). Örneğin 127.0.0.3:5025 dinleyen simülatöre yerel bir istemci 127.0.0.1 ile bağlanabilir. Bu beklenen davranış; komutun doğru modele ulaştığını hedef IP/port ve *IDN? yanıtı doğrular. Listeden bir sunucu seçip **IP:Port kopyala** veya **VISA adresini kopyala** düğmesine bas. Sunucu duruyorsa kayıtlı adres kopyalanır. Başka bir bilgisayardan bağlanmak için sunucunun LAN IPv4 adresini kullan; 127 ile başlayan adresler yereldir. Gerçek cihaz veya RF çıkışı kontrol edilmez. ASCII SCPI komutlarını LF/CRLF ile gönder: *IDN?, *OPC?, SYST:ERR?; ağ analizöründe CALC:DATA? SDATA, spektrumda TRAC:DATA? TRACE1, jeneratörde FREQ, POW ve OUTP. Ham TCP oturumu şifrelemeli değildir; sunucuyu internete açma. Uygulama güvenlik duvarını değiştirmez. Mesaj görünümü seçili profilin yerel ve sınırlı yakın geçmişidir; çok uzun yanıtlar kısaltılır.

### Sadece IP ile bağlantı

1. Sunucu profilinde **Aktif yerel IP seç** listesinden PC’ye atanmış bir adresi seç (aynı PC için 127.0.0.1 kullanılabilir). Varsayılan port seçeneğini açık bırak ve sunucuyu başlat.
2. **IP ile doğrudan bağlantı** bölümüne yalnız IP’yi gir. PC Manager TCP 5025’e bağlanır, *IDN? ile PC Manager simülatörünü tanır ve yanıt veren modeli gösterir. Dilersen aynı oturumdan başka bir SCPI sorgusu gönder.
3. Birden fazla modeli yalnız IP ile ayırmak için her sunucuya farklı aktif IPv4 adresi ver; her biri aynı 5025 portunu kullanabilir. Aynı IP üzerinde birden fazla sunucu gerekiyorsa farklı port ve IP:Port/VISA adresi gerekir.

Paneldeki bağlantı ham TCP’dir; VISA Socket adresleri de aynı şekilde çalışır. Connection Expert gibi harici istemcilerde protokol otomatik olarak VXI-11 seçilirse **Socket** olarak değiştir. Uygulama IP atamaz ve güvenlik duvarını değiştirmez. 127.x.x.x yalnızca sunucunun kendi bilgisayarında çalışır.

## Derleme

Bir Windows geliştirme bilgisayarında .NET SDK ve .NET Framework 4.8 hedefleme paketini kur, ardından **build.ps1** çalıştır. Tek uygulama dosyası **portable/PCManager.exe**’dir. NSIS 3.x kuruluysa **build-setup.ps1** ile Windows kurulumunu üret. Yeni modüller **ui/Workspace.cs** içindeki modül kaydına eklenir; harici DLL otomatik yüklenmez.


## Windows’ta ilk deneme

1. Ethernet’i boşta bir ağ kartında aç. Kablo çıkınca Kayıtlı IPv4’ün korunduğunu, Anlık IPv4’ün ayrı değiştiğini kontrol et. Manuel Tekli veya Manuel Çoklu modunu seç; varsayılan maske 255.255.255.0. Hız değişikliği bağlantıyı kısa süre kesebilir.
2. USB ve COM için deneme aygıtı tak/çıkar. USB’de boş satır olmamalı; COM olay akışında Windows’un gördüğü değişiklik görünmeli.
3. İki Keysight profilini 127.0.0.1:5025 ve :5026’da başlat, her birine *IDN? gönder. Birini durdurunca diğeri cevap vermeye devam etmeli. Pencereyi kapatıp açınca durumlar yeniden okunur.
4. Aynı tarihli iki örnek dosyayı karşılaştır. .bin dosyalarının eşit satırları da görünür; klasör tablosundaki düğme varsa Beyond Compare 4/3’ü açar.
