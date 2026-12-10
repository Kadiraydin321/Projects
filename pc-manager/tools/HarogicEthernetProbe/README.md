# HAROGIC doğrudan Ethernet bağlantı denemesi

Bu, Müdür ekranına henüz eklenmemiş bir teşhis yardımcısıdır. HAROGIC'in HTRA API'siyle cihazın kendi IPv4 adresini açıp kimlik ve firmware bilgilerini okur, sonra bağlantıyı kapatır. SAStudio4, HTRA_SCPI, SCPI portu 5025, tarama ayarı, RF çıkışı ve firmware güncellemesi kullanmaz. Varsayılan port 5000, üreticinin C# Ethernet örneğinden gelir. Yalnızca bilinen ve yetkili cihaz adresini kullanın; ağ taranmaz.

## Ön koşul

Cihaz modeline ve donanım revizyonuna uygun Windows x64 SDK ve gerekiyorsa üreticinin o cihaza ait kalibrasyon dosyası. SDK'nın aynı sürümden `HtraApi.cs` ve yerel DLL'lerini kullanın; farklı paketlerden dosyaları karıştırmayın. SAStudio4 ve cihazı kullanan diğer uygulama/hizmetler kapalı olmalı. Cihaz uyumluluğunu bir SDK dosya adı veya bu yardımcı aracın sürüm kontrolü tek başına kanıtlamaz.

N400 R2 / HCD 2101 vakasında cihaz MCU 0.55.65, FPGA 0.55.28, BUS 0.55.8 bildiriyor. Üretici bu üçlüyü 0.55.64 API ile listeliyor; güncel 0.55.100 satırı N400 R2V2 içindir. R2'ye R2V2 firmware'i uygulamayın. Testten önce üreticiden bu revizyon için uygun Windows paketi teyidi alın.

## Derleme ve deneme

```powershell
dotnet build -c Release '-p:HtraWrapper=C:\ResmiHTRASDK\HtraApi.cs'
# EXE'yi aynı SDK paketinin htra_api.dll ve bağımlılıklarının olduğu dizine alın.
.\HarogicEthernetProbe.exe CIHAZ_IPV4 ONAYLI_SDK_SURUMU
```

Yardımcı araç beklenen sürümü yüklenen DLL ile karşılaştırır; uyuşmazlıkta cihaza ulaşmadan durur. HTRA kodunu veya model/firmware özetini yazdırır; seri numarası yazdırmaz. SDK dosyaları bu repoya alınmadı. Resmî C# arayüzüyle derlendi; sahte kütüphaneyle giriş doğrulaması, eksik/yanlış SDK, bağlantı hatası ve başarılı aç/kapat kontrol edildi. Fiziksel cihaz ve üretim ölçüm entegrasyonu henüz doğrulanmadı.

- [HAROGIC Windows SDK ve C# örnekleri](https://www.harogic.com/windows-sdk/)
- [HTRA API kılavuzu](https://www.harogic.com/wp-content/uploads/2026/09/HAROGIC-HTRA-API-Programming-Guide-V0.55.100.pdf)
- [Üreticinin firmware/SDK eşleştirmeleri](https://www.harogic.com/wp-content/uploads/2026/09/Updater-Release-Note-EN.txt)
