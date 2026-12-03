# PC Manager

Birbirinden bağımsız beş modülü olan, x64 Windows için taşınabilir masaüstü uygulaması. WPF yalnızca arayüzü çalıştırır; Rust arka ucu Windows IP Helper, USB hub API’leri ve Ethernet için Windows’un PowerShell/WMI katmanını kullanır. Mevcut Keysight Multitool arşivi ve kaynakları değiştirilmez.

## Çalıştırma

Paketin `portable` klasörünü yazılabilir bir yere çıkar ve `PCManager.exe` dosyasını aç. İki EXE aynı klasörde kalmalı. **.NET Framework 4.8** Windows’ta bulunmalı; uygulama kurulum yapmaz. Program normal yetkiyle açılır; yalnızca ağ ayarında ve USB sıfırlamada Windows yönetici onayı istenir. Uygulama içi ayarlar aynı klasörde, Ethernet yedekleri bilgisayara ve adaptöre göre ayrı JSON dosyalarında tutulur.

| Modül | Kullanım |
| --- | --- |
| **Ethernet** | Fiziksel adaptörü seç, IPv4/maskeyi, ağ geçidini ve özel IPv4 DNS’i düzenle veya DHCP’yi seç. Uygulama önce JSON yedeğini alır. Başarısız işlemde geri alma denenir; önceki yedek elle de geri yüklenebilir. Mevcut çoklu IPv4/ağ geçidi veya IPv6 özel DNS gibi güvenle korunamayan yapılandırmalar değiştirilmez. |
| **Cihaz izleme** | İsim, IPv4 ve isteğe bağlı MAC ile cihaz ekle. Seçili cihaza dört ping gönder veya listedeki cihazları aynı anda izle. MAC yalnızca uygun yerel ağda doğrulanır. Ping yanıtı gelmemesi cihazın kapalı olduğunu kanıtlamaz. |
| **USB Portları** | Fiziksel hub ve portları, boş/dolu durumunu, bağlı cihazın adını (okunabiliyorsa) ve VID:PID değerini gösterir. Liste iki saniyede bir yenilenir. Yalnızca baştan sona USB video sınıfı olarak doğrulanabilen aygıtlarda port sıfırlaması denenebilir; giriş, depolama ve bilinmeyen aygıtlara dokunulmaz. Bağımsız port açma/kapatma uygulanmaz. |
| **Karşılaştırma** | Klasörleri göreli yol ve son değişiklik tarihine göre listele; yeni tarih yeşil, eski kırmızı gösterilir. İki dosyayı içerik ve hex düzeyinde karşılaştır. |
| **Keysight simülatörü** | Üç cihaz türünden 21 model arasından birini seçer ve tek TCP adresinde sunar. Varsayılan `127.0.0.1:5025`. Aynı IP/portu koruyarak model değiştirmek için sunucuyu durdur, modeli değiştir ve tekrar başlat. |

## Arayüz ve dosya seçimi

Windows 10/11’de **Modern tema** araçları solda ve geçerli ekranın başlığını üstte gösterir. Sağ üstte **Klasik tema** da seçilebilir; yüksek karşıtlık açıkken sistem görünümü korunur.

Tek tek dosya karşılaştırmak için **Karşılaştırma → Dosyalar / Hex** ekranını aç. **A dosyasını seç…** ile referansı, **B dosyasını seç…** ile ikinci dosyayı seç. İstersen Dosya Gezgini’nden her kutuya bir dosya sürükle. **İçeriği karşılaştır** düğmesiyle sonucu al; .bin için **Hex** görünümü açılır. A ve B’nin eski/yeni sırasına uyması gerekmez.

## Klasör, dosya ve hex karşılaştırması

- **Klasörler:** A/B köklerinin altındaki dosya ve klasörleri göreli yola göre eşleştirir. Son değişiklik tarihi en yeni olandan eskiye sıralanır. Eşit tarihler nötr kalır; tek tarafta olanlar ayrı işaretlenir. Eşit tarih eşit içerik demek değildir. Arama göreli yolu, durum filtresi seçilen fark türünü gösterir. Sembolik bağlantı ve junction hedefleri taranmaz; erişilemeyen alanlar raporlanır.
- **Dosyalar / Hex:** İki dosyayı seç veya klasör tablosundan eşleşen dosyaları aç. Tarihlerden bağımsız olarak tüm baytlar akış halinde karşılaştırılır. İlk farkın adresi ve farklı bayt konumu sayısı gösterilir. Desteklenen küçük UTF-8/UTF-16 BOM’lu metinlerde A’dan silinen satırlar ve B’ye eklenen satırlar listelenir. Büyük metinlerde veya tanınmayan kodlamalarda bayt karşılaştırması yine tamamlanır.
- **Hex:** .bin varsayılan olarak hex görünümünü açar. İlk 16 farklı satırı gösterir; «Adrese git» ile istenen bölgeden başlayarak 256 bayt okunabilir. ^ aynı adresteki farklı baytı, -- o tarafta bayt olmadığını gösterir. Arama görüntülenen satırları/adresleri filtreler; tüm dosyayı bir hex kalıbı için taramaz. Bu araç salt okunurdur; dosya değiştirme veya birleştirme yapmaz.

## Keysight SCPI

- PC Manager kapanınca sunucu arka planda kalır. Durması için **Sunucuyu durdur**’u kullan; oturum kapanır veya bilgisayar yeniden başlarsa süreç kalıcı olmaz.
- Uygulama gerçek cihaza komut göndermez; frekans, seviye, çıktı durumu ve grafik verisi simülasyondur. Gerçek seri numarası kullanılmaz.
- Komutları satır sonu (LF veya CRLF) ile gönder. Genel: `*IDN?`, `*OPC?`, `*RST`, `*CLS`, `SYST:ERR?`. Ağ analizörü: `SENS:SWE:POIN 101`, `CALC:DATA? SDATA`. Spektrum: `FREQ:CENT 1e9`, `FREQ:SPAN 2e7`, `TRAC:DATA? TRACE1`. Jeneratör: `FREQ 1e9`, `POW -20`, `OUTP ON`, `OUTP?`. Tüm Keysight komut kümesini ve ikili grafik bloklarını taklit etmez.
- Yerel bağlantı örneği: `TCPIP0::127.0.0.1::5025::SOCKET`. Başka bir bilgisayar için yalnızca güvenilen bir ağdaki kendi yerel IPv4 adresini kullan. Ham TCP SCPI oturumu şifrelenmez ve giriş istemez; sunucuyu internete açma. Uygulama güvenlik duvarını veya Windows IP ayarını otomatik değiştirmez.

## Derleme ve doğrulama

Windows 10/11 geliştirme bilgisayarında Rust **1.77.2** (Windows 7 hedefi için), Visual Studio C++ Build Tools, .NET SDK ve .NET Framework 4.8 targeting pack ile `./build.ps1` çalıştır. Sonuç `portable/` içine çıkar.

| Sistem | Hedef ve sınırlama |
| --- | --- |
| Windows 7 SP1 x64 | .NET 4.8 gerekir, klasik tema. USB port listeleme hedeflenir; Windows, hub port sıfırlama isteğini bu sürümde desteklemez. |
| Windows 8.1 x64 | .NET 4.8 gerekir, klasik tema. USB sıfırlama sürücüye bağlı. |
| Windows 10/11 x64 | .NET 4.8 ve uygun sürücü gerekir. Modern görünüm varsayılan, tema elle değiştirilebilir. |

Bu paket için Rust Windows hedefi ve C#/.NET 4.8 derlemesi yapıldı; IPv4 maske/MAC, USB güvenlik filtresi, SCPI/TCP, özyinelemeli klasör okuma, metin farkı ve ikili bayt karşılaştırması testleri çalıştırıldı. Windows donanımı üzerinde WPF açılışı, DHCP/geri yükleme, fiziksel USB reset ve pencere kapandıktan sonra Windows alt süreç davranışı fiilen test edilmedi. Windows 7/8.1 desteği doğrulanmış uyumluluk vaadi değildir.

Windows’ta hızlı doğrulama: yönetici olmadan aç; bağlı bir cihazda dört ping dene; klavye ve depolamada USB sıfırlamanın kapalı olduğunu kontrol et; boşta bir Ethernet kartında DHCP/statik/yedekten dönmeyi dene; SCPI’yi başlat, pencereyi kapat ve tekrar `*IDN?` gönder; pencereyi tekrar açıp sunucuyu durdur.
