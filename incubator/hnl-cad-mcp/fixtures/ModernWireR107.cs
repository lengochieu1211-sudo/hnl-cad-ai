using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Hnl.CadMcp {
 // R107 test-only candidate. No product inclusion, host binding or request serialization.
 internal static class ModernWireR107 {
  internal const int MaxChars=2097152,MaxNodes=200000;
  static readonly UTF8Encoding StrictUtf8=new UTF8Encoding(false,true);
  static ArgumentException Bad(){return new ArgumentException("Invalid modern wire fixture.");}
  internal static Dictionary<string,object> Read(string raw,int nodeLimit=MaxNodes){
   if(String.IsNullOrWhiteSpace(raw)||raw.Length>MaxChars||nodeLimit<1||nodeLimit>MaxNodes)throw Bad();
   try{
    StrictUtf8.GetByteCount(raw);
    using(var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=64,AllowTrailingCommas=false,CommentHandling=JsonCommentHandling.Disallow})){
     int remaining=nodeLimit;
     var value=ConvertNode(doc.RootElement,ref remaining) as Dictionary<string,object>;
     if(value==null)throw Bad();
     return value;
    }
   }catch(JsonException){throw Bad();}
   catch(InvalidOperationException){throw Bad();}
   catch(EncoderFallbackException){throw Bad();}
  }
  static object ConvertNode(JsonElement value,ref int remaining){
   if(remaining--<=0)throw Bad();
   switch(value.ValueKind){
    case JsonValueKind.Object:
     var result=new Dictionary<string,object>(StringComparer.Ordinal);
     foreach(var prop in value.EnumerateObject()){
      if(result.ContainsKey(prop.Name))throw Bad();
      result.Add(prop.Name,ConvertNode(prop.Value,ref remaining));
     }
     return result;
    case JsonValueKind.Array:
     var list=new List<object>();
     foreach(var item in value.EnumerateArray())list.Add(ConvertNode(item,ref remaining));
     return list.ToArray();
    case JsonValueKind.String:
     string text=value.GetString();StrictUtf8.GetByteCount(text);return text;
    case JsonValueKind.True:return true;
    case JsonValueKind.False:return false;
    case JsonValueKind.Null:return null;
    case JsonValueKind.Number:
     int i;long l;double d;
     if(value.TryGetInt32(out i))return i;
     if(value.TryGetInt64(out l))return l;
     if(!value.TryGetDouble(out d)||Double.IsNaN(d)||Double.IsInfinity(d))throw Bad();
     return d;
    default:throw Bad();
   }
  }
 }
}
