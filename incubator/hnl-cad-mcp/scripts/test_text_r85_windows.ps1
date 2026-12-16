$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$base=[IO.File]::ReadAllText((Join-Path $PWD 'fixtures/ModifyApproval.cs'),[Text.Encoding]::UTF8)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'fixtures/TextEditApproval.cs'),[Text.Encoding]::UTF8)
# Add-Type expects using directives before namespace declarations.
$src=$src -replace '(?m)^using System(?:\.Collections\.Generic)?;\r?\n',''
$test=@'
namespace Hnl.CadMcp {
 public static class TextR85Fixture {
  static void Check(bool b,string n){if(!b)throw new Exception(n);Console.WriteLine("PASS "+n);}
  static ModifySnapshot S(){return new ModifySnapshot("db-A",5,4,true);}
  static TextSlot T(TextSlotKind kind=TextSlotKind.Text){return new TextSlot(kind,"A1");}
  static TextState State(TextSlot slot,string value="Cu",string metadata="style:1;owner:A1",bool safe=true){return new TextState(slot,value,metadata,safe);}
  static TextChange Change(TextSlot slot,string after="Moi"){return new TextChange(State(slot),after);}
  sealed class Mock : ITextEditTransaction {
   internal ModifySnapshot Snapshot=S();
   internal Dictionary<string,TextState> Live=new Dictionary<string,TextState>();
   internal Dictionary<string,TextState> Stage=new Dictionary<string,TextState>();
   internal bool Drift,Normalize,FailSecond,FailCommit,Committed,Disposed;
   internal int Writes,Opened;
   internal Mock(params TextChange[] rows){foreach(var r in rows)Live.Add(r.Before.Slot.Key,r.Before);}
   public ModifySnapshot Context(){return Snapshot;}
   public TextState Read(TextSlot slot){TextState state;if(Stage.TryGetValue(slot.Key,out state)||Live.TryGetValue(slot.Key,out state))return state;return null;}
   public void SetPlainText(TextSlot slot,string value){
    Writes++;if(FailSecond&&Writes==2)throw new InvalidOperationException("write fixture");
    var state=Read(slot);Stage[slot.Key]=new TextState(slot,Normalize?value+" ":value,Drift?"changed":state.Metadata,state.PlainEditable);
   }
   public void Commit(){if(FailCommit)throw new InvalidOperationException("commit fixture");foreach(var kv in Stage)Live[kv.Key]=kv.Value;Committed=true;}
   public void Dispose(){Stage.Clear();Disposed=true;}
   internal ITextEditTransaction Open(){Opened++;return this;}
  }
  static bool Throws(Action a){try{a();return false;}catch(InvalidOperationException){return true;}}
  public static void Run(){
   var g=new TextEditApproval();var text=T();var mt=new TextSlot(TextSlotKind.MText,"A2");
   var att=new TextSlot(TextSlotKind.Attribute,"B1","B2");var cell=new TextSlot(TextSlotKind.TableCell,"C1",null,2,3);
   var rows=new[]{Change(text,"Trần thạch cao"),Change(mt,"Dòng 1\nDòng 2"),Change(att,"VÁCH"),Change(cell,"12.5")};
   var m=new Mock(rows);var t=g.Begin(S(),rows);
   Check(t!=null,"four supported slot kinds");
   Check(!g.Apply(t,false,m.Open)&&m.Opened==0,"decline before opening");
   Check(!g.Apply(t,true,m.Open),"declined ticket cannot replay");
   t=g.Begin(S(),rows);g.Cancel();Check(!g.Apply(t,true,m.Open),"cancel invalidates");
   Check(g.Begin(S(),new[]{Change(text,"Cu")})==null,"no-op only denied");
   Check(g.Begin(S(),new[]{rows[0],rows[0]})==null,"duplicate slot denied");
   Check(g.Begin(S(),new[]{Change(text),Change(new TextSlot(TextSlotKind.MText,"A1"))})==null,"R94 incompatible types on one owner");
   Check(g.Begin(S(),new[]{Change(att),Change(new TextSlot(TextSlotKind.Attribute,"B3","B2"))})==null,"R94 duplicate attribute child across owners");
   Check(g.Begin(S(),new[]{Change(att),Change(new TextSlot(TextSlotKind.Text,"B2"))})==null,"R94 child as later owner denied");
   Check(g.Begin(S(),new[]{Change(new TextSlot(TextSlotKind.Text,"B2")),Change(att)})==null,"R94 earlier owner as child denied");
   Check(g.Begin(S(),new[]{Change(cell),Change(new TextSlot(TextSlotKind.TableCell,"C1",null,2,4))})!=null,"R94 distinct cells in same table");
   Check(g.Begin(S(),new[]{Change(att),Change(new TextSlot(TextSlotKind.Attribute,"B1","B3"))})!=null,"R94 distinct attributes in same block");
   Check(g.Begin(S(),new[]{Change(new TextSlot(TextSlotKind.Attribute,"B1","B1"))})==null,"attribute owner not child");
   Check(g.Begin(S(),new[]{Change(new TextSlot(TextSlotKind.TableCell,"C1",null,-1,0))})==null,"negative table row");
   Check(g.Begin(S(),new[]{Change(new TextSlot(TextSlotKind.Text,"0A"))})==null,"noncanonical handle");
   Check(g.Begin(S(),new[]{new TextChange(State(text,"Cu","",true),"Moi")})==null,"missing metadata denied");
   Check(g.Begin(S(),new[]{new TextChange(State(att,"Cu","meta",false),"Moi")})==null,"unverified or protected ATT denied");
   Check(g.Begin(S(),new[]{new TextChange(State(cell,"Cu","meta",false),"Moi")})==null,"linked merged or formula cell denied");
   Check(g.Begin(S(),new[]{new TextChange(State(mt,"%<field>%"),"Moi")})==null,"existing field denied");
   Check(g.Begin(S(),new[]{Change(text,"%<field>%")})==null,"field insertion denied");
   Check(g.Begin(S(),new[]{Change(mt,"{rich}")})==null,"inline formatting denied");
   Check(g.Begin(S(),new[]{Change(text,"%%d")})==null,"CAD percent escape denied");
   Check(g.Begin(S(),new[]{Change(cell," =SUM(A1)")})==null,"formula insertion denied");
   Check(g.Begin(S(),new[]{Change(text,"a\nb")})==null,"single-line text newline denied");
   Check(g.Begin(S(),new[]{Change(att,"a\tb")})==null,"control character denied");
   Check(g.Begin(S(),new[]{Change(text,new string('x',513))})==null,"content bounded");
   Check(g.Begin(S(),new[]{Change(text,new string((char)0xD800,1))})==null,"malformed Unicode denied");
   m=new Mock(rows);m.Snapshot=new ModifySnapshot("db-B",5,4,true);t=g.Begin(S(),rows);Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"wrong drawing denied");
   m=new Mock(rows);m.Live[att.Key]=State(att,"changed");t=g.Begin(S(),rows);Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"old content changed preflight");
   m=new Mock(rows);m.Live[cell.Key]=State(cell,"Cu","new metadata");t=g.Begin(S(),rows);Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"format changed preflight");
   m=new Mock(rows);m.Live.Remove(cell.Key);t=g.Begin(S(),rows);Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"missing cell preflight");
   m=new Mock(rows);m.Drift=true;t=g.Begin(S(),rows);Check(!g.Apply(t,true,m.Open)&&!m.Committed&&m.Live[text.Key].Value=="Cu"&&m.Disposed,"format drift aborts");
   m=new Mock(rows);m.Normalize=true;t=g.Begin(S(),rows);Check(!g.Apply(t,true,m.Open)&&!m.Committed&&m.Live[text.Key].Value=="Cu","unexpected normalization aborts");
   m=new Mock(rows);m.FailSecond=true;t=g.Begin(S(),rows);Check(Throws(()=>g.Apply(t,true,m.Open))&&!m.Committed&&m.Live[text.Key].Value=="Cu"&&m.Disposed,"second write fails atomically in mock");
   m=new Mock(rows);m.FailCommit=true;t=g.Begin(S(),rows);Check(Throws(()=>g.Apply(t,true,m.Open))&&!m.Committed&&m.Live[text.Key].Value=="Cu"&&m.Disposed,"commit fails atomically in mock");
   m=new Mock(rows);t=g.Begin(S(),rows);var copy=t.Rows();copy[0]=Change(text,"Wrong");
   Check(g.Apply(t,true,m.Open)&&m.Committed&&m.Writes==4&&m.Live[text.Key].Value=="Trần thạch cao"&&m.Live[mt.Key].Value=="Dòng 1\nDòng 2"&&m.Live[att.Key].Value=="VÁCH"&&m.Live[cell.Key].Value=="12.5","exact literal changes committed");
   Check(m.Live[text.Key].Metadata==rows[0].Before.Metadata,"metadata preserved in mock");
   Check(!g.Apply(t,true,m.Open),"successful ticket cannot replay");
   var noops=new[]{Change(text,"Cu"),Change(mt,"")};m=new Mock(noops);t=g.Begin(S(),noops);
   Check(g.Apply(t,true,m.Open)&&m.Writes==1&&m.Live[mt.Key].Value=="","explicit empty text and no-op skip");
  }
 }
}
'@
Add-Type -TypeDefinition ($base+$src+$test) -ReferencedAssemblies 'System.dll','System.Core.dll'
[Hnl.CadMcp.TextR85Fixture]::Run()
$proj=[IO.File]::ReadAllText((Join-Path $PWD 'native/Hnl.CadMcp.Palette.csproj'))
if($proj.Contains('TextEditApproval.cs')){throw 'R85 fixture must not be compiled into product'}
Write-Host 'R85 mock text/attribute/table contract only; no CAD, COM or field evaluation'
