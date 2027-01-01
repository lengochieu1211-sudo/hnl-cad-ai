using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HNL.HGP;
using Geometry=HNL.HGP.Geometry;
static class Program {
    static int checks;
    static void Require(bool ok,string text){checks++;if(!ok)throw new Exception(text);}
    static void Reject(Action a,string text){bool fail=false;try{a();}catch(Exception){fail=true;}Require(fail,text);}
    [STAThread] static int Main(string[] args){
        var rows=new[]{new MeasureRow("A","LWPOLYLINE",12000000,14000,null,true),new MeasureRow("B","CIRCLE",Math.PI*1000000,Math.PI*2000,null,true),new MeasureRow("C","3DSOLID",null,null,1000000000,true),new MeasureRow("D","TEXT",null,null,null,true),new MeasureRow("E","INVALID",null,null,null,false),new MeasureRow("A","LWPOLYLINE",12000000,14000,null,true)};
        var z=Geometry.Calculate(rows,0.001);Require(z.Count==4&&z.WithoutNumbers==1&&z.Skipped==1,"selection/filter/dedupe");Require(Math.Abs(z.S-(12+Math.PI))<1e-10&&Math.Abs(z.L-(14+2*Math.PI))<1e-10&&Math.Abs(z.V-1)<1e-10,"TKT geometry unit powers");
        for(int i=1;i<=100;i++){double k=i*0.001;var v=Geometry.Calculate(rows,k);Require(Math.Abs(v.S-(12000000+Math.PI*1000000)*k*k)<1e-5&&Math.Abs(v.L-(14000+Math.PI*2000)*k)<1e-5&&Math.Abs(v.V-1000000000*k*k*k)<1e-5,"no intermediate rounding");}
        Require(Geometry.ParseScale("0,001")==0.001&&Geometry.ParseScale("1e-9")==1e-9,"scale formats");Reject(()=>Geometry.ParseScale("1,234.5"),"ambiguous");Reject(()=>Geometry.ParseScale("0"),"zero");Reject(()=>Geometry.ParseScale("Infinity"),"nonfinite");
 #if !HGP_NATIVE_ONLY
        var source=Encoding.UTF8.GetBytes(";; synthetic fixture only\r\n(defun c:TKT ( / ) (princ \"fixture\"))\r\n");
        var expected=Payload.Sha(source);var transformed=Encoding.UTF8.GetString(Payload.Transform(source,expected));
        Require(!transformed.Contains("(defun c:TKT (")&&transformed.Contains(Payload.NewDeclaration)&&transformed.Contains(Payload.Entry)&&transformed.EndsWith(Payload.Scope),"exact fixture namespace transform");
        Reject(()=>Payload.Transform(source,Payload.OriginalSha),"wrong original hash");Reject(()=>Payload.Transform(Encoding.UTF8.GetBytes("wrong"),Payload.Sha(Encoding.UTF8.GetBytes("wrong"))),"missing entry");
        var twice=Encoding.UTF8.GetBytes("(defun c:TKT ( / ) nil)(defun c:TKT ( / ) nil)");Reject(()=>Payload.Transform(twice,Payload.Sha(twice)),"ambiguous entry");
        Require(Payload.Modules.Length==5&&Payload.Modules.SelectMany(m=>m.Commands).Distinct().Count()==18,"all original routes retained");
        foreach(var module in Payload.Modules)foreach(var cmd in module.Commands){Require(Payload.Resolve(cmd)==module&&module.Call(cmd).Length>0,"route and namespace");}
        Reject(()=>Payload.VerifyInstalled(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString()),"OFT"),"missing module payload refused");
#else
        Require(typeof(HgpWindow).Assembly.GetType("HNL.HGP.Payload")==null&&NativeCommands.All.Distinct().Count()==18&&typeof(HgpPreferences).GetField("NativeTrial")==null,"native-only assembly absent payload and fallback flag");
#endif
        var empty=new FieldTerm[0];var x1=new FieldTerm(123,"Area");var x2=new FieldTerm(1234,"Area");
        var simple=NativeFields.Build(FieldMeasure.AreaConverted,new[]{x1,x1},empty);
        Require(simple=="%<\\AcObjProp Object(%<\\_ObjId 123>%).Area \\f \"%lu6%qf1%ct8[1e-6]\">%"&&NativeFields.ObjectTokens(simple).SequenceEqual(new[]{123UL}),"AF single format, dedupe");
        var sum=NativeFields.Build(FieldMeasure.AreaRaw,new[]{x1,x2},new[]{x1});
        Require(sum.StartsWith("%<\\AcExpr ")&&sum.Contains(" - %<\\AcObjProp")&&sum.EndsWith("\\f \"%lu6%qf1\">%")&&NativeFields.ObjectTokens(sum).SequenceEqual(new[]{123UL,1234UL}),"AFM subtract and units");
        var lf=NativeFields.Build(FieldMeasure.LengthConverted,new[]{new FieldTerm(5,"ArcLength"),new FieldTerm(6,"Circumference"),new FieldTerm(7,"Length")},empty);
        Require(lf.Contains(".ArcLength")&&lf.Contains(".Circumference")&&lf.Contains(".Length")&&lf.EndsWith("\\f \"%lu6%ct8[0.001]\">%"),"LF exact property formats");
        var lfm=NativeFields.Build(FieldMeasure.LengthRaw,new[]{new FieldTerm(5,"Length")},new[]{new FieldTerm(6,"Length")});Require(lfm.EndsWith("\\f \"%lu6\">%")&&lfm.Contains(" - "),"LFM raw subtract");
        var bf=NativeFields.Build(FieldMeasure.BlockCount,new[]{new FieldTerm(8,"XScaleFactor"),new FieldTerm(9,"XScaleFactor")},empty);Require(bf.Contains("1+0*%<\\AcObjProp")&&bf.EndsWith("\\f \"%lu2%pr0\">%")&&NativeFields.ObjectTokens(bf).Length==2,"BF live object count");
        Reject(()=>NativeFields.Build(FieldMeasure.AreaConverted,new[]{x1},new[]{x2}),"AF no subtraction");Reject(()=>NativeFields.Build(FieldMeasure.AreaRaw,empty,empty),"no source");Reject(()=>NativeFields.Build(FieldMeasure.AreaRaw,new[]{new FieldTerm(1,"Length")},empty),"mixed property");
        string compound="A: "+sum+" / literal 123 / "+sum+" / B";string compoundNext=NativeFields.ReplaceObjectToken(compound,123,9876);Require(compoundNext.StartsWith("A: ")&&compoundNext.Contains(" / literal 123 / ")&&compoundNext.EndsWith(" / B")&&!NativeFields.ObjectTokens(compoundNext).Contains(123UL),"OFT compound text exact pointer substitution");string relink=NativeFields.ReplaceObjectToken(sum+" 123 12345",123,9876);Require(NativeFields.ObjectTokens(relink).SequenceEqual(new[]{9876UL,1234UL})&&relink.EndsWith(" 123 12345"),"OFT exact token, no substring corruption");
        var owners=new System.Collections.Generic.Dictionary<string,string>{{"att1","b1"},{"e2","e2"},{"foreign","other"},{"unsupported",null}};
        var plan=LinkedSelectionPlanner.Build(new[]{"b1"},new[]{"att1","e2","foreign","foreign","unsupported","gone"},owners,new System.Collections.Generic.HashSet<string>{"b1","e2"},new System.Collections.Generic.HashSet<string>{"other"});
        Require(plan.Selected.SequenceEqual(new[]{"b1","e2"})&&plan.Outside==1&&plan.Rejected==1&&plan.Missing==1,"BAS selection owner mapping");
        var attrs=new[]{new FormulaAttribute("RONG","2,5",701),new FormulaAttribute("DAI","4",702),new FormulaAttribute("rong","99",703)};
        var formula=TktFormula.Compute("([RONG] * [DAI] + 1)/-2",attrs,true);Require(Math.Abs(formula.Value+5.5)<1e-10&&formula.Field.Contains("701")&&formula.Field.Contains("702")&&!formula.Field.Contains("703"),"TKT first-match tag, arithmetic, unary, live Field");
        Reject(()=>TktFormula.Compute("[MISSING]+1",attrs,false),"unknown tag");Reject(()=>TktFormula.Compute("5/0",attrs,false),"divide zero");Reject(()=>TktFormula.Compute("1+2abc",attrs,false),"trailing data");Reject(()=>TktFormula.Compute("(1+2",attrs,false),"missing closing");Reject(()=>TktFormula.Compute("1,2.3",attrs,false),"ambiguous decimal");Reject(()=>TktFormula.Compute("1;DROP",attrs,false),"non arithmetic token");
        Require(TktFormula.Compute("1 / ([RONG]-2,5)",attrs,false,true).Value==0,"syntax-only divide zero");
        Require(TktSort.Natural("A2","A10")<0&&TktSort.Natural("A02","A2")>0&&TktSort.Natural("A99999999999999999999","A100000000000000000000")<0,"natural sort large digit chunks");
        var sorted=TktSort.Sort(new[]{new TktSortRow("a","L",0,5,new object[]{"A2",10}),new TktSortRow("b","L",2,7,new object[]{"A2",5}),new TktSortRow("c","L",4,7,new object[]{"A10",5})},new[]{new TktSortKey(0,false),new TktSortKey(1,true)},false);Require(sorted.Select(r=>r.Key).SequenceEqual(new[]{"a","b","c"}),"multi-level numeric sort");
        var ts=new[]{new TktSource(1,"A","A2","L",0,9,1000000,4000,1000000000,"Length",attrs),new TktSource(2,"B","A10","L2",3,7,2000000,6000,2000000000,"Length",attrs)};
        var groupedByLayer=TktTable.Build(ts.AsEnumerable().Reverse(),new[]{new TktColumn("STT","STT"),new TktColumn("LAYER","Layer")},0.001,1,"","",false,new[]{new TktSortKey(1,true)},false);Require(groupedByLayer.RowKeys.SequenceEqual(new[]{"A","B"}),"TKT layer column forces layer grouping even with descending quantity");
        var lengthSort=new[]{new TktSource(1,"A","A","L",0,0,null,10,null,"Length",new FormulaAttribute[0],sortLength:30),new TktSource(2,"B","B","L",0,0,null,20,null,"Length",new FormulaAttribute[0],sortLength:5),new TktSource(3,"C","C","L",0,0,null,null,null,null,new FormulaAttribute[0])};var sortLength=TktTable.Build(lengthSort,new[]{new TktColumn("CD","Chiều dài")},1,1,"","",false,new[]{new TktSortKey(2,false)},false);Require(sortLength.RowKeys.SequenceEqual(new[]{"C","B","A"})&&sortLength.Rows[1][0].Text=="20.0000","TKT geometric sort length distinct from Field property table value; missing geometry sorts as zero");
        var cp=TktTable.Build(ts,new[]{new TktColumn("STT","STT"),new TktColumn("DT","DIỆN TÍCH"),new TktColumn("CUST1","CT","[RONG]*[DAI]",true)},0.001,5,"P","",true,new TktSortKey[0],true);
        Require(cp.Rows[0][0].Text=="5"&&cp.Names[0]=="P5"&&cp.Total[1].Text=="3.0000"&&cp.Total[1].Field.Contains("%ct8[0.000001]")&&cp.Total[1].Field.Contains("Sum(B3:B4)")&&NativeFields.ObjectTokens(cp.Total[1].Field).Length==0,"TKT original range-linked total with one display scale");
        Require(cp.Rows[0][2].Text=="10.0000"&&cp.Rows[0][2].Field.Contains("701"),"custom formula cell Field");
        var nam=TktTable.Build(new[]{new TktSource(99,"T","Ghi chú","L",0,0,null,null,null,null,new FormulaAttribute[0],isText:true),ts[0]},new[]{new TktColumn("STT","STT"),new TktColumn("TEN","Tên")},0.001,3,"P","S",false,new[]{new TktSortKey(7,false)},true,layerPrefix:true);
        Require(!nam.HasTotal&&nam.Names.Contains("Ghi chú")&&nam.Names.Contains("PL-4S")&&nam.Rows[0][1].Field.Contains("99"),"TKT source Text retained and linked; generated label prefix/layer/suffix only in name; no total without quantity");
        var faRows=new[]{
            new FieldOwnerRow("t1","t1","TEXT","","","A Measurement","active",AuditFieldState.Healthy,new[]{"g1","b1-a"}),
            new FieldOwnerRow("t2","t2","MTEXT","","","B","active",AuditFieldState.Error,new[]{"g1"}),
            new FieldOwnerRow("g1","g1","LINE","","","","active",AuditFieldState.None,new string[0]),
            new FieldOwnerRow("g2","g2","LINE","","","","active",AuditFieldState.None,new string[0]),
            new FieldOwnerRow("b1","b1","INSERT","B","", "", "active",AuditFieldState.None,new string[0]),
            new FieldOwnerRow("b1-a","b1","INSERT","B","A","foo","active",AuditFieldState.None,new string[0]),
            new FieldOwnerRow("b1-b","b1","INSERT","B","B","bar","active",AuditFieldState.None,new string[0])};
        var fo=new FieldAuditOptions{MissingGeometry=true,MissingBlock=true,AllMatchingAttributes=true};
        var fsrc=new System.Collections.Generic.HashSet<string>{"t1","t2","b1"};
        var fgeo=new System.Collections.Generic.HashSet<string>{"g1","g2"};var fblocks=new System.Collections.Generic.HashSet<string>{"b1"};
        var fa=FieldAudit.Run(faRows,fsrc,fgeo,fblocks,fo);
        Require(fa.Errors.SequenceEqual(new[]{"t2"})&&fa.Duplicates.SequenceEqual(new[]{"g1","t1","t2"})&&fa.MissingGeometry.SequenceEqual(new[]{"g2"})&&fa.MissingBlocks.SequenceEqual(new[]{"b1"}),"CFE/CFA/CFL/CFB strict all-ATT");
        fo.Tag="A";Require(FieldAudit.Run(faRows,fsrc,fgeo,fblocks,fo).MissingBlocks.Length==0,"CFB exact TAG link");
        fo.Tag="B";Require(FieldAudit.Run(faRows,fsrc,fgeo,fblocks,fo).MissingBlocks.Length==1,"CFB missing TAG not satisfied by other ATT");
        fo.Filter=true;fo.FieldCondition=1;fo.Content="measurement";fo.ContentMode=1;Require(FieldAudit.Run(faRows,fsrc,fgeo,fblocks,fo).Filtered.SequenceEqual(new[]{"t1"}),"CFS AND case-insensitive content state");
        string dxf="0\nSECTION\n2\nOBJECTS\n0\nTEXT\n5\nA\n102\n{ACAD_XDICTIONARY\n360\nD\n102\n}\n0\nDICTIONARY\n5\nD\n3\nACAD_FIELD\n360\nE\n0\nDICTIONARY\n5\nE\n3\nTEXT\n360\nF\n0\nFIELD\n5\nF\n90\n1\n360\n10\n97\n0\n0\nFIELD\n5\n10\n90\n0\n97\n3\n331\nB\n331\nC\n102\n{ACAD_REACTORS\n331\nBAD\n102\n}\n0\nLINE\n5\nB\n0\nLINE\n5\nC\n0\nENDSEC\n0\nEOF\n";
        var dg=DxfFieldGraph.Parse(new StringReader(dxf));var evidence=dg.FromOwner("A");Require(evidence.Native&&evidence.Missing==1&&evidence.Fields.Length==2&&evidence.References.SequenceEqual(new[]{"B","C"}),"DXF exact 331/97 slots and child dictionary, ignores reactor");
        Require(dg.DirectReferences("B").Single().Handle=="10","OFT exact raw Field pointer");var combined=dg.FromOwnerAndRoots("A",new[]{"F","10","10"});Require(combined.Fields.Length==2&&combined.Missing==1&&combined.References.SequenceEqual(new[]{"B","C"}),"CFM owner plus repeated indexed field visits physical nodes only once");Require(dg.TopRootsForReference("B").Single().Handle=="F","OFT nested reference maps to unique top root");Reject(()=>DxfFieldGraph.Parse(new StringReader(dxf.Replace("0\nENDSEC","0\nFIELD\n5\n11\n90\n1\n360\n10\n97\n0\n0\nENDSEC"))).TopRootsForReference("B"),"OFT shared child roots rejected");
        Reject(()=>DxfFieldGraph.Parse(new StringReader(dxf.Replace("0\nEOF\n",""))),"truncated DXF rejected");
        Reject(()=>DxfFieldGraph.Parse(new StringReader(dxf.Replace("5\nC\n","5\nB\n"))),"duplicate handle rejected");
        string raw="%<\\AcExpr %<\\AcObjProp Object(%<\\_ObjId 11>%).Area>% + %<\\AcObjProp Object(%<\\_ObjId 22>%).Area>% \\f \"%lu2\">%";
        var rp=RestrictedRepair.Prove(raw,new[]{11UL},1,true);Require(rp!=null&&rp.Removed==1&&rp.Replacement.Contains("_ObjId 11")&&!rp.Replacement.Contains("_ObjId 22"),"CFE strict additive proof");
        Require(RestrictedRepair.Prove(raw,new[]{11UL},0,true)==null,"no missing-slot proof blocks unknown ID");
        Require(RestrictedRepair.Prove(raw,new[]{11UL,11UL},1,true)==null,"surviving leaf bag mismatch");
        Require(RestrictedRepair.Prove(raw,new[]{11UL},1,false)==null,"child graph incomplete");
        Require(RestrictedRepair.Prove(raw.Replace(" + "," - "),new[]{11UL},1,true)==null,"subtraction not repaired");
        Require(RestrictedRepair.Prove("prefix "+raw,new[]{11UL},1,true)==null,"literal prefix not discarded");
        Require(RestrictedRepair.Prove(raw.Replace("22","0"),new[]{11UL},0,true)!=null,"zero ID with missing slot omitted");
        string configText="(setq *GeomScaleFactor* 0.001)\n(setq *TblRowOrder* '(\"DT\" \"STT\" \"TEN\"))\n(setq *BlkTemplateName* \"ABC\")\n(setq *PrefixStr* \"\\U+0110\")";
        var cfg=TktConfig.Parse(new StringReader(configText));Require(cfg.Count==4&&cfg.String("*PREFIXSTR*")=="Đ"&&cfg.Number("*GEOMSCALEFACTOR*",0)==0.001&&cfg.List("*TBLROWORDER*",new string[0])[0]=="DT","TKT strict TXT literals");
        using(var twr=new StringWriter()){cfg.Write(twr);Require(TktConfig.Parse(new StringReader(twr.ToString())).String("*BLKTEMPLATENAME*")=="ABC","TKT keeps untouched legacy TXT keys");}
        Reject(()=>TktConfig.Parse(new StringReader("(setq *PREFIXSTR* (eval 1))")),"config rejects executable forms");
        Reject(()=>TktConfig.Parse(new StringReader("(setq *UNKNOWN* \"x\")")),"config rejects unknown keys");
        Reject(()=>TktConfig.Parse(new StringReader("(setq *GEOMSCALEFACTOR* -1)")),"config rejects negative scale");
        Reject(()=>TktConfig.Parse(new StringReader("(setq *TBLCUSTLBLLIST* '(\"one\"))")),"config rejects short custom list");
        Require(NativeExcelCore.SafeText("=1+2")=="'=1+2"&&NativeExcelCore.SafeText("-1.25")=="-1.25"&&NativeExcelCore.SafeText("\\U+0110")=="Đ","Excel literal text defense");
        var exm=NativeExcelCore.Build(new[]{new string[,]{{"A","=1+2"}},new string[,]{{"B"}}});Require(exm.GetLength(0)==4&&exm.GetLength(1)==2&&(string)exm[0,1]=="'=1+2"&&exm[1,0]==null&&(string)exm[3,0]=="B","Excel separate tables, no formula evaluation");
        Require(NativeFields.IsSingleExpression(raw)&&!NativeFields.IsSingleExpression("prefix "+raw)&&!NativeFields.IsSingleExpression(raw+raw)&&!NativeFields.IsSingleExpression(raw.Substring(0,raw.Length-2)),"LA replace only complete bare expression");
        var bta=new[]{new FormulaAttribute("STT","",810),new FormulaAttribute("TEN","A2",811),new FormulaAttribute("DIENTICH","2,5",812),new FormulaAttribute("CHIEUDAI","3",813),new FormulaAttribute("RONG","4",814),new FormulaAttribute("DAI","5",815)};
        var btb=new[]{new FormulaAttribute("STT","8",820),new FormulaAttribute("TEN","A10",821),new FormulaAttribute("DIENTICH","1.25",822),new FormulaAttribute("CHIEUDAI","6",823),new FormulaAttribute("RONG","2",824),new FormulaAttribute("DAI","3",825)};
        var bs=new[]{new TktSource(1,"A","Layer","L",0,9,null,null,null,null,bta,"MẪU"),new TktSource(2,"B","Layer","L",3,7,null,null,null,null,btb,"mẫu"),new TktSource(3,"C","Layer","L",8,6,null,null,null,null,bta,"KHÁC")};
        var mapped=TktBlockTable.Sample(bs[0]);Require(mapped.Select(c=>c.Id).SequenceEqual(new[]{"STT","TEN","DT","CD","CUST1","CUST2"})&&mapped[2].Tag=="DIENTICH","BTBL sample auto maps known and custom TAGs");
        var bp=TktBlockTable.Build(bs,bs[0],true,mapped,10,new TktSortKey[]{new TktSortKey(0,false)},true);
        Require(bp.Rows.Length==2&&bp.Rows[0][0].Text=="10"&&bp.Rows[1][0].Text=="8"&&bp.Rows[1][0].Field.Contains("820")&&bp.Total[2].Text=="3.7500"&&bp.Total[2].Field.Contains("Sum(C3:C4)")&&bp.HasTotal,"BTBL exact block, STT fallback, linked total without geometry rescaling");
        var blockFormula=new[]{new TktColumn("CUST1","Công thức","[RONG]*[DAI]",true)};bp=TktBlockTable.Build(bs,bs[0],false,blockFormula,1,new TktSortKey[0],false);Require(bp.Rows.Length==3&&!bp.HasTotal&&bp.Rows[0][0].Text=="20.0000","BTBL no total on nonquantity, static formula");
        var hiddenSort=TktBlockTable.Build(bs,bs[0],false,new[]{new TktColumn("STT","STT",tag:"STT")},1,new[]{new TktSortKey(0,true)},false,new[]{new TktColumn("TEN","Tên",tag:"TEN"),new TktColumn("STT","STT",tag:"STT")});Require(hiddenSort.Rows.Length==3&&hiddenSort.Rows[0][0].Text=="8","BTBL hidden sort column retains attribute mapping");
        Reject(()=>TktBlockTable.Build(bs,bs[0],true,new[]{new TktColumn("STT","STT",tag:"TEN"),new TktColumn("TEN","Tên",tag:"ten")},1,new TktSortKey[0],true),"BTBL rejects duplicate TAG");
        var repairItems=new[]{new RepairBatchItem("A","FF",rp)};
        Require(RepairBatchGuard.Same(repairItems,repairItems)&&!RepairBatchGuard.Same(repairItems,new[]{new RepairBatchItem("A","GG",rp)})&&!RepairBatchGuard.Same(repairItems,new RepairBatchItem[0])&&!RepairBatchGuard.Same(repairItems.Concat(repairItems),repairItems.Concat(repairItems)),"CFE immutable batch proof: reject stale, missing and duplicate field");
        Require(TktResourceNames.BlockPrefix(new[]{"STT","LAYER","TEN","DT"})=="AP_BLK_V101_STTTENDT_"&&TktResourceNames.Next("TKT_STYLE_V101_",n=>n=="TKT_STYLE_V101_1"||n=="TKT_STYLE_V101_2")=="TKT_STYLE_V101_3","TKT original resource names skip collisions without replacing existing entries");
        var occupied=new System.Collections.Generic.List<TagRect>();for(int i=0;i<120;i++){var position=TagPlacement.Place(new TagRect(0,0,10,5),occupied,2.5);Require(occupied.All(x=>position.Rect.Clear(x,2.125)),"generated tag deterministic no overlap");occupied.Add(position.Rect);}Require(occupied[1].Left>occupied[0].Right,"tag search starts to the right");
        var tagCols=BlockAnnotation.Validate(BlockAnnotation.Defaults());Require(tagCols.Single(c=>c.Id=="DT").Tag=="DIENTICH"&&tagCols.Single(c=>c.Id=="CD").Tag=="CHIEUDAI","generated original standard TAG defaults");
        var sampleCols=BlockAnnotation.Sample(bta);Require(sampleCols.Any(c=>c.Id=="CUST1"&&c.Tag=="RONG"&&c.Custom=="4")&&sampleCols.Any(c=>c.Id=="DT"&&c.Tag=="DIENTICH"),"sample annotation retains custom attribute value");
        Reject(()=>BlockAnnotation.Validate(new[]{new TktColumn("STT","STT",tag:"BAD")},bta),"sample rejects missing TAG");
        var slotA=new RepairBatchItem("T","F1",rp,0,1,0);var slotB=new RepairBatchItem("T","F2",rp,0,1,1);Require(RepairBatchGuard.Same(new[]{slotA,slotB},new[]{slotB,slotA})&&!RepairBatchGuard.Same(new[]{slotA,slotB},new[]{slotA,new RepairBatchItem("T","F2",rp,0,2,1)})&&!RepairBatchGuard.Same(new[]{slotA,new RepairBatchItem("T","F1",rp,1,1,0)},new[]{slotA,new RepairBatchItem("T","F1",rp,1,1,0)}),"CFE stable indexed cell ownership and shared Field rejection");
        var defaults=TktConfig.Defaults();Require(defaults.Count==91&&defaults.String("*BTUSEEXACTBLOCK*")=="1"&&!defaults.Flag("*ISEXPANDED*")&&defaults.Number("*OBJTEXTHEIGHT*",0)==2.5,"complete 91 original config defaults");
        Reject(()=>TktConfig.Parse(new StringReader("; empty")),"original rejects empty TXT");Reject(()=>TktConfig.Parse(new StringReader("(setq *PREFIXSTR* \"A\")\n(setq *prefixstr* \"B\")")),"original rejects duplicate setting");Reject(()=>TktConfig.Parse(new StringReader("(setq *STARTNUM* 1.0)")),"original requires integer literal STT");
        var merged=defaults.Merge(TktConfig.Parse(new StringReader("(setq *PREFIXSTR* \"M\")\n(setq *TBLCUSTLBLLIST* '(\"GHI CHU\" \"VAT LIEU\" \"C3\" \"C4\" \"C5\"))")));Require(merged.Count==91&&merged.String("*PREFIXSTR*")=="M"&&merged.String("*BTUSEEXACTBLOCK*")=="1"&&merged.List("*TBLCUSTLBLLIST*",new string[0])[0]=="GHI CHÚ"&&defaults.String("*PREFIXSTR*")=="","original import preserves unmentioned keys, label upgrade, atomic clone");
        Require(TktSnapshot.Same(ts,ts)&&!TktSnapshot.Same(ts,ts.AsEnumerable().Reverse())&&!TktSnapshot.Same(ts,new[]{new TktSource(1,"A","A2","L",0,9,1000001,4000,1000000000,"Length",attrs),ts[1]}),"TKT stale source/selection changes rejected");
        var btSpecs=defaults.ReadMode("BT").Select(c=>c.Id=="CUST1"?new TktModeColumn(c.Id,true,"Công thức","RONG",formula:true,expression:"[RONG]*[DAI]"):c).ToArray();var btSaved=defaults.WriteMode("BT",btSpecs);var btAgain=btSaved.ReadMode("BT").Single(c=>c.Id=="CUST1");Require(btAgain.Enabled&&btAgain.Formula&&btAgain.Tag=="RONG"&&btAgain.Expression=="[RONG]*[DAI]"&&btSaved.Count==91&&defaults.ReadMode("BT").Single(c=>c.Id=="CUST1").Enabled==false,"BT config independently retains TAG and formula and original other modes");
        var chainRows=new[]{new FieldOwnerRow("A","A","TEXT","","","","active",AuditFieldState.Healthy,new[]{"B"}),new FieldOwnerRow("B","B","TEXT","","","","definition",AuditFieldState.Healthy,new[]{"C"}),new FieldOwnerRow("C","C","TEXT","","","","outside",AuditFieldState.Error,new[]{"B"}),new FieldOwnerRow("D","D","LINE","","","","active",AuditFieldState.None,new string[0])};
        var chainOpts=new FieldAuditOptions{Error=true,Duplicate=false,Filter=true,FieldCondition=3,IncludeErrorOwners=true};var chainResult=FieldAudit.Run(chainRows,new System.Collections.Generic.HashSet<string>{"A"},new System.Collections.Generic.HashSet<string>(),new System.Collections.Generic.HashSet<string>(),chainOpts);Require(chainResult.Errors.SequenceEqual(new[]{"A","C"})&&chainResult.Filtered.SequenceEqual(new[]{"A"}),"CFE propagates linked source error across definitions/cycle and selects actual error owner");
        var skipOpts=new FieldAuditOptions{Error=false,Duplicate=false,MissingGeometry=true,MissingBlock=true};var noRefs=new System.Collections.Generic.HashSet<string>{"D"};var skippedLink=FieldAudit.Run(chainRows,noRefs,new System.Collections.Generic.HashSet<string>{"D"},new System.Collections.Generic.HashSet<string>(),skipOpts,noRefs,noRefs,true,true);Require(skippedLink.SkippedGeometryScope&&skippedLink.SkippedBlockScope&&skippedLink.MissingGeometry.Length==0,"selected source without valid refs does not falsely mark all targets missing");
        Require(FieldAudit.ErrorMarker("abc ####")&&FieldAudit.ErrorMarker("#ERR")&&!FieldAudit.ErrorMarker("A#001"),"original Field display marker rules");
        string zeroLeaf="%<\\AcObjProp Object(%<\\_ObjId 0>%).Area \\f \"%lu2\">%";var zeroPlan=RestrictedRepair.ProveTable(zeroLeaf,new ulong[0],0,true);Require(zeroPlan!=null&&zeroPlan.Replacement=="%<\\AcExpr 0 \\f \"%lu2\">%"&&zeroPlan.Surviving.Length==0,"CFE exact Table zero-ID leaf may become linked zero expression");
        var countRepair=RestrictedRepair.Prove(NativeFields.Build(FieldMeasure.BlockCount,new[]{new FieldTerm(11,"XScaleFactor"),new FieldTerm(22,"XScaleFactor")},new FieldTerm[0]),new[]{11UL},1,true);Require(countRepair!=null&&RestrictedRepair.ExpectedCount(countRepair)==1&&RestrictedRepair.VerifyTableNumber(countRepair,"%lu2%pr0","1",1.0)&&!RestrictedRepair.VerifyTableNumber(countRepair,"%lu2%pr0","2",1.0)&&!RestrictedRepair.VerifyTableNumber(countRepair,"%lu2%pr0","####",null),"CFE exact BF numeric readback");Require(RestrictedRepair.VerifyTableNumber(zeroPlan,"%lu2","0",0.0)&&!RestrictedRepair.VerifyTableNumber(zeroPlan,"%lu2","1",0.0),"CFE zero display and numeric value must agree");
        var explicitPlan=RestrictedRepair.ProveTable(raw.Replace("22","0"),new[]{11UL},0,true);Require(explicitPlan!=null&&explicitPlan.Surviving.SequenceEqual(new[]{11UL})&&RestrictedRepair.ProveTable(raw.Replace("22","0"),new ulong[0],0,true)==null,"CFE explicit zero table cannot drop an unproven nonzero ID");
        Require(RestrictedRepair.Equivalent(raw,raw.Replace(" + ","+"))&&!RestrictedRepair.Equivalent(raw,raw.Replace(" + "," - ")),"CFE safe Field signature tolerates spacing not changed operators");
        Require(!RepairBatchGuard.Same(new[]{new RepairBatchItem("T","F",rp,0,0,0,"fmtA")},new[]{new RepairBatchItem("T","F",rp,0,0,0,"fmtB")}),"CFE stale Table format/sibling metadata blocks writes");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var dest=args.Length>0?args[0]:"evidence";Directory.CreateDirectory(dest);
        var w=new HgpWindow(rows,0.001,true,"");w.Show();Drain(w);Require(w.Title==BuildInfo.Title&&BuildInfo.Stamp==Environment.GetEnvironmentVariable("HGP_EXPECTED_STAMP"),"build title");Require(w.Current!=null&&w.LegacyEnabled,"native preview valid");Save(w,Path.Combine(dest,"HGP-native-totals.png"));Require(!w.TestAreaLabel.EndsWith("m²"),"do not guess drawing units");w.TestUnits(true);Drain(w);Require(w.TestAreaLabel.EndsWith("m²"),"explicit mm units");SaveNativeWindow(w,Path.Combine(dest,"HGP-native-window.png"));w.TestScrollEnd();Drain(w);Save(w,Path.Combine(dest,"HGP-native-extension-groups.png"));SaveNativeWindow(w,Path.Combine(dest,"HGP-native-extension-window.png"));
        w.TestToggleSettings();Drain(w);Require(w.TestSettingsOpen&&w.TestRailVisible(),"settings and HCF 34 rail reachable");SaveNativeWindow(w,Path.Combine(dest,"HGP-settings-dark.png"));w.TestTheme(false);Drain(w);SaveNativeWindow(w,Path.Combine(dest,"HGP-settings-light.png"));w.TestPrecision(2);Drain(w);Require(w.TestAreaLabel.Contains("15.14 m²"),"precision changes without changing geometry");w.TestPrecision(4);
#if !HGP_NATIVE_ONLY
        w.TestNativeTrial(true);Require(w.TestNativeMode,"native mode explicit opt-in");w.TestNativeTrial(false);Require(!w.TestNativeMode,"legacy preserved default");
#endif
        w.TestTheme(true);w.TestToggleSettings();Drain(w);Require(!w.TestSettingsOpen&&w.Current!=null,"settings retained");w.Width=540;w.Height=420;Drain(w);Require(w.TestRailVisible(),"rail visible at minimum");SaveNativeWindow(w,Path.Combine(dest,"HGP-compact-window.png"));w.Width=620;w.Height=710;w.TestScale("0");Drain(w);Require(w.Current==null&&!w.LegacyEnabled,"invalid scale gates");Save(w,Path.Combine(dest,"HGP-invalid-scale.png"));w.Close();
#if HGP_NATIVE_ONLY
        foreach(string command in NativeCommands.All){var native=new HgpWindow(rows,0.001,false,"");native.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{if(command=="TKT")native.TestClickTkt();else native.TestClickCommand(command);}));native.ShowDialog();Require(native.Action==HgpAction.Native&&native.LegacyCommand==command,"Native-only actual button dispatch "+command);}
#endif
        var route=new HgpWindow(rows,0.001,true,"");
#if !HGP_NATIVE_ONLY
        route.TestNativeTrial(true);
#endif
        route.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>route.TestClickTkt()));route.ShowDialog();Require(route.Action==HgpAction.Native&&route.LegacyCommand=="TKT","actual TKT native button click route");
        var tw=new TktNativeWindow(ts);tw.Show();Drain(tw);Require(tw.CanCreate&&tw.Plan.Rows.Length==2,"actual native TKT preview");Require(!tw.TestIsExpanded,"TKT default compact preserves original expanded flag");tw.TestExpanded(true);Drain(tw);Require(tw.TestFooterVisible()&&tw.TestSortDirectionVisible()&&tw.TestThemed(),"TKT normal footer, direction label, HCF dark controls");Save(tw,Path.Combine(dest,"HGP-TKT-native-preview.png"));SaveNativeWindow(tw,Path.Combine(dest,"HGP-TKT-native-window.png"));tw.TestImport(configText);Drain(tw);Require(tw.Build()&&tw.Plan.Columns[0].Id=="DT"&&TktConfig.Parse(new StringReader(tw.TestExport())).String("*BLKTEMPLATENAME*")=="ABC","actual TKT configuration roundtrip and column order");SaveNativeWindow(tw,Path.Combine(dest,"HGP-TKT-config-import-window.png"));tw.TestExpanded(true);tw.Width=720;tw.Height=460;Drain(tw);Require(tw.TestFooterVisible()&&tw.TestSortDirectionVisible()&&tw.TestHeaderWidths(),"TKT minimum footer and header widths remain visible via horizontal scroll");SaveNativeWindow(tw,Path.Combine(dest,"HGP-TKT-small-window.png"));Save(tw,Path.Combine(dest,"HGP-TKT-small-125.png"),120);tw.TestScale("0");Drain(tw);Require(!tw.CanCreate&&!tw.Build(),"TKT invalid preview disarms create");tw.Close();
        var emptyTkt=new TktNativeWindow(new TktSource[0]);emptyTkt.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>emptyTkt.TestChooseSelection(2)));emptyTkt.ShowDialog();Require(emptyTkt.SelectionAction==2&&emptyTkt.WorkingConfig.Count==91,"TKT opens even empty and rescan requested without writes");
        var blockRoute=new TktNativeWindow(bs);blockRoute.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>blockRoute.TestClickBlockTable()));blockRoute.ShowDialog();Require(blockRoute.BlockTableRequested,"actual TKT block-table button route");
        var bw=new BlockTableWindow(bs);bw.Show();Drain(bw);Require(bw.CanCreate&&bw.Plan.Rows.Length==2&&bw.Plan.HasTotal,"native BTBL WPF preview");SaveNativeWindow(bw,Path.Combine(dest,"HGP-BTBL-native-window.png"));if(bw.Plan.Columns.Length>4){int count=bw.Plan.Columns.Length;bw.TestPage(1);Drain(bw);Require(bw.TestDisplayedColumns==4&&bw.Plan.Columns.Length==count,"BTBL preview column page does not change export plan");SaveNativeWindow(bw,Path.Combine(dest,"HGP-BTBL-page-one.png"));bw.TestPage(0);Drain(bw);Require(bw.TestDisplayedColumns==count,"BTBL show all columns");}bw.TestExact(false);Drain(bw);Require(!bw.CanCreate&&bw.Build()&&bw.Plan.Rows.Length==3,"BTBL exact-filter switch invalidates & rebuilds");var savedBt=bw.TestSave();Require(savedBt.String("*BTUSEEXACTBLOCK*")=="0"&&savedBt.String("*BTTEMPLATENAME*")=="MẪU"&&savedBt.ReadMode("BT").Single(c=>c.Id=="DT").Tag=="DIENTICH","actual BT config persists sample and exact filter");var bReload=new BlockTableWindow(bs,true,savedBt);bReload.Show();Drain(bReload);Require(bReload.CanCreate&&bReload.Plan.Rows.Length==3,"actual BT settings roundtrip on same sample");bReload.Close();bw.TestStart("0");Drain(bw);Require(!bw.CanCreate&&!bw.Build(),"BTBL invalid STT blocks writes");bw.Close();
        var ag=new TktNativeWindow(ts);ag.TestCaptureGlobals();var aw=new BlockAnnotationWindow(ts,ag);aw.Show();Drain(aw);Require(aw.CanCreate&&aw.AnnotationColumns.Length==5&&aw.FieldPlan.Rows[0][2].Field!=null,"native Block annotation preview includes quantity Field");SaveNativeWindow(aw,Path.Combine(dest,"HGP-BLOCK-generated-annotations.png"));aw.Close();
        var asw=new BlockAnnotationWindow(ts,ag,bta,"MẪU");asw.Show();Drain(asw);Require(asw.CanCreate&&asw.AnnotationColumns.Any(c=>c.Tag=="RONG"&&c.Custom=="4"),"native sample annotation preview and retained custom value");SaveNativeWindow(asw,Path.Combine(dest,"HGP-BLOCK-sample-annotations.png"));var savedBlk=asw.TestSave();Require(savedBlk.String("*USEEXACTBLOCK*")=="1"&&savedBlk.String("*BLKTEMPLATENAME*")=="MẪU"&&savedBlk.ReadMode("BLK").Single(c=>c.Id=="CUST1").Value=="4","actual BLK config retains sample custom value");asw.Close();ag.Close();
        var lightTkt=new TktNativeWindow(ts,false);lightTkt.Show();Drain(lightTkt);Require(lightTkt.TestThemed()&&lightTkt.TestFooterVisible(),"TKT light controls and footer");SaveNativeWindow(lightTkt,Path.Combine(dest,"HGP-TKT-light-window.png"));lightTkt.Close();
        var fieldRoute=new HgpWindow(rows,0.001,true,"");
#if !HGP_NATIVE_ONLY
        fieldRoute.TestNativeTrial(true);
#endif
        fieldRoute.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>fieldRoute.TestClickCommand("CFM")));fieldRoute.ShowDialog();Require(fieldRoute.Action==HgpAction.Native&&fieldRoute.LegacyCommand=="CFM","actual CFM native button click route");
        var fw=new FieldAuditWindow("CFM");fw.Show();Drain(fw);fw.Capture();Require(fw.Options.Error&&fw.Options.Duplicate&&!fw.Options.MissingGeometry&&!fw.Options.MissingBlock&&!fw.Options.Filter,"CFM original defaults");Save(fw,Path.Combine(dest,"HGP-native-field-manager.png"));SaveNativeWindow(fw,Path.Combine(dest,"HGP-native-field-manager-window.png"));fw.TestRepairMode(1);Drain(fw);fw.Capture();Require(fw.RepairMode==1&&!fw.TestRefreshEnabled,"CFE preview-only disables refresh");fw.TestRepairMode(3);Drain(fw);fw.Capture();Require(fw.RepairMode==3&&!fw.Refresh,"CFE individual Table slot mode");SaveNativeWindow(fw,Path.Combine(dest,"HGP-CFE-modes-window.png"));fw.Close();
        var rw=new RepairPlanWindow(repairItems,2,true);rw.Show();Drain(rw);Require(rw.TestCanApply&&rw.TestBefore==rp.Original&&rw.TestAfter==rp.Replacement&&!rw.Confirmed,"actual CFE repair preview no auto-write");SaveNativeWindow(rw,Path.Combine(dest,"HGP-CFE-repair-preview.png"));rw.TestSelect(0,false);Require(!rw.TestCanApply,"CFE deselected repair cannot apply");rw.Close();var tableRepair=new RepairPlanWindow(new[]{slotA,slotB},0,true);tableRepair.Show();Drain(tableRepair);Require(tableRepair.TestCanApply,"CFE indexed slot WPF list");SaveNativeWindow(tableRepair,Path.Combine(dest,"HGP-CFE-table-slots.png"));tableRepair.Close();
        var ro=new RepairPlanWindow(repairItems,0,false);ro.Show();Drain(ro);Require(!ro.TestCanApply&&!ro.Confirmed,"CFE preview-only command cannot apply");ro.Close();
        var missing=new HgpWindow(rows,0.001,false,"Thiếu dữ liệu V101 đã xác minh.");missing.Show();Drain(missing);
#if HGP_NATIVE_ONLY
        Require(missing.LegacyEnabled&&missing.Current!=null,"native-only works with no payload");
#else
        Require(!missing.LegacyEnabled&&missing.Current!=null,"missing payload gates original but native totals usable");
#endif
        Save(missing,Path.Combine(dest,"HGP-payload-missing.png"));missing.Close();app.Shutdown();
        Console.WriteLine("HGP core + native WPF "+checks+"/"+checks+" PASS");Console.WriteLine(BuildInfo.Title);return 0;
    }
    [StructLayout(LayoutKind.Sequential)] struct WinRect {public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd,out WinRect r);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd,StringBuilder text,int count);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr hdc,uint flags);
    static void SaveNativeWindow(Window w,string file){
        IntPtr hwnd=new WindowInteropHelper(w).Handle;var title=new StringBuilder(200);GetWindowText(hwnd,title,title.Capacity);
        Require(title.ToString()==w.Title,"HWND native title");
        WinRect r;if(!GetWindowRect(hwnd,out r))throw new Exception("Window bounds unavailable");
        using(var bmp=new System.Drawing.Bitmap(r.Right-r.Left,r.Bottom-r.Top))
        using(var g=System.Drawing.Graphics.FromImage(bmp)){var hdc=g.GetHdc();bool ok=false;try{ok=PrintWindow(hwnd,hdc,2);}finally{g.ReleaseHdc(hdc);}if(ok)bmp.Save(file,System.Drawing.Imaging.ImageFormat.Png);}
    }
    static void Drain(Window w){w.UpdateLayout();w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));}
    static void Save(Window w,string file,double dpi=96){var target=(FrameworkElement)w.Content;var bmp=new RenderTargetBitmap((int)Math.Ceiling(target.ActualWidth*dpi/96),(int)Math.Ceiling(target.ActualHeight*dpi/96),dpi,dpi,PixelFormats.Pbgra32);bmp.Render(target);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(file))enc.Save(f);}
}