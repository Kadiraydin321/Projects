# Windows Portable açılış ve gezinme testi

Windows 10/11 x64, etkileşimli masaüstü ve .NET Framework 4.8+ ile, depo kökünden:

```powershell
powershell.exe -NoProfile -File .\pc-manager\tests\WindowsWorkspaceSmoke\Run.ps1 -Executable 'C:\Temp\PC-Manager\portable\PCManager.exe'
```

Test yalnızca sizin sağladığınız Portable EXE'nin geçici bir kopyasını çalıştırır. Önce gerçek uygulamanın sıfır Portable yapılandırmasıyla yanıt veren bir WPF penceresi açtığını ve normal kapandığını kontrol eder. Sonra aynı derlemenin tüm gezinme sekmelerini oluşturur, seçer ve bellekte çizdirir. Bu ikinci aşamada otomatik ağ keşfi ve yenileme zamanlayıcıları çalışmaz. Yönetici işlemleri, gönderme, güvenlik duvarı ve ayar değiştiren düğmeler tetiklenmez; ekran görüntüsü veya kullanıcı verisi kaydedilmez.

Bu test sayfa oluşturma ve Windows üzerindeki çizim için regresyon kontrolüdür; donanıma bağlı işlemleri, uygulamanın tamamını veya kullanıcı Excel dosyalarını doğrulamaz. Sıfır olmayan çıkış kodu başarısızlığı gösterir. Gerçek uygulamanın başlangıç hatası denendiği kullanıcının olağan yerel tanı kaydına düşebilir.


Ölçüm kontrolü sentetik bir Excel üretir ve uygulamanın dosya seçicisinden sonra çağırdığı aynı içe aktarma yoluyla açar. Uygulanan B:E değerlerini, ölçülen J/K ve G/I değerlerini, 121 frekansı ve PA tekrarlarının korunduğunu doğrular. Gerçek kullanıcı dosyaları okunmaz.

PA ve **Test ayarları** ekranları ile ayrı **Pulse Width / PRI** görünümünü tek yerel PNG olarak almak için komuta `-Screenshot 'C:\Temp\PC-Manager-Olcum-Ornegi.png'` ekleyin. Klasör önceden var olmalı, hedef PNG dosyası ise mevcut olmamalıdır. Dosya bir yere yüklenmez.
