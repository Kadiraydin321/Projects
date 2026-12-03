// Smoke test only: .NET Core does not ship System.Web.Extensions.
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace System.Web.Script.Serialization {
    sealed class JavaScriptSerializer {
        public int MaxJsonLength {get;set;}
        public int RecursionLimit {get;set;}
        public string Serialize(object value)=>JsonSerializer.Serialize(value);
        public object DeserializeObject(string value) {
            using(var doc=JsonDocument.Parse(value,new JsonDocumentOptions{MaxDepth=RecursionLimit}))return Convert(doc.RootElement);
        }
        static object Convert(JsonElement value) {
            switch(value.ValueKind){
                case JsonValueKind.Array:return value.EnumerateArray().Select(Convert).ToArray();
                case JsonValueKind.Object:return value.EnumerateObject().ToDictionary(x=>x.Name,x=>Convert(x.Value));
                case JsonValueKind.String:return value.GetString();
                case JsonValueKind.True:return true;
                case JsonValueKind.False:return false;
                case JsonValueKind.Number:return value.TryGetInt32(out var n)?(object)n:value.GetInt64();
                default:return null;
            }
        }
    }
}
