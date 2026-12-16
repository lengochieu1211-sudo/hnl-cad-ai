using System;
using System.Collections.Generic;
namespace Hnl.CadMcp {
 // R86 isolated contract: no Autodesk references, filesystem, DST or Xref access.
 // An adapter would need to establish stable database identity and revision under
 // a document lock, complete layout coverage, and authoritative dependency state.
 internal enum SheetDependency { Unknown, VerifiedUnlinked, Linked }
 internal sealed class LayoutStamp {
  internal readonly string Database,ActiveLayout;
  internal readonly long Revision;
  internal LayoutStamp(string database,long revision,string active){Database=database;Revision=revision;ActiveLayout=active;}
  internal bool Valid {get{return !String.IsNullOrWhiteSpace(Database)&&Revision>0&&!String.IsNullOrWhiteSpace(ActiveLayout);}}
  internal bool Same(LayoutStamp b){return b!=null&&Valid&&b.Valid&&Database==b.Database&&Revision==b.Revision&&ActiveLayout==b.ActiveLayout;}
 }
 internal sealed class LayoutRecord {
  internal readonly string Handle,Name,Metadata;
  internal readonly int Order,ViewportCount;
  internal readonly bool Model,Editable;
  internal readonly SheetDependency Dependency;
  // Metadata is an adapter-provided canonical snapshot of non-name state,
  // including paper settings, viewport identity/geometry and reference dependencies.
  internal LayoutRecord(string h,string n,int order,bool model,int viewports,string metadata,bool editable,SheetDependency dependency){
   Handle=h;Name=n;Order=order;Model=model;ViewportCount=viewports;Metadata=metadata;Editable=editable;Dependency=dependency;
  }
  internal bool SameExceptName(LayoutRecord b){
   return b!=null&&Handle==b.Handle&&Order==b.Order&&Model==b.Model&&ViewportCount==b.ViewportCount&&Metadata==b.Metadata&&Editable==b.Editable&&Dependency==b.Dependency;
  }
 }
 internal sealed class LayoutInventory {
  internal readonly bool Complete;
  readonly LayoutRecord[] rows;
  internal LayoutInventory(bool complete,LayoutRecord[] records){Complete=complete;rows=records==null?null:(LayoutRecord[])records.Clone();}
  internal LayoutRecord[] Rows(){return rows==null?null:(LayoutRecord[])rows.Clone();}
 }
 internal interface ILayoutRenameTransaction : IDisposable {
  LayoutStamp Context();
  LayoutInventory Inventory();
  // Single local layout name only; no tab activation, viewport change, external writes.
  void Rename(string handle,string name);
  void Commit();
 }
 internal sealed class LayoutRenameApproval {
  internal sealed class Ticket {
   internal readonly LayoutStamp Stamp;
   internal readonly string Handle,OldName,NewName;
   readonly LayoutRecord[] rows;
   internal Ticket(LayoutStamp stamp,LayoutRecord[] records,string handle,string oldName,string newName){
    Stamp=stamp;rows=(LayoutRecord[])records.Clone();Handle=handle;OldName=oldName;NewName=newName;
   }
   internal LayoutRecord[] Rows(){return (LayoutRecord[])rows.Clone();}
  }
  Ticket pending;
  readonly int thread=System.Threading.Thread.CurrentThread.ManagedThreadId;
  void Guard(){if(System.Threading.Thread.CurrentThread.ManagedThreadId!=thread)throw new InvalidOperationException("Wrong UI thread");}
  static bool Handle(string s){
   if(String.IsNullOrEmpty(s)||s.Length>16||s[0]=='0')return false;
   foreach(char c in s)if(!((c>='0'&&c<='9')||(c>='A'&&c<='F')))return false;return true;
  }
  // Deliberately conservative subset of layout names; no path-like or CAD syntax.
  static bool Name(string s){
   if(String.IsNullOrWhiteSpace(s)||s.Length>128||s.Trim()!=s)return false;
   foreach(char c in s)if(!(Char.IsLetterOrDigit(c)||c==' '||c=='_'||c=='-'||c=='.'))return false;
   return s!="."&&s!="..";
  }
  static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
  static LayoutRecord[] ValidRows(LayoutInventory inv,LayoutStamp stamp){
   if(inv==null||!inv.Complete||stamp==null||!stamp.Valid)return null;
   var rows=inv.Rows();if(rows==null||rows.Length<2||rows.Length>500)return null;
   var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   var ids=new HashSet<string>(StringComparer.Ordinal);
   var orders=new HashSet<int>();int models=0,active=0;
   foreach(var r in rows){
    if(r==null||!Handle(r.Handle)||!Name(r.Name)||r.Order<0||r.Order>=500||r.ViewportCount<0||
       String.IsNullOrEmpty(r.Metadata)||r.Metadata.Length>8192||!Enum.IsDefined(typeof(SheetDependency),r.Dependency)||
       !names.Add(r.Name)||!ids.Add(r.Handle)||!orders.Add(r.Order)||r.Model!=(r.Order==0)||r.Model!=Same(r.Name,"Model"))return null;
    if(r.Model)models++;
    if(r.Handle==stamp.ActiveLayout)active++;
   }
   return models==1&&active==1?rows:null;
  }
  static bool Verify(LayoutRecord[] actual,LayoutRecord[] expected,string renamed,string newName){
   if(actual==null||expected.Length!=actual.Length)return false;
   var byId=new Dictionary<string,LayoutRecord>(StringComparer.Ordinal);
   foreach(var r in actual)byId.Add(r.Handle,r);
   foreach(var old in expected){
    LayoutRecord now;if(!byId.TryGetValue(old.Handle,out now)||!old.SameExceptName(now)||
      now.Name!=(old.Handle==renamed?newName:old.Name))return false;
   }
   return true;
  }
  internal void Cancel(){Guard();pending=null;}
  internal Ticket Begin(LayoutStamp stamp,LayoutInventory inventory,string handle,string oldName,string newName){
   Guard();pending=null;
   var rows=ValidRows(inventory,stamp);
   if(rows==null||!Handle(handle)||!Name(oldName)||!Name(newName)||Same(oldName,newName)||Same(newName,"Model"))return null;
   LayoutRecord target=null;
   foreach(var r in rows){if(Same(r.Name,newName))return null;if(r.Handle==handle)target=r;}
   // Fail closed on unknown/linked sheet references and active layout rename.
   if(target==null||target.Name!=oldName||target.Model||!target.Editable||target.Dependency!=SheetDependency.VerifiedUnlinked||target.Handle==stamp.ActiveLayout)return null;
   pending=new Ticket(stamp,rows,handle,oldName,newName);return pending;
  }
  internal bool Apply(Ticket ticket,bool approved,Func<ILayoutRenameTransaction> open){
   Guard();bool valid=ticket!=null&&Object.ReferenceEquals(ticket,pending);pending=null;
   if(!valid||!approved||open==null)return false;
   using(var tx=open()){
    if(tx==null||!ticket.Stamp.Same(tx.Context()))return false;
    var expected=ticket.Rows();
    if(!Verify(ValidRows(tx.Inventory(),ticket.Stamp),expected,null,null)||!ticket.Stamp.Same(tx.Context()))return false;
    tx.Rename(ticket.Handle,ticket.NewName);
    if(!Verify(ValidRows(tx.Inventory(),ticket.Stamp),expected,ticket.Handle,ticket.NewName)||!ticket.Stamp.Same(tx.Context()))return false;
    tx.Commit();return true;
   }
  }
 }
}
