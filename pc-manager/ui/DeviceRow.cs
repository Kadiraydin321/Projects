using System;

namespace PCManager {
    public sealed class Device : System.ComponentModel.INotifyPropertyChanged {
        bool marked;
        string state,latency,verification,lastCheck;
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        [System.Web.Script.Serialization.ScriptIgnore]
        public bool IsChecked {
            get=>marked;
            set{if(marked==value)return;marked=value;PropertyChanged?.Invoke(this,new System.ComponentModel.PropertyChangedEventArgs("IsChecked"));}
        }
        public string Name {get;set;}
        public string Address {get;set;}
        public string Mac {get;set;}
        public string State {get=>state;set=>Set(ref state,value,nameof(State));}
        public string Latency {get=>latency;set=>Set(ref latency,value,nameof(Latency));}
        public string Verification {get=>verification;set=>Set(ref verification,value,nameof(Verification));}
        [System.Web.Script.Serialization.ScriptIgnore]
        public string LastCheck {get=>lastCheck;set=>Set(ref lastCheck,value,nameof(LastCheck));}
        void Set(ref string field,string value,string name){
            if(string.Equals(field,value,StringComparison.Ordinal))return;
            field=value;PropertyChanged?.Invoke(this,new System.ComponentModel.PropertyChangedEventArgs(name));
        }
        public override string ToString() {return Name;}
    }
}
