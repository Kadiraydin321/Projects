using System;
using System.Globalization;

namespace PCManager {
    internal static class RfCalculatorMath {
        internal enum PowerUnit { Dbm, Watts, Milliwatts, VoltsRms }
        internal enum MatchUnit { ReturnLoss, S11, Vswr }
        internal const double LightMetresPerNs=0.299792458;
        internal static bool TryNumber(string text,out double value) {
            return (double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value)||
                double.TryParse(text,NumberStyles.Float,CultureInfo.GetCultureInfo("tr-TR"),out value))&&Finite(value);
        }
        static bool Finite(double n)=>!double.IsNaN(n)&&!double.IsInfinity(n);

        // Keysight 89600 VSA, Useful Formulas and Conversions: P = Vrms²/R.
        internal static (double Dbm,double Watts,double Vrms) Power(double input,PowerUnit unit,double ohms) {
            if(!Finite(input)||!Finite(ohms)||ohms<=0)throw new ArgumentException("Sonlu bir değer ve sıfırdan büyük yük direnci gir.");
            if(unit!=PowerUnit.Dbm&&input<=0)throw new ArgumentException("Güç veya RMS gerilim sıfırdan büyük olmalı.");
            double logWatts;
            switch(unit) {
                case PowerUnit.Dbm:logWatts=input/10-3;break;
                case PowerUnit.Watts:logWatts=Math.Log10(input);break;
                case PowerUnit.Milliwatts:logWatts=Math.Log10(input)-3;break;
                case PowerUnit.VoltsRms:logWatts=2*Math.Log10(input)-Math.Log10(ohms);break;
                default:throw new ArgumentException("Geçersiz güç birimi.");
            }
            double watts=Math.Pow(10,logWatts),vrms=Math.Pow(10,(logWatts+Math.Log10(ohms))/2);
            if(!Finite(watts)||watts==0||!Finite(vrms)||vrms==0)throw new ArgumentException("Değer hesaplama aralığının dışında.");
            return ((logWatts+3)*10,watts,vrms);
        }
        // R&S RF Fundamentals Part 3: VSWR = (1+|Γ|)/(1-|Γ|); RL = -20 log10|Γ|.
        internal static (double ReturnLoss,double S11,double Vswr,double Reflection,double ReflectedPercent) Match(double input,MatchUnit unit) {
            if(!Finite(input))throw new ArgumentException("Sonlu bir ölçüm değeri gir.");
            double reflection,loss,vswr;
            switch(unit) {
                case MatchUnit.ReturnLoss:
                case MatchUnit.S11:
                    loss=unit==MatchUnit.S11?-input:input;
                    if(loss<0)throw new ArgumentException(unit==MatchUnit.S11?
                        "Pasif yük için S11 değeri 0 dB veya daha küçük olmalı.":"Geri dönüş kaybı 0 dB veya daha büyük olmalı.");
                    reflection=Math.Pow(10,-loss/20);
                    if(loss==0)vswr=double.PositiveInfinity;
                    else {
                        // 1 - exp(-x) would round to zero for very small x.
                        double x=loss*(Math.Log(10)/20);
                        double denominator=x<1e-5?x*(1-x*(0.5-x/6)):1-reflection;
                        vswr=(1+reflection)/denominator;
                    }
                    break;
                case MatchUnit.Vswr:
                    if(input<1)throw new ArgumentException("VSWR en az 1 olmalı. 2:1 için 2 yaz.");
                    reflection=(input-1)/(input+1);
                    loss=input==1?double.PositiveInfinity:input>1e8?(40/Math.Log(10))/input:-20*Math.Log10(reflection);
                    vswr=input;break;
                default:throw new ArgumentException("Geçersiz ölçüm birimi.");
            }
            return (loss,-loss,vswr,reflection,100*reflection*reflection);
        }
        // Keysight VNA Time Domain: reflection delay is round-trip; transmission delay is one-way.
        internal static (double Metres,double OneWayNs,double RoundTripNs) Cable(double input,bool fromLength,double velocityFactor,bool roundTrip) {
            if(!Finite(input)||input<0)throw new ArgumentException("Uzunluk veya gecikme negatif olamaz.");
            if(!Finite(velocityFactor)||velocityFactor<=0||velocityFactor>1)throw new ArgumentException("Hız faktörünü 0 ile 1 arasında gir. Örnek: 0,66.");
            double speed=LightMetresPerNs*velocityFactor;
            double oneWay=fromLength?input/speed:input/(roundTrip?2:1);
            double metres=fromLength?input:oneWay*speed,twoWay=oneWay*2;
            if(!Finite(metres)||!Finite(twoWay)||(input>0&&(metres==0||oneWay==0)))
                throw new ArgumentException("Değer hesaplama aralığının dışında.");
            return (metres,oneWay,twoWay);
        }
    }
}
