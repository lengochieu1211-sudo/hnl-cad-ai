using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
namespace HnlLayout {
    static class CoreTests {
        static int passed;
        static void Check(bool x,string label){if(!x)throw new Exception("FAIL: "+label);passed++;Console.WriteLine("PASS: "+label);}
        static Sheet Row(int i,string path){return new Sheet{Path=path,Name="Layout-"+i,Tab=i,Handle=i.ToString(),Device="DWG To PDF.pc3",Media="A3",Style="mono.ctb",Rotation="Degrees090"};}
        static void Main(){
            string p=Path.GetFullPath("test.dwg");var old=Enumerable.Range(1,32).Select(i=>Row(i,p)).ToList();old[1].Checked=false;old.Reverse();
            var next=Core.Merge(old,Enumerable.Range(2,32).Select(i=>Row(i,p)).ToList());
            Check(next.Count==32,"32 rows");Check(next[0].Tab==32,"order retained");Check(!next.Single(x=>x.Tab==2).Checked,"check retained");Check(!next.Single(x=>x.Tab==33).Checked,"new row not selected");Check(next.All(x=>x.Tab!=1),"deleted row removed");
            Check(Core.FilePart("A/B:C*")=="A_B_C_","invalid file chars");Check(Core.FilePart("")=="Sheet","empty title");Check(Core.FilePart(new string('a',200)).Length==80,"filename length");Check(Core.Title(old[0],0).StartsWith("001-"),"numbered title");
            Check(Core.SameSetup(Row(1,p),Row(1,p)),"equal setup");var changed=Row(1,p);changed.Media="A0";Check(!Core.SameSetup(Row(1,p),changed),"changed media");
            string folder=Path.Combine(Path.GetTempPath(),"hnl-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
            try{string f=Path.Combine(folder,"project.hnlsheets");Core.SaveProject(f,next);var loaded=Core.ReadProject(f);Check(loaded.Select(x=>x.Key).SequenceEqual(next.Select(x=>x.Key)),"project order");Check(loaded.Select(x=>x.Checked).SequenceEqual(next.Select(x=>x.Checked)),"project selection");bool exists=false;try{Core.SaveProject(f,next);}catch(IOException){exists=true;}Check(exists,"no overwrite");string pdf=Path.Combine(folder,"a.pdf");File.WriteAllText(pdf,"%PDF-1.7");Check(Core.PdfHeader(pdf),"header smoke check");File.WriteAllText(pdf,"not PDF");Check(!Core.PdfHeader(pdf),"reject non-PDF");}finally{Directory.Delete(folder,true);}
            foreach(var encoding in new System.Text.Encoding[]{System.Text.Encoding.UTF8,System.Text.Encoding.Unicode,System.Text.Encoding.BigEndianUnicode,System.Text.Encoding.Latin1}){
                var before=encoding.GetPreamble().Concat(encoding.GetBytes("DWG=C:\\café.dwg\r\nPromptForDwfName=TRUE\r\nX=1\r\n")).ToArray();
                var expected=encoding.GetPreamble().Concat(encoding.GetBytes("DWG=C:\\café.dwg\r\nPromptForDwfName=FALSE\r\nX=1\r\n")).ToArray();
                var after=Core.DisableDsdPrompt(before);
                Check(after.SequenceEqual(expected),"DSD byte preservation "+encoding.WebName);
                Check(Core.DisableDsdPrompt(after).SequenceEqual(after),"DSD idempotent "+encoding.WebName);
            }
            foreach(var bad in new[]{"X=1", "PromptForDwfName=TRUE\nPromptForDwfName=FALSE", "DWG=PromptForDwfName=TRUE"}){
                bool rejected=false;try{Core.DisableDsdPrompt(System.Text.Encoding.ASCII.GetBytes(bad));}catch(InvalidDataException){rejected=true;}
                Check(rejected,"reject ambiguous DSD option");
            }
            Console.WriteLine(passed+" tests passed; no AutoCAD API tested.");
        }
    }
}
