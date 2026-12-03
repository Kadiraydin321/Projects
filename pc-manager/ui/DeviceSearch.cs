using System;
using System.Globalization;

namespace PCManager {
    internal static class DeviceSearch {
        static readonly CompareInfo Turkish = CultureInfo.GetCultureInfo("tr-TR").CompareInfo;

        internal static bool Matches(string query, params string[] fields) {
            if(string.IsNullOrWhiteSpace(query))return true;
            query=query.Trim();
            if(fields==null)return false;
            foreach(string value in fields) {
                if(string.IsNullOrEmpty(value))continue;
                // Keep ordinal behavior for IPv4/MAC and recognize Turkish dotted/dotless I in labels.
                if(value.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||
                    Turkish.IndexOf(value,query,CompareOptions.IgnoreCase)>=0)return true;
            }
            return false;
        }
    }
}
