# Render the exact UI class in isolation on Windows, without loading AutoCAD SDK.
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
$match=[regex]::Match($src,'(?s)// BEGIN HNL_STANDALONE_PREVIEW\s*(.*?)\s*// END HNL_STANDALONE_PREVIEW')
if (-not $match.Success) {throw 'Preview class missing'}
$code="using System; using System.Collections.Generic; using System.Drawing; using System.Windows.Forms; namespace Hnl.CadMcp {`n"+$match.Groups[1].Value+@'
 public static class PreviewRegression {
  static Dictionary<string,object> Shape(string kind, double[] a, double[] b){return new Dictionary<string,object>{{"kind",kind},{"start",a},{"end",b}};}
  static Dictionary<string,object> Plan(params object[] shapes){return new Dictionary<string,object>{{"shapes",shapes}};}
  static void Assert(bool ok,string note){if(!ok)throw new Exception(note);}
  static int Count(Bitmap bmp,bool yellow,out Rectangle bounds){
   int n=0,l=bmp.Width,t=bmp.Height,r=-1,b=-1;
   for(int y=0;y<bmp.Height-22;y++)for(int x=0;x<bmp.Width;x++){
    Color c=bmp.GetPixel(x,y);
    bool match=yellow?c.R>180&&c.G>145&&c.B<100:c.R<100&&c.G>135&&c.B>180;
    if(match){n++;l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);}
   }
   bounds=n>0?Rectangle.FromLTRB(l,t,r+1,b+1):Rectangle.Empty;return n;
  }
  public static void Run(){
   Assert(PrintScale.ModelMillimetres(4)==1&&PrintScale.ModelMillimetres(6)==1000,"model units");
   Assert(Math.Abs(PrintScale.LabelHeight("M\u1EB6T B\u1EB0NG T\u1EA6NG 1",250)-350)<1e-6&&Math.Abs(PrintScale.LabelHeight("PH\u00D2NG KH\u00C1CH",250)-250)<1e-6,"print text height");
   Assert(PrintScale.PreviewLabelHeight("WC",250,110,false)==110&&PrintScale.PreviewLabelHeight("WC",250,110,true)==250&&PrintScale.DimensionHeight(900,250,false)==22.5&&PrintScale.DimensionHeight(900,250,true)==250,"R47 model annotation size versus fixed print layout");
   double pw,ph;PrintScale.Paper("A3",out pw,out ph);Assert(pw==420&&ph==297,"A3 landscape");
   Assert(PrintScale.Fits(25000,40000,1,200,390,242)&&!PrintScale.Fits(25000,40000,1,100,390,242),"sheet fit");
   Assert(PrintScale.Fits(25,40,1000,200,390,242),"metre sheet fit");
   using(var canvas=new PlanPreviewCanvas())using(var bmp=new Bitmap(360,240))using(var g=Graphics.FromImage(bmp)){
    var area=new Rectangle(0,0,bmp.Width,bmp.Height);Rectangle a,b;
    canvas.SetPlan(Plan(Shape("rectangle",new double[]{-6000,-8000},new double[]{0,0}),new Dictionary<string,object>{{"kind","circle"},{"center",new double[]{-3000,-4000}},{"radius",500.0}}));
    canvas.Render(g,area);Assert(Count(bmp,false,out a)>100,"rectangle pixels absent");Assert(Math.Abs((double)a.Width/a.Height-.75)<.035,"rectangle aspect ratio distorted");
    Assert(Count(bmp,true,out b)>15,"circle pixels absent");Assert(a.Contains(b),"circle not inside rectangle");
    Assert(Math.Abs(b.Width-b.Height)<=2,"circle distorted");
    canvas.SetPlan(Plan(new Dictionary<string,object>{{"kind","arc"},{"center",new double[]{0,0}},{"radius",500.0},{"start_angle",0.0},{"sweep",90.0}}));canvas.Render(g,area);
    Assert(Count(bmp,true,out b)>20&&b.Left>=area.Width/2-3&&b.Bottom<=((area.Height-22)/2+3),"arc sweep or orientation invalid");
    canvas.ClearPlan();canvas.Render(g,area);Assert(Count(bmp,false,out a)==0&&Count(bmp,true,out b)==0,"old plan survived clear");
    canvas.SetPlan(Plan(Shape("line",new double[]{7,-10},new double[]{7,10})));canvas.Render(g,area);Assert(Count(bmp,false,out a)>30&&a.Height>100&&a.Width<5,"vertical line fit failed");
    canvas.SetPlan(Plan(new Dictionary<string,object>{{"kind","polyline"},{"points",new object[]{new double[]{0,0},new double[]{10,0},new double[]{0,10}}},{"closed",true}}));canvas.Render(g,area);Assert(Count(bmp,false,out a)>100,"polyline absent");
    canvas.SetPlan(Plan(new Dictionary<string,object>{{"kind","library_block"},{"id","toilet1"},{"position",new double[]{10,20}},{"scale",1.0},{"rotation",90.0},{"paths",new object[]{new object[]{new double[]{0,0},new double[]{100,0},new double[]{100,20}}}}}));canvas.Render(g,area);Assert(Count(bmp,false,out a)>100&&a.Height>a.Width*3,"library geometry preview rotation");
    canvas.SetPlan(Plan(new Dictionary<string,object>{{"kind","dim"},{"start",new double[]{0,0}},{"end",new double[]{100,0}},{"position",new double[]{50,-20}}}));canvas.Render(g,area);Assert(Count(bmp,true,out b)>40,"aligned dimension preview absent");
    canvas.SetPlan(Plan(new Dictionary<string,object>{{"kind","text"},{"position",new double[]{0,0}}}));canvas.Render(g,area);Assert(Count(bmp,false,out a)>0,"text insertion marker absent");
    bool rejected=false;try{canvas.SetPlan(Plan(Shape("line",new double[]{double.NaN,0},new double[]{1,1})));}catch(ArgumentException){rejected=true;}Assert(rejected,"invalid geometry accepted");canvas.Render(g,area);Assert(Count(bmp,false,out a)==0,"invalid plan retained old geometry");
    canvas.Render(g,new Rectangle(0,0,40,40));
   }
  }
 }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies 'System.dll','System.Drawing.dll','System.Windows.Forms.dll' -Language CSharp
[Hnl.CadMcp.PreviewRegression]::Run()
Write-Host 'Standalone geometry preview render regression PASS (not AutoCAD runtime)'
