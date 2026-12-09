# PC Manager v0.7.68

- Portable ZIP’te yalnızca PCManager.exe bulunur; .NET Framework 4.7.2+.
- RF genliği −100 ile +40 dBm arasında 0,25 dB adımlı. 0 dBm üstünde kullanıcı pasif test düzeneğinin güvenli jeneratör sınırını girer. SCPI jeneratöründe sabit güç modu, sıfır genlik ofseti ve frekans başına ayar geri okuması doğrulanır. Cihaz kabul etmiyorsa ilgili noktada RF açılmaz.
- **Bağlantı ayarları → Çıkış sınırını oku**: destekleyen Ethernet SG’lerde o anki frekansa ait ayar sınırı dBm. Bu gerçek çıkışın ölçümü değildir.
- Bilinen analizör giriş sınırları model ve koşullarıyla dBm olarak gösterilir; ölçüm hedefi ve yazılımın güvenli saydığı otomatik izin değildir. 50/75 Ω fiziksel uyum gereksinimi değişmedi.
- 94 otomatik kontrol geçti. Fiziksel jeneratör/analizör denenmedi.

Kılavuzlar: [HAROGIC NXN/NXM](https://www.harogic.com/wp-content/uploads/2026/02/HAROGIC-SAN-SAM-NXN-NXM-Series-Spectrum-Analyzer-Product-Manual-V1.9.pdf#page=9), [R&S FPL referans giriş sınırları](https://scdn.rohde-schwarz.com/ur/pws/dl_downloads/pdm/cl_brochures_and_datasheets/specifications/5214_6974_22/FPL1000_specs_en_5214-6974-22_v1400.pdf#page=6), [Keysight N9000B](https://www.keysight.com/th/en/assets/9018-04781/technical-specifications/9018-04781.pdf#page=20).
