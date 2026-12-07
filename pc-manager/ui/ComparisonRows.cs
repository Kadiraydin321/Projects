using System;

namespace PCManager {
    public sealed class FolderRow {
        public string PathText {get;set;}
        public string RelativeA {get;set;}
        public string RelativeB {get;set;}
        public string KindCodeA {get;set;}
        public string KindCodeB {get;set;}
        public string TypeText {get;set;}
        public string Status {get;set;}
        public string Detail {get;set;}
        public string DateA {get;set;}
        public string DateB {get;set;}
        public DateTime? StampA {get;set;}
        public DateTime? StampB {get;set;}
    }
    public sealed class DiffRow {
        public string Flag {get;set;}
        public string LineA {get;set;}
        public string LineB {get;set;}
        public string TextA {get;set;}
        public string TextB {get;set;}
    }
    public sealed class HexRow {
        public long Address {get;set;}
        public string Offset {get;set;}
        public string BytesA {get;set;}
        public string BytesB {get;set;}
        public string Marks {get;set;}
        public string AsciiA {get;set;}
        public string AsciiB {get;set;}
        public int DifferentCount {get;set;}
        public bool HasDifferences=>DifferentCount>0;
    }

}
