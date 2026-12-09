# PC Manager v0.7.67

**Canlı kablo kaybı, yeni Ethernet modelleri (belge ve simüle SCPI ile doğrulandı):**
- Keysight Signal Generator: N5166B, N5173B, N5183B, E8267D.
- Keysight Spectrum Analyzer: N9000A, N9010A, N9020A, N9030A.
- Rohde & Schwarz sinyal jeneratörü: SMA100A, SMA100B.
- Rohde & Schwarz spektrum analizörü: FSVR ailesi, FPL1003, FPL1007, FPL1014, FPL1026.

Fiziksel model/firmware ile çalıştırılmadı. Cihazın SCPI Socket portu 5025 değilse **Adres / SDK…** üzerinden cihazdaki portu gir. Ölçüm öncesinde analizörü spektrum analizine, jeneratörü modülasyonsuz taşıyıcıya ayarla. Mevcut modeller ve RF ayarları korunur.

71 otomatik kontrol geçti. Portable içinde yalnızca PCManager.exe var.
