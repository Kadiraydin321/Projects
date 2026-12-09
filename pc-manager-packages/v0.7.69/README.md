# PC Manager v0.7.69

- ZIP’te yalnızca PCManager.exe bulunur; .NET Framework 4.7.2+ gerekir.
- Canlı kablo ölçümü ilk referansta da seçilen iki cihazın kimliğini doğrular. Pozitif RF için HAROGIC preamp, giriş zayıflatması ve referans seviyesi her noktada, RF kapalıyken okunur. AUTO/okunamayan ayarlarda ya da referansla farklı ayarlarda RF açılmaz. Yeni arka plan sorgusu yoktur.
- Yazılım kontrolü fiziksel hasar koruması değildir. Yalnız tüm bantta bağımsız doğrulanan sabit harici zayıflatma hesaba katılır; analizörün iç zayıflatmasına kredi verilmez. Diğer markalarda test düzeneğinin sınırını operatör fiziksel olarak doğrular. İlk gerçek testi düşük ve bağımsız doğrulanmış seviyede yap.
- x64/x86 derlendi; 105 otomatik kablo ölçümü/SCPI kontrolü geçti. Fiziksel cihazlar denenmedi.

Kaynaklar: [HAROGIC ürün kılavuzu](https://www.harogic.com/wp-content/uploads/2026/02/HAROGIC-SAN-SAM-NXN-NXM-Series-Spectrum-Analyzer-Product-Manual-V1.9.pdf#page=9) ve [SCPI kılavuzu](https://www.harogic.com/wp-content/uploads/2026/08/HAROGIC-Spectrum-Analyzer-SCPI-Application-Guide-V4.55.64.pdf).
