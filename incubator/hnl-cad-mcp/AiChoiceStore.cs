using System;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Hnl.CadMcp {
 // Only an explicit selection from the model catalogue, not API keys, endpoints,
 // messages, file paths or arbitrary settings. Stored as one per-user registry value.
 internal sealed class AiChoiceStore {
  const string ValueName="AiChoiceV1";
  readonly string subkey;
  internal AiChoiceStore():this(@"Software\HNL\CAD MCP Pro\Preferences"){}
  internal AiChoiceStore(string path){
   if(String.IsNullOrWhiteSpace(path))throw new ArgumentException("Registry path required.");
   subkey=path;
  }
  internal static bool Valid(string provider,string model){
   if(model==null||model.Length>160)return false;
   if(provider=="Demo")return model=="offline-test";
   if(provider=="HNL Offline")return model=="hnl-rules";
   switch(provider){case "Gemini":case "OpenAI":case "Claude":case "Grok":case "DeepSeek":case "Ollama":break;default:return false;}
   if(model.Length==0)return true;
   if(!Regex.IsMatch(model,@"\A[A-Za-z0-9][A-Za-z0-9._:/-]{0,159}\z",RegexOptions.CultureInvariant))return false;
   if(model.Contains("..")||model.Contains("://")||model.StartsWith("sk-",StringComparison.OrdinalIgnoreCase)||model.StartsWith("AIza",StringComparison.OrdinalIgnoreCase)||model.StartsWith("xai-",StringComparison.OrdinalIgnoreCase))return false;
   return true;
  }
  internal bool TryLoad(out string provider,out string model){
   provider=null;model=null;
   using(var k=Registry.CurrentUser.OpenSubKey(subkey,false)){
    if(k==null)return false;
    var raw=k.GetValue(ValueName,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
    if(raw==null||raw.Length>200)return false;
    var p=raw.Split('|');
    if(p.Length!=2||!Valid(p[0],p[1]))return false;
    provider=p[0];model=p[1];return true;
   }
  }
  internal void Save(string provider,string model){
   if(!Valid(provider,model))throw new ArgumentException("Invalid AI selection.");
   using(var k=Registry.CurrentUser.CreateSubKey(subkey)){
    if(k==null)throw new InvalidOperationException("Cannot open local preferences.");
    k.SetValue(ValueName,provider+"|"+model,RegistryValueKind.String);
   }
  }
  internal void Forget(){
   using(var k=Registry.CurrentUser.OpenSubKey(subkey,true)){
    if(k!=null)k.DeleteValue(ValueName,false);
   }
  }
 }
}
