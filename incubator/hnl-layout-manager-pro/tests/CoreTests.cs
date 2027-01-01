using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
namespace HnlLayout {
    static class CoreTests {
        static int passed;
        static void Check(bool x,string label){if(!x)throw new Exception("FAIL: "+label);passed++;Console.WriteLine("PASS: "+label);}
        static Sheet Row(int i,string path){return new Sheet{Path=path,Name="Layout-"+i,Tab=i,Handle=i.ToString(),Device="DWG To PDF.pc3",Media="A3",Style="mono.ctb",Rotation="Degrees090",Fingerprint="drawing-1",PlotSignature="scale=1"};}
        static bool RejectPdf(string path){try{Core.VerifiedPdfPages(path);return false;}catch(InvalidDataException){return true;}}
        static string MakePdf(int pages,int claimed,string parentExtra="",string pageExtra="",bool omitPageBox=false){
            var b=new System.Text.StringBuilder("%PDF-1.4\n");var offsets=new List<int>{0};
            Action<string> obj=s=>{offsets.Add(b.Length);b.Append((offsets.Count-1)+" 0 obj\n"+s+"\nendobj\n");};
            obj("<< /Type /Catalog /Pages 2 0 R >>");obj("<< /Type /Pages /Count "+claimed+" /Kids ["+string.Join(" ",Enumerable.Range(3,pages).Select(i=>i+" 0 R"))+"] "+parentExtra+" >>");
            for(int i=0;i<pages;i++)obj("<< /Type /Page /Parent 2 0 R "+(omitPageBox?"":"/MediaBox [0 0 842 595] ")+pageExtra+" >>");
            int x=b.Length;b.Append("xref\n0 "+offsets.Count+"\n0000000000 65535 f \n");foreach(var o in offsets.Skip(1))b.Append(o.ToString("D10")+" 00000 n \n");b.Append("trailer\n<< /Size "+offsets.Count+" /Root 1 0 R >>\nstartxref\n"+x+"\n%%EOF\n");return b.ToString();
        }
        static void Main(){
            var layers=ResourceTools.Layers("Name\tACI\tLinetype\r\nHNL_TEST_A\t1\tContinuous\r\nHNL_TEST_B\t255");
            Check(layers.Count==2&&layers[0].Name=="HNL_TEST_A"&&layers[1].Linetype=="Continuous","TLE create-only strict TSV");
            foreach(string bad in new[]{"L\t256","L\t0","L\t1\nl\t2","0\t1","Bad|X\t5","A\t1\tL\tExtra"}){bool fail=false;try{ResourceTools.Layers(bad);}catch(InvalidDataException){fail=true;}Check(fail,"TLE invalid/duplicate/protected row refused");}
            var code=ResourceTools.FieldSum(new[]{"1234","4321"},"Area");Check(ResourceTools.FieldRefs(code).SequenceEqual(new[]{"1234","4321"})&&code.Contains(".Area"),"Field bounded expression retains exact object references");
            Check(ResourceTools.FieldRefs(@"abc \_ObjId 24 no closing >%").Length==0,"Field token parser requires field marker");
            Check(ResourceTools.ReplacePlain("A-A","A","B")=="B-B","FRM plain text literal replace");
            foreach(string protectedText in new[]{@"%<\AcExpr 2>%",@"{\fArial;ABC}",@"A\PB","A%%d"}){bool fail=false;try{ResourceTools.ReplacePlain(protectedText,"A","B");}catch(InvalidDataException){fail=true;}Check(fail,"FRM protected formatting or field unchanged");}
            // Synthetic inventory/opaque DST fixture: never a native or user DST.
            string sf=Path.Combine(Path.GetTempPath(),"hnl-sheetset-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(sf);
            try{
                string dst=Path.Combine(sf,"sample.dst"),csv=Path.Combine(sf,"sample.csv"),dwg=Path.Combine(sf,"sample.dwg"),outPath=Path.Combine(sf,"plan.xml");
                File.WriteAllText(dst,"opaque fixture, not a DST");File.WriteAllText(dwg,"drawing fixture");
                File.WriteAllText(csv,"Id,Subset,Number,Title,DWG,Layout,Custom:Revision\r\nA,Khu A,A01,\"Trần, tầng 1\",sample.dwg,L1,R0\r\nB,Khu B,A02,Vách,sample.dwg,L2,R0",new System.Text.UTF8Encoding(true));
                var sp=SheetSetPlan.Read(dst,csv);
                Check(sp.After.Count==2&&sp.After[0].Title=="Trần, tầng 1"&&sp.After[1].Custom["Revision"]=="R0","Sheet Set strict UTF-8 CSV and custom preview");
                sp.Batch(new[]{"a"},true,"TEMP",1,1,1,"",false,"","","","");
                Check(sp.After[0].Number=="TEMP1"&&sp.Before[0].Number=="A01","Sheet Set case-insensitive stable ID batch");
                sp.After[0].Number=sp.Before[0].Number;
                sp.After[0].Title="Bad\u0001";
                Check(sp.Issues().Any(x=>x.StartsWith("Giá trị không hợp lệ")),"Sheet Set invalid XML character blocked before export");
                sp.After[0].Title=sp.Before[0].Title;
                sp.After[0].Dwg="not-drawing.txt";
                Check(sp.Issues().Any(x=>x.StartsWith("Danh tính/đường dẫn")),"Sheet Set link identity cannot be edited");
                sp.After[0].Dwg=sp.Before[0].Dwg;

                sp.Batch(new[]{"A"},true,"A",2,1,2,"",false,"","","","");Check(sp.Issues().Any(x=>x.StartsWith("Number trùng")),"Sheet Set duplicate with unselected sheet rejected");
                sp.Batch(new[]{"A","B"},true,"T-",10,2,3,"-R",true,"Trần","Trần chìm",""," / 2027");
                Check(sp.After[0].Number=="T-010-R"&&sp.After[1].Number=="T-012-R"&&sp.Before[0].Number=="A01","Sheet Set batch preserves original");
                Check(sp.After[0].Title=="Trần chìm, tầng 1 / 2027"&&sp.Issues().Count==0,"Sheet Set title replace and link preflight");
                sp.After[0].Custom["Revision"]="R1";sp.Export(outPath);
                string xml=File.ReadAllText(outPath);Check(xml.Contains("PreviewOnly")&&xml.Contains("nativeVerified=\"false\"")&&xml.Contains("R1")&&File.ReadAllText(dst)=="opaque fixture, not a DST","Sheet Set preview export only");
                bool rejected=false;try{sp.Export(outPath);}catch(IOException){rejected=true;}Check(rejected,"Sheet Set XML refuses overwrite");
                sp.After[1].Layout="L1";Check(sp.Issues().Any(x=>x.StartsWith("Trùng liên kết")),"Sheet Set duplicate drawing/layout link detected");sp.After[1].Layout="L2";
                File.AppendAllText(dst," changed");Check(sp.Issues().Any(x=>x.StartsWith("DST đã thay đổi")),"Sheet Set stale source blocked");
                rejected=false;try{SheetSetPlan.Csv("Id,\"bad");}catch(InvalidDataException){rejected=true;}Check(rejected,"Sheet Set rejects malformed CSV");
            }finally{Directory.Delete(sf,true);}
            var gate=new LegacyCommandGate();var d1=new object();var d2=new object();DateTime now=new DateTime(2026,12,25,15,0,0,DateTimeKind.Utc);
            string token=gate.Arm(d1,"C:\\A.dwg","HNL_LMP_RNL",now);
            Check(gate.Pending&&!gate.Started,"legacy queued holds gate");
            Check(!gate.TryStart(d2,"C:\\A.dwg","HNL_LMP_RNL",token,now),"legacy wrong document blocked");
            Check(!gate.TryStart(d1,"C:\\B.dwg","HNL_LMP_RNL",token,now),"legacy changed path blocked");
            Check(!gate.TryStart(d1,"C:\\A.dwg","HNL_LMP_TKL",token,now),"legacy wrong command blocked");
            Check(!gate.TryStart(d1,"C:\\A.dwg","HNL_LMP_RNL","wrong",now),"legacy wrong token blocked");
            Check(!gate.TryStart(d1,"C:\\A.dwg","HNL_LMP_RNL",token,now.AddSeconds(31)),"legacy timeout blocked");
            Check(gate.TryStart(d1,"C:\\a.dwg","HNL_LMP_RNL",token,now.AddSeconds(1)),"legacy exact one-shot dispatch");
            Check(!gate.TryStart(d1,"C:\\A.dwg","HNL_LMP_RNL",token,now.AddSeconds(2)),"legacy replay blocked");
            Check(!gate.Expired(d1,"C:\\A.dwg",now.AddMinutes(3)),"legacy running command not expired");
            Check(!gate.Complete(d2,"HNL_LMP_RNL")&&!gate.Complete(d1,"HNL_LMP_TKL"),"legacy incorrect completion blocked");
            Check(gate.Complete(d1,"HNL_LMP_RNL")&&!gate.Pending,"legacy exact completion clears");
            string oldToken=gate.Arm(d1,"C:\\A.dwg","HNL_LMP_RNL",now);gate.Clear();string newToken=gate.Arm(d1,"C:\\A.dwg","HNL_LMP_RNL",now);
            Check(!gate.TryStart(d1,"C:\\A.dwg","HNL_LMP_RNL",oldToken,now)&&gate.TryStart(d1,"C:\\A.dwg","HNL_LMP_RNL",newToken,now),"legacy canceled old command cannot consume newer ticket");gate.Clear();
            string p=Path.GetFullPath("test.dwg");var old=Enumerable.Range(1,32).Select(i=>Row(i,p)).ToList();old[1].Checked=false;old.Reverse();
            var next=Core.Merge(old,Enumerable.Range(2,32).Select(i=>Row(i,p)).ToList());
            Check(next.Count==33,"33 rows including missing");Check(next[0].Tab==32,"order retained");Check(!next.Single(x=>x.Tab==2).Checked,"check retained");Check(!next.Single(x=>x.Tab==33).Checked,"new row not selected");Check(next.Single(x=>x.Tab==1).Missing&&next.Single(x=>x.Tab==1).Checked,"deleted checked row retained as missing");
            Check(Core.FilePart("A/B:C*")=="A_B_C_","invalid file chars");Check(Core.FilePart("")=="Sheet","empty title");Check(Core.FilePart(new string('a',200)).Length==80,"filename length");Check(Core.Title(old[0],0).StartsWith("001-"),"numbered title");
            Check(Core.SameSetup(Row(1,p),Row(1,p)),"equal setup");var changed=Row(1,p);changed.Media="A0";Check(!Core.SameSetup(Row(1,p),changed),"changed media");changed=Row(1,p);changed.PlotSignature="scale=0.5";Check(!Core.SameSetup(Row(1,p),changed),"changed plot scale");changed=Row(1,p);changed.Handle="99";Check(!Core.SameIdentity(Row(1,p),changed),"same-name replacement rejected");changed=Row(1,p);changed.Fingerprint="drawing-2";Check(!Core.SameIdentity(Row(1,p),changed),"replacement DWG rejected");
            string folder=Path.Combine(Path.GetTempPath(),"hnl-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
            try{string f=Path.Combine(folder,"project.hnlsheets");bool rejectedMissing=false;try{Core.SaveProject(f,next);}catch(InvalidDataException){rejectedMissing=true;}Check(rejectedMissing,"unresolved identity cannot save");next=next.Where(x=>!x.Missing).ToList();Core.SaveProject(f,next);var loaded=Core.ReadProject(f);Check(loaded.Select(x=>x.Key).SequenceEqual(next.Select(x=>x.Key)),"project order");Check(loaded.Select(x=>x.Checked).SequenceEqual(next.Select(x=>x.Checked)),"project selection");Check(loaded.Zip(next,(a,b)=>Core.SameIdentity(a,b)).All(x=>x),"identity round trip");Check(!loaded.Any(x=>x.Legacy),"v2 verified schema");bool exists=false;try{Core.SaveProject(f,next);}catch(IOException){exists=true;}Check(exists,"no overwrite");string pdf=Path.Combine(folder,"a.pdf");File.WriteAllText(pdf,"%PDF-1.7");Check(Core.PdfHeader(pdf),"header smoke only");Check(RejectPdf(pdf),"reject header-only");File.WriteAllText(pdf,"not PDF");Check(!Core.PdfHeader(pdf),"reject non-PDF");File.WriteAllText(pdf,MakePdf(32,32),System.Text.Encoding.ASCII);Check(Core.VerifiedPdfPages(pdf)==32,"classic xref 32 pages");Check(Core.VerifiedPdfPages(pdf)!=31,"actual count distinguishes missing page");File.WriteAllText(pdf,MakePdf(31,32),System.Text.Encoding.ASCII);Check(RejectPdf(pdf),"reject inconsistent page tree count");File.WriteAllText(pdf,MakePdf(2,2).Replace("%%EOF",""),System.Text.Encoding.ASCII);Check(RejectPdf(pdf),"reject truncated EOF");File.WriteAllText(pdf,MakePdf(1,1).Replace("/Root 1 0 R","/Root 9 0 R"),System.Text.Encoding.ASCII);Check(RejectPdf(pdf),"reject missing catalog");}finally{Directory.Delete(folder,true);}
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
            Check(Core.CsvCell("Công trình A")=="\"Công trình A\"","CSV Vietnamese text");
            Check(Core.CsvCell("A\"B, C")=="\"A\"\"B, C\"","CSV quoted name");
            Check(Core.CsvCell(" =SUM(A1)")=="\"' =SUM(A1)\"","CSV formula guard leading space");
            Check(Core.CsvCell("\t@SUM(A1)")=="\"'\t@SUM(A1)\"","CSV formula guard tab");
            Check(Core.CsvCell("-1+2")=="\"'-1+2\"","CSV formula guard minus");
            Check(Core.CsvRow(new[]{"A","B"},';')=="\"A\";\"B\"","CSV semicolon delimiter");
            Check(Core.CsvCell("\uFEFF=1")=="\"'\uFEFF=1\"","CSV formula guard BOM");
            Check(Core.CsvCell("A\nB")=="\"A\nB\"","CSV multiline field");
            Check(Core.CsvCell(null)=="\"\"","CSV blank field");
            bool badSep=false;try{Core.CsvRow(new[]{"A"},'\t');}catch(ArgumentException){badSep=true;}Check(badSep,"CSV rejects unknown delimiter");
            var csvFolder=Path.Combine(Path.GetTempPath(),"HNL-CSV-Test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(csvFolder);
            try{
                var target=Path.Combine(csvFolder,"index.csv");
                Core.SaveCsvNew(target,new[]{new[]{"STT","Tên"}},',');
                var bytes=File.ReadAllBytes(target);
                Check(bytes.Take(3).SequenceEqual(new byte[]{0xEF,0xBB,0xBF}),"CSV UTF-8 BOM");
                Check(System.Text.Encoding.UTF8.GetString(bytes.Skip(3).ToArray())=="\"STT\",\"Tên\"\r\n","CSV UTF-8 CRLF content");
                bool exists=false;try{Core.SaveCsvNew(target,new[]{new[]{"Mới"}},',');}catch(IOException){exists=true;}
                Check(exists&&File.ReadAllBytes(target).SequenceEqual(bytes),"CSV refuses overwrite");
                Check(Directory.GetFiles(csvFolder).Length==1,"CSV no residual temp on collision");
                var failed=Path.Combine(csvFolder,"failed.csv");bool incomplete=false;
                try{Core.SaveCsvNew(failed,new[]{new[]{"OK"},null},',');}catch(ArgumentNullException){incomplete=true;}
                Check(incomplete&&!File.Exists(failed)&&Directory.GetFiles(csvFolder).Length==1,"CSV cleans incomplete new output");
            }finally{Directory.Delete(csvFolder,true);}
            var h1=Row(1,p);h1.Fingerprint=Guid.NewGuid().ToString("D");h1.Handle="1A";h1.Hidden=true;h1.Checked=true;
            var h2=Row(1,p);h2.Fingerprint=h1.Fingerprint;h2.Handle="1A";
            Check(Core.HiddenGroupKey(h1)==Core.HiddenGroupKey(h2),"hidden key same saved DWG");
            h2.Name="Renamed";h2.Handle="1A";Check(Core.HiddenGroupKey(h1)==Core.HiddenGroupKey(h2),"hidden group not layout name");
            h2.Fingerprint=Guid.NewGuid().ToString("D");Check(Core.HiddenGroupKey(h1)!=Core.HiddenGroupKey(h2),"hidden group changed drawing fingerprint");
            h2.Fingerprint=h1.Fingerprint;h2.Path=Path.Combine(Path.GetDirectoryName(p),"copy.dwg");Check(Core.HiddenGroupKey(h1)!=Core.HiddenGroupKey(h2),"hidden group source path differs");
            h2.Handle="bad-handle";Check(Core.HiddenGroupKey(h2)==null,"invalid hidden handle not persisted");
            Check(Core.HiddenHandles(new[]{"A","a","BAD-HANDLE","1"}).SetEquals(new[]{"A","1"}),"hidden handles bounded validated and deduplicated");
            h2=Row(1,p);h2.Fingerprint=h1.Fingerprint;h2.Handle=h1.Handle;
            var mergedHidden=Core.Merge(new[]{h1},new[]{h2});
            Check(mergedHidden.Single().Hidden&&mergedHidden.Single().Checked,"visibility state independent of selection and survives merge");
            string hiddenProject=Path.Combine(Path.GetTempPath(),"HNL-hidden-"+Guid.NewGuid().ToString("N")+".hnlsheets");
            try{Core.SaveProject(hiddenProject,new[]{h1});var read=Core.ReadProject(hiddenProject).Single();
                Check(read.Hidden&&read.Checked&&read.Handle==h1.Handle,"project v3 hidden roundtrip");
                var xml=File.ReadAllText(hiddenProject).Replace("version=\"3\"","version=\"2\"").Replace(" hidden=\"true\"","");
                File.WriteAllText(hiddenProject,xml);Check(!Core.ReadProject(hiddenProject).Single().Hidden,"legacy v2 defaults visible");
            }finally{File.Delete(hiddenProject);}
            var pdfOpts=new PdfOptions();
            Check(!pdfOpts.Overrides&&!pdfOpts.Separate&&pdfOpts.Stem(Row(1,p),0)=="Bo_ho_so","PDF defaults preserve Page Setup");
            var orderedPdf=new[]{Row(3,p),Row(1,p),Row(2,p)};
            Check(pdfOpts.Order(orderedPdf).Select(x=>x.Tab).SequenceEqual(new[]{3,1,2}),"PDF default list order");
            pdfOpts.Ordering=1;Check(pdfOpts.Order(orderedPdf).Select(x=>x.Tab).SequenceEqual(new[]{1,2,3}),"PDF tab order");
            pdfOpts.Ordering=2;Check(pdfOpts.Order(orderedPdf).Select(x=>x.Tab).SequenceEqual(new[]{2,1,3}),"PDF reverse order");
            pdfOpts.Separate=true;pdfOpts.Name="Hồ sơ";Check(pdfOpts.Stem(Row(1,p),0).StartsWith("Hồ sơ-001-"),"PDF separate numbered names");
            pdfOpts.Device="AutoCAD PDF (High Quality Print).pc3";Check(pdfOpts.Overrides,"PDF selected PC3 is job-local override");
            Check(orderedPdf[0].Device=="DWG To PDF.pc3","PDF options do not mutate Sheet metadata");
            foreach(var bad in new[]{"../bad","CON","LPT1.txt","A:B","",new string('x',61)}){bool rejected=false;try{pdfOpts.Name=bad;pdfOpts.Stem(Row(1,p),0);}catch(InvalidDataException){rejected=true;}Check(rejected,"reject invalid PDF name: "+bad);}
            var handoffDir=Path.Combine(Path.GetTempPath(),"HNL PDF – "+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(handoffDir);
            try{
                var a=Path.Combine(handoffDir,"Mặt bằng.pdf");var b=Path.Combine(handoffDir,"Chi tiết.PDF");File.WriteAllText(a,"fixture");File.WriteAllText(b,"fixture");
                Check(Core.PdfManagerArguments(new[]{a,b})=="--import \""+a+"\" \""+b+"\"","PDF handoff quotes Unicode file paths in order");
                foreach(var bad in new[]{new string[0],new[]{"relative.pdf"},new[]{Path.Combine(handoffDir,"missing.pdf")},new[]{a+"\" --self-test"}}){
                    bool denied=false;try{Core.PdfManagerArguments(bad);}catch(InvalidDataException){denied=true;}Check(denied,"PDF handoff rejects empty/invalid/missing input");
                }
                bool oversized=false;try{Core.PdfManagerArguments(Enumerable.Repeat(a,2000));}catch(InvalidDataException){oversized=true;}
                Check(oversized,"PDF handoff never truncates command line");
            }finally{Directory.Delete(handoffDir,true);}
            var expectedPaper=Core.ExpectedMediaPoints("ISO_A3_(297.00_x_420.00_MM)","Degrees090");
            Check(Core.SamePdfSize(Tuple.Create(1191.0,842.0),expectedPaper),"PDF A3 landscape matches points");
            Check(!Core.SamePdfSize(Tuple.Create(842.0,1191.0),expectedPaper),"PDF A3 wrong orientation detected");
            Check(Core.ExpectedMediaPoints("custom_unknown","Degrees000")==null,"PDF unknown paper not claimed verified");
            string sizePdf=Path.Combine(Path.GetTempPath(),"HNL-size-"+Guid.NewGuid().ToString("N")+".pdf");
            try{File.WriteAllText(sizePdf,MakePdf(2,2),System.Text.Encoding.ASCII);var boxes=new List<Tuple<double,double>>();Check(Core.VerifiedPdfPages(sizePdf,boxes)==2&&boxes.Count==2&&Core.SamePdfSize(boxes[1],Tuple.Create(842.0,595.0)),"PDF MediaBox read from actual xref page");}finally{File.Delete(sizePdf);}
            string rotatedPdf=Path.Combine(Path.GetTempPath(),"HNL-rotate-"+Guid.NewGuid().ToString("N")+".pdf");
            try{
                var inherited=new List<Tuple<double,double>>();
                File.WriteAllText(rotatedPdf,MakePdf(1,1,"/MediaBox [0 0 595 842] /Rotate 90","",true),System.Text.Encoding.ASCII);
                Check(Core.VerifiedPdfPages(rotatedPdf,inherited)==1&&Core.SamePdfSize(inherited.Single(),Tuple.Create(842.0,595.0)),"PDF inherited MediaBox and Rotate=90 verified");
                inherited.Clear();File.WriteAllText(rotatedPdf,MakePdf(1,1,"/MediaBox [0 0 595 842] /Rotate 90","/Rotate 0",true),System.Text.Encoding.ASCII);
                Check(Core.VerifiedPdfPages(rotatedPdf,inherited)==1&&Core.SamePdfSize(inherited.Single(),Tuple.Create(595.0,842.0)),"PDF page rotation overrides parent");
                inherited.Clear();File.WriteAllText(rotatedPdf,MakePdf(1,1,"","/Rotate 90 0 R"),System.Text.Encoding.ASCII);
                Check(Core.VerifiedPdfPages(rotatedPdf,inherited)==1&&inherited.Single()==null,"PDF indirect Rotate not claimed verified");
                inherited.Clear();File.WriteAllText(rotatedPdf,MakePdf(1,1,"","/UserUnit 2"),System.Text.Encoding.ASCII);
                Check(Core.VerifiedPdfPages(rotatedPdf,inherited)==1&&inherited.Single()==null,"PDF UserUnit not silently assumed standard");
            }finally{File.Delete(rotatedPdf);}
            Console.WriteLine(passed+" tests passed; no AutoCAD API tested.");
        }
    }
}
