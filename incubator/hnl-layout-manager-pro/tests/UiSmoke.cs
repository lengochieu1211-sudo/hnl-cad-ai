using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;
using HnlLayout;

internal sealed class TestSurface : LayoutSurface {
    internal TestSurface():base(false){}
    internal DataGridView Grid { get {return grid;} }
    internal TextBox Filter { get {return filter;} }
    internal CheckBox Warning { get {return warning;} }
    internal Label Summary { get {return summary;} }
    internal void Seed() {
        string[] titles={"MB trần tầng 1","Mặt bằng vách tầng 2","Chi tiết cửa","Mặt bằng bố trí xương","Chi tiết đầu vách","Mặt đứng tầng 3","Cấu tạo N.3","Chi tiết trần sảnh"};
        for(int i=0;i<titles.Length;i++)grid.Rows.Add(i%2==0,(i+1).ToString(),titles[i],"HNL-shopdrawing.dwg",i%3==0?"?":"2","ISO A3 420×297","DWG To PDF.pc3","monochrome.ctb","Ngang",i%3==0?"Cần xác minh khi in":"Đã đọc cấu hình");
        grid.CurrentCell=grid.Rows[2].Cells[1];
        summary.Text="Layout: 8 | Ẩn: 0 | Đã chọn: 4 | Đang hiện: 8 | DWG: 1";
        ShowStatus("Sẵn sàng · Hồ sơ mẫu dùng kiểm thử UI");
    }
}
internal static class UiSmoke {
    private static int checks;
    [STAThread] public static void Main(string[] args){
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Console.WriteLine("UI smoke: initialize fixture host");
        string dest=Path.GetFullPath(args.Length>0?args[0]:"ui-evidence");Directory.CreateDirectory(dest);
        using(var form=new Form{Text="HNL Layout UI smoke (fixture, not AutoCAD)",ClientSize=new Size(620,760),StartPosition=FormStartPosition.Manual,Location=new Point(5,5),AutoScaleMode=AutoScaleMode.Dpi})
        using(var view=new TestSurface()){
            var invoked=new HashSet<string>(StringComparer.Ordinal);int clicks=0;
            view.ActionRequested+=key=>{invoked.Add(key);clicks++;};
            Console.WriteLine("UI smoke: control constructor complete");
            form.Controls.Add(view);form.Show();view.Seed();Flush(form);
            Console.WriteLine("UI smoke: host shown and grid seeded");
            var ids=new[]{"current","add","refresh","count","open","model","all","visibleYes","visibleNo","none","up","down","order","remove","balanced","fast","lowRam","display","restore","benchmark","audit","merge","split","save","load","dsd","publish","pdfManager","legacyRnl","legacyTkl","legacyClm","legacySap","legacyPsl","legacyApt","legacyCreateVp","legacyCaptureVp","legacyApplyVp","legacyMs2ps","legacyDmbv","legacyDmbvCsv","legacyClmCheck","legacyTcdCheck","hideSheets","restoreSheets","splitDwg","suspendVp","restoreVp","sheetSetPlan","sheetSetProbe","layerCreate","layerColor","layerByLayer","layerFind","fieldAudit","fieldSources","fieldMissing","fieldSum","blockStats","blockMatch","blockCopy","textFind","textReplace","textStyle"};
            for(int i=0;i<11;i++){
                var railButton=Button(view,"rail"+i);((ScrollableControl)railButton.Parent.Parent).ScrollControlIntoView(railButton);railButton.PerformClick();Flush(form);
                foreach(var id in ids){var b=Button(view,"action_"+id);if(!b.Visible)continue;b.PerformClick();}
            }
            Check("all 63 action buttons route exactly once",invoked.SetEquals(ids)&&clicks==63);
            ((ScrollableControl)Button(view,"rail0").Parent.Parent).ScrollControlIntoView(Button(view,"rail0"));Button(view,"rail0").PerformClick();Flush(form);
            var rowCount=view.Grid.Rows.Count;
            var selectedCell=view.Grid.CurrentCell;
            view.Filter.Text="vách";view.Warning.Checked=true;
            Button(view,"appearance").PerformClick();Flush(form);
            Check("settings overlay hides dashboard without executing commands",Combo(view,"pref1").Visible&&!view.Grid.Visible&&clicks==63);
            Check("HCF settings controls present",new[]{1,2,3,4,5,6,7,8}.All(i=>Combo(view,"pref"+i).Items.Count>=3));
            Combo(view,"pref4").SelectedIndex=2;Flush(form);Check("HCF light mode changes shared palette",view.AppearanceForDialogs.Theme.Light);
            Combo(view,"pref5").SelectedIndex=4;Flush(form);Check("HCF accent selector updates theme",view.AppearanceForDialogs.Theme.Accent==ColorTranslator.FromHtml("#F97316"));
            Combo(view,"pref6").SelectedIndex=3;Flush(form);Check("HCF text selector changes Ink",view.AppearanceForDialogs.Theme.Ink==ColorTranslator.FromHtml("#1D4ED8"));
            Combo(view,"pref7").SelectedIndex=0;Combo(view,"pref8").SelectedIndex=2;Flush(form);Check("HCF spacing preferences propagate to dialogs",view.AppearanceForDialogs.ColumnSpacing=="Gọn"&&view.AppearanceForDialogs.CardSpacing=="Thoáng");
            Combo(view,"pref6").SelectedIndex=0;Combo(view,"pref7").SelectedIndex=1;Combo(view,"pref8").SelectedIndex=0;Combo(view,"pref1").SelectedIndex=1;Combo(view,"pref1").SelectedIndex=0;Flush(form);

            for(int i=0;i<5;i++){
                Combo(view,"pref1").SelectedIndex=i;Flush(form);
                Save(view,dest,"appearance_"+i);
                Check("HCF 27 DIP field + popup metric "+i,Math.Abs(Combo(view,"pref1").Height-27)<=2&&Combo(view,"pref1").ItemHeight==26);
                Check("theme "+i+" settings readable and owner-drawn",Combo(view,"pref1").Width>=110&&Combo(view,"pref1").Height>=18&&Combo(view,"pref1").DrawMode==DrawMode.OwnerDrawFixed);
                Button(view,"closeAppearance").PerformClick();Flush(form);
                Check("theme "+i+" preserves rows/checkbox/filter/current cell",view.Grid.Rows.Count==rowCount&&Equals(view.Grid.CurrentCell,selectedCell)&&view.Filter.Text=="vách"&&view.Warning.Checked&&(bool)view.Grid.Rows[0].Cells[0].Value&&clicks==63);
                view.Filter.Text="";view.Warning.Checked=false;Flush(form);
                Save(view,dest,"layout_"+i);
                view.Filter.Text="vách";view.Warning.Checked=true;
                Button(view,"appearance").PerformClick();Flush(form);
            }
            Combo(view,"pref1").SelectedIndex=0;Combo(view,"pref2").SelectedIndex=3;Combo(view,"pref3").SelectedIndex=2;Button(view,"closeAppearance").PerformClick();Flush(form);
            form.ClientSize=new Size(390,480);Flush(form);
            Check("390x480 / 120% keeps grid present",view.Grid.ClientSize.Height>32&&view.Grid.ClientSize.Width>120);
            var expanded=view.Grid.Height;Button(view,"collapseActions").PerformClick();Flush(form);
            Check("collapse increases grid room without data change",view.Grid.Height>expanded&&view.Grid.Rows.Count==rowCount);
            Save(view,dest,"narrow_collapsed_120pct");
            Button(view,"collapseActions").PerformClick();Flush(form);
            Button(view,"appearance").PerformClick();Flush(form);
            Check("narrow settings fit",Combo(view,"pref2").Width>=90&&Combo(view,"pref2").Height>=18);
            var title=view.Controls.Find("settingsTitle",true).Single();
            Check("narrow 120% settings title has full width",TextRenderer.MeasureText(title.Text,title.Font).Width<=title.Width);
            Save(view,dest,"narrow_settings_120pct");
            Combo(view,"pref2").SelectedIndex=1;Combo(view,"pref3").SelectedIndex=0;Button(view,"closeAppearance").PerformClick();Flush(form);
            form.ClientSize=new Size(500,700);Flush(form);
            Check("500x700 has room for grid and action header",view.Grid.Height>140&&Button(view,"collapseActions").Height>=26);
            view.Filter.Text="";view.Warning.Checked=false;Flush(form);
            Save(view,dest,"compact_500x700");
            for(int i=1;i<=10;i++){var railButton=Button(view,"rail"+i);((ScrollableControl)railButton.Parent.Parent).ScrollControlIntoView(railButton);railButton.PerformClick();Flush(form);Save(view,dest,"module_"+i);}
            Check("UI preferences did not mutate fixture data/actions",view.Grid.Rows.Count==8&&clicks==63);
            // Buttons are fully visible at standard 620x760 when space permits.
            form.ClientSize=new Size(620,760);((ScrollableControl)Button(view,"rail0").Parent.Parent).ScrollControlIntoView(Button(view,"rail0"));Button(view,"rail0").PerformClick();Flush(form);
            var last=Button(view,"action_remove");var host=last.Parent.Parent;
            Check("standard viewport shows final Hồ sơ action",host.ClientRectangle.Contains(host.PointToClient(last.PointToScreen(Point.Empty)))&&host.ClientRectangle.Contains(host.PointToClient(last.PointToScreen(new Point(last.Width-1,last.Height-1)))));
            Save(view,dest,"layout_measured_actions");
            var sheets=new List<Sheet>{new Sheet{Path=@"C:\Fixture\shop.dwg",Name="Mặt bằng trần",Tab=2,Device="DWG To PDF.pc3",Media="ISO_A3_(297.00_x_420.00_MM)",Style="monochrome.ctb",Rotation="Degrees090"},new Sheet{Path=@"C:\Fixture\shop.dwg",Name="Mặt bằng vách",Tab=1,Device="DWG To PDF.pc3",Media="ISO_A4_(210.00_x_297.00_MM)",Style="monochrome.ctb",Rotation="Degrees000"}};
            using(var pdf=new PdfExportOptionsDialog(sheets,false,new[]{"DWG To PDF.pc3","AutoCAD PDF (High Quality Print).pc3"},new[]{"monochrome.ctb","acad.ctb"},d=>new[]{"ISO_A3_(297.00_x_420.00_MM)","ISO_A4_(210.00_x_297.00_MM)"},new UiAppearance(UiTheme.Resolve("Cổ điển"),view.Font,true))){
                pdf.Show(form);Flush(pdf);
                var pv=(TextBox)pdf.Controls.Find("pdfPreview",true).Single();var confirm=Button(pdf,"pdfConfirm");
                Check("PDF default preview lists both sheets and requires folder",pv.Text.Contains("Giữ nguyên Page Setup")&&pv.Text.Contains("Mặt bằng vách")&&!confirm.Enabled);
                Combo(pdf,"pdfDevice").SelectedIndex=2;Combo(pdf,"pdfMedia").SelectedIndex=1;Combo(pdf,"pdfStyle").SelectedIndex=2;Combo(pdf,"pdfMode").SelectedIndex=1;Combo(pdf,"pdfOrder").SelectedIndex=2;Flush(pdf);
                Check("PDF option preview reflects selected PC3/media and reverse order",pv.Text.Contains("High Quality Print")&&pv.Text.Contains("2 PDF")&&pv.Text.IndexOf("1. Mặt bằng vách",StringComparison.Ordinal)>=0);
                Save(pdf,dest,"pdf_options_fixture");pdf.Close();
            }
            // Actual PDF modal: known invalid settings must never enable the commit button.
            var mixed=new List<Sheet>{new Sheet{Path=@"C:\Fixture\a.dwg",Name="A",Device="DWG To PDF.pc3",Media="A3",Style="monochrome.ctb"},new Sheet{Path=@"C:\Fixture\b.dwg",Name="B",Device="Other PDF.pc3",Media="A4",Style="monochrome.ctb"}};
            using(var pdf=new PdfExportOptionsDialog(mixed,false,new[]{"DWG To PDF.pc3","Other PDF.pc3"},new[]{"monochrome.ctb","named.stb"},d=>new[]{"A3","A4"},new UiAppearance(UiTheme.Resolve("Cổ điển"),view.Font,true))){
                pdf.Show(form);Flush(pdf);
                var pv=(TextBox)pdf.Controls.Find("pdfPreview",true).Single();var confirm=Button(pdf,"pdfConfirm");
                ((TextBox)pdf.Controls.Find("pdfFolder",true).Single()).Text=dest;Flush(pdf);
                Check("PDF mixed PC3 blocks export with valid folder",!confirm.Enabled&&pv.Text.Contains("Chọn cùng máy in PDF"));
                Combo(pdf,"pdfDevice").SelectedIndex=1;Flush(pdf);
                Check("PDF explicit installed PC3 resolves mixed PC3",confirm.Enabled);
                Combo(pdf,"pdfStyle").SelectedIndex=3;Flush(pdf);
                Check("PDF opposite CTB/STB blocks export",!confirm.Enabled&&pv.Text.Contains("khác loại"));
                Combo(pdf,"pdfStyle").SelectedIndex=0;Flush(pdf);
                Check("PDF keep original CTB resolves mismatch",confirm.Enabled);pdf.Close();
            }
            mixed[1].Device="Printer.pc3";mixed[1].Media="MissingMedia";mixed[1].Style="missing.ctb";
            using(var pdf=new PdfExportOptionsDialog(mixed,false,new[]{"DWG To PDF.pc3"},new[]{"monochrome.ctb"},d=>new[]{"A3","A4"},new UiAppearance(UiTheme.Resolve("Cổ điển"),view.Font,true))){
                pdf.Show(form);Flush(pdf);var pv=(TextBox)pdf.Controls.Find("pdfPreview",true).Single();var confirm=Button(pdf,"pdfConfirm");
                ((TextBox)pdf.Controls.Find("pdfFolder",true).Single()).Text=dest;Combo(pdf,"pdfDevice").SelectedIndex=1;Flush(pdf);
                Check("PDF missing original paper and table blocked",!confirm.Enabled&&pv.Text.Contains("Chọn khổ giấy")&&pv.Text.Contains("Không tìm thấy CTB/STB"));
                Combo(pdf,"pdfMedia").SelectedIndex=1;Combo(pdf,"pdfStyle").SelectedIndex=2;Flush(pdf);
                Check("PDF valid paper/table overrides resolve preflight",confirm.Enabled);pdf.Close();
            }
            // Use the exact same dialog constructors and shared style helpers as production.
            string[] skins={"Cổ điển","Liquid Glass","Liquid Glass Premium","Titanium Graphite","Frosted Light"};
            var classic=UiTheme.Resolve("Cổ điển");var liquid=UiTheme.Resolve("Liquid Glass");var frost=UiTheme.Resolve("Frosted Light");
            Check("exact HCF classic colors and radius",classic.Surface==ColorTranslator.FromHtml("#1B1F23")&&classic.Card==ColorTranslator.FromHtml("#252A30")&&classic.InputBorder==ColorTranslator.FromHtml("#4A535D")&&classic.ControlRadius==4);
            Check("exact HCF gradient stops and radius",liquid.SurfaceTop==ColorTranslator.FromHtml("#193044")&&liquid.CardBottom==ColorTranslator.FromHtml("#21313F")&&liquid.InputTop==ColorTranslator.FromHtml("#293F50")&&liquid.CardRadius==8&&frost.Light);

            foreach(int pct in new[]{100,120})for(int si=0;si<skins.Length;si++)using(var fnt=new Font("Segoe UI",9F*pct/100F)){
                var look=new UiAppearance(UiTheme.Resolve(skins[si]),fnt,true);
                using(var pdf=new PdfExportOptionsDialog(sheets,false,new[]{"DWG To PDF.pc3","AutoCAD PDF (High Quality Print).pc3"},new[]{"monochrome.ctb"},d=>new[]{"ISO_A3_(297.00_x_420.00_MM)"},look)){
                    pdf.Show(form);Flush(pdf);
                    var cb=Combo(pdf,"pdfDevice") as UiOption;var tb=(TextBox)pdf.Controls.Find("pdfName",true).Single();var pv=(TextBox)pdf.Controls.Find("pdfPreview",true).Single();
                    Check("shared PDF appearance "+skins[si]+" "+pct,cb!=null&&cb.Theme==look.Theme&&tb.BorderStyle==BorderStyle.FixedSingle&&Math.Abs(cb.Font.SizeInPoints-fnt.SizeInPoints)<.01&&pv.Height>36&&Button(pdf,"pdfConfirm").Height>=look.ButtonHeight);
                    Check("PDF HCF field metrics "+si+" "+pct,Math.Abs(cb.Height-(int)Math.Round(27*pct/100F))<=2&&Math.Abs(cb.ItemHeight-(int)Math.Round(26*pct/100F))<=1);
                    Save(pdf,dest,"pdf_skin_"+si+"_"+pct);pdf.Close();
                }
                using(var split=UiKit.LegacyForm("Chọn Layout tách sang DWG",490,440)){
                    var list=UiKit.LayoutChecklist(split,new[]{"Mặt bằng trần tầng 1","Mặt bằng vách tầng 2","Chi tiết cửa"},"Mặt bằng trần tầng 1",look);
                    UiKit.LegacyFooter(split,false,look);split.Show(form);Flush(split);
                    ((CheckBox)split.Controls.Find("layoutChecklistAll",true).Single()).Checked=true;
                    Check("shared split checklist "+skins[si]+" "+pct,list.CheckedItems.Count==3&&list.BackColor==look.Theme.Input&&list.Height>80&&Math.Abs(list.Font.SizeInPoints-fnt.SizeInPoints)<.01);
                    Save(split,dest,"split_skin_"+si+"_"+pct);split.Close();
                }
            }
            // Same actual hidden/restore factory used in Panel. Legacy components cover generic Pick/scale/checklist and nested CLM review tabs.
            foreach(int pct in new[]{100,120})for(int si=0;si<skins.Length;si++)using(var fnt=new Font("Segoe UI",9F*pct/100F)){
                var look=new UiAppearance(UiTheme.Resolve(skins[si]),fnt,true);
                using(var h=UiKit.HiddenLayoutForm(true,new[]{"Layout A","Layout B"},new[]{true,false},look)){
                    h.Show(form);Flush(h);var list=(CheckedListBox)h.Controls.Find("hiddenLayoutChecklist",true).Single();
                    Check("shared hidden and restore form "+si+" "+pct,h is UiDialogBase&&list.CheckedItems.Count==1&&list.BackColor==look.Theme.Input);
                    ((CheckBox)h.Controls.Find("hiddenLayoutAll",true).Single()).Checked=true;
                    Check("hidden checklist selection "+si+" "+pct,list.CheckedItems.Count==2);
                    Save(h,dest,"hidden_skin_"+si+"_"+pct);h.Close();
                }
                using(var legacy=UiKit.LegacyForm("Tạo Layout từ khung Model (fixture)",480,360)){
                    var combo=new UiOption{Dock=DockStyle.Top,Name="legacyChoice",AccessibleName="Mẫu Layout"};combo.Items.AddRange(new[]{"Layout A","Layout B","Layout C"});combo.SelectedIndex=0;
                    var tabs=new UiReviewTabs{Dock=DockStyle.Fill,Name="legacyReviewTabs"};
                    tabs.TabPages.Add(new TabPage("Layout") {BackColor=look.Theme.Surface});tabs.TabPages.Add(new TabPage("Tên trùng") {BackColor=look.Theme.Surface});
                    legacy.Controls.Add(tabs);legacy.Controls.Add(combo);UiKit.LegacyFooter(legacy,false,look);
                    legacy.Show(form);Flush(legacy);
                    Check("legacy themed nested tab and Combo "+si+" "+pct,combo.Theme==look.Theme&&tabs.Theme==look.Theme&&Math.Abs(combo.Font.SizeInPoints-fnt.SizeInPoints)<.01&&Math.Abs(combo.Height-(int)Math.Round(27*pct/100F))<=2);
                    tabs.SelectedIndex=1;Check("native nested tab changes "+si+" "+pct,tabs.SelectedIndex==1);
                    if(si==1&&pct==100){legacy.TopMost=true;legacy.Activate();combo.Focus();Flush(legacy);
                        if(GetForegroundWindow()==legacy.Handle){SendKeys.SendWait("{F4}");Application.DoEvents();Check("native F4 opens dropdown",combo.DroppedDown);SendKeys.SendWait("{END}");Application.DoEvents();SendKeys.SendWait("{ENTER}");Application.DoEvents();Check("native keyboard selects last item",!combo.DroppedDown&&combo.SelectedIndex==2);SendKeys.SendWait("{F4}");Application.DoEvents();SendKeys.SendWait("{ESC}");Application.DoEvents();Check("native Escape closes dropdown",!combo.DroppedDown);}
                        legacy.TopMost=false;
                    }
                    Save(legacy,dest,"legacy_skin_"+si+"_"+pct);CheckActualTabChrome(legacy,tabs,look,si,pct);legacy.Close();
                }
            }
            foreach(int pct in new[]{100,120})for(int si=0;si<skins.Length;si++)using(var fnt=new Font("Segoe UI",9F*pct/100F)){
                var look=new UiAppearance(UiTheme.Resolve(skins[si]),fnt,true);
                DataGridView grid;using(var lfb=UiKit.ResourceGrid("Field · kiểm tra liên kết","Xem trước, không sửa Field",new[]{"Handle","Loại","Liên kết"},new[]{new[]{"1F","ATT","Source A"},new[]{"24","TABLE R2 C3","Source B"}},look,true,"Chọn nguồn",out grid)){
                    lfb.Show(form);Flush(lfb);Check("LFB shared report "+si+" "+pct,grid.BackgroundColor==look.Theme.Surface&&grid.Rows.Count==2&&grid.ReadOnly&&grid.Height>100);Save(lfb,dest,"lfb_report_"+si+"_"+pct);lfb.Close();
                }
                TextBox[] input;using(var lfb=UiKit.ResourceInput("Tạo Layer từ Excel","Dán cột tên và màu ACI",new[]{"Tên / ACI / kiểu nét"},new[]{"HNL_TC_XC\t1\tContinuous"},true,look,out input)){
                    lfb.Show(form);Flush(lfb);Check("LFB shared paste "+si+" "+pct,input[0].BackColor==look.Theme.Input&&input[0].Height>75&&input[0].Multiline);Save(lfb,dest,"lfb_paste_"+si+"_"+pct);lfb.Close();
                }
            }
            // Preview-only Sheet Set fixture: no DST parsing/COM activation.
            string planFolder=Path.Combine(Path.GetTempPath(),"HNL-plan-ui-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(planFolder);
            try{
                string dst=Path.Combine(planFolder,"fixture.dst"),csv=Path.Combine(planFolder,"fixture.csv");File.WriteAllText(dst,"Opaque test data, not native DST");
                File.WriteAllText(Path.Combine(planFolder,"model.dwg"),"Opaque test data");
                File.WriteAllText(csv,"Id,Subset,Number,Title,DWG,Layout,Custom:Revision\r\n1,Trần,A01,Mặt bằng trần,model.dwg,L1,R0\r\n2,Trần / Tầng 1,A02,Chi tiết,model.dwg,L2,R0\r\n3,Vách,B01,Mặt bằng vách,model.dwg,L3,R0");
                var plan=SheetSetPlan.Read(dst,csv);using(var dialog=new SheetSetPlanDialog(plan,new UiAppearance(UiTheme.Resolve("Cổ điển"),view.Font,true))){
                    dialog.Show(form);Flush(dialog);var g=(DataGridView)dialog.Controls.Find("sheetSetGrid",true).Single();
                    var subset=Combo(dialog,"sheetSetSubset");subset.SelectedItem="Trần";
                    var buttons=AllControls(dialog).OfType<Button>().ToList();buttons.Single(x=>x.Text=="Chọn theo subset").PerformClick();
                    Check("Sheet Set nested subset selection real UI",g.Rows.Count==3&&(bool)g.Rows[0].Cells[0].Value&&(bool)g.Rows[1].Cells[0].Value&&!(bool)g.Rows[2].Cells[0].Value);
                    ((CheckBox)dialog.Controls.Find("sheetSetNumber",true).Single()).Checked=true;
                    buttons.Single(x=>x.Text=="Áp phương án vào các dòng chọn").PerformClick();Flush(dialog);
                    Check("Sheet Set batch preview preserves original DST and old values",plan.After[0].Number=="01"&&plan.Before[0].Number=="A01"&&File.ReadAllText(dst)=="Opaque test data, not native DST");
                    Save(dialog,dest,"sheetset_plan_fixture");dialog.Close();
                }
                foreach(int pct in new[]{100,120})for(int si=0;si<skins.Length;si++)using(var fnt=new Font("Segoe UI",9F*pct/100F)){
                    var look=new UiAppearance(UiTheme.Resolve(skins[si]),fnt,true);
                    using(var dialog=new SheetSetPlanDialog(SheetSetPlan.Read(dst,csv),look)){
                        dialog.Show(form);Flush(dialog);
                        var g=(DataGridView)dialog.Controls.Find("sheetSetGrid",true).Single();var cb=Combo(dialog,"sheetSetSubset") as UiOption;
                        Check("shared Sheet Set appearance "+skins[si]+" "+pct,g.BackgroundColor==look.Theme.Surface&&cb!=null&&cb.Theme==look.Theme&&Math.Abs(g.Font.SizeInPoints-fnt.SizeInPoints)<.01&&g.Height>100);
                        Save(dialog,dest,"sheetset_skin_"+si+"_"+pct);dialog.Close();
                    }
                }
            }finally{Directory.Delete(planFolder,true);}
            form.ClientSize=new Size(390,480);Button(view,"rail6").PerformClick();Flush(form);
            var sheetRail=Button(view,"rail6");var scroll=sheetRail.Parent.Parent as ScrollableControl;if(scroll!=null)scroll.ScrollControlIntoView(sheetRail);Flush(form);
            Check("narrow Sheet Set rail keeps gear and actions reachable",Button(view,"appearance").Visible&&Button(view,"action_sheetSetPlan").Visible&&view.Grid.Height>30);
            Save(view,dest,"sheetset_narrow_fixture");
            form.Close();
        }
        File.WriteAllText(Path.Combine(dest,"SMOKE.txt"),"PASS: "+checks+" real WinForms checks; five skins, settings, 63 action dispatches, narrow layout, collapse; fixture host only, not AutoCAD runtime.");
        Console.WriteLine("PASS "+checks+"/"+checks+" native WinForms shell checks. AutoCAD runtime NOT tested.");
    }
    private static IEnumerable<Control> AllControls(Control root){foreach(Control c in root.Controls){yield return c;foreach(var item in AllControls(c))yield return item;}}
    private static void Flush(Form f){f.PerformLayout();Application.DoEvents();f.Refresh();Application.DoEvents();}
    private static Button Button(Control root,string name){return (Button)root.Controls.Find(name,true).Single();}
    private static ComboBox Combo(Control root,string name){return (ComboBox)root.Controls.Find(name,true).Single();}
    private static void Check(string name,bool pass){if(!pass)throw new InvalidOperationException("FAIL: "+name);checks++;Console.WriteLine("PASS: "+name);}
    private static void Save(Control host,string dir,string name){using(var bitmap=new Bitmap(host.Width,host.Height,PixelFormat.Format32bppArgb)){host.DrawToBitmap(bitmap,new Rectangle(Point.Empty,host.Size));bitmap.Save(Path.Combine(dir,name+".png"),ImageFormat.Png);}
        if(name.StartsWith("appearance_")||name.StartsWith("pdf_skin_")||name.StartsWith("sheetset_skin_")||name.StartsWith("legacy_skin_")||name.StartsWith("hidden_skin_")||name.StartsWith("split_skin_")) CaptureDesktop(host,dir,name);
    }
    private static void CheckActualTabChrome(Form f,TabControl tabs,UiAppearance look,int skin,int pct){
        bool old=f.TopMost;try{
            f.TopMost=true;f.Activate();Flush(f);Thread.Sleep(100);Application.DoEvents();
            if(GetForegroundWindow()!=f.Handle)return;
            var tab=tabs.GetTabRect(0);var p=tabs.PointToScreen(new Point(tabs.Width-10,tab.Top+tab.Height/2));
            if(GetAncestor(WindowFromPoint(p),2)!=f.Handle)return;
            using(var pixel=new Bitmap(1,1)){using(var g=Graphics.FromImage(pixel))g.CopyFromScreen(p,Point.Empty,new Size(1,1),CopyPixelOperation.SourceCopy);
                var c=pixel.GetPixel(0,0);var want=look.Theme.Surface;
                Check("actual nested tab background "+skin+" "+pct,Math.Abs(c.R-want.R)<=4&&Math.Abs(c.G-want.G)<=4&&Math.Abs(c.B-want.B)<=4);
            }
        }finally{f.TopMost=old;}
    }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hWnd,uint gaFlags);
    private static void CaptureDesktop(Control host,string dir,string name){
        var form=host as Form??host.FindForm();
        try {
            if(form==null)throw new InvalidOperationException("No form");
            bool old=form.TopMost;try{
                form.TopMost=true;form.BringToFront();form.Activate();Flush(form);Thread.Sleep(100);Application.DoEvents();
                if(GetForegroundWindow()!=form.Handle)throw new InvalidOperationException("Desktop foreground unavailable");
                var visible=AllControls(host).OfType<ComboBox>().Where(c=>c.Visible&&c.Width>30&&c.Height>12).ToList();
                foreach(var combo in visible){
                    var r=combo.RectangleToScreen(combo.ClientRectangle);
                    var sample=new Point(r.Right-8,r.Top+Math.Min(6,r.Height-3));
                    if(!Screen.FromControl(combo).Bounds.Contains(r))continue;
                    if(GetAncestor(WindowFromPoint(sample),2)!=form.Handle)continue;
                    using(var shot=new Bitmap(r.Width,r.Height,PixelFormat.Format32bppArgb)){
                        using(var g=Graphics.FromImage(shot))g.CopyFromScreen(r.Location,Point.Empty,r.Size,CopyPixelOperation.SourceCopy);
                        int total=0,white=0;
                        for(int y=3;y<r.Height-3;y++)for(int x=r.Width-18;x<r.Width-3;x++){var c=shot.GetPixel(x,y);total++;if(c.R>230&&c.G>230&&c.B>230)white++;}
                        var id=String.IsNullOrEmpty(combo.Name)?"unnamed":combo.Name;
                        shot.Save(Path.Combine(dir,"actual_"+name+"_"+id+".png"),ImageFormat.Png);
                        File.AppendAllText(Path.Combine(dir,"DESKTOP_CAPTURE.txt"),name+" "+id+" "+r.Size+" white_arrow="+white+"/"+total+" pixel="+shot.GetPixel(r.Width-7,5)+Environment.NewLine);
                    }
                }
                var full=Rectangle.Intersect(host.RectangleToScreen(host.ClientRectangle),Screen.FromControl(host).Bounds);
                if(full.Width>0&&full.Height>0)using(var shot=new Bitmap(full.Width,full.Height,PixelFormat.Format32bppArgb)){
                    using(var g=Graphics.FromImage(shot))g.CopyFromScreen(full.Location,Point.Empty,full.Size,CopyPixelOperation.SourceCopy);
                    shot.Save(Path.Combine(dir,"actual_"+name+".png"),ImageFormat.Png);
                }
            }finally{form.TopMost=old;}
        }catch(Exception e){File.AppendAllText(Path.Combine(dir,"DESKTOP_CAPTURE.txt"),name+" unavailable: "+e.GetType().Name+" "+e.Message+Environment.NewLine);}
    }

}

