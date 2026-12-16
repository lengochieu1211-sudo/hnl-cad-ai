using System;
using System.Collections.Generic;

namespace Hnl.CadMcp {
 // R84 isolated contract. NOT wired to CAD, COM, MCP tools or installer.
 // A future native adapter must bind session/revision to Document+Database
 // identity and own a document lock and an actual AutoCAD transaction.
 internal sealed class ModifySnapshot {
  internal readonly string Session;
  internal readonly long Revision;
  internal readonly int Units;
  internal readonly bool ModelSpace;
  internal ModifySnapshot(string session,long revision,int units,bool modelSpace){
   Session=session;Revision=revision;Units=units;ModelSpace=modelSpace;
  }
  internal bool Valid {get{return !String.IsNullOrWhiteSpace(Session)&&Revision>0&&Units>=0&&Units<=24&&ModelSpace;}}
  internal bool Matches(ModifySnapshot other){return other!=null&&Valid&&other.Valid&&Session==other.Session&&Revision==other.Revision&&Units==other.Units;}
 }
 internal sealed class ModifyRow {
  internal readonly string Handle,Kind,Before,After;
  internal ModifyRow(string handle,string kind,string before,string after){Handle=handle;Kind=kind;Before=before;After=after;}
 }
 internal sealed class ModifyEntity {
  internal readonly string Handle,Kind,Layer;
  internal readonly bool DirectModelSpace,Editable;
  internal ModifyEntity(string handle,string kind,string layer,bool direct,bool editable){Handle=handle;Kind=kind;Layer=layer;DirectModelSpace=direct;Editable=editable;}
 }
 internal interface IModifyTransaction : IDisposable {
  // Contract: all reads and writes are inside the same lock/transaction.
  // Dispose without successful Commit must abort every staged write.
  ModifySnapshot Context();
  ModifyEntity Read(string handle);
  bool LayerEditable(string name);
  void SetLayer(string handle,string name);
  void Commit();
 }
 internal sealed class ModifyApproval {
  internal sealed class Ticket {
   internal readonly ModifySnapshot Snapshot;
   readonly ModifyRow[] rows;
   internal Ticket(ModifySnapshot snapshot,ModifyRow[] source){Snapshot=snapshot;rows=(ModifyRow[])source.Clone();}
   internal ModifyRow[] Rows(){return (ModifyRow[])rows.Clone();}
  }
  Ticket pending;
  readonly int thread=System.Threading.Thread.CurrentThread.ManagedThreadId;
  void RequireThread(){if(System.Threading.Thread.CurrentThread.ManagedThreadId!=thread)throw new InvalidOperationException("Wrong UI thread");}
  static bool Name(string s){
   return !String.IsNullOrWhiteSpace(s)&&s.Length<=255&&s.Trim()==s&&s.IndexOfAny(new[]{'*','?','<','>','|'})<0&&!HasControl(s);
  }
  static bool HasControl(string s){foreach(char c in s)if(Char.IsControl(c))return true;return false;}
  static bool Handle(string s){
   if(String.IsNullOrEmpty(s)||s.Length>16||s[0]=='0')return false;
   foreach(char c in s)if(!((c>='0'&&c<='9')||(c>='A'&&c<='F')))return false;
   return true;
  }
  static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
  internal void Cancel(){RequireThread();pending=null;}
  internal Ticket Begin(ModifySnapshot snapshot,ModifyRow[] rows){
   RequireThread();pending=null;
   if(snapshot==null||!snapshot.Valid||rows==null||rows.Length<1||rows.Length>100)return null;
   var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   string target=null;bool changes=false;
   foreach(var r in rows){
    if(r==null||!Handle(r.Handle)||!Name(r.Kind)||!Name(r.Before)||!Name(r.After)||!seen.Add(r.Handle))return null;
    if(target==null)target=r.After;
    if(!Same(target,r.After))return null;
    changes|=!Same(r.Before,r.After);
   }
   if(!changes)return null;
   pending=new Ticket(snapshot,rows);return pending;
  }
  // The caller must display exact ticket rows, obtain explicit local approval,
  // and pass only an actual lock+transaction adapter (mock in R84).
  internal bool Apply(Ticket ticket,bool approved,Func<IModifyTransaction> open){
   RequireThread();bool valid=ticket!=null&&Object.ReferenceEquals(ticket,pending);
   pending=null; // consume even on refusal, failure or stale context
   if(!valid||!approved||open==null)return false;
   using(var tx=open()){
    if(tx==null||!ticket.Snapshot.Matches(tx.Context()))return false;
    var rows=ticket.Rows();
    // Complete preflight before the first write.
    foreach(var row in rows){
     var entity=tx.Read(row.Handle);
     if(entity==null||!entity.DirectModelSpace||!entity.Editable||!String.Equals(entity.Handle,row.Handle,StringComparison.Ordinal)||
       !String.Equals(entity.Kind,row.Kind,StringComparison.Ordinal)||!Same(entity.Layer,row.Before)||
       !tx.LayerEditable(row.Before)||!tx.LayerEditable(row.After))return false;
    }
    if(!ticket.Snapshot.Matches(tx.Context()))return false;
    foreach(var row in rows)if(!Same(row.Before,row.After))tx.SetLayer(row.Handle,row.After);
    // Verify actual staged results, including no-op rows, inside the same transaction.
    foreach(var row in rows){
     var entity=tx.Read(row.Handle);
     if(entity==null||!entity.DirectModelSpace||!entity.Editable||!String.Equals(entity.Handle,row.Handle,StringComparison.Ordinal)||
       !String.Equals(entity.Kind,row.Kind,StringComparison.Ordinal)||!Same(entity.Layer,row.After)||
       !tx.LayerEditable(row.Before)||!tx.LayerEditable(row.After))return false;
    }
    // Context check must not count staged changes as externally committed revision.
    if(!ticket.Snapshot.Matches(tx.Context()))return false;
    tx.Commit();return true;
   }
  }
 }
}
