using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Hnl.CadMcp {
 // Isolated compatibility experiment. No process, disk, API, CAD or credential access.
 internal static class ModernRequestR108 {
  const int MaxNodes=200000, MaxChars=1500000;
  static readonly UTF8Encoding Strict=new UTF8Encoding(false,true);
  static ArgumentException Bad(){return new ArgumentException("Invalid synthetic modern request.");}
  static void Text(string value,ref int remaining){
   if(value==null||value.Length>remaining)throw Bad();
   Strict.GetByteCount(value);
   remaining-=value.Length;
  }
  static void Check(object value,int depth,ref int nodes,ref int chars){
   if(depth>64||nodes--<=0)throw Bad();
   if(value==null||value is bool||value is int||value is long)return;
   if(value is string){Text((string)value,ref chars);return;}
   if(value is double){
    double d=(double)value;if(Double.IsNaN(d)||Double.IsInfinity(d))throw Bad();return;
   }
   if(value.GetType()==typeof(Dictionary<string,object>)){
    foreach(var entry in (Dictionary<string,object>)value){
     Text(entry.Key,ref chars);Check(entry.Value,depth+1,ref nodes,ref chars);
    }
    return;
   }
   if(value.GetType()==typeof(Dictionary<string,string>)){
    foreach(var entry in (Dictionary<string,string>)value){
     Text(entry.Key,ref chars);Check(entry.Value,depth+1,ref nodes,ref chars);
    }
    return;
   }
   var type=value.GetType();
   if(type==typeof(List<Dictionary<string,object>>)||type==typeof(Dictionary<string,string>[])||
      type==typeof(object[])||type==typeof(double[])||type==typeof(double[][])||type==typeof(double[][][])){
    foreach(object item in (IList)value)Check(item,depth+1,ref nodes,ref chars);
    return;
   }
   throw Bad();
  }
  static byte[] Encode(object value,int cap){
   if(value==null||cap<1||cap>MaxChars)throw Bad();
   int nodes=MaxNodes,chars=cap;Check(value,0,ref nodes,ref chars);
   byte[] data;
   try{data=JsonSerializer.SerializeToUtf8Bytes(value,new JsonSerializerOptions{MaxDepth=64});}
   catch(JsonException){throw Bad();}
   if(data.Length>cap)throw Bad();
   return data;
  }
  // Match existing Go wire byte ceilings. Actual Go validation remains mandatory.
  internal static byte[] Request(Dictionary<string,object> input){
   if(input==null||input.GetType()!=typeof(Dictionary<string,object>))throw Bad();
   object attachment,action;
   bool has=input.TryGetValue("Attachment",out attachment)&&attachment!=null;
   if(has&&(!input.TryGetValue("Action",out action)||!Object.Equals(action,"plan")))throw Bad();
   return Encode(input,has?1500000:65536);
  }
  // Same serializer, same session only. Do not migrate a pending approval across runtimes.
  internal static string Snapshot(List<Dictionary<string,object>> selection){
   if(selection==null||selection.Count<1||selection.Count>40)throw Bad();
   return Strict.GetString(Encode(selection,65536));
  }
  internal static string LibraryKey(string id,double[][][] paths){
   if(String.IsNullOrWhiteSpace(id)||id.Length>64||paths==null)throw Bad();
   // Length prefix prevents ambiguous ID/path concatenation; no cross-runtime cache reuse.
   return id.Length+":"+id+":"+Strict.GetString(Encode(paths,209715));
  }
 }
 public static class ModernRequestRegressionR108 {
  static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS R108 "+name);}
  static bool Reject(Action a){try{a();return false;}catch(ArgumentException){return true;}}
  static Dictionary<string,object> Row(string handle,double x){
   return new Dictionary<string,object>{{"kind","line"},{"handle",handle},{"values",new double[]{0,0,0,x,100,0}}};
  }
  static Dictionary<string,object> Input(){
   return new Dictionary<string,object>{{"Action","plan"},{"Provider","Demo"},{"Model",""},{"Key",""},{"Prompt","Vẽ trần thạch cao 🏠"},{"Units",4}};
  }
  public static void Run(){
   var a=Input();var bytes=ModernRequestR108.Request(a);
   var decoded=ModernWireR107.Read(Encoding.UTF8.GetString(bytes));
   Check((string)decoded["Prompt"]==(string)a["Prompt"]&&decoded["Units"] is int,"UTF8 Vietnamese and integer units");
   Check(bytes[0]==(byte)'{'&&((string)decoded["Key"])=="","no BOM and empty synthetic key");
   a["History"]=new[]{new Dictionary<string,string>{{"User","Vẽ phòng"},{"Assistant","Đề xuất"}}};
   a["Selection"]=new List<Dictionary<string,object>>{Row("A1",12.5)};
   decoded=ModernWireR107.Read(Encoding.UTF8.GetString(ModernRequestR108.Request(a)));
   Check(((IList)decoded["History"]).Count==1&&((IList)decoded["Selection"]).Count==1,"history and selection shape");
   var rows=(List<Dictionary<string,object>>)a["Selection"];string first=ModernRequestR108.Snapshot(rows);
   Check(first==ModernRequestR108.Snapshot(new List<Dictionary<string,object>>{Row("A1",12.5)}),"identical selection snapshot");
   Check(first!=ModernRequestR108.Snapshot(new List<Dictionary<string,object>>{Row("A2",12.5)}),"changed handle");
   Check(first!=ModernRequestR108.Snapshot(new List<Dictionary<string,object>>{Row("A1",12.500000000000002)}),"adjacent double coordinate change");
   Check(ModernRequestR108.Snapshot(new List<Dictionary<string,object>>{Row("A1",1),Row("A2",2)})!=ModernRequestR108.Snapshot(new List<Dictionary<string,object>>{Row("A2",2),Row("A1",1)}),"selection order retained");
   rows[0]["values"]=new double[]{0,0,0,13,100,0};
   Check(first!=ModernRequestR108.Snapshot(rows),"snapshot independent of mutation");
   Check(Reject(()=>ModernRequestR108.Snapshot(new List<Dictionary<string,object>>{Row("A1",Double.NaN)})),"nonfinite value denied");
   Check(Reject(()=>ModernRequestR108.Snapshot(new List<Dictionary<string,object>>())),"empty selection denied");
   var tooMany=new List<Dictionary<string,object>>();for(int i=0;i<41;i++)tooMany.Add(Row("A1",i));
   Check(Reject(()=>ModernRequestR108.Snapshot(tooMany)),"selection count cap");
   a=Input();a["Prompt"]=new string('x',65536);
   Check(Reject(()=>ModernRequestR108.Request(a)),"wire byte cap includes envelope");
   a=Input();a["Prompt"]=new string('ệ',20000);
   Check(Reject(()=>ModernRequestR108.Request(a)),"escaped Unicode byte cap");
   a=Input();a["Prompt"]=new string((char)0xD800,1);
   Check(Reject(()=>ModernRequestR108.Request(a)),"invalid UTF16 denied");
   a=Input();a["unknown"]=new object();
   Check(Reject(()=>ModernRequestR108.Request(a)),"unsupported CLR object denied");
   a=Input();a["recursive"]=a;
   Check(Reject(()=>ModernRequestR108.Request(a)),"cyclic graph bounded");
   a=Input();a["Attachment"]=new Dictionary<string,object>{{"mime","text/plain"},{"data","dGVzdA=="}};
   decoded=ModernWireR107.Read(Encoding.UTF8.GetString(ModernRequestR108.Request(a)));
   Check((string)((Dictionary<string,object>)decoded["Attachment"])["data"]=="dGVzdA==","synthetic attachment preserved");
   a["Action"]="models";Check(Reject(()=>ModernRequestR108.Request(a)),"attachment nonplan denied");
   a=Input();a["Attachment"]=new Dictionary<string,object>{{"mime","text/plain"},{"data",new string('A',1500000)}};
   Check(Reject(()=>ModernRequestR108.Request(a)),"attachment wire ceiling");
   var paths=new[]{new[]{new[]{0.0,0.0},new[]{1.0,2.0}}};
   string key=ModernRequestR108.LibraryKey("toilet1",paths);
   Check(key==ModernRequestR108.LibraryKey("toilet1",paths)&&key!=ModernRequestR108.LibraryKey("toilet2",paths),"library key identity");
   paths[0][1][1]=2.0000000000000004;
   Check(key!=ModernRequestR108.LibraryKey("toilet1",paths),"library coordinate change");
  }
  // Only hardcoded synthetic request; no credentials or drawing data.
  public static byte[] DemoBytes(){return ModernRequestR108.Request(Input());}
 }
}
