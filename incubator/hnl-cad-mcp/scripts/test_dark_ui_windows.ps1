$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
$m=[regex]::Match($src,'(?s)// BEGIN HNL_CONTRAST_BUTTON\s*(.*?)\s*// END HNL_CONTRAST_BUTTON')
if(-not $m.Success){throw 'Contrast button class missing'}
$code="using System; using System.Drawing; using System.Windows.Forms; namespace Hnl.CadMcp {`n"+$m.Groups[1].Value+@'
public static class ContrastRegression {
 static double Linear(int v){double s=v/255.0;return s<=0.04045?s/12.92:Math.Pow((s+0.055)/1.055,2.4);}
 static double L(Color c){return .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);}
 public static void Run(){
  foreach(bool primary in new[]{true,false})using(var b=new ContrastButton(primary)){
   b.Text="Test";b.Size=new Size(150,32);
   foreach(bool enabled in new[]{true,false}){
    b.Enabled=enabled;
    double ratio=(L(b.TextColor)+.05)/(L(b.Surface)+.05);
    if(ratio<4.5)throw new Exception("Insufficient contrast");
    using(var bmp=new Bitmap(150,32)){
     b.DrawToBitmap(bmp,new Rectangle(0,0,150,32));
     int bright=0;for(int y=3;y<29;y++)for(int x=5;x<145;x++){var c=bmp.GetPixel(x,y);if(c.G>135&&c.B>150)bright++;}
     if(bright<10)throw new Exception("Text render missing");
     int corner=Color.FromArgb(27,31,35).ToArgb();
     if(bmp.GetPixel(0,0).ToArgb()!=corner||bmp.GetPixel(149,0).ToArgb()!=corner||bmp.GetPixel(0,31).ToArgb()!=corner||bmp.GetPixel(149,31).ToArgb()!=corner)throw new Exception("Rounded corner pixels missing");
     if(bmp.GetPixel(75,2).ToArgb()==corner)throw new Exception("Rounded fill missing");
    }
   }
  }
 }
}
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies 'System.dll','System.Drawing.dll','System.Windows.Forms.dll' -Language CSharp
[Hnl.CadMcp.ContrastRegression]::Run()
Write-Host 'Standalone dark button contrast/render PASS (not AutoCAD runtime)'
