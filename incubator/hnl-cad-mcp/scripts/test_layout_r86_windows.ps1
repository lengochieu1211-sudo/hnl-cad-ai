$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'fixtures/LayoutRenameApproval.cs'),[Text.Encoding]::UTF8)
$test=@'
namespace Hnl.CadMcp {
 public static class LayoutR86Fixture {
  static void Check(bool b,string n){if(!b)throw new Exception(n);Console.WriteLine("PASS "+n);}
  static LayoutStamp S(){return new LayoutStamp("db-A",5,"A2");}
  static LayoutRecord R(string h,string n,int order,bool model=false,int views=2,string meta="paper;viewports;xref",bool editable=true,SheetDependency dep=SheetDependency.VerifiedUnlinked){return new LayoutRecord(h,n,order,model,views,meta,editable,dep);}
  static LayoutRecord[] Rows(){return new[]{R("A1","Model",0,true,0),R("A2","S01",1),R("A3","S02",2)};}
  static LayoutInventory I(LayoutRecord[] r,bool complete=true){return new LayoutInventory(complete,r);}
  static LayoutRenameApproval.Ticket Begin(LayoutRenameApproval g,LayoutRecord[] rows=null,string target="A3",string old="S02",string name="Mặt bằng trần"){return g.Begin(S(),I(rows??Rows()),target,old,name);}
  sealed class Mock : ILayoutRenameTransaction {
   internal LayoutStamp Stamp=S();internal LayoutRecord[] Live=Rows(),Stage;
   internal bool Complete=true,Drift,OtherDrift,FailCommit,FailRename,Committed,Disposed;
   internal int Opened,Writes;
   public LayoutStamp Context(){return Stamp;}
   public LayoutInventory Inventory(){return I(Stage??Live,Complete);}
   public void Rename(string handle,string name){
    Writes++;if(FailRename)throw new InvalidOperationException("rename fixture");
    Stage=(LayoutRecord[])Live.Clone();
    for(int i=0;i<Stage.Length;i++){var x=Stage[i];if(x.Handle==handle)Stage[i]=R(x.Handle,name,x.Order,x.Model,Drift?99:x.ViewportCount,x.Metadata,x.Editable,x.Dependency);}
    if(OtherDrift){var x=Stage[1];Stage[1]=R(x.Handle,x.Name,x.Order,x.Model,x.ViewportCount,"xref changed",x.Editable,x.Dependency);}
   }
   public void Commit(){if(FailCommit)throw new InvalidOperationException("commit fixture");Live=Stage;Committed=true;}
   public void Dispose(){Stage=null;Disposed=true;}
   internal ILayoutRenameTransaction Open(){Opened++;return this;}
  }
  static bool Throws(Action a){try{a();return false;}catch(InvalidOperationException){return true;}}
  public static void Run(){
   var g=new LayoutRenameApproval();var m=new Mock();var t=Begin(g);
   Check(t!=null,"valid nonactive paper layout");
   Check(!g.Apply(t,false,m.Open)&&m.Opened==0,"decline before transaction");
   Check(!g.Apply(t,true,m.Open),"decline consumes ticket");
   t=Begin(g);g.Cancel();Check(!g.Apply(t,true,m.Open),"cancel invalidates ticket");
   Check(Begin(g,target:"A1",old:"Model")==null,"model protected");
   Check(Begin(g,target:"A2",old:"S01")==null,"active layout protected");
   Check(Begin(g,name:"s01")==null,"case insensitive collision");
   Check(Begin(g,name:"s02")==null,"case only rename denied");
   Check(Begin(g,name:"Model")==null,"reserved model name");
   var badModel=Rows();badModel[0]=R("A1","Paper",0,true,0);
   Check(Begin(g,badModel)==null,"R95 model identity inconsistent");
   badModel=Rows();badModel[0]=R("A1","Paper",0,true,0);badModel[2]=R("A3","Model",2);
   Check(Begin(g,badModel)==null,"R95 model name on paper layout denied");
   Check(Begin(g,name:"../external")==null,"path-like name denied");
   Check(Begin(g,name:" S03")==null,"ambiguous whitespace denied");
   Check(Begin(g,old:"old")==null,"stale old name denied");
   Check(Begin(g,target:"FF")==null,"unknown handle denied");
   var r=Rows();r[2]=R("A3","S02",2,dep:SheetDependency.Linked);
   Check(Begin(g,r)==null,"linked sheet protected");
   r[2]=R("A3","S02",2,dep:SheetDependency.Unknown);
   Check(Begin(g,r)==null,"unknown sheet linkage protected");
   r[2]=R("A3","S02",2,editable:false);
   Check(Begin(g,r)==null,"noneditable layout denied");
   r=Rows();r[2]=R("A3","S02",1);
   Check(Begin(g,r)==null,"duplicate tab order denied");
   r=Rows();r[2]=R("A2","S02",2);
   Check(Begin(g,r)==null,"duplicate handle denied");
   r=Rows();r[2]=R("A3","s01",2);
   Check(Begin(g,r)==null,"duplicate inventory name denied");
   Check(g.Begin(S(),I(Rows(),false),"A3","S02","S03")==null,"incomplete inventory denied");
   m=new Mock();m.Stamp=new LayoutStamp("db-B",5,"A2");t=Begin(g);
   Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"wrong drawing denied");
   m=new Mock();m.Stamp=new LayoutStamp("db-A",6,"A2");t=Begin(g);
   Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"stale revision denied");
   m=new Mock();m.Stamp=new LayoutStamp("db-A",5,"A3");t=Begin(g);
   Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"active layout changed denied");
   m=new Mock();m.Live[2]=R("A3","S02",2,dep:SheetDependency.Linked);t=Begin(g);
   Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"sheet link changed preflight");
   m=new Mock();m.Complete=false;t=Begin(g);Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"incomplete recheck");
   m=new Mock();m.Live[1]=R("A2","S01",1,views:3);t=Begin(g);
   Check(!g.Apply(t,true,m.Open)&&m.Writes==0,"viewport changed preflight");
   m=new Mock();m.Drift=true;t=Begin(g);
   Check(!g.Apply(t,true,m.Open)&&!m.Committed&&m.Live[2].Name=="S02"&&m.Disposed,"viewport drift aborts mock");
   m=new Mock();m.OtherDrift=true;t=Begin(g);
   Check(!g.Apply(t,true,m.Open)&&!m.Committed&&m.Live[2].Name=="S02","unrelated xref metadata drift aborts mock");
   m=new Mock();m.FailRename=true;t=Begin(g);
   Check(Throws(()=>g.Apply(t,true,m.Open))&&!m.Committed&&m.Disposed,"rename failure aborts mock");
   m=new Mock();m.FailCommit=true;t=Begin(g);
   Check(Throws(()=>g.Apply(t,true,m.Open))&&!m.Committed&&m.Live[2].Name=="S02"&&m.Disposed,"commit failure aborts mock");
   m=new Mock();r=Rows();t=Begin(g,r);r[2]=R("A3","WRONG",2);var copy=t.Rows();copy[2]=r[2];
   Check(g.Apply(t,true,m.Open)&&m.Committed&&m.Writes==1&&m.Live[2].Name=="Mặt bằng trần"&&m.Live[1].Name=="S01","immutable exact Vietnamese rename");
   Check(m.Live[2].ViewportCount==2&&m.Live[2].Order==2&&m.Live[2].Metadata=="paper;viewports;xref","non-name metadata preserved in mock");
   Check(!g.Apply(t,true,m.Open),"successful ticket cannot replay");
  }
 }
}
'@
Add-Type -TypeDefinition ($src+$test) -ReferencedAssemblies 'System.dll','System.Core.dll'
[Hnl.CadMcp.LayoutR86Fixture]::Run()
$proj=[IO.File]::ReadAllText((Join-Path $PWD 'native/Hnl.CadMcp.Palette.csproj'))
if($proj.Contains('LayoutRenameApproval.cs')){throw 'R86 fixture must not be compiled into product'}
Write-Host 'R86 mock layout rename only; no CAD, DST, external reference or product execution'
