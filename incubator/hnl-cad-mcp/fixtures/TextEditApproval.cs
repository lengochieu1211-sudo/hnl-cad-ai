using System;
using System.Collections.Generic;
namespace Hnl.CadMcp {
 // R85 isolated prototype. Not compiled into Palette or exposed by MCP.
 // A native adapter must prove ownership, field/formula/format state and
 // canonical metadata before returning a slot. Unknown state is not editable.
 internal enum TextSlotKind { Text, MText, Attribute, TableCell }
 internal sealed class TextSlot {
  internal readonly TextSlotKind Kind;
  internal readonly string Owner,Child;
  internal readonly int Row,Column;
  internal TextSlot(TextSlotKind kind,string owner,string child=null,int row=-1,int column=-1){Kind=kind;Owner=owner;Child=child;Row=row;Column=column;}
  static bool Handle(string s){if(String.IsNullOrEmpty(s)||s.Length>16||s[0]=='0')return false;foreach(char c in s)if(!((c>='0'&&c<='9')||(c>='A'&&c<='F')))return false;return true;}
  internal bool Valid {get{
   if(!Handle(Owner))return false;
   switch(Kind){
    case TextSlotKind.Text:case TextSlotKind.MText:return Child==null&&Row==-1&&Column==-1;
    case TextSlotKind.Attribute:return Handle(Child)&&Child!=Owner&&Row==-1&&Column==-1;
    case TextSlotKind.TableCell:return Child==null&&Row>=0&&Row<100000&&Column>=0&&Column<10000;
    default:return false;
   }
  }}
  internal string Key {get{return Owner+":"+(int)Kind+":"+(Child??"")+":"+Row+":"+Column;}}
 }
 internal sealed class TextState {
  internal readonly TextSlot Slot;
  internal readonly string Value,Metadata;
  internal readonly bool PlainEditable;
  // PlainEditable must be false for fields, formulas, linked/merged/multicontent
  // cells, unknown formatting, locked layers, Xrefs, hidden/constant ATT,
  // nested entities or any unverified ownership. Metadata covers every
  // non-content property incl. format, style, alignment, position, owner/tag.
  internal TextState(TextSlot slot,string value,string metadata,bool plainEditable){Slot=slot;Value=value;Metadata=metadata;PlainEditable=plainEditable;}
 }
 internal sealed class TextChange {
  internal readonly TextState Before;
  internal readonly string After;
  internal TextChange(TextState before,string after){Before=before;After=after;}
 }
 internal interface ITextEditTransaction : IDisposable {
  ModifySnapshot Context();
  TextState Read(TextSlot slot);
  // Only logical plain content. Adapter must encode safely; never evaluate field,
  // formula or execute command. Dispose without Commit aborts staged changes.
  void SetPlainText(TextSlot slot,string value);
  void Commit();
 }
 internal sealed class TextEditApproval {
  internal sealed class Ticket {
   internal readonly ModifySnapshot Snapshot;
   readonly TextChange[] rows;
   internal Ticket(ModifySnapshot snapshot,TextChange[] source){Snapshot=snapshot;rows=(TextChange[])source.Clone();}
   internal TextChange[] Rows(){return (TextChange[])rows.Clone();}
  }
  Ticket pending;
  readonly int thread=System.Threading.Thread.CurrentThread.ManagedThreadId;
  void Guard(){if(System.Threading.Thread.CurrentThread.ManagedThreadId!=thread)throw new InvalidOperationException("Wrong UI thread");}
  // Conservative literal subset; no inline CAD escapes, field delimiters,
  // formatting braces, percent control sequences, formula prefixes or malformed UTF-16.
  internal static bool Plain(string value,TextSlotKind kind){
   if(value==null||value.Length>512||value.IndexOfAny(new[]{'\\','{','}','%'})>=0)return false;
   if(kind==TextSlotKind.TableCell&&value.TrimStart().StartsWith("=",StringComparison.Ordinal))return false;
   for(int i=0;i<value.Length;i++){
    char c=value[i];
    if(Char.IsHighSurrogate(c)){if(i+1>=value.Length||!Char.IsLowSurrogate(value[++i]))return false;continue;}
    if(Char.IsLowSurrogate(c))return false;
    if(Char.IsControl(c)&&!(c=='\n'&&kind==TextSlotKind.MText))return false;
   }
   return true;
  }
  static bool Safe(TextState s){return s!=null&&s.Slot!=null&&s.Slot.Valid&&s.PlainEditable&&!String.IsNullOrEmpty(s.Metadata)&&s.Metadata.Length<=8192&&Plain(s.Value,s.Slot.Kind);}
  static bool Matches(TextState s,TextState expected,string value){return Safe(s)&&s.Slot.Key==expected.Slot.Key&&s.Metadata==expected.Metadata&&s.Value==value;}
  internal void Cancel(){Guard();pending=null;}
  internal Ticket Begin(ModifySnapshot snapshot,TextChange[] rows){
   Guard();pending=null;
   if(snapshot==null||!snapshot.Valid||rows==null||rows.Length<1||rows.Length>20)return null;
   var seen=new HashSet<string>(StringComparer.Ordinal);
   var owners=new Dictionary<string,TextSlotKind>(StringComparer.Ordinal);
   var children=new HashSet<string>(StringComparer.Ordinal);bool changes=false;
   foreach(var r in rows){
    if(r==null||!Safe(r.Before)||!Plain(r.After,r.Before.Slot.Kind)||!seen.Add(r.Before.Slot.Key))return null;
    var slot=r.Before.Slot;TextSlotKind previous;
    if(children.Contains(slot.Owner)||(owners.TryGetValue(slot.Owner,out previous)&&previous!=slot.Kind))return null;
    owners[slot.Owner]=slot.Kind;
    if(slot.Kind==TextSlotKind.Attribute&&(owners.ContainsKey(slot.Child)||!children.Add(slot.Child)))return null;
    changes|=r.Before.Value!=r.After;
   }
   if(!changes)return null;
   pending=new Ticket(snapshot,rows);return pending;
  }
  internal bool Apply(Ticket ticket,bool approved,Func<ITextEditTransaction> open){
   Guard();bool valid=ticket!=null&&Object.ReferenceEquals(ticket,pending);pending=null;
   if(!valid||!approved||open==null)return false;
   using(var tx=open()){
    if(tx==null||!ticket.Snapshot.Matches(tx.Context()))return false;
    var rows=ticket.Rows();
    foreach(var r in rows)if(!Matches(tx.Read(r.Before.Slot),r.Before,r.Before.Value))return false;
    if(!ticket.Snapshot.Matches(tx.Context()))return false;
    foreach(var r in rows)if(r.Before.Value!=r.After)tx.SetPlainText(r.Before.Slot,r.After);
    // Re-read every approved slot; format drift or unexpected normalization aborts.
    foreach(var r in rows)if(!Matches(tx.Read(r.Before.Slot),r.Before,r.After))return false;
    if(!ticket.Snapshot.Matches(tx.Context()))return false;
    tx.Commit();return true;
   }
  }
 }
}
