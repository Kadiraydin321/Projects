using System;

namespace PCManager {
    internal static class RfSignalMath {
        static bool Finite(double value)=>!double.IsNaN(value)&&!double.IsInfinity(value);
        static bool Positive(double value)=>Finite(value)&&value>0;

        // Constant rectangular pulses; average power is measured over the whole cycle.
        internal static (double PriSeconds,double PrfHz,double DutyPercent,double OffSeconds,double DifferenceDb,
            double? OnDbm,double? AverageDbm) Pulse(double widthSeconds,double timing,bool isRate,double? powerDbm,bool isAverage){
            if(!Positive(widthSeconds))throw new ArgumentException("Darbe süresi sıfırdan büyük olmalı.");
            if(!Positive(timing))throw new ArgumentException(isRate?"PRF sıfırdan büyük olmalı.":"PRI sıfırdan büyük olmalı.");
            double pri=isRate?1/timing:timing,prf=isRate?timing:1/timing;
            if(!Positive(pri)||!Positive(prf))throw new ArgumentException("Tekrar değeri hesaplama aralığının dışında.");
            double duty=widthSeconds/pri;
            if(duty>1+1e-12)throw new ArgumentException("Darbe süresi tekrar aralığından (PRI) uzun olamaz.");
            if(!Positive(duty))throw new ArgumentException("Süre oranı hesaplama aralığının dışında.");
            if(Math.Abs(duty-1)<=1e-12)duty=1;
            double difference=-10*Math.Log10(duty);
            double? on=null,average=null;
            if(powerDbm.HasValue){
                double p=powerDbm.Value;
                on=isAverage?p+difference:p;
                average=isAverage?p:p-difference;
                if(!Finite(on.Value)||!Finite(average.Value))throw new ArgumentException("Güç değeri hesaplama aralığının dışında.");
            }
            return (pri,prf,100*duty,duty==1?0:pri-widthSeconds,difference,on,average);
        }

        internal static (double FreeMetres,double CableMetres,double Wavelengths,double PhaseDegrees,double WrappedDegrees)
            ElectricalLength(double hz,double metres,double velocityFactor){
            if(!Positive(hz))throw new ArgumentException("Frekans sıfırdan büyük olmalı.");
            if(!Finite(metres)||metres<0)throw new ArgumentException("Kablo boyu negatif olamaz.");
            if(!Positive(velocityFactor)||velocityFactor>1)throw new ArgumentException("Hız faktörü 0’dan büyük, en fazla 1 olmalı.");
            const double c=299792458.0; // metres per second, exact SI value
            double free=c/hz,cable=free*velocityFactor;
            if(!Positive(free)||!Positive(cable))throw new ArgumentException("Dalga boyu hesaplama aralığının dışında.");
            double n=metres/cable,phase=360*n;
            if(!Finite(phase)||n>1e12)throw new ArgumentException("Elektriksel uzunluk hesaplama aralığının dışında.");
            double wrapped=360*(n-Math.Floor(n));
            return (free,cable,n,phase,wrapped>=360?0:wrapped);
        }
    }
}
