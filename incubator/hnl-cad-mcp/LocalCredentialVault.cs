using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Hnl.CadMcp {
 // R63: isolated component, NOT connected to Palette or engine while incident is open.
 // Explicit opt-in integration must never copy this directory into backups.
 // DPAPI CurrentUser protects at rest, not against software running as the same user.
 internal sealed class LocalCredentialVault {
  const int MaxPlain=4096,MaxBlob=16384;
  static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
  readonly string root;
  internal static LocalCredentialVault ForCurrentUser(){
   string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
   if(String.IsNullOrWhiteSpace(local))throw new InvalidOperationException("Local user profile is unavailable.");
   return new LocalCredentialVault(Path.Combine(local,"HNL CAD MCP Pro Credentials"));
  }
  internal LocalCredentialVault(string folder){
   if(String.IsNullOrWhiteSpace(folder)||!Path.IsPathRooted(folder))throw new ArgumentException("Local credential directory required.");
   root=Path.GetFullPath(folder);
  }
  internal static bool Supports(string provider){
   switch(provider){case "Gemini":case "OpenAI":case "Claude":case "Grok":case "DeepSeek":return true;default:return false;}
  }
  string Slot(string provider){
   if(!Supports(provider))throw new ArgumentException("Unsupported credential provider.");
   return Path.Combine(root,provider+".dpapi");
  }
  static byte[] Entropy(string provider){return Utf8.GetBytes("HNL.CAD.MCP.Credential.v1/"+provider);}
  static void Clear(byte[] bytes){if(bytes!=null)Array.Clear(bytes,0,bytes.Length);}
  static void CheckSecret(string key){
   if(String.IsNullOrWhiteSpace(key)||key.Length>MaxPlain||key!=key.Trim())throw new ArgumentException("Invalid credential length or whitespace.");
   foreach(char c in key)if(Char.IsControl(c))throw new ArgumentException("Invalid credential characters.");
   if(Utf8.GetByteCount(key)>MaxPlain)throw new ArgumentException("Credential too long.");
  }
  static void CheckEntry(string path,bool directory){
   FileAttributes attr=File.GetAttributes(path);
   if((attr&FileAttributes.ReparsePoint)!=0||((attr&FileAttributes.Directory)!=0)!=directory)throw new IOException("Unexpected credential storage entry.");
  }
  // File.Exists/Directory.Exists suppress access and malformed-entry errors.
  // Only genuine missing entries are optional; wrong types and reparse points fail closed.
  static bool EntryExists(string path,bool directory){
   try{CheckEntry(path,directory);return true;}
   catch(FileNotFoundException){return false;}
   catch(DirectoryNotFoundException){return false;}
  }
  bool CheckRoot(bool create){
   if(EntryExists(root,true))return true;
   if(!create)return false;
   Directory.CreateDirectory(root);
   CheckEntry(root,true);
   return true;
  }
  internal void Save(string provider,string key){
   string path=Slot(provider);CheckSecret(key);CheckRoot(true);
   EntryExists(path,false);
   byte[] plain=null,blob=null;
   string temp=Path.Combine(root,Guid.NewGuid().ToString("N")+".tmp");bool owned=false;
   try{
    plain=Utf8.GetBytes(key);blob=ProtectedData.Protect(plain,Entropy(provider),DataProtectionScope.CurrentUser);
    if(blob.Length<1||blob.Length>MaxBlob)throw new CryptographicException("Invalid encrypted credential.");
    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
     owned=true;stream.Write(blob,0,blob.Length);stream.Flush(true);
    }
    if(!CheckRoot(false))throw new IOException("Credential directory disappeared.");
    if(EntryExists(path,false)){
     File.Replace(temp,path,null);
    }else File.Move(temp,path);
    owned=false;
   }finally{
    Clear(plain);Clear(blob);
    if(owned){try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
   }
  }
  internal string Load(string provider){
   string path=Slot(provider);if(!CheckRoot(false)||!EntryExists(path,false))return null;
   byte[] blob=null,plain=null;
   try{
    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
     long n=stream.Length;if(n<1||n>MaxBlob)throw new IOException("Invalid encrypted credential length.");
     blob=new byte[(int)n];int offset=0;while(offset<blob.Length){int read=stream.Read(blob,offset,blob.Length-offset);if(read==0)throw new IOException("Incomplete encrypted credential.");offset+=read;}
     if(stream.ReadByte()!=-1)throw new IOException("Encrypted credential changed.");
    }
    plain=ProtectedData.Unprotect(blob,Entropy(provider),DataProtectionScope.CurrentUser);
    if(plain.Length<1||plain.Length>MaxPlain)throw new CryptographicException("Invalid credential payload.");
    string key=Utf8.GetString(plain);CheckSecret(key);return key;
   }finally{Clear(blob);Clear(plain);}
  }
  internal void Forget(string provider){
   string path=Slot(provider);if(!CheckRoot(false)||!EntryExists(path,false))return;
   File.Delete(path);
  }
 }
}
