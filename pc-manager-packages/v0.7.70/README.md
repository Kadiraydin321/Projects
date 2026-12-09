# PC Manager v0.7.70

- Portable ZIP’te yalnızca PCManager.exe bulunur; .NET Framework 4.7.2+ gerekir.
- Kablo Kaybı → Cihazla ölç: Hızlı 1, Standart 3, Hassas 5 okuma. Referans ve kablo için ayrı ayrı gürültü (RF kapalı) ve taşıyıcı (RF açık) okunur. Kayıp, iki taşıyıcı ortancasının farkıdır. Standart ≥10 dB sinyal payı ve ≤1 dB okuma yayılımı; Hassas ≥15 dB ve ≤0,5 dB. Doğrulanamayan frekansta tarama durur, değer uydurulmaz.
- Sonuçta minimum/maksimum kayıp, en düşük sinyal payı ve tekrar yayılımı. CSV her noktayı ve ham okumaları içerir; eski XML formatı korunur.
- **Referansı kontrol et…**: RF kapalıyken ilk referans hattı yeniden kurulduğunda, isteğe bağlı üçüncü tarama sapmayı ölçer. 0,5 dB aşılırsa grafik/XML kapanır, teşhis CSV’si kalır. Bu eşik VNA kalibrasyonu veya ölçüm belirsizliği değildir.
- 125 odaklı otomatik kontrol geçti; x64/x86 derlendi. Fiziksel ölçüm tezgâhında denenmedi.
