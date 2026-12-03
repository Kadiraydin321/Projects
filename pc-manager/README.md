# PC Manager v0.7.3

Sekiz modüllü, 64 bit Windows aracı. Arayüz WPF, uygulama ve arka plan işlemleri C#/.NET Framework 4.8. Rust, ayrı arka uç EXE’si ve çalışma zamanında PowerShell gerektirmez.

## Kurulum

- **Setup:** ZIP’i çıkar, **PC-Manager-v0.7.3-Setup-x64.exe** dosyasını aç. Kurulum Program Files’a yazar ve Başlat menüsüne kısayol ekler. Önce mevcut PC Manager’ı ve Keysight sunucusunu kapat. Güncelleme eski arka uç EXE’sini kaldırır, kullanıcı ayarlarını ve mevcut yedekleri silmez.
- **Taşınabilir:** Portable ZIP’ini yazılabilir bir klasöre çıkar ve **portable/PCManager.exe** dosyasını aç. Aynı EXE, gerektiğinde yönetici işlemini veya Keysight arka plan işçisini başlatır. Ayarlar taşınabilir klasörde ya da kurulu sürümde kullanıcıya ait Yerel Uygulama Verileri altında.
- x64 Windows ve .NET Framework 4.8+ gereklidir. Kurulum imzasızdır. Windows 7 SP1/8.1 eski Windows hedefleri olarak kalır; bu sürümlerde çalışma doğrulanmadı. Adaptör sürücüsü ve bağlantı türü bazı işlemleri kısıtlayabilir.

| Bölüm | Davranış |
| --- | --- |
| **Genel bakış** | Bilgisayar ve oturum adı, etkin IPv4/IPv6 adresleri, yerel RDP durumu, yönetici izni, işlemci/RAM kullanımı ve yerel sabit disk doluluğu. |
| **Ethernet** | DHCP, manuel tekli ve manuel çoklu IPv4 modları var. Windows’a kayıtlı IPv4/maskeler ve varsayılan ağ geçidi, anlık etkin adreslerden ayrı gösterilir. Yeni statik adresin alt ağ maskesi varsayılan olarak **255.255.255.0**’dır. Özel DNS ayarı kaldırıldı; uygulama DNS yazmaz. Bağlantı hızı/dupleks seçenekleri sürücüden okunur. Ağ değişikliği bağlantıyı geçici olarak kesebilir ve yönetici izni gerektirir. |
| **Cihaz izleme** | Üstte kayıtlı/yanıt veren/yanıt vermeyen sayıları; listede hızlı arama ve son ölçüm saati var. Her cihazın yanında işlem için bir kutu var. **Hepsini seç** ve **Seçimi kaldır** bu kutuları değiştirir. **Ping’i durdur / başlat** sürekli izlemeyi yönetir; açıkken kayıtlı ve yeni eklenen cihazlar izlenir. Durdurma durumu kaydedilir. Satır kutuları dört ping ve silme içindir; durdurulmuşken manuel ping de gönderilmez. Ping yanıtının olmaması, cihazın kapalı olduğunu kanıtlamaz. |
| **USB Portları** | Yalnızca bağlı aygıtlar, kısa Hub - Port değeri ve Windows aygıt adıyla listelenir. Arama ile bu değerler veya VID:PID hızlıca süzülebilir. Güvenle eşleşen video/görüntüleme ve yazıcı aygıtları devre dışı bırakılıp tekrar etkinleştirilebilir. Bu, port elektriğini kesmez. Uygun video aygıtları sıfırlanabilir; depolama, giriş aygıtları, hub’lar ve belirlenemeyen aygıtlar korunur. |
| **COM Portları** | Windows’un gördüğü fiziksel veya sanal seri portları ve bağlanma/ayrılma olaylarını gösterir. Seri porta bağlanmaz ve bayt okumaz. Uzak donanımın fiziksel bağlantısını bazı sürücüler Windows’a bildirmez; olaylar Windows’un port durumunu yansıtır. NPort Administrator için yerel kurulum/ayar konumlarında okunabilir INI otomatik aranır. Yalnızca açıkça eşleşen COM/IP kayıtları alınır. Yalnızca yapılandırmada bulunan bir COM, Windows’ta bağlı gibi gösterilmez. Kaynak bulunamazsa **NPort eşlemesini aç…** ile uygun INI veya **COM Mapping → Export COM Mapping** çıktısını seç. |
| **Keysight simülatörü** | 21 model arasından farklı IP:port çiftleriyle birden fazla profil oluştur. Her satırı ayrı başlat/durdur; seçili sunucunun gelen SCPI komutları ve giden yanıtlarını, istemci ve simülatör adresleriyle canlı izle. *IDN? testi ve IP:Port ve VISA kopyalama var. Sunucular pencere kapanınca devam eder; oturum kapanışı veya yeniden başlatmadan sonra yeniden başlatılmaları gerekir. |
| **Karşılaştırma** | Klasör görünümünde tarih biçimi **gg.aa.yyyy - ss:dd**. Eşleşen bir dosya çifti seçilip tablo üstündeki düğmeyle Beyond Compare 4/3 açılır; bulunamazsa iç karşılaştırıcı kullanılır. İç araçta eşit satırlar da gösterilir, yalnızca farklara odaklanmak isteğe bağlıdır. Dosyaların kendisi değiştirilmez. |
| **Ağ paylaşımı** | Aynı yerel IPv4 ağında yayını açık PC Manager alıcılarını bulur. Dosya gönderimi şifreli ve alıcı onaylıdır; uzak bilgisayarda dosya tarama veya otomatik kabul yoktur. |

## Cihaz paketleri ve IPv4 şablonları

- **Cihaz izleme → Cihaz paketi içe aktar…** ile bir JSON paketi seç. Eklemeden önce sayıları görürsün. Mevcut cihazlar değişmez; yeni cihazlar işaretlenmez. Ping açıksa, onaydan sonra yeni satırlar da ölçülür.
- Kendi listen ve şablonların için **Cihaz paketi dışa aktar…** seçeneğini kullan. Paket cihaz adı, IP, isteğe bağlı MAC ve şablonları içerir; paylaşmadan önce bu bilgilerin kime gideceğini kontrol et.
- **IPv4 şablonları** bölümünde bir ad ve biçim gir: örneğin `192.168.x.x` veya `10.x.20.x`. **Şablonu kaydet**. Cihaz eklerken şablonu seç; sadece adresin üzerinde kutu olarak görünen `x` yerlerini doldur ve **Ekle**’ye bas. Örneğin `192.168.1.x` şablonunda ekranda `192.168.1.` ve tek bir kutu görürsün. **Elle IPv4 gir** seçeneği olduğu gibi durur.

`ornek-cihaz-paketi.json` arşivdeki kurgu örneğidir. İçindeki cihaz IP’sini kendi adresinle değiştirerek kullanabilirsin.

## Ağ paylaşımı

İki bilgisayar aynı ağda olsun ve ikisinde de PC Manager açık kalsın.

1. **Alıcı:** Ağ paylaşımı → **Al** → **Alımı aç**. Davet kodunu gönderene ver.
2. **Gönderen:** **Gönder** ekranına dosyayı bırak veya **Dosya seç…** ile ekle. **Yakındaki cihazlar** bölümünde alıcının kartına tıkla. Kodu yapıştırıp **Gönder** de.
3. **Alıcı:** Açılan istekte **Kabul et**. Dosya **Al** ekranında gösterilen klasöre gelir.

Cihaz listede yoksa **Yenile** ya da **IP adresiyle gönder** seçeneğini kullan. Gerekli IP adresi alıcının **Al** ekranında görünür.

Aktarım PC Manager bilgisayarları arasında, aynı özel veya bağlantı-yerel IPv4 alt ağında gerçekleşir. Üst sınır dosya başına 20 GB; her seferinde tek dosya gönderilir. TLS 1.2, oturuma özel davet kodu ve SHA-256 bütünlük kontrolü kullanılır. Bu özellikte LocalSend ile protokol uyumluluğu yoktur. TCP 49731 aktarım, UDP 49732 keşif içindir. Windows izin isterse sadece güvendiğiniz özel ağda izin verin. Kurum ağı veya misafir Wi‑Fi istemcileri birbirinden yalıtıyorsa erişim olmayabilir. Uygulama paylaşım için güvenlik duvarı kurallarını değiştirmez.

## Arayüz

Sağ üstte **Açık tema** ve **Koyu tema** var. Sol menü her ikisinde de aynı. Yüksek karşıtlık açıkken sistem renklerine öncelik verilir.

## Yönetici izni

Temanın yanındaki **Yönetici izni iste** düğmesi Windows’un normal UAC onayını açar. Onaydan sonra, bu pencere kapanana kadar Ethernet ve USB yönetim düğmeleri için tekrar UAC istenmez. **(Yönetici)** etiketi bu işlemleri gösterir; her işlemin kendi onayı korunur. Yalnızca gerekli işlemleri yapan PC Manager yardımcı süreci yükseltilir. Ana pencere, Keysight ve harici karşılaştırma uygulamaları bununla birlikte yönetici olarak başlatılmaz. Düğmeyi kullanmazsan Windows gereken işlemlerde ayrı ayrı izin ister.

Hız/dupleks değeri seçilen adaptörün kimliği doğrulandıktan sonra uygulanır. Adaptör geçici olarak devre dışı bırakılırsa Windows’tan tekrar bulunur. İşlem bağlantıyı kısa süre kesebilir.

## Dashboard

**Genel bakış**, Windows’u özetler. Uzak Masaüstü (RDP) göstergesi Windows ayarını ve yerel TCP dinleme durumunu gösterir; başka bir bilgisayarın gerçekten bağlanabildiğini veya kullanıcının oturum açma yetkisini doğrulamaz. IP alanı salt okunurdur. Disk göstergesi boş alanı/doluluğu gösterir, disk trafiğini ölçmez.

Windows Güvenlik Duvarı düğmesi sadece **Özel ağ** profilini değiştirir. Genel ve etki alanı profillerine dokunmaz. Kapatmak ayrıca onay ister; Windows izni veya kurum politikası engellerse uyarı gösterilir. Ağ paylaşımı için güvenlik duvarını kapatmayın.

## Karşılaştırma

Klasörlerde göreli yol ve değişiklik tarihi karşılaştırılır; eşit tarih eşit içerik demek değildir. Beyond Compare araması önce Windows kaydı ve kurulum konumlarını, ardından yerel sabit diskleri dener. Hızlı aramada sonuç yoksa iç karşılaştırıcı açılır ve yerel arama arka planda devam eder; ağ sürücüleri ve bağlantı hedefleri otomatik taranmaz. Korumasız konumlar veya eski doğrulanamayan kurulumlar çalıştırılmadan önce onay ister. Bir dosya çiftini seçerek içeriği karşılaştırabilir veya **Dosyalar / Hex** sayfasından iki dosyayı tek tek açabilir ya da ikisini birlikte sürükleyebilirsin. Tek tek bırakırken A/B kutuları hedefi belirler. Dosya özellikleri A/B için ayrı gösterilir. **Klasörler** sekmesinde klasörleri tek tek veya çift olarak kutulara sürükle ya da **Klasör seç** ile açılan Windows penceresinin adres çubuğuna bir klasör yolu (ör. `C:\Test` ya da `\\sunucu\paylasim`) yapıştır. Metinde eşit, eklenen ve silinen satırlar; ikili dosyalarda hex adresleri ve bayt farkları görülür. Büyük dosyalar sayfalı görüntülenebilir. Klasör karşılaştırması sembolik bağlantı/junction hedeflerini gezmez.

## Keysight SCPI

**Yeni sunucu** ile model/IP/port kaydet, ardından satırdaki **Başlat** düğmesini kullan. Aynı IP’de birden fazla model için her profile farklı TCP portu ver (ör. 5025 ve 5026). Varsayılan adres **127.0.0.1:5025** (yalnızca bu bilgisayar). Örneğin 127.0.0.3:5025 dinleyen simülatöre yerel bir istemci 127.0.0.1 ile bağlanabilir. Bu beklenen davranış; komutun doğru modele ulaştığını hedef IP/port ve *IDN? yanıtı doğrular. Listeden bir sunucu seçip **IP:Port kopyala** veya **VISA adresini kopyala** düğmesine bas. Sunucu duruyorsa kayıtlı adres kopyalanır. Başka bir bilgisayardan bağlanmak için sunucunun LAN IPv4 adresini kullan; 127 ile başlayan adresler yereldir. Gerçek cihaz veya RF çıkışı kontrol edilmez. ASCII SCPI komutlarını LF/CRLF ile gönder: *IDN?, *OPC?, SYST:ERR?; ağ analizöründe CALC:DATA? SDATA, spektrumda TRAC:DATA? TRACE1, jeneratörde FREQ, POW ve OUTP. Ham TCP oturumu şifrelemeli değildir; sunucuyu internete açma. Uygulama güvenlik duvarını değiştirmez. Mesaj görünümü seçili profilin yerel ve sınırlı yakın geçmişidir; çok uzun yanıtlar kısaltılır.

### Sadece IP ile bağlantı

1. Sunucu profilinde **Aktif yerel IP seç** listesinden PC’ye atanmış bir adresi seç (aynı PC için 127.0.0.1 kullanılabilir). Varsayılan port seçeneğini açık bırak ve sunucuyu başlat.
2. **IP ile doğrudan bağlantı** bölümüne yalnız IP’yi gir. PC Manager TCP 5025’e bağlanır, *IDN? ile PC Manager simülatörünü tanır ve yanıt veren modeli gösterir. Dilersen aynı oturumdan başka bir SCPI sorgusu gönder.
3. Birden fazla modeli yalnız IP ile ayırmak için her sunucuya farklı aktif IPv4 adresi ver; her biri aynı 5025 portunu kullanabilir. Aynı IP üzerinde birden fazla sunucu gerekiyorsa farklı port ve IP:Port/VISA adresi gerekir.

Paneldeki bağlantı ham TCP’dir; VISA Socket adresleri de aynı şekilde çalışır. Connection Expert gibi harici istemcilerde protokol otomatik olarak VXI-11 seçilirse **Socket** olarak değiştir. Uygulama IP atamaz ve güvenlik duvarını değiştirmez. 127.x.x.x yalnızca sunucunun kendi bilgisayarında çalışır.

## Derleme

Bir Windows geliştirme bilgisayarında .NET SDK ve .NET Framework 4.8 hedefleme paketini kur, ardından **build.ps1** çalıştır. Tek uygulama dosyası **portable/PCManager.exe**’dir. NSIS 3.x kuruluysa **build-setup.ps1** ile Windows kurulumunu üret. Yeni modüller **ui/Workspace.cs** içindeki modül kaydına eklenir; harici DLL otomatik yüklenmez.

Ağ aktarımı testleri .NET 8 ile `dotnet run --project tests/LanShareSmoke`, cihaz paketi testleri `dotnet run --project tests/DevicePackageTests.csproj -- examples/ornek-cihaz-paketi.json` komutuyla çalışır. Windows Güvenlik Duvarı, WPF ve COM aygıtları için canlı deneme ayrıca gerekir.


## Windows’ta ilk deneme

1. Ethernet’i boşta bir ağ kartında aç. Kablo çıkınca Kayıtlı IPv4’ün korunduğunu, Anlık IPv4’ün ayrı değiştiğini kontrol et. Manuel Tekli veya Manuel Çoklu modunu seç; varsayılan maske 255.255.255.0. Hız değişikliği bağlantıyı kısa süre kesebilir.
2. USB ve COM için deneme aygıtı tak/çıkar. USB’de boş satır olmamalı; COM olay akışında Windows’un gördüğü değişiklik görünmeli.
3. İki Keysight profilini 127.0.0.1:5025 ve :5026’da başlat, her birine *IDN? gönder. Birini durdurunca diğeri cevap vermeye devam etmeli. Pencereyi kapatıp açınca durumlar yeniden okunur.
4. Aynı tarihli iki örnek dosyayı karşılaştır. .bin dosyalarının eşit satırları da görünür; klasör tablosundaki düğme varsa Beyond Compare 4/3’ü açar.

5. Karşılaştırmada iki dosyayı birlikte bırak, iki bilgi kartını kontrol et. Klasör seçicide bir yerel yol ve varsa izninin olduğu bir UNC yolunu adres çubuğuna yapıştır.
6. İki bilgisayarda özel ağ paylaşımını başlat ve küçük bir deneme dosyası gönder. İlk isteği reddet, ikinciyi kabul et. Aynı adlı dosyayı tekrar gönderdiğinde ilki korunmalı.
7. Dashboard’u aç; CPU’nun ikinci ölçümle dolduğunu, aktif IP’lerin düzenlenemediğini ve RDP ifadesinin yerel durumu yansıttığını kontrol et.
