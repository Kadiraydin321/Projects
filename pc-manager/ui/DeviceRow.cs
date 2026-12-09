using System;

namespace PCManager {
    public sealed class Device : System.ComponentModel.INotifyPropertyChanged {
        bool marked;
        string state,latency,lastCheck,mac,observedMac,name,address;
        internal int AddressRevision {get;private set;}
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        [System.Web.Script.Serialization.ScriptIgnore]
        public bool IsChecked {
            get=>marked;
            set{if(marked==value)return;marked=value;PropertyChanged?.Invoke(this,new System.ComponentModel.PropertyChangedEventArgs("IsChecked"));}
        }
        public string Name {get=>name;set=>Set(ref name,value,nameof(Name));}
        public string Address {
            get=>address;
            set{
                if(string.Equals(address,value,StringComparison.Ordinal))return;
                AddressRevision++;
                Set(ref address,value,nameof(Address));
            }
        }
        public string Mac {
            get=>mac;
            set{
                if(!Set(ref mac,value,nameof(Mac)))return;
                Changed(nameof(ExpectedMacDisplay));Changed(nameof(ObservedMacDisplay));
            }
        }
        [System.Web.Script.Serialization.ScriptIgnore]
        public string ExpectedMacDisplay=>DeviceMac.Display(Mac);
        [System.Web.Script.Serialization.ScriptIgnore]
        public string ObservedMac {
            get=>observedMac;
            set{if(Set(ref observedMac,value,nameof(ObservedMac)))Changed(nameof(ObservedMacDisplay));}
        }
        [System.Web.Script.Serialization.ScriptIgnore]
        public string ObservedMacDisplay=>DeviceMac.ObservedText(Mac,ObservedMac);
        public string State {get=>state;set=>Set(ref state,value,nameof(State));}
        public string Latency {get=>latency;set=>Set(ref latency,value,nameof(Latency));}
        [System.Web.Script.Serialization.ScriptIgnore]
        public string LastCheck {get=>lastCheck;set=>Set(ref lastCheck,value,nameof(LastCheck));}
        bool Set(ref string field,string value,string name){
            if(string.Equals(field,value,StringComparison.Ordinal))return false;
            field=value;Changed(name);return true;
        }
        void Changed(string name)=>PropertyChanged?.Invoke(this,new System.ComponentModel.PropertyChangedEventArgs(name));
        public override string ToString() {return Name;}
    }
}
