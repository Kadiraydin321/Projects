using System;
using System.Collections.Generic;

namespace PCManager {
    internal static class RfCableLossMath {
        const double HundredFeetMetres=30.48;
        internal sealed class Model {
            internal readonly string Brand,Name,Source,Method;
            internal readonly double MinMhz,MaxMhz,Ohms;
            readonly double a,b,unitMhz,referenceMetres;
            readonly double[] tableF,tableLoss;
            internal Model(string brand,string name,double minMhz,double maxMhz,double ohms,double a,double b,
                double unitMhz,double referenceMetres,string source){
                Brand=brand;Name=name;MinMhz=minMhz;MaxMhz=maxMhz;Ohms=ohms;this.a=a;this.b=b;
                this.unitMhz=unitMhz;this.referenceMetres=referenceMetres;Source=source;Method="Üretici formülü · tipik kayıp";
            }
            internal Model(string brand,string name,double ohms,double[] tableF,double[] tableLoss,string source){
                Brand=brand;Name=name;Ohms=ohms;this.tableF=tableF;this.tableLoss=tableLoss;
                MinMhz=tableF[0];MaxMhz=tableF[tableF.Length-1];Source=source;
                Method="Üretici tablosu · ara değerler doğrusal hesaplanır";
            }
            public override string ToString()=>Name;
            internal double LossPerMetre(double freqMhz){
                if(!Finite(freqMhz)||freqMhz<MinMhz||freqMhz>MaxMhz)
                    throw new ArgumentException("Frekans, seçilen modelin katalog aralığında olmalı.");
                if(tableF==null){
                    double f=freqMhz/unitMhz;
                    return (a*Math.Sqrt(f)+b*f)/referenceMetres;
                }
                int hit=Array.BinarySearch(tableF,freqMhz);
                if(hit>=0)return tableLoss[hit]/HundredFeetMetres;
                int hi=~hit,lo=hi-1;
                return (tableLoss[lo]+(tableLoss[hi]-tableLoss[lo])*(freqMhz-tableF[lo])/(tableF[hi]-tableF[lo]))/HundredFeetMetres;
            }
        }
        internal static readonly IReadOnlyList<Model> Models=Array.AsReadOnly(new[]{
            new Model("HUBER+SUHNER","SUCOFLEX 103",200,33000,50,0.2836,0.0071,1000,1,
                "https://www.hubersuhner.com/Asset/eyJpZGVudGlmaWVyIjo3NjUzOCwidHlwZSI6ImFzc2V0In0/Kcvpa4sigfg2_1cg/H-S_SUCOFLEX_103_EN.pdf#page=2"),
            new Model("HUBER+SUHNER","SUCOFLEX 104",200,26500,50,0.2291,0.0071,1000,1,
                "https://www.hubersuhner.com/Asset/eyJpZGVudGlmaWVyIjo3NjUyOCwidHlwZSI6ImFzc2V0In0/1alKEp0OlDt51ov3/H%2BS_SUCOFLEX_104_EN.PDF#page=2"),
            new Model("HUBER+SUHNER","SUCOFLEX 106",200,18000,50,0.15,0.0071,1000,1,
                "https://www.hubersuhner.com/Asset/eyJpZGVudGlmaWVyIjo3NjU0NCwidHlwZSI6ImFzc2V0In0/_jhxJiy6SPbu97QN/H%2BS_SUCOFLEX_106_EN.PDF#page=2"),
            new Model("Times Microwave","LMR-240",30,8000,50,0.242080,0.000330,1,HundredFeetMetres,
                "https://timesmicrowave.com/wp-content/uploads/2022/06/lmr-240-datasheet.pdf#page=2"),
            new Model("Times Microwave","LMR-400",30,8000,50,0.122290,0.000260,1,HundredFeetMetres,
                "https://timesmicrowave.com/wp-content/uploads/2022/06/lmr-400-datasheet.pdf#page=2"),
            new Model("Belden","1694A",75,
                new[]{1d,3.58,5,6,7,10,12,25,67.5,71.5,88.5,100,135,143,180,270,360,540,720,750,1000,1500,2000,2250,3000,4500,6000},
                new[]{.24,.44,.52,.57,.61,.71,.78,1.08,1.65,1.69,1.86,1.95,2.24,2.3,2.57,3.17,3.69,4.5,5.3,5.4,6.3,7.8,9.2,9.8,11.5,14.5,17.7},
                "https://catalog.belden.com/techdata/EN/1694A_techdata.pdf#page=2")
        });
        static bool Finite(double n)=>!double.IsNaN(n)&&!double.IsInfinity(n);
        internal static (double CableDb,double TotalDb,double InputDbm,double OutputDbm,double OutputVrms) Budget(
            double lossPerMetre,double metres,double extraLoss,double levelDbm,double impedance,bool fromTarget){
            if(!Finite(lossPerMetre)||lossPerMetre<0||!Finite(metres)||metres<0||!Finite(extraLoss)||extraLoss<0)
                throw new ArgumentException("Uzunluk ve kayıp değerleri negatif olamaz.");
            if(!Finite(levelDbm)||!Finite(impedance)||impedance<=0)
                throw new ArgumentException("Geçerli bir güç seviyesi ve empedans gir.");
            double cable=lossPerMetre*metres,total=cable+extraLoss;
            double input=fromTarget?levelDbm+total:levelDbm,output=fromTarget?levelDbm:levelDbm-total;
            if(!Finite(total)||!Finite(input)||!Finite(output))throw new ArgumentException("Değer hesaplama aralığının dışında.");
            double volts=RfCalculatorMath.Power(output,RfCalculatorMath.PowerUnit.Dbm,impedance).Vrms;
            return (cable,total,input,output,volts);
        }
    }
}
