# Müdür v0.7.76

Önceki adı PC Manager. Mevcut ayarlarla, kurulum konumuyla ve eski dosyalarla uyumluluk için `PCManager.exe` ve teknik kimlikler değişmedi. GitHub yedek dalındaki Windows testi yalnızca bilinçli olarak `[windows-check]` işaretli bir kaynak değişikliği gönderildiğinde çalışır.

**Ölçüm grafiği çizdir** menüsü, kayıp ve S-parametre grafiklerini aynı sayfada toplar. Cihazla canlı ölçüm **Kablo kaybı ölçümü** sayfasındadır; sonuç istenirse ayrı çizim sayfasına açılır.

**Klasör boyutu** sonuçlarında bir dosya ya da klasörü seçip açabilir, Windows panosuna dosya olarak kopyalayabilir veya onay vererek silebilirsin. Windows mümkünse Geri Dönüşüm Kutusu’nu kullanır; kalıcı silme uyarıları engellenmez. Sonuçlar dosyaların bildirilen boyutunu gösterir, diskte ayrılan alanı değil.

**Ağ paylaşımı → Dosya al** varsayılan olarak Windows Masaüstü klasörünü kullanır; **Değiştir…** ile başka klasör seçilebilir.

RF Hesaplayıcı’da **Kablo kaybı** sekmesi katalog seçimi, özel dB/m, toplam kayıp ve giriş/çıkış hesabı sağlar. **Serbest uzay kaybı** sekmesi cm/m/km, iki antenin dBi kazancı, ek kayıp ve isteğe bağlı alıcı güç tahminini destekler. Katalog tahminleri modelin belirtilen frekans aralığı dışına taşmaz.

- Cihaz İzleme: IPv4 ve MAC şablonları yan yana. Bir satırı seçip düzenleyerek adı, IPv4’ü veya beklenen MAC’i değiştirebilirsin; mevcut kayıt korunur.
- Cihaz İzleme: kompakt arama ve aynı satırda tablo işlemleri; paralel ping sadece bu sayfa açıkken ve izleme duraklatılmamışken çalışır. Menü kategorileri bağımsız açılır.
- Kablo kaybı: HAROGIC span komutu üretici biçimiyle gönderilir; -104 ile reddedilirse aynı pencere için alternatif denenir ve merkez/span geri okunur. Bağlan, otomatik doğrulanan cihazları tekrar sorgulamaz.
- Canlı kablo kaybı ölçümü tamamlanınca sonuç, uygulama dizininin Kablo Kayıpları klasörüne benzersiz adla XML olarak yazılır. Kurulu sürümde uygulama dizinine yazılamazsa kullanıcı veri klasörü kullanılır. Windows bildirimi ve kayıt klasörünü açma düğmesi vardır.
- Kablo kaybı ölçümü: bağlantı ve tarama ayarları ayrı pencerelerde; ana akış cihaz, referans ve kablo adımlarını gösterir. HAROGIC komut hataları tam komutla bildirilir.
HAROGIC SAStudio4: gerçek cihazda görülen SCPI −104 için merkez frekansı, span ve RBW varsayılan Hz biriminde salt sayı olarak gönderilir. Her ayarın hata yanıtı ayrı kontrol edilir, değerler geri okunur. Diğer üreticilerin komut biçimi ve RF korumaları değişmedi.

**Canlı kablo kaybı:** Hızlı (1), Standart (3, varsayılan) veya Hassas (5) okuma seç. Her noktada RF kapalıyken gürültü, açıkken taşıyıcı ayrı ayrı örneklenir. Kayıp, referans ve kablo taşıyıcı ortancalarının farkıdır. Ölçüm kalitesi en zayıf taşıyıcı ve en yüksek gürültü ile değerlendirilir; eşik altı, kararsız veya geçersiz nokta varsa koşu durur ve uydurma kayıp yazılmaz. Ölçüm kartı minimum/maksimum ve en düşük sinyal payını frekansıyla gösterir. **Ölçüm raporu (CSV)** her noktanın ham okumalarını, ayarları ve cihaz kimliğini içerir. İsteğe bağlı **Referansı kontrol et** adımı ölçüm sonu sapmasını gösterir. 0,5 dB aşılırsa grafik ve XML verilmez; CSV teşhis için kalır. XML biçimi değişmedi. Bu, VNA kalibrasyonu veya ölçüm belirsizliği sertifikası değildir.

Canlı kablo ölçümü ilk referansta da iki cihazın kimliğini tekrar doğrular. Pozitif RF için HAROGIC preamp, sabit giriş zayıflatması ve referans seviyesi RF açılmadan okunur. Yalnız doğrulanmış sabit harici zayıflatmayı hesaba katar; otomatik/iç zayıflatmaya güvenmez. Bu yazılım kontrolü gerçek giriş gücünü ölçmez, kablo düzenini doğrulamaz veya donanım koruması yerine geçmez. Diğer analizörlerde düzenek sınırı elle doğrulanmalıdır.

**Pozitif RF genliği:** 0 dBm üstünde doğrulanmış test düzeneği sınırını yaz. Jeneratör sabit güç modunu, sıfır genlik ofsetini ve istenen seviyeyi doğrulamazsa o noktada RF çıkışı açılmaz. Ayar okuması fiziksel güç ölçümü değildir. **Bağlantı ayarları → Çıkış sınırını oku**, destekleyen Ethernet jeneratörlerinde mevcut frekanstaki sınırı gösterir. Analizörün bilinen üretici giriş sınırları koşullarıyla gösterilir; bilinmeyene sayı verilmez. Mutlak giriş sınırı ölçüm hedefi değildir. Fiziksel cihazla doğrulanmadı.

**Canlı kablo kaybı, yeni Ethernet modelleri (belge ve simüle SCPI ile doğrulandı):**
- Keysight Signal Generator: N5166B, N5173B, N5183B, E8267D.
- Keysight Spectrum Analyzer: N9000A, N9010A, N9020A, N9030A.
- Rohde & Schwarz sinyal jeneratörü: SMA100A, SMA100B.
- Rohde & Schwarz spektrum analizörü: FSVR ailesi, FPL1003, FPL1007, FPL1014, FPL1026.

Fiziksel model/firmware ile çalıştırılmadı. Cihazın SCPI Socket portu 5025 değilse **Adres / SDK…** üzerinden cihazdaki portu gir. Ölçüm öncesinde analizörü spektrum analizine, jeneratörü modülasyonsuz taşıyıcıya ayarla. Mevcut modeller ve RF ayarları korunur.

**Ethernet jeneratörü:** Bağlantı Ayarları’nda doğrulanan son Keysight veya Rohde & Schwarz jeneratörü hatırlanır. Sonraki açılışta model ve seri numarası yeniden doğrulanır; aynı IP’ye başka bir cihaz geldiyse otomatik seçilmez. Başka jeneratör için **Otomatik bul** veya **Adres → Bağlan** kullan. Arka planda sorgu yoktur.

Canlı ölçümde bağlantı penceresi açıldığında yalnızca bir keşif turu yapılır; pencere kapatılırsa iptal edilir. Adaylar yerel SCPI, aynı alt ağdaki Windows komşuları ve cihaz listesi adresleridir. Kimlikten desteklenen rol otomatik seçilir; birden fazla sonuçta seçim yapılır. Vaunix USB için üretici SDK’sı ayrı tutulur ve aynı DLL ile model otomatik tanınabilir.
HTRA: Harogic için yerel 5025 bağlantısı gerektiğinde kurulu HTRA_SCPI hizmeti başlatılır. Yol önbelleğe alınır. SAStudio4 açıkken eski hizmet başlatılmaz; güncel SAStudio4 içinde SCPI etkinleştirilir. Beyond Compare 3/4 başarıyla açıldıktan sonra dosya yolu saklanır ve sonraki açılışta yeniden doğrulanır.
## VNA olmadan kablo kaybını ölç

**RF ve Ölçüm → Kablo kaybı → Cihazla ölç… → Bağlantı ayarları…** Pencere ilk açıldığında tek keşif turu çalışır. Tek uyumlu analizör veya jeneratör otomatik seçilir. Bir rol için birkaç sonuç varsa **Otomatik bul** ile seçim yap; farklı bir adres veya SDK için cihazın yanındaki **Adres / SDK…** düğmesini kullan. Yeşil LED kimliğin doğrulandığını gösterir. Keşif, en fazla 24 adayda salt okunur `*IDN?` kullanır; tüm alt ağı taramaz ve arka planda tekrarlanmaz. **Bağlantıyı kes** açılıştaki keşfi durdurur; **Bağlan** veya **Otomatik bul** yeniden etkinleştirir. Gerçek ölçüm yalnızca seçilmiş iki cihazı açar.

- **HAROGIC NXN-400 ve seçilebilir diğer spektrum analizörleri:** [HAROGIC HTRA Server SCPI kılavuzu](https://www.harogic.com/wp-content/uploads/2026/08/HAROGIC-Spectrum-Analyzer-SCPI-Application-Guide-V4.55.64.pdf) kapsamındaki SWP ve tepe ölçümü kullanılır. HTRA Server cihazla bağlı olmalıdır. Müdür aynı bilgisayardaysa `127.0.0.1`, ayrı bilgisayardaysa **sunucunun** IPv4 adresi; varsayılan kontrol portu 5025. Bazı HTRA sürümleri ticari model yerine dahili kart kimliği döndürür: HTRA’da doğru cihazı seç.
- **Vaunix:** [Resmi Vaunix Windows SDK](https://vaunix.com/software/), uygulamayla aynı bit mimarisi. LMS için `vnx_fmsynth.dll`, LSG için `vnx_fsynth.dll`. Cihaz USB’den bağlanır; yazılım test modu devre dışıdır. Birden çok aynı model varsa seri numarasını yaz. DLL’ler portable pakete dahil değildir.
- **Keysight ve Rohde & Schwarz:** listelenen model profilleri, Ethernet SCPI TCP Socket ve analizörde spektrum modu gerektirir. VISA INSTR/VXI-11/HiSLIP veya diğer modeller otomatik desteklenmez. Bir komut ya da RBW desteklenmiyorsa işlem sonuç üretmeden durur. Cihazdaki modülasyon/sweep ayarlarını CW ölçümüne uygun hale getir.

Pasif test hattını hazırla, analizörün RF giriş limitini ve varsa DC engelleme/koruma elemanlarını cihaz kılavuzundan doğrula. **RF genliği** varsayılan −20 dBm; cihazın desteklediği **−100 ile +40 dBm** arasından 0,25 dB adımla seç. **Hat empedansı** 50 veya 75 Ω’dur; bu seçim fiziksel portu değiştirmez. 75 Ω hattı seçtiğinde fiziksel eşleşmeyi onayla ve varsa 50↔75 Ω uyum elemanlarını her iki ölçümde aynı tut. Genlik veya empedans değişirse referansı yeniden al. MHz başlangıç/bitiş/adım ve Hz RBW gir. Önce test kablosu olmadan **Referans ölç**; RF’nin kapalı olduğunu cihazdan doğrula; aynı referans hattına kabloyu ekleyip **Kabloyu ölç**. Her noktada kaynak kapalıyken arka plan, açıkken taşıyıcı okunur. Sinyal en az 10 dB öne çıkmıyorsa sonuç çizilmez. Kayıp = referans dBm − kablolu dBm; pozitif dB zayıflamadır. **Grafiği göster** mevcut yakınlaştırma/tam ekranı kullanır; **XML kaydet** aynı `Kablo_Kaybı` formatındadır. Bu yöntem faz, S11, S22 veya VNA kalibrasyonu üretmez. Fiziksel laboratuvar doğrulaması gerekir.



Ölçüm, Touchstone ve Kablo Kaybı grafiklerinde **Tam ekran** düğmesi var. Yakınlaştırma ve fareyle veri okuma korunur. Ölçüm grafiklerinin PNG kaydı tam ekranda da çalışır; Esc normal görünüme döndürür.

Ölçüm, Touchstone ve Kablo Kaybı grafiklerinin Y ekseni, kullanılabilir yüksekliğe göre sıklaşan tam sayı çizgileri kullanır. Ölçülen değerler ve fareyle okunan ayrıntılar yuvarlanmaz. PA 2 için −100 dB ve altındaki yer tutucular çizime veya fark hesabına girmez. Seçimde geçerli PA 2 kalmazsa yalnız PA 1 gösterilir ve PA farkı gizlenir. PA farkı grafiğinde seçilen verilerin en yüksek ve en düşük farkı, ölçüldükleri MHz ile birlikte grafikte ve PNG’de görünür.

Ölçüm ekranındaki **PA farkı** aynı satırdaki PA 1 − PA 2 değerini dB olarak çizer. Pozitif ve negatif farklar 0 dB referansıyla gösterilir. Dinamik alan ve frekans filtreleri, yakınlaştırma ve PNG kaydı kullanılabilir; eksik çiftler tahmin edilmez.

Q sütununda 1–6 varsa **AP’ye göre ayır** seçeneği görünür. Açıldığında her dinamik alan AP 1–AP 6 olarak ayrılır; kapatıldığında aynı Excel, yeniden okunmadan standart grafik görünümüne döner. Tekrar sayıları eşit olmak zorunda değildir. Filtreler’den alan ve anten grubu seçilebilir. Bu dosyalarda boş ve geçersiz antenler «Anten belirsiz» grubunda kalır; Q’suz dosyalar aynı şekilde açılır. Antenli çizimde her grup bir renk kullanır; PA 1 düz, PA 2 kesiklidir. Anten bilgisi olmayan dosyalarda her dinamik alanın PA 1 ve PA 2 çizgileri ayrı renk kullanır. Renkler Filtreler altında gösterilir; çok alanlı PNG dosyasına alanların renk anahtarı eklenir.

PNG kaydı, hazır grafik çizimini kullanır; resmi oluşturma, kodlama ve dosyaya yazma arka planda gerçekleşir. PNG’yi iptal et seçeneği mevcut dosyayı korur.

Yoğun ölçüm grafiğinde gerçek PA tekrarlarından seçilen çizgiler ölçümden ölçüme bağlanır. Pulse Width ve PRI tekrarları aynı sıradaki okumalarla bağlanır; boş ölçümlerde çizgi kesilir. Yakınlaştırmada ayrıntı geri gelir.

Yoğun Excel grafiklerinin mevcut çizgileri, eksenleri ve ekran görüntüsü arka planda hazırlanır. Hızlı yakınlaştırma ve pencere boyutlandırmada eski çizim isteği iptal edilir; ekrana yalnız son görünüm gelir.

Grafik işleri sıraya alındı: Excel, Touchstone ve Kablo Kaybı okumaları, Excel çizim hazırlığı ve PNG kaydı aynı anda ağır iş başlatmaz. Filtre art arda değişirse eski bekleyen çizim iptal olur. Yeniden kullanılabilir PA izleri sayı ve tahmini bellek bütçesiyle sınırlandırılır.

Excel açıldığında seçili dinamik alanların tüm frekansları çizilir. Tek frekans için değeri girip Git’e bas; bir bant için Filtreler’den frekans aralığını uygula.

Ölçüm, S-parametreleri ve Kablo Kaybı grafiklerinde sol tuşla dikdörtgen çizerek iki ekseni birlikte yakınlaştır. Ctrl + fare tekerleği ve + düğmesi yatay yakınlaştırma yapar. Geri al önceki görünüme, Sığdır tüm seçili veriye döner. Yakınlaştırma ölçümleri veya tabloyu değiştirmez.

Ölçüm grafiğinde fare bilgisi yalnız ayrı bir katmanda güncellenir. Çok yoğun çizimlerde bağlantılı ekran özeti gösterilir; MHz aralığını daraltınca tek tek PA tekrar çizgilerine dönülür. Excel ölçümleri korunur.

Büyük Excel dosyaları: x64 sürümde dosya ve tek açılmış çalışma sayfası için 512 MiB, x86’da 256 MiB sınırı var. Ölçüm satırı sınırı x64’te 250.000, x86’da 100.000. Yalnız gerekli hücreler okunur; uzun aktarım iptal edilebilir.

Grafik denetimi: Excel’de eksik satırlar PA tekrarlarını kaydırmaz. Touchstone çizgisi tanımsız faz değerlerinin üzerinden geçmez. Kablo kaybında aynı MHz’de üst üste gelen noktalar, tıklanan dB konumuna göre seçilir.

Ölçüm ekranında grafik ana alanı kaplar. Excel ve PNG işlemleri üstte; PA/Darbe ve frekans seçimi tek sırada, aralık ve dinamik alanlar grafiği yeniden boyutlandırmayan Filtreler panelinde. Çok sayıda dinamik alan varsa liste sayfalara bölünür. Test ayarları grafiğin altından açılır.

Müdür artık .NET Framework 4.7.2, 4.8 veya 4.8.1 üzerinde aynı EXE ile açılır. Açılış denetimi, kurulu çalışma zamanı yeterliyse görünmez; eksikse çevrimdışı kurulum yolunu gösterir. Windows 10 1803 ve 1809’da 4.7.2, 1903 ve sonrasında 4.8 kutudan çıkar. Windows 10 1507/1511 uyumlu .NET’i kuramaz; bu iki sürümde önce Windows güncellenmelidir. Aynı Portable ve Setup dosyası 32 bit (x86) ve 64 bit (x64) Windows ile uyumluluk için hazırlanmıştır.

Hex görünümünde bir bayta tıklayarak tam adresi ve A/B değerlerini gör, ayrıntıları tek tuşla kopyala. Sayfa göstergesi ve ilk/son farka atlama eklendi.

Hex görünümünde değişen ve eksik baytlar, ASCII karşılıklarıyla birlikte kırmızı gösterilir. Hex okuma tamamlanamazsa uygun Beyond Compare 3/4 aranır; kuruluysa dosyalar salt okunur Hex Compare’a gönderilir. Ekleme veya silme sonrası baytları hizalamak için **Beyond Compare’da aç** düğmesi de kullanılabilir.

PA, Pulse Width, PRI, Touchstone ve Kablo kaybı için Başlangıç/Bitiş MHz aralığı eklenmiştir. Sınırlar dahildir; boş sınır o yönde kısıt koymaz. Kaynak veriler değişmez.

Touchstone sayfasında **PRN → S2P…**: sütunları doğrula, dört ölçülmüş dB değeriyle dönüştür. Ölçüm hücresi eksikse Veri bozuk uyarısı çıkar ve dosya yazılmaz. Yalnız eşlenmemiş faz sütunları 0° alınır. Çıktı Touchstone 1.x, MHz, dB ve 50 Ω.

Dosya karşılaştırması yeni satır hizalaması, farklar arasında gezinme ve yan yana Hex / ASCII gösterimi sunar. Hex farkları aynı bayt adresine göre hesaplanır; klasör karşılaştırması değişmedi.

Kablo kaybı ekranı XML yanında Touchstone 1.x açar. .s2p için S21 (varsayılan) veya S12 iletim seviyesi, .s1p için S11 yansıması gösterilir; işaret ve ölçüm frekansı korunur.

Ölçüm grafiğinde **PNG olarak kaydet…** seçeneği, açık PA grafiğini veya Pulse Width ve PRI grafiklerini birlikte dışa aktarır. Excel dosyası değişmez.

Ölçüm grafiği, aynı PA filtreleriyle Tüm frekanslar’a dönüldüğünde son çizimi yeniden kullanır. Veri, tema ve pencere değişikliklerinde çizim doğru ayarlarla yenilenir.

Sol menü artık dört açılır bölümden oluşur: Bilgisayar, Ağ ve Cihazlar, RF ve Ölçüm, Dosyalar.

Cihaz izleme: ağdan okunabilen MAC, beklenen MAC girilmemiş olsa da görünür. Adresler iki noktalı biçimde gösterilir.

Kablo kaybı: XML’deki numaralı Frekans/Kayıp etiketlerini eşleştir, MHz ve dB olarak grafik ve tabloda gör.

Touchstone: .s1p ve .s2p dosyalarında S11, S21, S12 ve S22 için büyüklük/faz grafikleri. S11/S22 için ayrıca VSWR ve geri dönüş kaybı.

Ölçüm grafiğinde frekansı MHz olarak yazıp Enter’a bas. İlk altı eşleşme tıklanabilir; Tüm frekanslar düğmesi filtreyi kaldırır.

Windows ölçüm ekranı: frekans seçicisi teknik sınıf adı yerine etkin MHz değerini veya Tüm frekanslar etiketini gösterir.

LocalSend: hatalı dosyanın geçici kopyası, alıcı sonucu bildirmeden önce temizlenir.

Touchstone S11 grafiği: frekans tepkisini gör; grafikte tıklayarak gerçek ölçüm satırına git.

Klasör boyutu: boyutları salt okunur tara; sonuçta seçtiğin öğeyi aç, kopyala veya onayla sil.

Touchstone S11: tek portlu .s1p ölçümlerinde S11, geri dönüş kaybı ve VSWR değerlerini incele.

Sistem envanteri: Windows sürümü, anakart, BIOS/UEFI, CPU, RAM modülleri, ekran, fiziksel diskler, yerel birimler, ağ bağdaştırıcıları, pil ve kayıtlı masaüstü uygulamaları. Bölüm filtresi, arama ve isteğe bağlı metin raporu.

RF hesaplayıcı: dBm/W/RMS, VSWR/S11, kablo gecikmesi/uzunluğu, PRI/PRF, darbe ve ortalama güç, dalga boyu ve elektriksel faz.

Kayıp grafiğinde İncele ve dışa aktar bölümü seçili frekans aralığının özetini, uç değerlere atlamayı ve Excel için CSV kaydetmeyi sunar.

Sol menü, sayfa başlıkları ve açık/koyu temalar yenilendi. Ölçüm grafiği ve diğer araçların çalışma biçimi değişmedi.
Ölçüm grafiği: filtreler arka planda hazırlanır; fareyle gezinirken çizgiler yeniden çizilmez.
İlk açılışta önce Genel bakış gösterilir. Diğer araçlar gerektiğinde yüklenir; açılış hatasında yerel bir tanı dosyası yazılır.
Arka plan yenilemeleri, cihaz izleme, USB listesi, Keysight mesajları ve ağ aktarım göstergesi daha az iş yapacak şekilde düzenlendi.

14 çalışma ekranı bulunan 32/64 bit Windows aracı. Arayüz WPF, uygulama ve arka plan işlemleri C#/.NET Framework 4.7.2. Rust, ayrı arka uç EXE’si ve çalışma zamanında PowerShell gerektirmez.

## Kurulum

- **Çevrimdışı .NET:** Eksikse çalışma zamanı kurucusunu interneti olan bilgisayardan [Microsoft’tan](https://dotnet.microsoft.com/download/dotnet-framework) indirip taşı. “Runtime” paketini seç; uygulamanın ZIP’ine .NET dahil değildir. Sadece denetlemek için komut satırından `PCManager.exe --runtime-check`: 0 uyumlu, 3 uyumsuz, 4 denetim yapılamadı.
- **Setup:** ZIP’i çıkar, **PC-Manager-v0.7.76-Setup-x86-x64.exe** dosyasını aç. Kurulum Program Files’a yazar ve Başlat menüsüne kısayol ekler. Önce mevcut Müdür’ü ve Keysight sunucusunu kapat. Güncelleme eski arka uç EXE’sini kaldırır, kullanıcı ayarlarını ve mevcut yedekleri silmez.
- **Taşınabilir:** Portable ZIP’ini yazılabilir bir klasöre çıkar ve **portable/PCManager.exe** dosyasını aç. Aynı EXE, gerektiğinde yönetici işlemini veya Keysight arka plan işçisini başlatır. Ayarlar taşınabilir klasörde ya da kurulu sürümde kullanıcıya ait Yerel Uygulama Verileri altında.
- 32 bit (x86) veya 64 bit (x64) Windows ve .NET Framework 4.7.2+ gereklidir. 4.8/4.8.1 zaten varsa bir şey kurma. Kurulum imzasızdır. Windows 7 SP1/8.1 eski Windows hedefleri olarak kalır; bu sürümlerde çalışma doğrulanmadı. Adaptör sürücüsü ve bağlantı türü bazı işlemleri kısıtlayabilir.

| Bölüm | Davranış |
| --- | --- |
| **Genel bakış** | Bilgisayar ve oturum adı, etkin IPv4/IPv6 adresleri, yerel RDP durumu, Windows oturum hesabının yönetici üyeliği, işlemci/RAM eğilimleri ve disk doluluğu. |
| **Sistem envanteri** | Windows ve donanım, ağ bağdaştırıcıları, pil ve kurulu masaüstü uygulamaları. Arama, bölüm seçimi ve metin raporu. |
| **Klasör boyutu** | Seçilen yerel klasörü salt okunur tarar. En çok yer kaplayan 50 dosya ve doğrudan alt klasörleri gösterir. Klasör bağlantılarını izlemez; iptalde sonuçların kısmi olduğu belirtilir. Aç, Kopyala ve onaylı Sil işlemleri seçili öğeye uygulanır. |
| **Ethernet** | DHCP, manuel tekli ve manuel çoklu IPv4 modları var. Windows’a kayıtlı IPv4/maskeler ve varsayılan ağ geçidi, anlık etkin adreslerden ayrı gösterilir. Yeni statik adresin alt ağ maskesi varsayılan olarak **255.255.255.0**’dır. Özel DNS ayarı kaldırıldı; uygulama DNS yazmaz. Bağlantı hızı/dupleks seçenekleri sürücüden okunur. Ağ değişikliği bağlantıyı geçici olarak kesebilir ve yönetici izni gerektirir. |
| **Cihaz izleme** | Üstte kayıtlı/yanıt veren/yanıt vermeyen sayıları; listede hızlı arama ve son ölçüm saati var. Her cihazın yanında işlem için bir kutu var. **Hepsini seç** ve **Seçimi kaldır** bu kutuları değiştirir. **Ping’i durdur / başlat** sürekli izlemeyi yönetir; açıkken kayıtlı ve yeni eklenen cihazlar izlenir. Durdurma durumu kaydedilir. Satır kutuları dört ping ve silme içindir. **İşaretlilere 4 ping**, sürekli izleme kapalıyken de çalışır ve onu yeniden açmaz. Ping yanıtının olmaması, cihazın kapalı olduğunu kanıtlamaz. |
| **USB Portları** | Yalnızca bağlı aygıtlar, kısa Hub - Port değeri ve Windows aygıt adıyla listelenir. Arama ile bu değerler veya VID:PID hızlıca süzülebilir. Güvenle eşleşen video/görüntüleme ve yazıcı aygıtları devre dışı bırakılıp tekrar etkinleştirilebilir. Bu, port elektriğini kesmez. Uygun video aygıtları sıfırlanabilir; depolama, giriş aygıtları, hub’lar ve belirlenemeyen aygıtlar korunur. |
| **COM Portları** | Windows’un gördüğü fiziksel veya sanal seri portları ve bağlanma/ayrılma olaylarını gösterir. Seri porta bağlanmaz ve bayt okumaz. Uzak donanımın fiziksel bağlantısını bazı sürücüler Windows’a bildirmez; olaylar Windows’un port durumunu yansıtır. NPort Administrator INI’leri kurulum/ayar konumlarında ve yaygın kullanıcı klasörlerinde aranır; isteğe bağlı geniş yerel disk araması vardır. Yalnızca açıkça eşleşen COM/IP kayıtları alınır. Yalnızca yapılandırmada bulunan bir COM, Windows’ta bağlı gibi gösterilmez. Kaynak bulunamazsa **NPort eşlemesini aç…** ile uygun INI veya **COM Mapping → Export COM Mapping** çıktısını seç. |
| **Keysight simülatörü** | 85 model/seri seçeneği arasından cihazını seç. En fazla 20 kayıt/çalışan cihaz; tüm yeni başlatmalar yereldir ve boş port otomatik atanır. VISA kopyalama, *IDN? testi ve mesaj takibi var. Sunucular pencere kapanınca devam eder; oturum kapanışı veya yeniden başlatmadan sonra yeniden başlatılmaları gerekir. |
| **Excel ölçüm grafiği** | .xlsx dosyasını çevrimdışı açar. İlk satır başlıktır: F frekans (MHz), G Pulse Width, I PRI, J PA 1, K isteğe bağlı PA 2, V dinamik alan. Frekansları 25 MHz adımına yuvarlar. **Tüm frekanslar** PA görünümünde aynı MHz’deki tekrarlar aynı yatay konumda kalır; her tekrar kendi düz bağlantı çizgisinde devam eder. İlk tekrar sonraki frekansın ilk tekrarıyla, ikinci tekrar ikinciyle eşleşir. Araya basamak eklenmez; frekans aralığı Excel’deki ölçümlere göre ayarlanır. En sık görülen tekrar sayısı beklenen sayı kabul edilir (eşitlikte küçük sayı). Eksik tekrar aynı frekanstaki ölçümlerin ortalamasıyla, tek bir eksik frekans da ölçülmüş iki komşusunun ortalamasıyla tahmin edilir. Mor elmas tahmini gösterir, üzerine gelince sayısı görülür; gerçek ve fazla ölçümler silinmez. Bir frekans seçilince aynı frekanstaki bütün satırlar Excel’deki ölçüm sırasına göre çizilir; ortalama alınmaz ve tekrarlar silinmez. aynı PA grafiğinde dinamik alanları ve PA 1/PA 2 çizgilerini ayrı ayrı seçebilirsin. **Darbe ölçümleri**, seçili alanlar için Pulse Width ve PRI değerlerini iki ayrı grafikte gösterir. PA grafiğinin Y ekseni seçili çizgilerin uç değerlerinin her iki yanında 2 birim boşluk bırakır. **Test ayarları** kartı seçili frekansta uygulanan frekans (B), genlik (C), Pulse Width (D) ve PRI (E) değerlerini ayrıca gösterir. Aynı değer bir kez görünür; değerler farklıysa kart bunu belirtir. Excel değiştirilmez. |
| **RF hesaplayıcı** | dBm, W ve RMS gerilim; VSWR, S11 ve geri dönüş kaybı; kablo gecikmesi ve uzunluğu. Çevrimdışıdır, cihaza komut göndermez. |
| **Ölçüm grafiği çizdir → S-parametreleri** | Touchstone 1.x `.s1p` ve `.s2p` için S11/S21/S12/S22, büyüklük ve faz. VSWR ve geri dönüş kaybı yalnız S11/S22’de. Grafikten veya frekans kutusundan en yakın gerçek ölçüme gidilir. |
| **Ölçüm grafiği çizdir → Kayıp grafiği** | `Kablo_Kaybı` XML kökündeki aynı numaralı `FrekansN` ve `KayıpN` alanları eşleştirilir. X ekseni MHz, Y ekseni dB. Eksik çiftler bildirilir, tahmin edilmez. Denemek için `examples/ornek-kablo-kaybi.xml` dosyasını kullan. |
| **Karşılaştırma** | Klasör görünümünde tarih biçimi **gg.aa.yyyy - ss:dd**. Eşleşen bir dosya çifti seçilip tablo üstündeki düğmeyle Beyond Compare 4/3 açılır; bulunamazsa iç karşılaştırıcı kullanılır. İç araçta eşit satırlar da gösterilir, yalnızca farklara odaklanmak isteğe bağlıdır. Dosyaların kendisi değiştirilmez. |
| **Ağ paylaşımı** | Aynı yerel IPv4 ağında yayını açık Müdür ve LocalSend alıcılarını bulur. Dosya gönderimi şifreli ve alıcı onaylıdır; uzak bilgisayarda dosya tarama veya otomatik kabul yoktur. |

## GitHub’dan güncelleme

**Genel bakış → Hızlı işlemler → Güncellemeyi denetle**. Uygulama [GitHub Releases](https://github.com/Kadiraydin321/Projects/releases) içindeki kararlı `pc-manager-v…` etiketlerini kontrol eder. Yeni sürüm varsa **Paketi indir** ve ardından kurulu sürümde **Kurulumu aç**. Windows onayından sonra güncelleme mevcut kurulumun üzerine yazılır; ayarlar korunur. Kurulum açılmadan önce diğer Müdür pencerelerini ve çalışan Keysight simülatörlerini kapat. Kurulum paketi imzasızdır; SHA-256, indirilen dosyanın GitHub’da yayımlanan dosyayla aynı olduğunu doğrular.

Taşınabilir sürüm güncelse işlem yapmaz; yeni sürüm varsa Portable ZIP’i indirir. Yeni ZIP’i ayrı bir klasöre çıkar ve gerekiyorsa eskisinin yanındaki `ayarlar.json` dosyasını yeni `portable` klasörüne kopyala. Hiçbir sürüm kendiliğinden kurulmaz.

Kurulu sürümde PowerShell’den aynı pencereyi açmak için:

```powershell
& "$env:ProgramFiles\PC Manager\PCManager.exe" --update
```

Yalnızca kontrol et ve yeni sürüm varsa indir (kurulum açılmaz):

```powershell
$p = Start-Process "$env:ProgramFiles\PC Manager\PCManager.exe" -ArgumentList '--update-download' -Wait -PassThru
$p.ExitCode
```

Çıkış kodları: `0` doğrulanmış paket indirildi, `10` zaten güncel, `11` GitHub’da yayımlanmış PC Manager sürümü yok, `12` kontrol/indirme hatası. Paketler `%LOCALAPPDATA%\PC Manager\Guncellemeler` altında bulunur. Taşınabilir sürümde komutta kendi EXE yolunu kullan.

Sürüm yayımlamak için `PC-Manager` dalında proje sürümünü yükselt. GitHub Actions, Windows kurulum EXE’si ve Portable ZIP’i aynı sürümün altında yayımlar; var olan bir sürümün dosyalarının üzerine yazmaz. Güncelleyici, doğru paket adı ve GitHub’ın SHA-256 özeti yoksa indirme başlatmaz.

## NPort INI içe aktarma

1. NPort Administrator’da **COM Mapping → Export COM Mapping** ile eşlemeyi kaydet.
2. Müdür’de **COM Portları → INI aç…** ile dosyayı seç veya tek bir INI’yi COM ekranına bırak. Otomatik bulunan dosyalar için **Bulunan INI → Seçili INI’yi içe aktar** seçeneği de var.
3. [Summary] / [Server1] düzeni desteklenir. Örneğin Port3=1,4,… satırı COM4 ve fiziksel port 3’tür. IP ve varsa etkin IP2 ayrı sütunlarda gösterilir. x.x.x.x yalnızca örnektir, geçerli IP değildir. Çelişkili COM numaralarında adres tahmin edilmez. Windows’ta bulunmayan eşlemeler bağlı port gibi gösterilmez.

Hızlı arama NPort/MOXA kurulum ve ayar klasörlerine, Masaüstü, Belgeler ve İndirilenler’e bakar. **Yerel disklerde geniş ara** erişilebilir sabit disklerde daha derine bakar; durdurulabilir. Ağ sürücüleri, başka kullanıcı profilleri, çevrimdışı dosyalar ve bağlantılı klasörler taranmaz. Geniş arama, NPort dışındaki klasörlerde bir INI’nin başındaki biçim işaretlerini kontrol eder. Bulunamazsa dosyayı elle seç. Windows kayıtları, NPort ayarları ve INI dosyasının kendisi değiştirilmez.

## Windows yayıncı imzası

GitHub’ın varsayılan kurulum paketi **imzasızdır**. SHA-256 kontrolü dosyanın GitHub’daki kopyayla aynı olduğunu gösterir, bir Windows yayıncı imzası değildir. SmartScreen veya Smart App Control’ü kapatmayın. Kurum bilgisayarında şirket politikasına tabi izinler için BT’ye başvurun.

Windows’un güvendiği bir kod imzalama sağlayıcısından alınan yayıncı sertifikası Windows’un kişisel sertifika deposunda varsa, Windows SDK ve NSIS ile EXE ve kurulum dosyasını birlikte imzalamak için:

```powershell
.\build-signed.ps1 -SigningThumbprint 'SERTIFIKANIN_40_HANELI_PARMAK_IZI' -TimestampUrl 'https://saglayicinin-rfc3161-adresi'
```

Betik sertifika veya güvenlik ayarı kurmaz. İmzayı ve zaman damgasını doğrulamadan dağıtım dosyası üretmez. Anahtar ve parola paylaşılmaz. İmzalı paketler ayrıca yetkili bir yayın adımı gerektirir. Yeni bir yayıncı veya yeni dosyada Windows’un tüm uyarıları kesin olarak kalkmayabilir. [Microsoft’un SmartScreen rehberi](https://learn.microsoft.com/tr-tr/windows/apps/package-and-deploy/smartscreen-reputation)

## Cihaz paketleri ve IPv4 şablonları

- **Cihaz izleme → Paketler ve güvenlik duvarı → Cihaz paketi içe aktar…** ile bir JSON paketi seç. Eklemeden önce sayıları görürsün. Mevcut cihazlar değişmez; yeni cihazlar işaretlenmez. Ping açıksa, onaydan sonra yeni satırlar da ölçülür.
- Kendi listen ve şablonların için **Cihaz paketi dışa aktar…** seçeneğini kullan. Paket cihaz adı, IP, isteğe bağlı MAC ve şablonları içerir; paylaşmadan önce bu bilgilerin kime gideceğini kontrol et.
- **Cihaz ekle → IPv4 şablonlarını düzenle** bölümünde bir ad ve biçim gir: örneğin `192.168.x.x` veya `10.x.20.x`. **Şablonu kaydet**. Cihaz eklerken şablonu seç; sadece adresin üzerinde kutu olarak görünen `x` yerlerini doldur ve **Ekle**’ye bas. Örneğin `192.168.1.x` şablonunda ekranda `192.168.1.` ve tek bir kutu görürsün. **Elle IPv4 gir** seçeneği olduğu gibi durur.

`ornek-cihaz-paketi.json` arşivdeki kurgu örneğidir. İçindeki cihaz IP’sini kendi adresinle değiştirerek kullanabilirsin.

## Cihaz listesi için güvenlik duvarı izni

**Cihaz izleme → Paketler ve güvenlik duvarı → Güvenlik duvarına izin ekle…** seçeneği, işaret veya arama filtresinden bağımsız olarak tüm kayıtlı cihazların geçerli IPv4 adreslerini alır. Kapsamı onayla ve Windows yönetici onayı ver. Yalnızca **Özel ağ** profilinde, listelenen adreslere giden bağlantılara ve bu adreslerden gelen ping isteklerine izin verilir. Gelen TCP/UDP portları açılmaz. Windows Güvenlik Duvarı'nın açık/kapalı durumu, Genel ve Etki Alanı profilleri ve diğer kurallar değiştirilmez. Açık engel kuralları, kurum ilkesi veya karşı cihazın güvenlik duvarı bağlantıyı hâlâ engelleyebilir.

MAC adresleri cihaz doğrulamasında kalır. Windows Güvenlik Duvarı’nın standart uzak adres kuralı MAC’i desteklemez. Listeyi değiştirince düğmeye tekrar bas; uygulama kendi önceki kapsamını günceller. **İzinleri kaldır…** yalnızca bu özelliğin kurallarını siler. Kurallar bilgisayar genelinde kalıcıdır; istersen uygulamayı kaldırmadan önce temizle. Windows tarafında kural grubu `Müdür - Device Monitor IPv4` adıyla görünür.

### Yalnızca seçili Ethernet adaptörüne cihaz izni

**Ethernet → Ethernet adaptörü → Adaptöre özel güvenlik duvarı izni → Bu adaptöre cihaz izni ver…**. Bu seçenek Cihaz İzleme’deki geçerli IPv4’leri kullanır. Yönetici onayından sonra yalnızca seçili Ethernet adaptöründe, bu adreslerle gelen ve giden trafiğe tüm portlarda izin verir. Windows güvenlik duvarı kapatılmaz; Wi‑Fi, diğer adaptörler ve FTP kuralları etkilenmez. Bu geniş izni yalnızca güvendiğin cihazların bulunduğu ağda kullan. Windows/kurum engel kuralları önceliklidir. Cihaz listesi değişirse izni yeniden uygula. Yeni adaptöre uygulamak önceki adaptör izninin yerini alır; **Adaptör izinlerini kaldır…** yalnızca bu özelliğin kurallarını siler. [Windows arayüze özel kural desteği](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ics/adding-a-per-interface-exception)

### Güvenlik duvarını kapatmadan FTP izni

**Cihaz izleme → Paketler ve güvenlik duvarı → FTP için güvenlik duvarı izni** bölümünde etkin Windows profili görünür. Başka bir FTP sunucusuna bu PC'den bağlanacaksan **giden**; bu PC sunucuysa **gelen** seç. Özel, Ortak veya Etki alanı profillerinden yalnızca birini seç. Varsayılan kontrol portu **TCP 21**. Pasif FTP aktarımı gerekiyorsa sunucunun gerçek veri portunu veya aralığını yaz (ör. **50000-50100**). Uygulama FTP sunucusu kurmaz, pasif port ayarını değiştirmez ve aktif FTP için ek gelen port açmaz.

**FTP izni ekle / güncelle…** filtre ve işaret kutularından bağımsız olarak listelenen benzersiz IPv4 adreslerine, seçili profil ve yönde yalnızca bu TCP portlarını açar. Bir uygulama, servis veya kaynak kimliği IP ile doğrulanmış olmaz; listeye yalnızca tanıdığın cihazları koy. FTP iznini değiştirmek önceki Müdür FTP kurallarının yerini alır. **FTP izinlerini kaldır…** yalnızca bu FTP kurallarını siler. Mevcut ping/Özel ağ izinleri, Windows profilinin durumu ve diğer uygulamaların kuralları değiştirilmez. Açık bir engel kuralı, kurum ilkesi, karşı tarafın güvenlik duvarı veya yanlış pasif port aralığı hâlâ bağlantıyı engelleyebilir. [Pasif FTP veri bağlantısı](https://learn.microsoft.com/en-us/iis/configuration/system.ftpserver/firewallsupport)

## Ağ paylaşımı

**Telefon → PC:** Müdür’de **Ağ paylaşımı → Al → Alımı aç**. Telefonda LocalSend’in **Gönder** ekranından PC adını seç. Gelen isteği PC’de **Kabul et**. LocalSend’de davet kodu gerekmez; dosya Al ekranındaki klasöre kaydedilir.

**PC → Telefon:** Telefonda LocalSend’i açık bırak. Müdür’de **Ağ paylaşımı → Gönder → LocalSend’i aç** (zaten açıksa **Yenile**) seçeneğini kullan. Dosyayı seç, **LocalSend** etiketli cihaz kartına tıkla ve **Gönder**. Telefon PIN istiyorsa alım PIN’ini yaz; ardından telefonda isteği kabul et.

İki cihaz aynı güvenilir yerel IPv4 ağında olmalı. Ethernet ve Wi-Fi kullanılabilir; misafir ağı bunları birbirinden ayırabilir. Telefonun LocalSend şifrelemesi açık kalsın. LocalSend, [v2 protokolü](https://github.com/localsend/protocol) üzerinden TCP/UDP 53317 kullanır. Uygulama güvenlik duvarını değiştirmez; Windows izin isterse yalnız güvenilen özel ağda izin ver. Telefon listede yoksa aynı ağa bağlı olduklarını kontrol et ve **Yenile**’ye bas. Misafir Wi‑Fi veya kurum ağı cihazlar arası bağlantıyı engelleyebilir. PC’de ayrıca LocalSend açıksa aynı port için çakışabilir.

**Müdür → Müdür:** İki bilgisayarda bu derleme açıkken alıcı **Alımı aç** der. Gönderen dosyayı ve **Müdür** etiketli alıcıyı seçip **Gönder**’e basar. Alıcı **Kabul et** veya **Reddet** der; yeni sürümler arasında davet kodu gerekmez. **IP adresiyle gönder** de aynı ağda alıcıyı arar. Eski sürümle aktarımda önceki davet kodu kullanılabilir.

Kodsuz mod, yerel keşifteki sertifika parmak izini TLS bağlantısında doğrular; davet sırrı ağda yayımlanmaz. İlk ağ keşfi tek başına kimlik doğrulaması değildir; bunu güvenilen yerel ağda kullanın, alıcı ve dosya beklenmiyorsa isteği reddedin. Kullanılan portlar TCP 49731 ve UDP 49732. Dosya en fazla 20 GiB olabilir. Dosyalar parça parça aktarılır, SHA-256 bütünlüğü kontrol edilir ve ancak (alıcı onayından ve kontrolden sonra) tamamlanmış dosya görünür. Var olan dosyanın üzerine yazılmaz ve gelen dosya otomatik açılmaz.

## Arayüz

Sağ üstteki **Tema** seçicisinde **Açık tema** ve **Koyu tema** var. Koyu temada sol menünün tüm yazı ve ikonları açık renktir. Uyarılar ve hatalar ilgili kutu veya işlemin altında kırmızı görünür; başarı ve ilerleme ayrı renktedir. Yüksek karşıtlık açıksa sistem renkleri ve “Uyarı/Hata” etiketleri kullanılır.

## Yönetici izni

Temanın yanındaki **Yönetici izni iste** düğmesi Windows’un normal UAC onayını açar. Onaydan sonra, bu pencere kapanana kadar Ethernet ve USB yönetim düğmeleri için tekrar UAC istenmez. **(Yönetici)** etiketi bu işlemleri gösterir; her işlemin kendi onayı korunur. Yalnızca gerekli işlemleri yapan Müdür yardımcı süreci yükseltilir. Ana pencere, Keysight ve harici karşılaştırma uygulamaları bununla birlikte yönetici olarak başlatılmaz. Düğmeyi kullanmazsan Windows gereken işlemlerde ayrı ayrı izin ister.

Hız/dupleks değeri seçilen adaptörün kimliği doğrulandıktan sonra uygulanır. Adaptör geçici olarak devre dışı bırakılırsa Windows’tan tekrar bulunur. İşlem bağlantıyı kısa süre kesebilir.

## Dashboard

**Genel bakış** ekranı Windows oturumunu, anlık işlemci/bellek kullanım yüzdelerini ve depolama durumunu ayrı kartlarda gösterir. **Windows hesap yetkisi**, oturum açan hesabın yerel Yöneticiler grubunda olup olmadığını gösterir; Müdür’ü yönetici olarak açmak bu değeri değiştirmez. Yönetici grubundaki hesaplarda Windows yine UAC onayı isteyebilir. Windows oturumu güvenle doğrulanamazsa ekranda “Yetki doğrulanamadı” görülür. Uzak Masaüstü (RDP) göstergesi Windows ayarını ve yerel TCP dinleme durumunu gösterir; başka bir bilgisayarın gerçekten bağlanabildiğini veya kullanıcının oturum açma yetkisini doğrulamaz. IP alanı salt okunurdur. Disk göstergesi boş alanı/doluluğu gösterir, disk trafiğini ölçmez.

Herhangi bir güvenlik duvarı profili kapalıysa, uygulamanın üst kısmında uyarı görünür. Genel bakış her üç Windows güvenlik duvarı profilini ayrı gösterir. **Özel güvenlik duvarı** düğmesi yalnızca Özel ağı değiştirir. **Üç profili kapat…** seçeneği, yalnızca izole test ağı için ayrı onay ve Windows yönetici izni ister; Wi‑Fi etkinse çalışmaz. Profiller, program kapansa veya bilgisayar yeniden başlasa bile **Üç profili aç** düğmesine basılana ya da Windows’tan etkinleştirilene kadar kapalı kalabilir. Kurum ilkesi atlanmaz. Ağ paylaşımı için güvenlik duvarını kapatmayın; seçili adaptöre izin vermek daha dar kapsamlıdır.

**Yerel yönetici yap…** yalnızca doğrulanabilen standart oturum hesabı için görünür. Hesap zaten yöneticiyse veya doğrulanamadıysa gizlenir. Hedef hesap gösterilir; onaydan sonra Windows gerekirse mevcut bir yönetici hesabıyla UAC onayı ister. Mevcut yönetici yetkisi olmadan işlem yapılamaz. Kurum bilgisayarlarında yalnızca BT izniyle kullan. Uygulama parola istemez veya saklamaz. Bu işlem hesabı yalnızca bu bilgisayarın yerel Yöneticiler grubuna ekler. Yetki, Windows oturumu kapatılıp tekrar açıldığında kullanılabilir; uygulama oturumu kendiliğinden kapatmaz.

## Karşılaştırma

Klasörlerde göreli yol ve değişiklik tarihi karşılaştırılır; eşit tarih eşit içerik demek değildir. Beyond Compare araması önce Windows kaydı ve kurulum konumlarını, ardından yerel sabit diskleri dener. Hızlı aramada sonuç yoksa iç karşılaştırıcı açılır ve yerel arama arka planda devam eder; ağ sürücüleri ve bağlantı hedefleri otomatik taranmaz. Korumasız konumlar veya eski doğrulanamayan kurulumlar çalıştırılmadan önce onay ister. Bir dosya çiftini seçerek içeriği karşılaştırabilir veya **Dosyalar / Hex** sayfasından iki dosyayı tek tek açabilir ya da ikisini birlikte sürükleyebilirsin. Tek tek bırakırken A/B kutuları hedefi belirler. Dosya özellikleri A/B için ayrı gösterilir. **Klasörler** sekmesinde klasörleri tek tek veya çift olarak kutulara sürükle ya da **Klasör seç** ile açılan Windows penceresinin adres çubuğuna bir klasör yolu (ör. `C:\Test` ya da `\\sunucu\paylasim`) yapıştır. Metinde eşit, eklenen ve silinen satırlar; ikili dosyalarda hex adresleri ve bayt farkları görülür. Büyük dosyalar sayfalı görüntülenebilir. Klasör karşılaştırması sembolik bağlantı/junction hedeflerini gezmez.

## Keysight simülatörü

1. Modeli seç ve **Cihaz ekle ve başlat** düğmesine bas.
2. **VISA adresini kopyala** düğmesiyle adresi aynı bilgisayardaki istemciye yapıştır.

IP ve port seçimi gerekmez. Program cihazı **127.0.0.1** üzerinde boş bir portla açar. Önceki otomatik port boşsa yeniden kullanır. Port değişmişse güncel VISA adresini yeniden kopyala. Her satır ayrı durdurulabilir ve yeniden başlatılabilir. Yeni listeler en fazla 20 cihaz içerir. SG, SA ve NA aynı anda, toplam 20 yuvayı paylaşır. Önceki sürümden 20’den fazla kayıt varsa silinmez; 20’şer kayıtlık sayfalarda yönetilir ve liste 20’nin altına inene kadar yeni cihaz eklenmez. Eski cihazlar yeniden başlatıldığında yerel adresi kullanır. Simülatör SG için birimli frekans/güç ve CW komutlarını, SA için RBW, iz ve marker komutlarını destekler. İz ve marker değerleri sentetiktir; bu, gerçek cihaz ölçümü değildir.

Model türleri İngilizce gösterilir: **Network Analyzer**, **Spectrum Analyzer**, **Signal Generator**, **Waveform Generator**. Modeller, türlerine göre ortak bir SCPI komut kümesini simüle eder; birebir cihaz yazılımı değildir. [Resmî Keysight model referansı](https://helpfiles.keysight.com/kmsic/English/keysight_mcp_for_instrument_control/Content/supported-instruments.html)

Müdür penceresi kapanınca çalışan simülatörler açık kalır; Windows oturumu kapandığında dururlar. **Bağlantı testi ve mesajlar** altında *IDN? testi ve son mesajlar görülebilir. Gerçek cihaz veya RF çıkışı kontrol edilmez.

## Derleme

Bir Windows geliştirme bilgisayarında .NET SDK ve .NET Framework 4.7.2 hedefleme paketini kur, ardından **build.ps1** çalıştır. Tek uygulama dosyası **portable/PCManager.exe**’dir. NSIS 3.x kuruluysa **build-setup.ps1** ile Windows kurulumunu üret. Yeni modüller **ui/Workspace.cs** içindeki modül kaydına eklenir; harici DLL otomatik yüklenmez.

Cihaz izleme ve kural planı testleri için `dotnet run --project tests/DevicePingSmoke` ve `dotnet run --project tests/DeviceFirewallSmoke` çalıştır. Ağ aktarımı testleri .NET 8 ile `dotnet run --project tests/LanShareSmoke`, cihaz paketi testleri `dotnet run --project tests/DevicePackageTests.csproj -- examples/ornek-cihaz-paketi.json` komutuyla çalışır. Keysight kapasite, port atama ve TCP oturumu için `dotnet run --project tests/ScpiPortsSmoke`, model kataloğu için `dotnet run --project tests/ScpiCatalogSmoke` çalıştır. LocalSend için `dotnet run --project tests/LocalSendReceiverSmoke` ve `dotnet run --project tests/LocalSendClientSmoke` çalıştır. WPF arayüzü, Windows Güvenlik Duvarı ve iki fiziksel cihazla LocalSend keşfi için canlı deneme ayrıca gerekir.


## Windows’ta ilk deneme

1. Ethernet’i boşta bir ağ kartında aç. Kablo çıkınca Kayıtlı IPv4’ün korunduğunu, Anlık IPv4’ün ayrı değiştiğini kontrol et. Manuel Tekli veya Manuel Çoklu modunu seç; varsayılan maske 255.255.255.0. Hız değişikliği bağlantıyı kısa süre kesebilir.
2. USB ve COM için deneme aygıtı tak/çıkar. USB’de boş satır olmamalı; COM olay akışında Windows’un gördüğü değişiklik görünmeli.
3. İki Keysight cihazını **Cihaz ekle ve başlat** ile aç. VISA adreslerinin farklı olduğunu gör ve her cihazın *IDN? testini yap. Birini durdurunca diğeri cevap vermeye devam etmeli. Pencereyi kapatıp açınca durumlar yeniden okunur.
4. Aynı tarihli iki örnek dosyayı karşılaştır. .bin dosyalarının eşit satırları da görünür; klasör tablosundaki düğme varsa Beyond Compare 4/3’ü açar.

5. Karşılaştırmada iki dosyayı birlikte bırak, iki bilgi kartını kontrol et. Klasör seçicide bir yerel yol ve varsa izninin olduğu bir UNC yolunu adres çubuğuna yapıştır.
6. İki bilgisayarda özel ağ paylaşımını başlat ve küçük bir deneme dosyası gönder. İlk isteği reddet, ikinciyi kabul et. Aynı adlı dosyayı tekrar gönderdiğinde ilki korunmalı.
7. Dashboard’u aç; CPU’nun ikinci ölçümle dolduğunu, aktif IP’lerin düzenlenemediğini ve RDP ifadesinin yerel durumu yansıttığını kontrol et.
8. Cihaz İzleme’de şablon adı gir, desen olarak `192.168.y.y` yaz ve kaydetmeyi dene. Uyarı kırmızı ve desen kutusunun altında olmalı. `192.168.x.x` yazınca uyarı temizlenmeli. Koyu temada seçili olmayan sol menü yazı ve ikonları da görünür olmalı.
9. Genel bakış’ta bir yönetici hesabı ile **Yerel yönetici yap…** görünmemeli. Doğrulanmış standart hesapta görünmeli. Sağ üstte uygulama zaten yönetici iznine sahipse pasif düğme yerine durum etiketi görünmeli.

**Dosyalar → Klasör şablonları:** Örnek klasörden veya elle yazılan göreli yol ve bayt listesinden birden çok şablon oluştur. Kontrol edilecek klasörde beklenen ve bulunan boyutu, bayt farkını, eksik/fazla öğeleri ve tür farklarını gör. Dosya içeriği karşılaştırılmaz; kaynak klasörlere yazılmaz.

### Keysight VNA kalibrasyonu
**RF ve Ölçüm → VNA kalibrasyonu** ekranında ağ kimliğini doğrula, ayrı RF şablonunda MHz başlangıç/bitiş, NOP veya MHz adımı, IF BW, AVG ve dBm ayarlarını kaydet. Önceki IPv4 ilk açılışta denenir; Otomatik bağlan yalnız bilinen yerel adayları yoklar. Model listesinde yalnız Keysight ailesi vardır (eski ENA kimliğinde Agilent adı kabul edilir); desteklenmeyen profillerde sadece kimlik okunur.

Kanal 1 ve port 1–2 için ECal, Thru Response ve mekanik kit akışları vardır. Cihazdan geri okuma eşleşmezse işlem durur. Thru ve mekanik kit bağlantıları operatör onayıyla ilerler. Modern Thru için kanal 1’de S21 izi ve cihazda doğru kit; mekanik kit için modern cihazdaki kit ve konnektör adları gereklidir. Cihazın RF çıkışı yazılımla otomatik açılmaz; kalibrasyon standartlarına ve portlarına uygun test düzenini doğrula.

CSA, desteklenen modern profillerde analizörün D: alanında kaydedilir ve geri çağrılır. E5071C/E5072A, eski State & Cal (.sta) biçimini kullanır. PC’ye otomatik dosya aktarımı yapılmaz.
[Keysight ENA örneği](https://helpfiles.keysight.com/csg/e5071c/programming/remote_control/sample_programs/calibration.htm) · [Guided ve ECal komutları](https://helpfiles.keysight.com/csg/e5080b/Programming/GP-IB_Command_Finder/Sense/CorrGuided.htm) · [CSA kaydetme/çağırma](https://helpfiles.keysight.com/csg/e5080b/Programming/GP-IB_Command_Finder/Memory.htm)

**0.7.76 PRN güncellemesi:** Ölçüm grafiği çizdir → S-parametreleri → PRN çiz… ile PRN doğrudan açılır. Frekans birimini ve en az bir ölçülmüş dB sütununu seç. Faz sütunu olmayan serilerde faz grafiği kapalıdır; S2P dönüşümü ayrı kalır.
