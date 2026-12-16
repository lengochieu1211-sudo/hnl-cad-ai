$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'fixtures/ModifyApproval.cs'),[Text.Encoding]::UTF8)
$test=@'
namespace Hnl.CadMcp {
 public static class ModifyR84Fixture {
  static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
  sealed class Mock : IModifyTransaction {
   internal ModifySnapshot Snapshot=new ModifySnapshot("db-instance-A",10,4,true);
   internal string A="TRAN",B="TRAN",StageA,StageB;
   internal bool Locked,Missing,WrongKind,Nested,FailSecond,FailCommit,ChangeOnWrite,Committed,Disposed,WrongAfter,KindDrift,LockAfter,Noncanonical;
   internal int Writes,Opened,Reads;
   public ModifySnapshot Context(){return Snapshot;}
   public ModifyEntity Read(string h){
    Reads++;if(Missing&&h=="A2")return null;
    return new ModifyEntity(Noncanonical?h.ToLowerInvariant():h,(WrongKind&&h=="A2")||(KindDrift&&Writes>0)?"Circle":"Line",h=="A1"?(StageA??A):(StageB??B),!Nested,true);
   }
   public bool LayerEditable(string name){return !(Locked||(LockAfter&&Writes>0))||name!="VACH";}
   public void SetLayer(string h,string layer){
    Writes++;if(FailSecond&&Writes==2)throw new InvalidOperationException("fixture write");
    if(h=="A1")StageA=WrongAfter?"OTHER":layer;else StageB=layer;
    if(ChangeOnWrite)Snapshot=new ModifySnapshot("db-instance-A",11,4,true);
   }
   public void Commit(){if(FailCommit)throw new InvalidOperationException("fixture commit");if(StageA!=null)A=StageA;if(StageB!=null)B=StageB;Committed=true;}
   public void Dispose(){Disposed=true;StageA=StageB=null;}
   internal IModifyTransaction Open(){Opened++;return this;}
   internal bool Unchanged(){return A=="TRAN"&&B=="TRAN"&&!Committed;}
  }
  static ModifySnapshot S(){return new ModifySnapshot("db-instance-A",10,4,true);}
  static ModifyRow[] Rows(){return new[]{new ModifyRow("A1","Line","TRAN","VACH"),new ModifyRow("A2","Line","TRAN","VACH")};}
  static bool Throws(Action a){try{a();return false;}catch(InvalidOperationException){return true;}}
  public static void Run(){
   var g=new ModifyApproval();var m=new Mock();var t=g.Begin(S(),Rows());
   Check(t!=null,"valid preview");
   Check(!g.Apply(t,false,m.Open)&&m.Opened==0,"decline no transaction");
   Check(!g.Apply(t,true,m.Open)&&m.Opened==0,"decline consumes ticket");
   t=g.Begin(S(),Rows());g.Cancel();Check(!g.Apply(t,true,m.Open),"cancel invalidates");
   t=g.Begin(S(),Rows());var newer=g.Begin(S(),Rows());Check(!g.Apply(t,true,m.Open),"old ticket denied");
   Check(!g.Apply(newer,true,m.Open),"invalid apply consumes pending");
   Check(g.Begin(S(),new[]{new ModifyRow("A1","Line","TRAN","TRAN")})==null,"no-op denied");
   Check(g.Begin(S(),new[]{Rows()[0],Rows()[0]})==null,"duplicate handle denied");
   Check(g.Begin(S(),new[]{new ModifyRow("0A","Line","TRAN","VACH")})==null,"noncanonical handle denied");
   Check(g.Begin(S(),new[]{new ModifyRow("A1","Line","TRAN","X|Y")})==null,"xref layer denied");
   Check(g.Begin(S(),new[]{Rows()[0],new ModifyRow("A2","Line","TRAN","OTHER")})==null,"mixed target denied");
   Check(g.Begin(new ModifySnapshot("db-instance-A",10,4,false),Rows())==null,"paper space denied");
   m=new Mock();m.Snapshot=new ModifySnapshot("db-instance-B",10,4,true);t=g.Begin(S(),Rows());
   Check(!g.Apply(t,true,m.Open)&&m.Writes==0&&m.Disposed,"different database denied");
   m=new Mock();m.Snapshot=new ModifySnapshot("db-instance-A",11,4,true);t=g.Begin(S(),Rows());
   Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"stale revision denied");
   m=new Mock();m.Snapshot=new ModifySnapshot("db-instance-A",10,6,true);t=g.Begin(S(),Rows());
   Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"units changed denied");
   m=new Mock();m.B="OTHER";t=g.Begin(S(),Rows());Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"all rows preflight before write");
   m=new Mock();m.Missing=true;t=g.Begin(S(),Rows());Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"missing entity denied");
   m=new Mock();m.WrongKind=true;t=g.Begin(S(),Rows());Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"kind changed denied");
   m=new Mock();m.Nested=true;t=g.Begin(S(),Rows());Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"nested denied");
   m=new Mock();m.Locked=true;t=g.Begin(S(),Rows());Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"locked target denied");
   m=new Mock();m.Noncanonical=true;t=g.Begin(S(),Rows());Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"R93 noncanonical readback denied");
   m=new Mock();m.WrongAfter=true;t=g.Begin(S(),Rows());Check(!g.Apply(t,true,m.Open)&&m.Unchanged()&&m.Disposed,"R93 wrong staged layer aborts");
   m=new Mock();m.KindDrift=true;t=g.Begin(S(),Rows());Check(!g.Apply(t,true,m.Open)&&m.Unchanged(),"R93 kind drift aborts");
   m=new Mock();m.LockAfter=true;t=g.Begin(S(),Rows());Check(!g.Apply(t,true,m.Open)&&m.Unchanged(),"R93 target lock drift aborts");
   m=new Mock();m.FailSecond=true;t=g.Begin(S(),Rows());Check(Throws(()=>g.Apply(t,true,m.Open))&&m.Unchanged()&&m.Disposed,"second write failure aborts staged mock");
   Check(!g.Apply(t,true,m.Open),"failed ticket cannot replay");
   m=new Mock();m.FailCommit=true;t=g.Begin(S(),Rows());Check(Throws(()=>g.Apply(t,true,m.Open))&&m.Unchanged()&&m.Disposed,"commit failure aborts mock");
   m=new Mock();m.ChangeOnWrite=true;t=g.Begin(S(),Rows());Check(!g.Apply(t,true,m.Open)&&m.Unchanged()&&m.Disposed,"revision during stage aborts");
   m=new Mock();var rows=Rows();t=g.Begin(S(),rows);rows[0]=new ModifyRow("A1","Line","TRAN","OTHER");var copy=t.Rows();copy[0]=rows[0];
   Check(g.Apply(t,true,m.Open)&&m.A=="VACH"&&m.B=="VACH"&&m.Writes==2&&m.Committed&&m.Disposed,"immutable exact scope commit");
   Check(!g.Apply(t,true,m.Open),"successful ticket cannot replay");
   m=new Mock();m.B="VACH";t=g.Begin(S(),new[]{Rows()[0],new ModifyRow("A2","Line","VACH","VACH")});
   Check(g.Apply(t,true,m.Open)&&m.Writes==1&&m.B=="VACH","no-op row not written");
  }
 }
}
'@
Add-Type -TypeDefinition ($src+$test) -ReferencedAssemblies 'System.dll','System.Core.dll'
[Hnl.CadMcp.ModifyR84Fixture]::Run()
$proj=[IO.File]::ReadAllText((Join-Path $PWD 'native/Hnl.CadMcp.Palette.csproj'))
if($proj.Contains('ModifyApproval.cs')){throw 'R84 fixture must not be compiled into product'}
Write-Host 'R84 mock transaction only; no CAD/COM/product execution'
