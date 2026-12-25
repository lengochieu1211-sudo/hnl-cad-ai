using System;
using System.Collections.Generic;
using System.Drawing;
using Font = System.Drawing.Font;
using Image = System.Drawing.Image;
using Rectangle = System.Drawing.Rectangle;
using Graphics = System.Drawing.Graphics;
using PointF = System.Drawing.PointF;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Windows;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using WinApp = System.Windows.Forms.Application;
using WinException = System.Exception;
[assembly: CommandClass(typeof(Hnl.CadMcp.Commands))]
namespace Hnl.CadMcp {
 // BEGIN HNL_DRAWING_REVISION_GATE
 public sealed class DrawingRevisionGate {
  readonly object sync=new object();
  long generation;
  string reason="Chưa theo dõi";
  public long Begin(){lock(sync){reason="";return ++generation;}}
  public void Invalidate(){Invalidate("Theo dõi đã kết thúc");}
  public void Invalidate(string code){lock(sync){if(reason.Length==0)reason=code;++generation;}}
  public bool Matches(long token){lock(sync){return token>0&&generation==token;}}
  public string Reason(long token){lock(sync){return token>0&&generation==token?"":reason;}}
 }
 // END HNL_DRAWING_REVISION_GATE
 // BEGIN HNL_VOICE_INTERACTION_GATE
 internal static class VoiceInteractionGate {
  internal static bool CanEdit(bool busy,bool recording){return !busy&&!recording;}
  internal static bool CanStop(bool recording,bool ready,bool finishing){return recording&&ready&&!finishing;}
  internal static bool CanToggle(bool busy,bool reading,bool eligible,bool cancelling){return !busy&&!reading&&eligible&&!cancelling;}
  internal static string ButtonText(bool recording,bool ready,bool finishing,bool cancelling,bool draft){
   if(recording)return cancelling?"Đang hủy…":CanStop(recording,ready,finishing)?"Dừng":"Hủy";
   return draft?"Gõ":"Nói";
  }
  internal static bool CanConfirm(bool sameContext,bool sameText,bool sameProvider,bool sameModel,bool sameKey,bool approved){
   return sameContext&&sameText&&sameProvider&&sameModel&&sameKey&&approved;
  }
 }
 // END HNL_VOICE_INTERACTION_GATE
 public class Commands {
  static PaletteSet palette;
  static PanelAI panel;
  [CommandMethod("HNLCADAI", CommandFlags.Session)] public void Open() {
   if(palette==null) {
    palette=new PaletteSet("HNL Tool – CAD MCP Pro | 0.4.6 TEST R58",new Guid("72abf614-7fc3-4294-a4f8-2d752560690f"));
    palette.MinimumSize=new Size(350,420); palette.Size=new Size(420,740);
    palette.DockEnabled=DockSides.Left|DockSides.Right;
    palette.Style=PaletteSetStyles.ShowAutoHideButton|PaletteSetStyles.ShowCloseButton|PaletteSetStyles.ShowPropertiesMenu;
    panel=new PanelAI(value=>palette.KeepFocus=value);palette.Add("Vẽ CAD",panel);
   }
   palette.Visible=true;
  }
  [CommandMethod("HNLAI",CommandFlags.Session)] public void Alias(){Open();}
  // A fixed native command, never a command supplied by an AI response.
  [CommandMethod("HNLCADAPPLY",CommandFlags.Modal)] public void ApplyConfirmed(){
   if(panel!=null&&!panel.IsDisposed)panel.ApplyQueued();
  }
  [CommandMethod("HNLCADAUDIT",CommandFlags.Modal)] public void Audit(){
   var doc=AcApp.DocumentManager.MdiActiveDocument;if(doc==null)return;
   try{DrawingAudit.Show(doc);}catch(WinException e){doc.Editor.WriteMessage("\nHNL Audit: "+e.Message);}
  }
  [CommandMethod("HNLCADTEST",CommandFlags.Modal)] public void Test(){
   PanelAI.TestNativeDrawing();
  }
 }
 class PanelAI:UserControl {
  // Graphite glass-inspired Palette; opaque local rendering, no desktop blur.
  static readonly Color background=Color.FromArgb(22,27,34), card=Color.FromArgb(34,41,51),
   border=Color.FromArgb(64,77,92), ink=Color.FromArgb(241,245,249),
   muted=Color.FromArgb(178,191,205), input=Color.FromArgb(23,30,40),
   inputBorder=Color.FromArgb(74,89,107), hover=Color.FromArgb(49,62,77),
   accent=Color.FromArgb(125,211,252), accentSoft=Color.FromArgb(18,48,66),
   accentBorder=Color.FromArgb(45,91,114), headerColor=Color.FromArgb(15,22,31);
  ComboBox provider,model; TextBox key,prompt,preview,modelFilter; SessionFeed status; string lastStatus="Sẵn sàng"; Button fetch,probe,plan,draw,settings,closeSettings,clearFeed,openPreview; CheckBox zoomAfter,autoLayers,autoDims,autoFrame,scaleText,makeLayout; ComboBox sheetScale,sheetSize; NumericUpDown paperTextHeight; Label docLabel,modelSourceLabel,modeLabel,connectionLabel,attachmentLabel; readonly ToolTip modeTip=new ToolTip(); Button attachButton,removeAttachment,voiceButton,readButton,testReadVoice; readonly Action<bool> retainPaletteFocus; bool voiceDraft,voiceNoticeAccepted; Document voiceDraftDoc,voiceContextDoc; CheckBox autoReadVoice,useWindowsVoice; System.Threading.CancellationTokenSource localVoiceCancel; System.Threading.ManualResetEventSlim localVoiceFinish; bool localVoiceDraft,localVoiceReady; readonly VoiceTurnGate voiceTurns=new VoiceTurnGate(); string readableAnswer=""; Document readableDoc; System.Threading.CancellationTokenSource readCancellation; string connectionState="Chưa thử",attachmentMime,attachmentData,attachmentName; TableLayoutPanel cloud,settingsRoot,previewRoot; readonly List<string> allModels=new List<string>(); string catalogSource="Chưa tải"; bool bindingModels,auditRequested; Form settingsDialog; TextBox settingsStatus; LinkLabel keyHelp; PlanPreviewCanvas picture; Timer debounce,queueTimer,planTimer; bool busy; System.Threading.CancellationTokenSource planCancellation; readonly Stopwatch planWatch=new Stopwatch(); readonly ChatMemory conversation=new ChatMemory(); Document conversationDoc; int conversationUnits; ObjectId conversationLayer; string conversationModel;
  Dictionary<string,object> pending,queued; Document target; int targetUnits; ObjectId targetLayer;
  readonly DrawingRevisionGate revisionGate=new DrawingRevisionGate();
  Database watchedDatabase; Document watchedDocument; string watchedName; long planRevision;
  DateTime queuedUntil; bool queuedZoom,queuedLayers,queuedDims,queuedFrame,queuedNormalize,queuedLayout; int queuedScale; string queuedPaper; double queuedPaperText;
  readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=2097152};
  const string DefaultDemoPrompt="Vẽ hình chữ nhật 6000 × 8000 từ (0,0), đường tròn tâm (3000,4000), bán kính 500 theo đơn vị bản vẽ.";
  const string OfflineExample="Vẽ hình chữ nhật 6000 × 8000 từ (0,0); Vẽ đường tròn tâm (3000,4000) bán kính 500";
  bool BuiltInMode(){return provider.Text=="Demo"||provider.Text=="HNL Offline";}
  static bool IsOfflineProceed(string text){string s=System.Text.RegularExpressions.Regex.Replace((text??"").Trim().ToLowerInvariant(),@"\s+"," ").Trim(' ','.','!');return s=="cứ vẽ đi"||s=="cứ vẽ"||s=="vẽ đi"||s=="tự bố trí giúp"||s=="tự đề xuất"||s=="thiết kế sơ bộ";}
  public PanelAI(Action<bool> retainFocus){
   retainPaletteFocus=retainFocus??(_=>{});
   AutoScaleMode=AutoScaleMode.Dpi; Font=new Font("Segoe UI",9); BackColor=background; ForeColor=ink; Dock=DockStyle.Fill;
   var root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(8),BackColor=background,ForeColor=ink};root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));GlassPaletteLayout.Configure(root);Controls.Add(root);
   var top=new GlassCard{Height=46,Dock=DockStyle.Fill,BackColor=card,ForeColor=ink,Padding=new Padding(6),Margin=new Padding(0,0,0,6)};
   modeLabel=new GlassStatus{Text="Offline",AutoEllipsis=true,AutoSize=false,Dock=DockStyle.Fill,Font=new Font("Segoe UI",9,FontStyle.Bold),TextAlign=ContentAlignment.MiddleLeft,ForeColor=muted,BackColor=card,Margin=new Padding(0,2,4,2)};
   settings=Button("Cài đặt",false);settings.Click+=(x,e)=>OpenSettings();modeLabel.Cursor=Cursors.Hand;modeLabel.Click+=(x,e)=>OpenSettings();clearFeed=Button("Chat mới",false);clearFeed.Click+=(x,e)=>{if(VoiceInteractionGate.CanEdit(busy,localVoiceCancel!=null)){StopReadAloud(true);ClearAttachment();conversation.Clear();InvalidatePlan();status.Clear();lastStatus="Sẵn sàng";}};GlassHeader.Arrange(top,modeLabel,clearFeed,settings);root.Controls.Add(top,0,0);
   docLabel=Label("Bản vẽ");docLabel.ForeColor=muted;docLabel.AutoEllipsis=true;docLabel.AutoSize=false;docLabel.Height=18;
   settingsRoot=new TableLayoutPanel{ColumnCount=1,Dock=DockStyle.Fill,AutoScroll=true,BackColor=background,ForeColor=ink,Padding=new Padding(8)};
   settingsRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   var connection=Section(settingsRoot,"KẾT NỐI AI");
   Add(connection,Label("Nhà cung cấp"));provider=DarkCombo(ComboBoxStyle.DropDownList);provider.Items.AddRange(new object[]{"Demo","HNL Offline","Gemini","OpenAI","Claude","Grok","DeepSeek","Ollama"});Add(connection,provider);
   cloud=new TableLayoutPanel{ColumnCount=1,Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Margin=new Padding(0),BackColor=card,ForeColor=ink};
   cloud.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Add(connection,cloud);
   Add(cloud,Label("API Key"));key=new TextBox{UseSystemPasswordChar=true,Dock=DockStyle.Top};StyleText(key);Add(cloud,key);
   keyHelp=new LinkLabel{Text="Lấy API Key Gemini",AutoSize=true,Dock=DockStyle.Top,LinkColor=accent,ActiveLinkColor=ink,VisitedLinkColor=accent,ForeColor=ink,BackColor=card,Margin=new Padding(0,1,0,2)};
   keyHelp.LinkClicked+=(s,e)=>{try{Process.Start(new ProcessStartInfo("https://aistudio.google.com/app/apikey"){UseShellExecute=true});}catch(WinException){Say("Mở aistudio.google.com/app/apikey trong trình duyệt.");}};Add(cloud,keyHelp);
   Add(cloud,Label("Lọc model"));modelFilter=new TextBox{Dock=DockStyle.Top};StyleText(modelFilter);Add(cloud,modelFilter);Add(cloud,Label("Model (có thể nhập tay)"));model=DarkCombo(ComboBoxStyle.DropDown);Add(cloud,model);modelFilter.TextChanged+=(x,e)=>{if(!bindingModels)BindModels(model.Text.Trim(),false);};
   modelSourceLabel=Label("Chưa tải model");modelSourceLabel.ForeColor=muted;Add(cloud,modelSourceLabel);
   connectionLabel=Label("● Chưa thử");connectionLabel.ForeColor=muted;Add(cloud,connectionLabel);
   fetch=Button("Tải model",false);probe=Button("Thử AI",false);Add(cloud,Pair(fetch,probe));
   var choiceNote=Label("Chỉ lưu nhà cung cấp và model đã chọn từ danh sách; không lưu API Key. Khôi phục không tự gọi API.");choiceNote.ForeColor=muted;Add(connection,choiceNote);
   var saveChoice=Button("Lưu lựa chọn AI",false);var forgetChoice=Button("Xóa lựa chọn đã lưu",false);Add(connection,Pair(saveChoice,forgetChoice));
   saveChoice.Click+=(x,e)=>SaveAiChoice();forgetChoice.Click+=(x,e)=>ForgetAiChoice();
   var memoryNote=Label("Giữ tối đa 5 lượt chat cho AI; Chat mới để xóa. Không lưu lịch sử xuống đĩa.");memoryNote.ForeColor=muted;Add(cloud,memoryNote);
   var desktopSection=Section(settingsRoot,"KẾT NỐI AI DESKTOP (MCP)");
   var desktopStatus=new TextBox{ReadOnly=true,Multiline=true,Height=100,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Top,Text="ChatGPT / Claude Desktop: nhấn Kiểm tra.\r\nKhông đồng nghĩa với nhà cung cấp API ở trên."};StyleText(desktopStatus);Add(desktopSection,desktopStatus);
   var desktopCheck=Button("Kiểm tra",false);var desktopOpen=Button("Mở kết nối",false);Add(desktopSection,Pair(desktopCheck,desktopOpen));
   desktopCheck.Click+=async (s,e)=>{if(busy||!desktopCheck.Enabled)return;desktopCheck.Enabled=false;desktopStatus.Text="Đang kiểm tra cục bộ…";
    try{var reply=await Task.Run(()=>Call(new Dictionary<string,object>{{"Action","desktop_status"}}));if(!desktopStatus.IsDisposed)desktopStatus.Text=Convert.ToString(reply["result"]).Replace("\r\n","\n").Replace("\n",Environment.NewLine);}
    catch(WinException){if(!desktopStatus.IsDisposed)desktopStatus.Text="Không kiểm tra được Engine. Kiểm tra nhật ký phần mềm bảo mật trước khi cài lại.";}
    finally{if(!desktopCheck.IsDisposed)desktopCheck.Enabled=true;}
   };
   desktopOpen.Click+=(s,e)=>{try{string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HNL","CAD MCP Pro","Desktop","START_HERE.html");if(!File.Exists(path))throw new WinException("Thiếu gói Desktop. Kiểm tra nhật ký bảo mật.");Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}catch(WinException){Say("Không mở được hướng dẫn Desktop. Kiểm tra nhật ký bảo mật; không cài lại gói bị chặn khi chưa xác minh.");}};
   var voiceSettings=Section(settingsRoot,"GIỌNG NÓI");
   useWindowsVoice=DraftCheck("Dùng giọng nói Windows (tùy chọn cũ)",false);Add(voiceSettings,useWindowsVoice);
   useWindowsVoice.CheckedChanged+=(s,e)=>{StopReadAloud(true);voiceDraft=false;localVoiceDraft=false;UpdateVoiceUi();};
   var installVoice=Button("Cài HNL Voice tiếng Việt",true);Add(voiceSettings,installVoice);
   installVoice.Click+=async (s,e)=>{if(busy||localVoiceCancel!=null||readCancellation!=null||!installVoice.Enabled)return;
    if(MessageBox.Show("Tải hoặc kiểm tra HNL Voice tiếng Việt (khoảng 240 MB nếu chưa cài). Không gửi âm thanh lên cloud. Tiếp tục?","HNL Voice",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
    installVoice.Enabled=false;installVoice.Text="Đang cài / kiểm tra...";
    try{string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HNL","CAD MCP Pro","HNL-CAD-MCP.exe");
     if(!File.Exists(exe))throw new WinException("Không tìm thấy HNL Engine. Kiểm tra nhật ký bảo mật trước khi cài lại.");
     int code=await Task.Run(()=>{using(var proc=Process.Start(new ProcessStartInfo(exe,"--setup-voice"){UseShellExecute=false,CreateNoWindow=true})){if(proc==null)return 1;proc.WaitForExit();return proc.ExitCode;}});
     if(!IsDisposed)Say(code==0?"HNL Voice đã kiểm tra xong. Thử Nói và Đọc.":"HNL Voice chưa sẵn sàng. Xem voice-setup.log trong thư mục cài HNL.");
    }catch(System.Exception){if(!IsDisposed)Say("Không cài được HNL Voice. Kiểm tra kết nối, nhật ký cài đặt và nhật ký bảo mật; không khôi phục file bị chặn.");}
    finally{if(!installVoice.IsDisposed){installVoice.Enabled=true;installVoice.Text="Cài / kiểm tra HNL Voice tiếng Việt";}}};
   autoReadVoice=DraftCheck("Tự đọc phản hồi sau lượt nói đã xác nhận",false);Add(voiceSettings,autoReadVoice);
   modeTip.SetToolTip(autoReadVoice,"Chỉ sau khi xác nhận đã dừng micro và gửi văn bản. Giọng HNL Voice cục bộ; không tự bật micro. Tùy chọn chỉ giữ trong phiên.");
   autoReadVoice.CheckedChanged+=(s,e)=>{if(!autoReadVoice.Checked){voiceTurns.Invalidate();StopReadAloud(false);}};
   var voiceNote=Label("HNL Voice: Nói → chữ tạm cập nhật theo từng đoạn khi CPU xử lý kịp → Dừng → nhận dạng lại toàn câu → kiểm tra → Gửi. Không tự gửi hoặc vẽ.");voiceNote.ForeColor=muted;Add(voiceSettings,voiceNote);
   testReadVoice=Button("Thử giọng đọc",false);testReadVoice.Click+=(x,e)=>{if(readCancellation!=null)StopReadAloud(false);else if(!busy&&!voiceDraft)PlayReadAloud("Xin chào. Đây là giọng đọc tiếng Việt của HNL CAD.",true);};
   var micSettings=Button("Micro Windows",false);micSettings.Click+=(x,e)=>{try{Process.Start(new ProcessStartInfo("ms-settings:privacy-microphone"){UseShellExecute=true});}catch(WinException){Say("Mở Cài đặt Windows > Quyền riêng tư và bảo mật > Micrô.");}};Add(voiceSettings,Pair(testReadVoice,micSettings));
   var ttsSettings=Button("Cài giọng tiếng Việt",false);ttsSettings.Click+=(x,e)=>{try{Process.Start(new ProcessStartInfo("ms-settings:speech"){UseShellExecute=true});}catch(WinException){Say("Mở Cài đặt Windows > Thời gian và ngôn ngữ > Giọng nói.");}};Add(voiceSettings,ttsSettings);
   var selectionHelp=Section(settingsRoot,"NGỮ CẢNH BẢN VẼ");
   var selectionNote=Label("Tự nhận yêu cầu cần vùng chọn. Ví dụ: Phân tích vùng chọn; Bố trí trần trong vùng này. Lệnh thống kê chạy cục bộ; gửi hình học tới AI phải xác nhận từng lần. Chọn đối tượng trước khi gửi.");selectionNote.ForeColor=muted;Add(selectionHelp,selectionNote);
   var drafting=Section(settingsRoot,"TRÌNH BÀY BẢN VẼ");
   autoLayers=DraftCheck("Layer, màu và nét ByLayer",true);Add(drafting,autoLayers);
   autoDims=DraftCheck("Tự DIM hình chữ nhật khi chưa có DIM riêng",true);Add(drafting,autoDims);
   autoFrame=DraftCheck("Khung bao Model (không phải khổ giấy)",false);Add(drafting,autoFrame);
   scaleText=DraftCheck("Chuẩn chiều cao chữ và DIM theo tỷ lệ in (mm/m)",true);Add(drafting,scaleText);
   Add(drafting,Label("Tỷ lệ in"));sheetScale=DarkCombo(ComboBoxStyle.DropDownList);sheetScale.Items.AddRange(new object[]{"25","50","75","100","150","200","250","500"});sheetScale.SelectedItem="100";Add(drafting,sheetScale);
   Add(drafting,Label("Chiều cao chữ in (mm)"));paperTextHeight=new NumericUpDown{Minimum=2,Maximum=5,DecimalPlaces=1,Increment=0.5M,Value=2.5M,Dock=DockStyle.Top,BackColor=input,ForeColor=ink};Add(drafting,paperTextHeight);
   makeLayout=DraftCheck("Tạo Layout mới + viewport khóa tỷ lệ",false);Add(drafting,makeLayout);
   Add(drafting,Label("Khổ giấy ngang"));sheetSize=DarkCombo(ComboBoxStyle.DropDownList);sheetSize.Items.AddRange(new object[]{"A3","A2","A1"});sheetSize.SelectedItem="A3";Add(drafting,sheetSize);
   sheetScale.SelectedIndexChanged+=(x,e)=>InvalidatePlan();sheetSize.SelectedIndexChanged+=(x,e)=>InvalidatePlan();paperTextHeight.ValueChanged+=(x,e)=>InvalidatePlan();
   foreach(var check in new[]{autoLayers,autoDims,autoFrame,scaleText,makeLayout})check.CheckedChanged+=(x,e)=>InvalidatePlan();
   Add(settingsRoot,docLabel);
   var auditButton=Button("Audit DWG (chỉ đọc)",false);auditButton.Click+=(x,e)=>{if(!busy&&settingsDialog!=null){auditRequested=true;settingsDialog.Close();}};Add(settingsRoot,auditButton);
   settingsStatus=new TextBox{ReadOnly=true,Multiline=true,Height=70,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Top};StyleText(settingsStatus);Add(settingsRoot,settingsStatus);
   closeSettings=Button("Xong",true);closeSettings.Click+=(x,e)=>{if(settingsDialog!=null&&!busy)settingsDialog.Close();};closeSettings.Dock=DockStyle.Fill;
   var work=new TableLayoutPanel{ColumnCount=1,RowCount=2,Dock=DockStyle.Fill,BackColor=background,ForeColor=ink,Margin=new Padding(0)};
   work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));work.RowStyles.Add(new RowStyle(SizeType.Percent,100));work.RowStyles.Add(new RowStyle(SizeType.AutoSize));root.Controls.Add(work,0,1);
   var feedCard=new GlassCard{ColumnCount=1,RowCount=1,Dock=DockStyle.Fill,Padding=new Padding(8),BackColor=card,Margin=new Padding(0,0,0,3)};feedCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));feedCard.RowStyles.Add(new RowStyle(SizeType.Percent,100));status=new SessionFeed{Dock=DockStyle.Fill,Font=Font,Margin=new Padding(0),BorderStyle=BorderStyle.None};feedCard.Controls.Add(status,0,0);work.Controls.Add(feedCard,0,0);
   // Keep only one compact action row in the docked Palette; full graphics are on demand.
   previewRoot=new TableLayoutPanel{ColumnCount=1,RowCount=1,Dock=DockStyle.Top,AutoSize=false,Height=35,BackColor=background,ForeColor=ink,Margin=new Padding(0)};
   previewRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));work.Controls.Add(previewRoot,0,1);
   picture=new PlanPreviewCanvas{Dock=DockStyle.Fill,Margin=new Padding(0,2,0,3)};
   preview=new TextBox{ReadOnly=true,Multiline=true,Height=100,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill};StyleText(preview);
   zoomAfter=DraftCheck("Zoom sau vẽ",true);Add(drafting,zoomAfter);
   openPreview=Button("Xem trước",false);openPreview.Click+=(x,e)=>OpenPreview();
   draw=Button("Xác nhận vẽ",true);draw.Enabled=false;previewRoot.Controls.Add(Pair(openPreview,draw),0,0);previewRoot.Visible=false;
   var composer=new GlassCard{ColumnCount=1,RowCount=2,Dock=DockStyle.Fill,AutoSize=false,BackColor=card,ForeColor=ink,Padding=new Padding(8),Margin=new Padding(0,5,0,0)};GlassPaletteLayout.ConfigureComposer(composer);root.Controls.Add(composer,0,3);var requestScroll=new TableLayoutPanel{ColumnCount=1,Dock=DockStyle.Fill,AutoScroll=true,BackColor=card,Margin=new Padding(0)};requestScroll.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));composer.Controls.Add(requestScroll,0,0);
   var composerHeading=Label("YÊU CẦU  ·  HNL AI");composerHeading.ForeColor=accent;Add(requestScroll,composerHeading);
   prompt=new TextBox{Multiline=true,Height=74,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Top,Text=OfflineExample};StyleText(prompt);Add(requestScroll,prompt);
   attachButton=Button("+",false);removeAttachment=Button("×",false);voiceButton=Button("Nói",false);voiceButton.AccessibleName="Nhập yêu cầu bằng giọng nói tiếng Việt";voiceButton.Click+=(x,e)=>ToggleVoiceDraft();readButton=Button("Đọc",false);readButton.Click+=(x,e)=>ReadLatestAnswer();
   attachButton.AccessibleName="Đính kèm tệp hoặc ảnh";removeAttachment.AccessibleName="Bỏ tệp đính kèm";
   attachButton.Click+=(x,e)=>ChooseAttachment();removeAttachment.Click+=(x,e)=>{if(VoiceInteractionGate.CanEdit(busy,localVoiceCancel!=null))ClearAttachment();};
   attachmentLabel=Label("");attachmentLabel.AutoEllipsis=true;attachmentLabel.AutoSize=false;attachmentLabel.ForeColor=muted;
   var attachmentRow=new TableLayoutPanel{Height=30,Dock=DockStyle.Top,BackColor=card,Margin=new Padding(0)};
   AttachmentInput.Arrange(attachmentRow,attachButton,attachmentLabel,removeAttachment,voiceButton,readButton);Add(requestScroll,attachmentRow);
   modeTip.SetToolTip(attachButton,"Chọn một tệp hoặc ảnh");modeTip.SetToolTip(removeAttachment,"Bỏ tệp đính kèm");
   WireAttachmentInput(prompt);WireAttachmentInput(status);WireAttachmentInput(feedCard);WireAttachmentInput(requestScroll);
   // The editable text grows with the request area, rather than leaving unused space.
   GlassPaletteLayout.ConfigureRequest(requestScroll,prompt);
   var grip=new GlassResizeGrip{Dock=DockStyle.Fill,Margin=new Padding(0),BackColor=background,AccessibleName="Kéo để thay đổi chiều cao vùng chat và yêu cầu"};
   root.Controls.Add(grip,0,2);GlassPaletteLayout.BindResize(root,grip);
   modeTip.SetToolTip(grip,"Kéo lên/xuống để đổi chiều cao vùng chat và yêu cầu. Nhấp đúp: mặc định. Có thể dùng phím mũi tên.");
   plan=Button("Lập kế hoạch",true);plan.Dock=DockStyle.Fill;composer.Controls.Add(plan,0,1);
   planTimer=new Timer{Interval=250};planTimer.Tick+=(x,e)=>UpdatePlanButton();
   prompt.KeyDown+=(x,e)=>{if(VoiceTyping.EnterSends(voiceDraft,e.KeyCode==Keys.Enter,e.Shift,e.Control,e.Alt)){e.SuppressKeyPress=true;if(!busy){debounce.Stop();Plan();}}};
   var shortcuts=new ToolTip();shortcuts.SetToolTip(prompt,"Enter: gửi · Shift+Enter: xuống dòng · Ctrl+V: dán chữ hoặc ảnh · Kéo thả một tệp");

   debounce=new Timer{Interval=1600};debounce.Tick+=(s,e)=>{debounce.Stop();if(settingsDialog!=null&&settingsDialog.Visible&&!busy && !BuiltInMode() && !key.Focused&&(provider.Text=="Ollama"||!String.IsNullOrWhiteSpace(key.Text))) LoadModels();};
   queueTimer=new Timer{Interval=250};queueTimer.Tick+=(s,e)=>{if(queued!=null&&(DateTime.UtcNow>queuedUntil||!System.Object.ReferenceEquals(AcApp.DocumentManager.MdiActiveDocument,target)))CancelQueued("Đã hủy lệnh vẽ chờ do hết thời gian hoặc chuyển DWG. Tạo lại kế hoạch.");};
   provider.SelectedIndexChanged+=(s,e)=>{StopReadAloud(true);SetConnection("Chưa thử");ClearAttachment();conversation.Clear();InvalidatePlan();UpdateMode();prompt.ReadOnly=provider.Text=="Demo";cloud.Visible=!BuiltInMode();keyHelp.Visible=provider.Text=="Gemini";UpdatePlanButton();key.Clear();allModels.Clear();catalogSource="Chưa tải";bindingModels=true;try{modelFilter.Clear();model.Items.Clear();model.Text="";}finally{bindingModels=false;}key.ReadOnly=BuiltInMode()||provider.Text=="Ollama";model.Enabled=!BuiltInMode();fetch.Enabled=!BuiltInMode();probe.Enabled=!BuiltInMode();if(provider.Text=="HNL Offline"){model.Text="hnl-rules";modelSourceLabel.Text="Nguồn: bộ phân tích lệnh cục bộ, không phải AI cloud";Say("Offline • Lệnh độc lập, không gọi AI. Thử: Phân tích bản vẽ này; Thống kê block; Thống kê theo layer. Lệnh vẽ có mẫu nhà cấp 4.");if(prompt.Text==DefaultDemoPrompt)prompt.Text=OfflineExample;}else if(provider.Text=="Demo"){model.Text="offline-test";modelSourceLabel.Text="Nguồn model: Demo offline";Say("Demo: 2 hình mẫu cố định.");}else{modelSourceLabel.Text="Nguồn model: đang chuẩn bị";Say("Chọn model trước, nhập key sau.");Schedule();}};
   key.TextChanged+=(s,e)=>{StopReadAloud(true);SetConnection("Chưa thử");conversation.Clear();InvalidatePlan();debounce.Stop();if(!BuiltInMode())modelSourceLabel.Text="Cần xác thực key";};key.Leave+=(s,e)=>{if(!busy&&!BuiltInMode()&&provider.Text!="Ollama"&&modelSourceLabel.Text.StartsWith("Cần xác thực"))Schedule();};model.TextChanged+=(s,e)=>{StopReadAloud(true);SetConnection("Chưa thử");if(!bindingModels)conversation.Clear();InvalidatePlan();UpdateMode();};prompt.TextChanged+=(s,e)=>InvalidatePlan();fetch.Click+=(s,e)=>{debounce.Stop();LoadModels();};probe.Click+=(s,e)=>{debounce.Stop();Probe();};plan.Click+=(s,e)=>{debounce.Stop();if(planCancellation!=null){planCancellation.Cancel();UpdatePlanButton();}else if(!busy)Plan();};draw.Click+=(s,e)=>QueueApply();provider.SelectedIndex=1;RestoreAiChoice();
   RefreshDocument();voiceContextDoc=AcApp.DocumentManager.MdiActiveDocument;VisibleChanged+=(s,e)=>{if(Visible){RefreshDocument();UpdateVoiceUi();}else{retainPaletteFocus(false);StopReadAloud(true);}};
   AcApp.DocumentManager.DocumentActivated+=ReadDocumentChanged;
   AcApp.DocumentManager.DocumentToBeDestroyed+=RevisionDocumentClosing;
   Disposed+=(s,e)=>{retainPaletteFocus(false);AcApp.DocumentManager.DocumentActivated-=ReadDocumentChanged;AcApp.DocumentManager.DocumentToBeDestroyed-=RevisionDocumentClosing;StopRevisionWatch();StopReadAloud(true);};
   UpdateReadUi();
  }
  void RestoreAiChoice(){
   try{
    string savedProvider,savedModel;
    if(!new AiChoiceStore().TryLoad(out savedProvider,out savedModel))return;
    if(!provider.Items.Contains(savedProvider))return;
    provider.SelectedItem=savedProvider;
    if(!BuiltInMode()&&!String.IsNullOrEmpty(savedModel)){
     model.Text=savedModel;modelSourceLabel.Text="Model đã lưu cục bộ • chưa xác thực";
    }
    debounce.Stop();SetConnection("Chưa thử");
   }catch(WinException){Say("Không đọc được lựa chọn AI đã lưu. Giữ cấu hình hiện tại.");}
  }
  void SaveAiChoice(){
   if(busy||localVoiceCancel!=null)return;
   try{
    string name=provider.Text,chosen=model.Text.Trim();
    if(!BuiltInMode()){
     if(!String.IsNullOrEmpty(chosen)&&!allModels.Contains(chosen)){Say("Hãy chọn model từ danh sách đã tải trước khi lưu. Model nhập tay không lưu.");return;}
     if(!String.IsNullOrEmpty(chosen)&&!String.IsNullOrEmpty(key.Text.Trim())&&chosen.IndexOf(key.Text.Trim(),StringComparison.Ordinal)>=0){Say("Không lưu lựa chọn chứa thông tin xác thực.");return;}
    }
    new AiChoiceStore().Save(name,chosen);Say("Đã lưu lựa chọn AI trên máy. Không lưu API Key.");
   }catch(WinException){Say("Không lưu được lựa chọn AI. Kiểm tra model hoặc quyền lưu cài đặt Windows.");}
  }
  void ForgetAiChoice(){
   if(busy||localVoiceCancel!=null)return;
   try{new AiChoiceStore().Forget();Say("Đã xóa lựa chọn AI đã lưu. Cấu hình phiên hiện tại không đổi.");}
   catch(WinException){Say("Không xóa được lựa chọn AI đã lưu.");}
  }
  void OpenPreview(){
   if(busy||pending==null)return;
   var doc=AcApp.DocumentManager.MdiActiveDocument;
   if(!RevisionMatches(doc)||!System.Object.ReferenceEquals(doc,target)||targetUnits!=(int)doc.Database.Insunits||targetLayer!=doc.Database.Clayer){InvalidatePlan();Say("Ngữ cảnh bản vẽ, đơn vị hoặc layer đã đổi. Lập lại kế hoạch trước khi xem trước.");return;}
   using(var dialog=new Form{Text="Xem trước bản vẽ",Font=Font,BackColor=background,ForeColor=ink,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(650,440),MinimumSize=new Size(350,260),MinimizeBox=false,ShowInTaskbar=false}){
    var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(6),BackColor=background,ForeColor=ink};
    layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,0));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,35));
    dialog.Controls.Add(layout);layout.Controls.Add(picture,0,0);layout.Controls.Add(preview,0,1);preview.Visible=false;
    var details=Button("Chi tiết",false);var close=Button("Đóng",true);
    details.Click+=(x,e)=>{bool show=!preview.Visible;preview.Visible=show;layout.RowStyles[1].Height=show?Math.Min(110,layout.ClientSize.Height/3):0;details.Text=show?"Thu chi tiết":"Chi tiết";};
    close.Click+=(x,e)=>dialog.Close();layout.Controls.Add(Pair(details,close),0,2);
    try{AcApp.ShowModalDialog(dialog);}finally{layout.Controls.Remove(picture);layout.Controls.Remove(preview);}
   }
  }
  CheckBox DraftCheck(string title,bool on){
   return new CheckBox{Text=title,Checked=on,AutoSize=true,Dock=DockStyle.Top,ForeColor=ink,BackColor=card,FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,Margin=new Padding(0,3,0,3)};
  }
  void UpdateMode(){
   if(modeLabel==null||provider==null)return;
   string name=provider.Text;
   bool active=connectionState=="Đã phản hồi";Color state=BuiltInMode()?muted:active?Color.FromArgb(74,222,128):connectionState=="Lỗi yêu cầu"?Color.FromArgb(248,113,113):Color.FromArgb(250,204,21);
   modeLabel.ForeColor=state;modeLabel.BackColor=card;((GlassStatus)modeLabel).Active=active&&!BuiltInMode();
   modeLabel.Text=BuiltInMode()?(name=="Demo"?"Demo":"Offline"):"● "+(active?"AI OK · ":connectionState=="Lỗi yêu cầu"?"Lỗi · ":"Chưa thử · ")+name+(model!=null&&!String.IsNullOrWhiteSpace(model.Text)?" · "+model.Text.Trim():"");
   modeLabel.Invalidate();modeTip.SetToolTip(modeLabel,modeLabel.Text+" | "+connectionState+" | Nhấn để mở cài đặt");
   if(connectionLabel!=null){connectionLabel.Text="● "+connectionState;connectionLabel.ForeColor=state;}
  }
  void SetConnection(string value){connectionState=value;UpdateMode();}
  bool CanAttach(){return provider!=null&&!BuiltInMode();}
  bool ImageProvider(){return provider.Text=="Gemini"||provider.Text=="OpenAI"||provider.Text=="Claude";}
  void UpdateAttachments(){
   if(attachButton==null)return;
   bool has=!String.IsNullOrEmpty(attachmentData);
   bool editable=VoiceInteractionGate.CanEdit(busy,localVoiceCancel!=null);
   attachButton.Enabled=editable&&CanAttach();removeAttachment.Enabled=editable&&has;removeAttachment.Visible=has;
   attachmentLabel.Text=has?attachmentName+" · chờ gửi":"";
   attachmentLabel.Visible=has;
   modeTip.SetToolTip(attachButton,CanAttach()?(ImageProvider()?"Đính kèm ảnh hoặc tệp · Ctrl+V / kéo thả ảnh":"Đính kèm TXT · kéo thả tệp TXT"):"Chọn AI hỗ trợ để đính kèm");
   attachmentLabel.ForeColor=has?accent:muted;
   modeTip.SetToolTip(attachmentLabel,has?attachmentName+" — chỉ gửi khi xác nhận.":"Chọn + hoặc dán/kéo thả một ảnh/tệp hỗ trợ. Không tự gửi.");
   UpdateVoiceUi();
  }
  void ReadDocumentChanged(object sender,DocumentCollectionEventArgs e){
   if(IsDisposed)return;
   if(conversationDoc!=null&&!System.Object.ReferenceEquals(conversationDoc,e.Document)){conversation.Clear();conversationDoc=null;}
   if(!System.Object.ReferenceEquals(voiceContextDoc,e.Document)){voiceContextDoc=e.Document;StopReadAloud(true);}
   if(watchedDocument!=null&&!System.Object.ReferenceEquals(watchedDocument,e.Document))revisionGate.Invalidate("Chuyển bản vẽ");
  }
  // Database callbacks only invalidate a token; no DB reads/writes or UI here.
  void RevisionObjectChanged(object sender,ObjectEventArgs e){revisionGate.Invalidate("Sự kiện thêm/sửa/Undo/Redo đối tượng");}
  void RevisionObjectErased(object sender,ObjectErasedEventArgs e){revisionGate.Invalidate("Sự kiện xóa/khôi phục đối tượng");}
  void RevisionDocumentClosing(object sender,DocumentCollectionEventArgs e){
   if(e.Document!=null&&System.Object.ReferenceEquals(conversationDoc,e.Document)){conversation.Clear();conversationDoc=null;}
   if(!IsDisposed&&e.Document!=null&&(System.Object.ReferenceEquals(voiceDraftDoc,e.Document)||System.Object.ReferenceEquals(readableDoc,e.Document)))StopReadAloud(true);
   if(System.Object.ReferenceEquals(watchedDocument,e.Document)){revisionGate.Invalidate("Đóng bản vẽ");StopRevisionWatch();}
  }
  void StartRevisionWatch(Document doc){
   StopRevisionWatch();watchedDocument=doc;watchedName=doc.Name;watchedDatabase=doc.Database;
   try{
    watchedDatabase.ObjectModified+=RevisionObjectChanged;
    watchedDatabase.ObjectAppended+=RevisionObjectChanged;
    watchedDatabase.ObjectErased+=RevisionObjectErased;
    watchedDatabase.ObjectUnappended+=RevisionObjectChanged;
    watchedDatabase.ObjectReappended+=RevisionObjectChanged;
    planRevision=revisionGate.Begin();
   }catch{StopRevisionWatch();throw;}
  }
  void StopRevisionWatch(){
   revisionGate.Invalidate();var db=watchedDatabase;watchedDatabase=null;watchedDocument=null;watchedName=null;
   if(db==null)return;
   db.ObjectModified-=RevisionObjectChanged;
   db.ObjectAppended-=RevisionObjectChanged;
   db.ObjectErased-=RevisionObjectErased;
   db.ObjectUnappended-=RevisionObjectChanged;
   db.ObjectReappended-=RevisionObjectChanged;
  }
  bool RevisionMatches(Document doc){
   return doc!=null&&System.Object.ReferenceEquals(doc,watchedDocument)&&System.Object.ReferenceEquals(doc.Database,watchedDatabase)&&String.Equals(doc.Name,watchedName,StringComparison.Ordinal)&&revisionGate.Matches(planRevision);
  }
  string RevisionReason(Document doc){
   if(!revisionGate.Matches(planRevision))return revisionGate.Reason(planRevision);
   if(doc==null||!System.Object.ReferenceEquals(doc,watchedDocument))return "Bản vẽ không còn hiện hành";
   if(!System.Object.ReferenceEquals(doc.Database,watchedDatabase))return "Database đã đổi";
   if(!String.Equals(doc.Name,watchedName,StringComparison.Ordinal))return "Tên hoặc vị trí DWG đã đổi";
   return "Ngữ cảnh không hợp lệ";
  }
  void UpdateReadUi(){
   if(readButton==null||IsDisposed||readButton.IsDisposed)return;
   bool running=readCancellation!=null;
   if(testReadVoice!=null&&!testReadVoice.IsDisposed){testReadVoice.Text=running?"Dừng đọc":"Thử giọng đọc";testReadVoice.Enabled=running?!readCancellation.IsCancellationRequested:!busy&&!voiceDraft;}
   readButton.Text=running?(readCancellation.IsCancellationRequested?"Chờ":"Dừng"):"Đọc";
   if(voiceButton!=null&&!voiceButton.IsDisposed){
    bool cancelling=localVoiceCancel!=null&&localVoiceCancel.IsCancellationRequested;
    voiceButton.Enabled=VoiceInteractionGate.CanToggle(busy,running,provider!=null&&(voiceDraft||provider.Text!="Demo"),cancelling);
    voiceButton.Text=VoiceInteractionGate.ButtonText(localVoiceCancel!=null,localVoiceReady,localVoiceFinish==null||localVoiceFinish.IsSet,cancelling,voiceDraft);
   }
   readButton.Enabled=running?!readCancellation.IsCancellationRequested:!busy&&!voiceDraft&&readableAnswer.Length>0&&settingsDialog==null;
   readButton.AccessibleName=running?"Dừng đọc phản hồi":"Đọc phản hồi mới nhất bằng tiếng Việt";
   modeTip.SetToolTip(readButton,running?"Dừng đọc.":"Đọc câu trả lời gần nhất bằng HNL Voice hoặc chế độ Windows tùy chọn. Không tự đọc. Dừng micro trước.");
  }
  void StopReadAloud(bool clear){
   if(clear){if(localVoiceCancel!=null)localVoiceCancel.Cancel();readableAnswer="";readableDoc=null;voiceTurns.Invalidate();if(voiceDraft){voiceDraftDoc=null;retainPaletteFocus(false);}}
   if(readCancellation!=null)readCancellation.Cancel();
   UpdateReadUi();
  }
  void RememberReadableAnswer(string answer){
   // Only validated planner output, never generic status, settings, key or raw local inventory.
   if(IsDisposed||!Visible||!System.Object.ReferenceEquals(target,AcApp.DocumentManager.MdiActiveDocument))return;
   readableAnswer=ReadAloudText.Prepare(Redact(answer??""));readableDoc=target;UpdateReadUi();
  }
  void ReadLatestAnswer(){
   if(readCancellation!=null){StopReadAloud(false);return;}
   if(busy||voiceDraft||settingsDialog!=null||!Visible||readableAnswer.Length==0)return;
   if(!System.Object.ReferenceEquals(readableDoc,AcApp.DocumentManager.MdiActiveDocument)){StopReadAloud(true);return;}
   PlayReadAloud(readableAnswer,false);
  }
  async void PlayReadAloud(string text,bool diagnostic){
   if(readCancellation!=null||busy||voiceDraft||IsDisposed||String.IsNullOrWhiteSpace(text))return;
   if(!useWindowsVoice.Checked&&!LocalVoice.HasPack()){Say("Chưa cài HNL Voice. Mở Cài đặt > Giọng nói > Cài HNL Voice tiếng Việt.");return;}
   var cancel=new System.Threading.CancellationTokenSource();readCancellation=cancel;UpdateReadUi();
   try{
    bool legacy=useWindowsVoice.Checked;
    string result=await Task.Run(()=>legacy?ReadAloudText.Speak(text,cancel.Token):LocalVoice.Speak(text,cancel.Token));
    if(!cancel.IsCancellationRequested&&!IsDisposed){if(!String.IsNullOrEmpty(result))Say(result);else if(diagnostic)Say("Engine báo đã phát mẫu tiếng Việt. Kiểm tra anh có nghe được âm thanh không.");}
   }catch(OperationCanceledException){}catch(WinException){if(!cancel.IsCancellationRequested&&!IsDisposed)Say("Không đọc được. Kiểm tra Cài HNL Voice và thiết bị âm thanh; nếu chọn chế độ cũ, kiểm tra Windows Speech.");}
   finally{if(System.Object.ReferenceEquals(readCancellation,cancel))readCancellation=null;cancel.Dispose();if(!IsDisposed)UpdateVoiceUi();}
  }
  void UpdateVoiceUi(){
   if(voiceButton==null||IsDisposed)return;
   bool recording=localVoiceCancel!=null;
   bool editable=VoiceInteractionGate.CanEdit(busy,recording);
   if(clearFeed!=null)clearFeed.Enabled=editable;
   if(settings!=null)settings.Enabled=editable;
   if(attachButton!=null)attachButton.Enabled=editable&&CanAttach();
   if(removeAttachment!=null)removeAttachment.Enabled=editable&&!String.IsNullOrEmpty(attachmentData);
   retainPaletteFocus(voiceDraft&&voiceDraftDoc!=null&&Visible&&settingsDialog==null&&!busy);
   voiceButton.Enabled=VoiceInteractionGate.CanToggle(busy,readCancellation!=null,provider!=null&&(voiceDraft||provider.Text!="Demo"),recording&&localVoiceCancel.IsCancellationRequested);
   if(prompt!=null)prompt.ReadOnly=busy||provider.Text=="Demo"||localVoiceCancel!=null;
   voiceButton.Text=VoiceInteractionGate.ButtonText(recording,localVoiceReady,localVoiceFinish==null||localVoiceFinish.IsSet,recording&&localVoiceCancel.IsCancellationRequested,voiceDraft);
   voiceButton.AccessibleName=voiceDraft?"Dừng hoặc trở về nhập bàn phím":"Nhập yêu cầu bằng giọng nói tiếng Việt";
   modeTip.SetToolTip(voiceButton,"Nói / Dừng / Hủy. Kiểm tra văn bản trước khi gửi; HNL không tự vẽ.");UpdateReadUi();if(plan!=null)UpdatePlanButton();
  }
  async void ToggleVoiceDraft(){
   if(busy||settingsDialog!=null||!Visible||readCancellation!=null)return;
   if(!useWindowsVoice.Checked){await ToggleLocalVoice();return;}
   if(voiceDraft){
    if(MessageBox.Show("Đã dừng micro trên thanh nhập giọng nói Windows? Bấm Có để bật lại phím Enter gửi yêu cầu.","HNL • Trở về bàn phím",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
    voiceDraft=false;voiceDraftDoc=null;voiceTurns.Invalidate();UpdateVoiceUi();prompt.Focus();return;
   }
   if(provider.Text=="Demo"||prompt.ReadOnly)return;
   if(AcApp.DocumentManager.MdiActiveDocument==null){Say("Mở bản vẽ trước khi nhập giọng nói.");return;}
   if(!voiceNoticeAccepted){
    if(MessageBox.Show("HNL mở công cụ nhập bằng giọng nói của Windows (Win+H). Windows có thể sử dụng dịch vụ nhận dạng trực tuyến của Microsoft và gửi âm thanh cho dịch vụ đó. HNL không tự thu/lưu âm thanh. Chọn tiếng Việt trong bàn phím Windows. Dừng micro trên thanh Windows, kiểm tra văn bản rồi bấm Lập kế hoạch; không tự gửi hoặc vẽ. Tiếp tục?","HNL • Nhập bằng giọng nói",MessageBoxButtons.YesNo,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
    voiceNoticeAccepted=true;
   }
   voiceDraftDoc=AcApp.DocumentManager.MdiActiveDocument;voiceDraft=true;UpdateVoiceUi();
   Say("Nhập giọng nói Windows • Enter chỉ xuống dòng. Dừng micro trên Windows, kiểm tra chữ rồi bấm Gửi yêu cầu. Bấm Gõ để hủy chế độ nói.");
   try{
    var requestedDoc=voiceDraftDoc;prompt.Focus();prompt.SelectAll();await Task.Delay(180);
    if(IsDisposed||!Visible||!voiceDraft||busy||settingsDialog!=null||!System.Object.ReferenceEquals(requestedDoc,voiceDraftDoc)||!System.Object.ReferenceEquals(requestedDoc,AcApp.DocumentManager.MdiActiveDocument))return;
    if(!prompt.Focus()||!VoiceTyping.TryOpen(prompt))Say("Chưa mở được thanh giọng nói tự động. Kích ô yêu cầu và nhấn Win+H; chọn bàn phím tiếng Việt bằng Win+Space. HNL vẫn ở chế độ không gửi bằng Enter.");
   }catch(WinException){Say("Windows chưa cho mở thanh giọng nói. Kích ô yêu cầu rồi nhấn Win+H; văn bản vẫn có thể nhập bằng bàn phím.");}
  }
  async Task ToggleLocalVoice(){
   if(localVoiceCancel!=null){
    if(localVoiceCancel.IsCancellationRequested)return;
    if(VoiceInteractionGate.CanStop(true,localVoiceReady,localVoiceFinish==null||localVoiceFinish.IsSet)){localVoiceFinish.Set();Say("Đang kết thúc thu âm…");}
    else{localVoiceCancel.Cancel();Say("Đang hủy lượt nói. Chưa gửi yêu cầu hoặc vẽ.");}
    UpdateVoiceUi();return;
   }
   if(voiceDraft){voiceDraft=false;voiceDraftDoc=null;localVoiceDraft=false;UpdateVoiceUi();prompt.Focus();return;}
   if(provider.Text=="Demo"||prompt.ReadOnly||AcApp.DocumentManager.MdiActiveDocument==null)return;
   if(!LocalVoice.HasPack()){Say("Chưa cài HNL Voice. Mở Cài đặt > Giọng nói > Cài HNL Voice tiếng Việt.");return;}
   if(MessageBox.Show("Thu âm tối đa 30 giây bằng micro mặc định. Whisper xử lý cục bộ; HNL không gửi âm thanh lên AI. Chữ tạm sẽ hiện theo tiến độ nhận dạng, bấm Dừng để xử lý toàn câu hoặc Hủy. Chưa gửi yêu cầu hoặc vẽ. Tiếp tục?","HNL • Nói tiếng Việt",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
   var doc=AcApp.DocumentManager.MdiActiveDocument;var original=prompt.Text;string displayed=original;bool accepted=false;
   if(doc==null)return;
   var cancel=new System.Threading.CancellationTokenSource();var finish=new System.Threading.ManualResetEventSlim(false);localVoiceCancel=cancel;localVoiceFinish=finish;localVoiceReady=false;
   voiceDraftDoc=doc;voiceDraft=true;localVoiceDraft=true;InvalidatePlan();UpdateVoiceUi();Say("HNL Voice: đang xác minh engine/model; sau khi báo nghe, nói tối đa 30 giây.");
   try{
    Func<bool> current=()=>System.Object.ReferenceEquals(localVoiceCancel,cancel)&&!cancel.IsCancellationRequested&&Visible&&!IsDisposed&&settingsDialog==null&&System.Object.ReferenceEquals(doc,voiceDraftDoc)&&System.Object.ReferenceEquals(doc,AcApp.DocumentManager.MdiActiveDocument)&&String.Equals(displayed,prompt.Text,StringComparison.Ordinal);
    Action<Action> post=action=>{if(!IsDisposed&&IsHandleCreated)try{BeginInvoke(action);}catch(InvalidOperationException){}};
    string result=await Task.Run(()=>LocalVoice.Listen(finish,cancel.Token,
     ()=>post(()=>{if(current()&&!finish.IsSet){localVoiceReady=true;UpdateVoiceUi();Say("Đang nghe… Chữ tạm xuất hiện theo tiến độ xử lý. Bấm Dừng khi nói xong.");}}),
     ()=>post(()=>{if(current()){localVoiceReady=false;Say("Đang nhận dạng lại toàn câu…");UpdateVoiceUi();}}),
     text=>post(()=>{if(current()&&!finish.IsSet){displayed=text;prompt.Text=text;prompt.SelectionStart=prompt.TextLength;prompt.ScrollToCaret();}})));
    if(current()){
     displayed=result;prompt.Text=result;accepted=true;Say("Đã nhận dạng cục bộ. Kiểm tra chữ, đặc biệt số liệu và kích thước, rồi Gửi yêu cầu.");prompt.Focus();
    }else{voiceDraft=false;voiceDraftDoc=null;localVoiceDraft=false;}
   }catch(OperationCanceledException){voiceDraft=false;voiceDraftDoc=null;localVoiceDraft=false;}
   catch(WinException ex){voiceDraft=false;voiceDraftDoc=null;localVoiceDraft=false;if(!IsDisposed&&!cancel.IsCancellationRequested)Say("HNL Voice chưa nhận dạng được. "+ex.Message);}
   finally{if(!accepted&&!IsDisposed&&String.Equals(displayed,prompt.Text,StringComparison.Ordinal))prompt.Text=original;localVoiceCancel=null;localVoiceFinish=null;localVoiceReady=false;finish.Dispose();cancel.Dispose();if(!IsDisposed)UpdateVoiceUi();}
  }
  bool ConfirmVoiceTurn(){
   var doc=AcApp.DocumentManager.MdiActiveDocument;string draft=prompt.Text;
   if(localVoiceCancel!=null)return false;
   string confirmedProvider=provider.Text,confirmedModel=model.Text.Trim(),confirmedKey=key.Text.Trim();
   if(!VoiceTurnGate.CanSubmit(doc!=null&&System.Object.ReferenceEquals(voiceDraftDoc,doc),!String.IsNullOrWhiteSpace(draft),true)){
    Say("Lượt nói trống hoặc ngữ cảnh đã thay đổi. Dừng micro; nếu đã đổi bản vẽ/cấu hình, bấm Gõ rồi Nói lại.");return false;
   }
   bool ok=MessageBox.Show((localVoiceDraft?"Anh đã kiểm tra nội dung nhận dạng cục bộ?":"Anh đã dừng micro trên thanh Windows và kiểm tra nội dung trong ô yêu cầu?")+"\nGửi văn bản tới "+provider.Text+" để lập kế hoạch. "+(autoReadVoice.Checked?"Nếu có phản hồi phù hợp, HNL sẽ đọc bằng giọng tiếng Việt. ":"")+"Chưa thực hiện lệnh vẽ.","HNL • Xác nhận lượt nói",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
   if(!VoiceInteractionGate.CanConfirm(System.Object.ReferenceEquals(voiceDraftDoc,doc)&&System.Object.ReferenceEquals(AcApp.DocumentManager.MdiActiveDocument,doc),String.Equals(draft,prompt.Text,StringComparison.Ordinal),String.Equals(confirmedProvider,provider.Text,StringComparison.Ordinal),String.Equals(confirmedModel,model.Text.Trim(),StringComparison.Ordinal),String.Equals(confirmedKey,key.Text.Trim(),StringComparison.Ordinal),ok)){
    if(ok)Say("Nội dung, bản vẽ hoặc cấu hình AI đã đổi trong lúc xác nhận. Kiểm tra và gửi lại.");return false;
   }
   voiceDraft=false;voiceDraftDoc=null;localVoiceDraft=false;UpdateVoiceUi();return true;
  }
  // User removal invalidates a pending plan. Consuming the already-confirmed
  // attachment during Plan must not invalidate the live drawing revision.
  void ClearAttachment(){ConsumeAttachment();if(picture!=null)InvalidatePlan();}
  void ConsumeAttachment(){attachmentMime=null;attachmentData=null;attachmentName=null;UpdateAttachments();}
  void StageAttachment(byte[] bytes,string mime,string name){
   if(!VoiceInteractionGate.CanEdit(busy,localVoiceCancel!=null)||!CanAttach())throw new WinException("Chọn nhà cung cấp AI và chờ yêu cầu hiện tại kết thúc.");
   if(mime!="text/plain"&&(!ImageProvider()||(mime!="image/png"&&mime!="image/jpeg")))throw new WinException("Nhà cung cấp chưa hỗ trợ ảnh.");
   int max=mime=="text/plain"?16384:1048576;
   if(bytes==null||bytes.Length<1||bytes.Length>max)throw new WinException("Ảnh tối đa 1 MB; TXT tối đa 16 KB.");
   string encoded=Convert.ToBase64String(bytes);bool replacing=!String.IsNullOrEmpty(attachmentData);
   attachmentData=encoded;attachmentMime=mime;attachmentName=name;InvalidatePlan();UpdateAttachments();
   if(replacing)Say("Đã thay tệp đính kèm trước. Chưa gửi tới AI.");
  }
  void ReadAttachmentFile(string path){
   if(!VoiceInteractionGate.CanEdit(busy,localVoiceCancel!=null)||!CanAttach())throw new WinException("Chọn nhà cung cấp AI trước khi đính kèm.");
   string ext=Path.GetExtension(path).ToLowerInvariant();string mime=ext==".png"?"image/png":ext==".jpg"||ext==".jpeg"?"image/jpeg":ext==".txt"?"text/plain":null;
   if(mime==null||mime!="text/plain"&&!ImageProvider())throw new WinException("Chỉ hỗ trợ PNG, JPG, JPEG hoặc TXT theo nhà cung cấp. Chưa hỗ trợ PDF.");
   int max=mime=="text/plain"?16384:1048576;byte[] bytes;
   using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
    if(stream.Length<1||stream.Length>max)throw new WinException("Ảnh tối đa 1 MB; TXT tối đa 16 KB. Có thể mở ảnh rồi Ctrl+C / Ctrl+V để giảm kích thước ảnh clipboard.");
    bytes=new byte[(int)stream.Length];int read=0;while(read<bytes.Length){int n=stream.Read(bytes,read,bytes.Length-read);if(n==0)throw new WinException("Không đọc đủ tệp.");read+=n;}if(stream.ReadByte()!=-1)throw new WinException("Tệp đã thay đổi.");
   }
   StageAttachment(bytes,mime,Path.GetFileName(path));
  }
  void ChooseAttachment(){
   if(!VoiceInteractionGate.CanEdit(busy,localVoiceCancel!=null)||!CanAttach())return;
   using(var picker=new System.Windows.Forms.OpenFileDialog{Title="Chọn tệp gửi tới "+provider.Text,Filter=ImageProvider()?"Ảnh / văn bản (*.png;*.jpg;*.jpeg;*.txt)|*.png;*.jpg;*.jpeg;*.txt":"Văn bản UTF-8 (*.txt)|*.txt",Multiselect=false,CheckFileExists=true}){
    if(picker.ShowDialog()!=DialogResult.OK)return;
    try{ReadAttachmentFile(picker.FileName);}catch(WinException e){Say("Không đính kèm: "+e.Message);}
   }
  }
  bool AcceptAttachmentData(System.Windows.Forms.IDataObject data){
   if(!AttachmentInput.HasPayload(data))return false;
   if(!VoiceInteractionGate.CanEdit(busy,localVoiceCancel!=null)||!CanAttach())throw new WinException("Chọn AI và chờ yêu cầu hiện tại kết thúc trước khi đính kèm.");
   if(data.GetDataPresent(DataFormats.FileDrop,false)){
    var paths=data.GetData(DataFormats.FileDrop,false) as string[];
    if(paths==null||paths.Length!=1)throw new WinException("Mỗi yêu cầu chỉ đính kèm một tệp.");
    ReadAttachmentFile(paths[0]);return true;
   }
   if(!ImageProvider())throw new WinException("Nhà cung cấp hiện tại chưa hỗ trợ ảnh.");
   var image=data.GetData(DataFormats.Bitmap,true) as Image;
   if(image==null)throw new WinException("Clipboard không chứa bitmap đọc được.");
   int w,h;byte[] bytes=AttachmentInput.EncodePng(image,out w,out h);
   StageAttachment(bytes,"image/png","Ảnh "+w+"×"+h+" PNG");
   if(w!=image.Width||h!=image.Height)Say("Đã thu ảnh clipboard/kéo thả từ "+image.Width+"×"+image.Height+" xuống "+w+"×"+h+" để vừa giới hạn 1 MB. Kiểm tra độ rõ trước khi gửi.");
   return true;
  }
  bool TryPasteAttachment(){
   if(!VoiceInteractionGate.CanEdit(busy,localVoiceCancel!=null))return false;
   try{return AcceptAttachmentData(System.Windows.Forms.Clipboard.GetDataObject());}
   catch(WinException e){Say("Không dán ảnh/tệp: "+e.Message);return true;}
  }
  void WireAttachmentInput(Control control){
   control.KeyDown+=(s,e)=>{if(e.Control&&!e.Alt&&!e.Shift&&e.KeyCode==Keys.V&&TryPasteAttachment()){e.Handled=true;e.SuppressKeyPress=true;}};
   // Normal text Ctrl+V/Ctrl+C are not intercepted. File/bitmap only.
   try{
    control.AllowDrop=true;
    DragEventHandler hint=(s,e)=>{
     e.Effect=DragDropEffects.None;
     try{if(VoiceInteractionGate.CanEdit(busy,localVoiceCancel!=null)&&CanAttach()&&(e.AllowedEffect&DragDropEffects.Copy)!=0&&AttachmentInput.HasPayload(e.Data))e.Effect=DragDropEffects.Copy;}catch(WinException){}
    };
    control.DragEnter+=hint;control.DragOver+=hint;
    control.DragDrop+=(s,e)=>{try{if(AcceptAttachmentData(e.Data))prompt.Focus();}catch(WinException ex){Say("Không nhận tệp kéo thả: "+ex.Message);}};
   }catch(WinException){/* Host may disallow OLE drop; Ctrl+V and + remain available. */}
  }
  void OpenSettings(){
   if(busy||settingsDialog!=null||localVoiceCancel!=null)return;
   voiceTurns.Invalidate();if(voiceDraft)voiceDraftDoc=null;retainPaletteFocus(false);StopReadAloud(false);auditRequested=false;
   using(var dialog=new Form{Text="Cài đặt AI",Font=new Font("Segoe UI",9),BackColor=background,ForeColor=ink,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.Sizable,MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,ClientSize=new Size(450,600),MinimumSize=new Size(380,300)}){
    RefreshDocument();settingsDialog=dialog;settingsStatus.Text=lastStatus;var shell=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Padding=new Padding(8),BackColor=background};GlassPaletteLayout.ConfigureSettings(shell);shell.Controls.Add(settingsRoot,0,0);shell.Controls.Add(closeSettings,0,1);dialog.Controls.Add(shell);
    dialog.FormClosing+=(x,e)=>{if(busy){e.Cancel=true;return;}debounce.Stop();};
    dialog.Shown+=(x,e)=>{cloud.Visible=!BuiltInMode();keyHelp.Visible=provider.Text=="Gemini";if(!BuiltInMode()&&model.Items.Count==0)Schedule();};
    try{AcApp.ShowModalDialog(dialog);}finally{StopReadAloud(false);debounce.Stop();shell.Controls.Remove(settingsRoot);shell.Controls.Remove(closeSettings);settingsDialog=null;UpdateMode();UpdateVoiceUi();}
   }
   if(auditRequested){auditRequested=false;try{var doc=AcApp.DocumentManager.MdiActiveDocument;if(doc!=null)doc.SendStringToExecute("HNLCADAUDIT ",false,false,false);}catch(WinException e){Say("Audit DWG: "+e.Message);}}
  }
  TableLayoutPanel Section(TableLayoutPanel root,string title){
   var frame=new GlassCard{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=1,BackColor=card,ForeColor=ink,Padding=new Padding(6),Margin=new Padding(0,0,0,8)};
   frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   var body=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=1,BackColor=card,ForeColor=ink,Padding=new Padding(5),Margin=new Padding(0)};
   body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   Add(frame,body);Add(root,frame);
   var heading=Label(title);heading.ForeColor=accent;heading.Margin=new Padding(0,0,0,3);Add(body,heading);
   return body;
  }
  Label Label(string text){return new Label{Text=text,AutoSize=true,Dock=DockStyle.Top,ForeColor=ink,Font=new Font("Segoe UI",9,FontStyle.Bold),Margin=new Padding(0,3,0,1)};}
  void StyleText(TextBox t){t.BackColor=input;t.ForeColor=ink;t.BorderStyle=BorderStyle.FixedSingle;t.Margin=new Padding(0,4,0,5);}
  ComboBox DarkCombo(ComboBoxStyle style){
   var c=new ComboBox{DropDownStyle=style,Dock=DockStyle.Top,BackColor=input,ForeColor=ink,FlatStyle=FlatStyle.Flat,DrawMode=DrawMode.OwnerDrawFixed,IntegralHeight=false,MaxDropDownItems=12,Margin=new Padding(0,1,0,2)};
   c.ItemHeight=Math.Max(c.Font.Height+4,20);c.DropDownHeight=240;
   c.DrawItem+=(sender,e)=>{
    bool selected=(e.State&DrawItemState.Selected)!=0;
    bool disabled=(e.State&DrawItemState.Disabled)!=0||!c.Enabled;
    string value=e.Index>=0&&e.Index<c.Items.Count?c.GetItemText(c.Items[e.Index]):c.Text;
    using(var brush=new SolidBrush(selected?accentSoft:input))e.Graphics.FillRectangle(brush,e.Bounds);
    TextRenderer.DrawText(e.Graphics,value,c.Font,e.Bounds,disabled?muted:ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
    if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
   };
   return c;
  }
  Button Button(string text,bool primary){
   return new ContrastButton(primary){Text=text,Height=32,Dock=DockStyle.Top,Font=new Font("Segoe UI",9,FontStyle.Bold),Margin=new Padding(0,2,0,2)};
  }
  TableLayoutPanel Pair(Control left,Control right){
   var row=new TableLayoutPanel{ColumnCount=2,RowCount=1,Height=35,Dock=DockStyle.Top,BackColor=card,ForeColor=ink,Margin=new Padding(0)};
   row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));left.Margin=new Padding(0,2,2,2);right.Margin=new Padding(2,2,0,2);row.Controls.Add(left,0,0);row.Controls.Add(right,1,0);return row;
  }
  void Add(TableLayoutPanel p,Control c){int n=p.RowCount;p.RowCount=n+1;p.RowStyles.Add(new RowStyle(SizeType.AutoSize));p.Controls.Add(c,0,n);}
  void RefreshDocument(){var d=AcApp.DocumentManager.MdiActiveDocument;docLabel.Text=d==null?"Chưa có bản vẽ":"DWG: "+Path.GetFileName(d.Name)+" · Đơn vị: "+d.Database.Insunits.ToString();}
  string Redact(string text){string secret=key==null?"":key.Text.Trim();return secret.Length>=4?text.Replace(secret,"[ẩn key]"):text;}
  void Say(string s){lastStatus=Redact(s??"");if(settingsDialog!=null)settingsStatus.Text=lastStatus;else status.AppendEntry("HNL",lastStatus,false);}
  void BindModels(string selected,bool chooseDefault){
   if(bindingModels)return;bindingModels=true;model.BeginUpdate();try{
    string term=modelFilter.Text.Trim();var visible=ModelFilter.Match(allModels,term);model.Items.Clear();model.Items.AddRange(visible.ToArray());
    int match=model.Items.IndexOf(selected);if(match>=0)model.SelectedIndex=match;
    else if(!String.IsNullOrWhiteSpace(selected)){model.SelectedIndex=-1;model.Text=selected;}
    else if(chooseDefault&&model.Items.Count>0){int first=0;if(provider.Text=="Gemini"){for(int j=0;j<model.Items.Count;j++){string name=model.Items[j].ToString();if(name.Contains("flash")&&!name.Contains("preview")){first=j;break;}}}model.SelectedIndex=first;}
    else{model.SelectedIndex=-1;model.Text="";}
    modelSourceLabel.Text=model.Items.Count+"/"+allModels.Count+" • "+catalogSource;
   }finally{model.EndUpdate();bindingModels=false;}UpdateMode();
  }
  void Schedule(){debounce.Stop();if(settingsDialog!=null&&!busy&&!BuiltInMode()&&(provider.Text=="Ollama"||!String.IsNullOrWhiteSpace(key.Text)))debounce.Start();}
  void InvalidatePlan(){StopRevisionWatch();pending=null;draw.Enabled=false;openPreview.Enabled=false;preview.Clear();picture.ClearPlan();previewRoot.Visible=false;}
  void UpdatePlanButton(){if(planCancellation!=null){plan.Text=planCancellation.IsCancellationRequested?"Đang dừng…":"Dừng • "+(int)planWatch.Elapsed.TotalSeconds+" giây";plan.Enabled=!planCancellation.IsCancellationRequested;}else{plan.Text=voiceDraft?"Gửi yêu cầu":provider.Text=="Demo"?"Hình mẫu Demo":"Lập kế hoạch";plan.Enabled=!busy&&localVoiceCancel==null;}}
  void Busy(bool b){if(b)StopReadAloud(false);busy=b;scaleText.Enabled=!b;makeLayout.Enabled=!b;sheetScale.Enabled=!b;sheetSize.Enabled=!b;paperTextHeight.Enabled=!b;UpdateAttachments();clearFeed.Enabled=!b;modelFilter.ReadOnly=b;autoLayers.Enabled=!b;autoDims.Enabled=!b;autoFrame.Enabled=!b;settings.Enabled=!b;closeSettings.Enabled=!b;provider.Enabled=!b;key.ReadOnly=b||BuiltInMode()||provider.Text=="Ollama";model.Enabled=!b&&!BuiltInMode();prompt.ReadOnly=b||provider.Text=="Demo";fetch.Enabled=!b&&!BuiltInMode();probe.Enabled=!b&&!BuiltInMode();UpdatePlanButton();draw.Enabled=!b&&pending!=null;openPreview.Enabled=!b&&pending!=null;}
  Dictionary<string,object> Input(string action,int units){return new Dictionary<string,object>{{"Action",action},{"Provider",provider.Text},{"Model",model.Text.Trim()},{"Key",key.Text.Trim()},{"Prompt",action=="plan"?prompt.Text:""},{"Units",units}};}
  static Dictionary<string,object> Call(Dictionary<string,object> input,System.Threading.CancellationToken token=default(System.Threading.CancellationToken)){
   string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HNL","CAD MCP Pro","HNL-CAD-MCP.exe");if(!File.Exists(exe))throw new WinException("Không tìm thấy AI Engine. Kiểm tra nhật ký phần mềm bảo mật; không khôi phục hoặc cài lại file bị chặn khi chưa xác minh.");
   var serializer=new JavaScriptSerializer{MaxJsonLength=2097152};var psi=new ProcessStartInfo(exe,"--palette"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
   byte[] data=Encoding.UTF8.GetBytes(serializer.Serialize(input));
   string action=Convert.ToString(input["Action"]);int limit=action=="models"?80000:action=="plan"||action=="probe"?70000:120000;
   string raw=WorkerPipe.Run(psi,data,limit,token);
   return WorkerReplyGuard.Parse(raw,action);
  }
  async void LoadModels(){
   if(!VoiceInteractionGate.CanEdit(busy,localVoiceCancel!=null)||BuiltInMode())return;
   var request=Input("models",0);string old=model.Text.Trim();InvalidatePlan();Busy(true);Say("Đang tải danh sách model…");
   try{
    var reply=await Task.Run(()=>Call(request));
    var ids=(System.Collections.IEnumerable)reply["result"];
    var values=new List<string>();var seenModels=new HashSet<string>(StringComparer.Ordinal);foreach(object id in ids){string name=Convert.ToString(id);if(!String.IsNullOrWhiteSpace(name)&&seenModels.Add(name))values.Add(name);}
    string source=reply.ContainsKey("model_source")?Convert.ToString(reply["model_source"]):"unknown";
    string notice=reply.ContainsKey("model_notice")?Convert.ToString(reply["model_notice"]):"Chưa xác định nguồn model. Cài lại R51 để đồng bộ Engine.";
    allModels.Clear();allModels.AddRange(values);catalogSource=source=="api"?"API":source=="local"?"Đã cài":source=="reference"?"Tham khảo":"Chưa xác thực";
    BindModels(old,true);
    SetConnection(source=="api"||source=="local"?"Đã tải model · cần thử":"Chưa thử");
    if(!String.IsNullOrWhiteSpace(old)&&!allModels.Contains(old))notice+=" | Giữ model nhập tay.";
    Say(notice);
   }catch(WinException e){SetConnection("Lỗi yêu cầu");modelSourceLabel.Text="Nguồn model: chưa xác thực";Say(provider.Text+" | "+e.Message+" | Giữ danh sách hiện có.");}
   finally{Busy(false);}
  }
  async void Probe(){if(!VoiceInteractionGate.CanEdit(busy,localVoiceCancel!=null)||BuiltInMode())return;if(String.IsNullOrWhiteSpace(model.Text)){Say("Tải danh sách và chọn model trước khi kiểm tra.");return;}InvalidatePlan();var input=Input("probe",4);Busy(true);Say("Đang thử AI…");try{await Task.Run(()=>Call(input));SetConnection("Đã phản hồi");Say("AI kiểm tra đạt. Chưa vẽ vào DWG.");}catch(WinException e){SetConnection("Lỗi yêu cầu");Say(provider.Text+" | "+e.Message);}finally{Busy(false);}}
  static Document Context(){var d=AcApp.DocumentManager.MdiActiveDocument;if(d==null)throw new WinException("Mở bản vẽ trước khi vẽ.");if(!d.Database.TileMode)throw new WinException("Chuyển sang Model trước khi vẽ.");if(!d.Editor.CurrentUserCoordinateSystem.IsEqualTo(Matrix3d.Identity))throw new WinException("Chuyển UCS về World trước khi vẽ.");return d;}
  // R29: a DWG-local, transaction-bound ledger for the two supported office sheets.
  // No persisted chat, file path, key, or cloud data. The ledger is only a Model receipt.
  static bool OfficeWorkflowPrompt(string text){
   string q=System.Text.RegularExpressions.Regex.Replace((text??"").Trim().ToLowerInvariant(),@"\s+"," ").Trim(' ','.','!').Replace("25×40m","25x40m");
   return q=="mẫu văn phòng 25x40m - triển khai";
  }
  const string OfficeLedgerPrefix="HNL_CAD_MCP_OFFICE_R29_";
  static HashSet<ObjectId> ReadOfficeStageIds(Database db,Transaction tr,ObjectId modelId,string code){
   var dict=(DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId,OpenMode.ForRead);
   string key=OfficeLedgerPrefix+code;
   if(!dict.Contains(key))return null;
   var xr=tr.GetObject(dict.GetAt(key),OpenMode.ForRead) as Xrecord;
   if(xr==null)throw new WinException("Dữ liệu tiến độ HNL không hợp lệ. Kiểm tra DWG.");
   var ids=new HashSet<ObjectId>();
   using(var rb=xr.Data){
    if(rb==null)throw new WinException("Thiếu dữ liệu tiến độ HNL.");
    foreach(TypedValue v in rb){
     if(v.TypeCode!=(int)DxfCode.SoftPointerId||!(v.Value is ObjectId))throw new WinException("Định dạng tiến độ HNL không hợp lệ.");
     var id=(ObjectId)v.Value;
     if(id.IsNull||!id.IsValid||id.IsErased||!ids.Add(id)||ids.Count>2048)throw new WinException("Đối tượng giai đoạn HNL đã mất hoặc dữ liệu trùng. Không tự vẽ lại.");
     var e=tr.GetObject(id,OpenMode.ForRead) as Entity;
     if(e==null||e.OwnerId!=modelId)throw new WinException("Đối tượng giai đoạn không còn thuộc Model.");
    }
   }
   if(ids.Count==0)throw new WinException("Giai đoạn HNL không có đối tượng.");
   return ids;
  }
  static string NextOfficeStage(Database db,Transaction tr,ObjectId modelId){
   var a=ReadOfficeStageIds(db,tr,modelId,"A01");
   var c=ReadOfficeStageIds(db,tr,modelId,"C01");
   if(c!=null&&a==null)throw new WinException("Thiếu giai đoạn A01. Không tiếp tục.");
   var expected=new HashSet<ObjectId>();
   if(a!=null)expected.UnionWith(a);
   if(c!=null){foreach(var id in c)if(!expected.Add(id))throw new WinException("Tiến độ HNL có đối tượng trùng.");}
   var ms=(BlockTableRecord)tr.GetObject(modelId,OpenMode.ForRead);
   var remaining=new HashSet<ObjectId>(expected);
   foreach(ObjectId id in ms){
    if(id.IsErased)continue;
    if(!remaining.Remove(id))throw new WinException("Model có đối tượng ngoài tiến độ HNL. Dùng DWG trống hoặc DWG đúng tiến độ; không tự xóa đối tượng.");
   }
   if(remaining.Count!=0)throw new WinException("Thiếu đối tượng giai đoạn HNL trong Model.");
   return a==null?"A01":c==null?"C01":"DONE";
  }
  static string NextOfficeStage(Document doc){
   using(doc.LockDocument())
   using(var tr=doc.Database.TransactionManager.StartOpenCloseTransaction()){
    var bt=(BlockTable)tr.GetObject(doc.Database.BlockTableId,OpenMode.ForRead);
    return NextOfficeStage(doc.Database,tr,bt[BlockTableRecord.ModelSpace]);
   }
  }
  static void WriteOfficeStage(Database db,Transaction tr,string code,List<ObjectId> ids){
   if((code!="A01"&&code!="C01")||ids.Count<1||ids.Count>2048)throw new WinException("Giai đoạn HNL vượt phạm vi.");
   var dict=(DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId,OpenMode.ForWrite);
   string key=OfficeLedgerPrefix+code;
   if(dict.Contains(key))throw new WinException("Giai đoạn đã có trong DWG.");
   var values=new TypedValue[ids.Count];
   for(int i=0;i<ids.Count;i++)values[i]=new TypedValue((int)DxfCode.SoftPointerId,ids[i]);
   using(var rb=new ResultBuffer(values))
   using(var xr=new Xrecord()){
    xr.Data=rb;dict.SetAt(key,xr);tr.AddNewlyCreatedDBObject(xr,true);
   }
  }
  // One-shot, user-selected Model entities only. No text, attributes, names or paths.
  static object CaptureSelection(Document doc){
   var result=new List<Dictionary<string,object>>();
   using(doc.LockDocument()){
    var picked=doc.Editor.SelectImplied();
    if(picked.Status!=Autodesk.AutoCAD.EditorInput.PromptStatus.OK||picked.Value==null||picked.Value.Count==0)throw new WinException("Chọn đối tượng trong Model trước, sau đó gửi lại yêu cầu. Kiểm tra PICKFIRST=1.");
    if(picked.Value.Count>40)throw new WinException("Chọn tối đa 40 đối tượng cho mỗi lần đọc.");
    using(var tr=doc.Database.TransactionManager.StartOpenCloseTransaction()){
     var bt=(BlockTable)tr.GetObject(doc.Database.BlockTableId,OpenMode.ForRead);var modelId=bt[BlockTableRecord.ModelSpace];
     foreach(var id in picked.Value.GetObjectIds()){
      var e=tr.GetObject(id,OpenMode.ForRead) as Entity;
      if(e==null||e.OwnerId!=modelId)throw new WinException("Vùng chọn phải chứa đối tượng trực tiếp trong Model.");
      string kind;double[] values;
      var line=e as Line;var circle=e as Circle;var arc=e as Arc;
      if(line!=null){kind="line";var a=line.StartPoint;var b=line.EndPoint;values=new[]{a.X,a.Y,a.Z,b.X,b.Y,b.Z};}
      else if(circle!=null){kind="circle";var p=circle.Center;var n=circle.Normal;values=new[]{p.X,p.Y,p.Z,circle.Radius,n.X,n.Y,n.Z};}
      else if(arc!=null){kind="arc";var p=arc.Center;var a=arc.StartPoint;var b=arc.EndPoint;var n=arc.Normal;values=new[]{p.X,p.Y,p.Z,arc.Radius,a.X,a.Y,a.Z,b.X,b.Y,b.Z,n.X,n.Y,n.Z};}
      else{kind=e is Polyline?"polyline_bounds":e is BlockReference?"block_bounds":e is Hatch?"hatch_bounds":"other_bounds";var ext=e.GeometricExtents;var a=ext.MinPoint;var b=ext.MaxPoint;values=new[]{a.X,a.Y,a.Z,b.X,b.Y,b.Z};}
      foreach(double v in values)if(Double.IsNaN(v)||Double.IsInfinity(v)||Math.Abs(v)>1e12)throw new WinException("Tọa độ vùng chọn vượt giới hạn.");
      result.Add(new Dictionary<string,object>{{"kind",kind},{"handle",e.Handle.ToString()},{"values",values}});
     }
    }
   }
   return result;
  }
  // Local read-only inventory is dispatched before any AI planning.
  bool TryLocalBlockInventory(){
   var layerQuery=LayerMeasureQuery.Parse(prompt.Text);
   int scope=LocalBlockQuery.Scope(prompt.Text);
   if(layerQuery!=null)scope=layerQuery.Area?7:8;
   BlockNameQuery filter=scope==0?BlockNameQuery.Parse(prompt.Text):null;
   if(filter!=null)scope=filter.Selected?2:1;
   if(scope==0)return false;
   status.AppendEntry("Bạn",Redact(prompt.Text),true);
   try{
    if(!String.IsNullOrEmpty(attachmentData))throw new WinException("Bỏ tệp đính kèm trước khi thống kê block cục bộ.");
    var doc=AcApp.DocumentManager.MdiActiveDocument;
    if(doc==null)throw new WinException("Mở bản vẽ trước khi thống kê block.");
    bool selected=layerQuery==null&&LocalBlockQuery.IsSelected(scope);
    string report=layerQuery!=null?DrawingAudit.ReadModelSummary(doc,scope,false,layerQuery.Name,layerQuery.HatchOnly):filter!=null?DrawingAudit.CountModelBlocks(doc,selected,filter):scope<=2?DrawingAudit.CountModelBlocks(doc,selected):DrawingAudit.ReadModelSummary(doc,scope,selected);
    conversation.Clear();Say(report);
    if(!selected&&Visible&&System.Object.ReferenceEquals(doc,AcApp.DocumentManager.MdiActiveDocument)){readableAnswer=ReadAloudText.Prepare(Redact(report));readableDoc=doc;UpdateReadUi();}
   }catch(WinException e){Say("Đọc bản vẽ cục bộ: "+e.Message);}
   prompt.SelectAll();return true;
  }
  async void Plan(){if(busy||localVoiceCancel!=null)return;bool spoken=voiceDraft;if(spoken&&!ConfirmVoiceTurn())return;StopReadAloud(true);InvalidatePlan();long voiceTicket=0;bool voiceReplyReady=false;if(TryLocalBlockInventory())return;try{Busy(true);target=Context();StartRevisionWatch(target);voiceTicket=voiceTurns.Arm(spoken&&autoReadVoice.Checked);targetUnits=(int)target.Database.Insunits;targetLayer=target.Database.Clayer;RefreshDocument();if(!BuiltInMode()&&String.IsNullOrWhiteSpace(model.Text))throw new WinException("Tải danh sách model và chọn model trước.");if(!System.Object.ReferenceEquals(conversationDoc,target)||conversationUnits!=targetUnits||conversationLayer!=targetLayer||conversationModel!=model.Text.Trim()){conversation.Clear();conversationDoc=target;conversationUnits=targetUnits;conversationLayer=targetLayer;conversationModel=model.Text.Trim();}
    var input=Input("plan",targetUnits);string originalPrompt=prompt.Text;string requestText=Redact(originalPrompt);string confirmedAttachmentData=null,confirmedAttachmentMime=null,confirmedAttachmentName=null;bool inspectSelection=SelectionIntent.NeedsSelection(prompt.Text);string selectionSnapshot=null;
    string expectedOfficeStage="";
    if(OfficeWorkflowPrompt(prompt.Text)){
     if(provider.Text!="HNL Offline")throw new WinException("Chọn HNL Offline để triển khai mẫu văn phòng R29. Không gửi dữ liệu DWG đến AI.");
     if(inspectSelection||!String.IsNullOrEmpty(attachmentData)||targetUnits!=4)throw new WinException("Triển khai R29 cần DWG mm, không vùng chọn hoặc tệp đính kèm.");
     expectedOfficeStage=NextOfficeStage(target);
     if(expectedOfficeStage=="DONE"){Say("Hồ sơ sơ bộ A01/C01 đã có trong Model. Chưa có khung xương, MEP, chi tiết hoặc thống kê; không tự vẽ trùng.");return;}
     input["Prompt"]="Mẫu văn phòng 25x40m - giai đoạn "+expectedOfficeStage;
     conversation.Clear();
     Say("Giai đoạn "+expectedOfficeStage+" • xem trước và xác nhận. Tiến độ ghi cùng Model; nhớ lưu DWG.");
    }
    bool hasAttachment=!String.IsNullOrEmpty(attachmentData);if(hasAttachment){if(inspectSelection)throw new WinException("Chọn đọc vùng chọn hoặc đính kèm, không dùng đồng thời.");if(!CanAttach())throw new WinException("Chọn nhà cung cấp AI trước khi gửi tệp.");confirmedAttachmentData=attachmentData;confirmedAttachmentMime=attachmentMime;confirmedAttachmentName=attachmentName;if(MessageBox.Show("Gửi tệp đã chọn tới "+provider.Text+"? Dữ liệu có thể được xử lý theo chính sách nhà cung cấp. HNL không gửi đường dẫn tệp.","Xác nhận gửi tệp",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;conversation.Clear();input["Attachment"]=new Dictionary<string,object>{{"mime",confirmedAttachmentMime},{"data",confirmedAttachmentData}};}
    if(inspectSelection){
     if(BuiltInMode())throw new WinException("HNL Offline hỗ trợ thống kê vùng chọn bằng lệnh cục bộ. Với yêu cầu phân tích hình học nâng cao, chọn AI hoặc Ollama. Chưa vẽ gì.");
     var selectedGeometry=(List<Dictionary<string,object>>)CaptureSelection(target);
     string requestedText=prompt.Text, requestedProvider=provider.Text, requestedModel=model.Text;
     string notice="Yêu cầu cần đọc "+selectedGeometry.Count+" đối tượng đang chọn. Gửi hình học giới hạn và mã handle tới "+requestedProvider+"? Không gửi nội dung chữ, Attribute, tên layer, tên file hoặc toàn bộ DWG. Chỉ phân tích / đề xuất; chưa chỉnh sửa hoặc vẽ.";
     if(MessageBox.Show(notice,"HNL • Xác nhận gửi hình học",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){Say("Đã hủy đọc vùng chọn. Chưa gửi dữ liệu hoặc vẽ.");return;}
     if(!System.Object.ReferenceEquals(AcApp.DocumentManager.MdiActiveDocument,target)||targetUnits!=(int)target.Database.Insunits||targetLayer!=target.Database.Clayer||!String.Equals(requestedText,prompt.Text,StringComparison.Ordinal)||!String.Equals(requestedProvider,provider.Text,StringComparison.Ordinal)||!String.Equals(requestedModel,model.Text,StringComparison.Ordinal))throw new WinException("Ngữ cảnh đã đổi. Gửi lại yêu cầu.");
     var currentGeometry=CaptureSelection(target);
     if(!String.Equals(json.Serialize(selectedGeometry),json.Serialize(currentGeometry),StringComparison.Ordinal))throw new WinException("Vùng chọn đã đổi. Gửi lại yêu cầu để xác nhận dữ liệu mới.");
     selectionSnapshot=json.Serialize(selectedGeometry);
     conversation.Clear();input["Selection"]=selectedGeometry;Say("Đã xác nhận gửi hình học vùng chọn tới "+requestedProvider+". Chỉ phân tích, không vẽ.");
    }
    // Never use a freshly reset revision to hide a context change.
    var beforeSend=Context();
    if(!System.Object.ReferenceEquals(beforeSend,target)||targetUnits!=(int)beforeSend.Database.Insunits||targetLayer!=beforeSend.Database.Clayer)throw new WinException("Bản vẽ, đơn vị hoặc layer đã đổi trước khi gửi. Lập lại yêu cầu.");
    if(!RevisionMatches(beforeSend))throw new WinException("Ngữ cảnh bản vẽ không còn hợp lệ trước khi gửi: "+RevisionReason(beforeSend)+". Chưa gửi tới AI. Lập lại yêu cầu.");
    if(!String.Equals(originalPrompt,prompt.Text,StringComparison.Ordinal)||!String.Equals(Convert.ToString(input["Provider"]),provider.Text,StringComparison.Ordinal)||!String.Equals(Convert.ToString(input["Model"]),model.Text.Trim(),StringComparison.Ordinal)||!String.Equals(Convert.ToString(input["Key"]),key.Text.Trim(),StringComparison.Ordinal))throw new WinException("Yêu cầu hoặc cấu hình AI đã đổi. Chưa gửi tới AI.");
    if(hasAttachment){
     if(!String.Equals(confirmedAttachmentData,attachmentData,StringComparison.Ordinal)||!String.Equals(confirmedAttachmentMime,attachmentMime,StringComparison.Ordinal)||!String.Equals(confirmedAttachmentName,attachmentName,StringComparison.Ordinal))throw new WinException("Tệp đính kèm đã đổi. Chưa gửi tới AI.");
     ConsumeAttachment();Say("Đã chuẩn bị tệp cho yêu cầu này; không lưu tệp trong lịch sử.");
    }
    if(!RevisionMatches(beforeSend))throw new WinException("Ngữ cảnh bản vẽ đã đổi khi chuẩn bị gửi: "+RevisionReason(beforeSend)+". Chưa gửi tới AI.");
    if(provider.Text!="Demo")input["History"]=conversation.Snapshot();planCancellation=new System.Threading.CancellationTokenSource();var token=planCancellation.Token;planWatch.Restart();planTimer.Start();status.AppendEntry("Bạn",Redact(provider.Text=="Demo"?"Hình mẫu Demo":prompt.Text),true);Busy(true);Say("Đang lập kế hoạch… Có thể nhấn Dừng.");Dictionary<string,object> reply;
    if(provider.Text=="Demo")reply=new Dictionary<string,object>{{"result",DemoPlan()}};
    else reply=await Task.Run(()=>Call(input,token));token.ThrowIfCancellationRequested();if(!String.Equals(originalPrompt,prompt.Text,StringComparison.Ordinal)||!String.Equals(Convert.ToString(input["Provider"]),provider.Text,StringComparison.Ordinal)||!String.Equals(Convert.ToString(input["Model"]),model.Text.Trim(),StringComparison.Ordinal)||!String.Equals(Convert.ToString(input["Key"]),key.Text.Trim(),StringComparison.Ordinal)){conversation.Clear();Say("Yêu cầu hoặc cấu hình AI đã đổi trong khi xử lý. Bỏ kết quả cũ.");return;}if(reply.ContainsKey("provider_verified")&&Convert.ToBoolean(reply["provider_verified"]))SetConnection("Đã phản hồi");if(!System.Object.ReferenceEquals(AcApp.DocumentManager.MdiActiveDocument,target)){RefreshDocument();Say("Đã chuyển bản vẽ trong lúc AI xử lý. Tạo lại kế hoạch trên bản vẽ hiện hành.");return;}var current=Context();if(targetUnits!=(int)current.Database.Insunits||targetLayer!=current.Database.Clayer){Say("Đơn vị hoặc layer đã đổi trong lúc lập kế hoạch. Tạo lại kế hoạch.");return;}if(!RevisionMatches(current)){conversation.Clear();Say("Ngữ cảnh bản vẽ đã đổi trong khi AI xử lý: "+RevisionReason(current)+". Bỏ kết quả cũ; lập lại kế hoạch.");return;}if(inspectSelection&&!String.Equals(selectionSnapshot,json.Serialize(CaptureSelection(current)),StringComparison.Ordinal)){conversation.Clear();Say("Vùng chọn đã thay đổi trong khi AI xử lý. Bỏ kết quả cũ; gửi lại yêu cầu.");return;}if(!RevisionMatches(current)){conversation.Clear();Say("Ngữ cảnh bản vẽ đã thay đổi. Bỏ kết quả cũ.");return;}var data=(Dictionary<string,object>)reply["result"];if(expectedOfficeStage!=""&&!data.ContainsKey("message")&&(!data.ContainsKey("office_stage")||Convert.ToString(data["office_stage"])!=expectedOfficeStage))throw new WinException("Engine không trả đúng giai đoạn R29. Cài lại bộ R29.");if(expectedOfficeStage==""&&data.ContainsKey("office_stage"))throw new WinException("Dùng lệnh Mẫu văn phòng 25x40m - triển khai để kiểm tra tiến độ DWG trước.");if(inspectSelection&&!data.ContainsKey("message"))throw new WinException("Kế hoạch đọc vùng chọn chỉ được trả lời phân tích, không tạo hình.");if(data.ContainsKey("message")){string message=Redact(Convert.ToString(data["message"]));if(hasAttachment)conversation.Clear();else if(inspectSelection||provider.Text=="HNL Offline")conversation.Clear();else if(provider.Text!="Demo")conversation.Add(requestText,message);Say(message);if(!hasAttachment&&!inspectSelection&&provider.Text!="Demo")RememberReadableAnswer(message);voiceReplyReady=readableAnswer.Length>0;prompt.SelectAll();return;}NativePlanPreflight.Validate(data);if(scaleText.Checked||makeLayout.Checked){if(targetUnits==4||targetUnits==6){double ht=(double)paperTextHeight.Value*Int32.Parse(sheetScale.Text)/PrintScale.ModelMillimetres(targetUnits);foreach(object obj in (System.Collections.IEnumerable)data["shapes"]){var s=(Dictionary<string,object>)obj;string k=Convert.ToString(s["kind"]);if(k=="text"||k=="mtext")s["height"]=PrintScale.PreviewLabelHeight(Convert.ToString(s["text"]),ht,N(s["height"]),makeLayout.Checked);}}else Say("Không chuẩn chữ theo tỷ lệ vì DWG không dùng mm/m.");}var shapes=(System.Collections.IEnumerable)data["shapes"];double reviewDimHeight=(scaleText.Checked||makeLayout.Checked)&&(targetUnits==4||targetUnits==6)?(double)paperTextHeight.Value*Int32.Parse(sheetScale.Text)/PrintScale.ModelMillimetres(targetUnits):0;int labelClashes=PrintScale.AnnotationClashes(shapes,reviewDimHeight,makeLayout.Checked);if(labelClashes>0)Say("Cảnh báo trình bày: "+labelClashes+" cặp chú thích/DIM có thể chồng lấn. Kiểm tra xem trước hoặc yêu cầu AI bố trí lại trước khi vẽ. Không tự đổi vị trí kích thước.");var sb=new StringBuilder();int n=0;foreach(object raw in shapes){var s=(Dictionary<string,object>)raw;sb.AppendLine((++n)+". "+Kind(Convert.ToString(s["kind"]))+"  "+json.Serialize(s));}string summary=data.ContainsKey("summary")?Redact(Convert.ToString(data["summary"])):"";foreach(object item in shapes){var check=(Dictionary<string,object>)item;if(Convert.ToString(check["kind"])=="library_block")CheckLibraryUnits(check,targetUnits);}NativePlanPreflight.Validate(data);var autoDimPreview=AutoDimensionRecipe.Build(shapes,autoDims.Checked,reviewDimHeight,makeLayout.Checked);if(autoDimPreview.Count==0)picture.SetPlan(data);else picture.SetPlan(data,autoDimPreview);previewRoot.Visible=true;preview.Text=(summary.Length>0?summary+Environment.NewLine+Environment.NewLine:"")+"INSUNITS="+targetUnits+" | Layer: "+(data.ContainsKey("layer")?Convert.ToString(data["layer"]):"hiện hành")+Environment.NewLine+(autoDimPreview.Count>0?"DIM tự động: "+autoDimPreview.Count+" (đã thể hiện vị trí dự kiến)."+Environment.NewLine:"")+(makeLayout.Checked?"Layout/viewport được tạo sau khi ghi Model; chưa mô phỏng tại đây."+Environment.NewLine:autoFrame.Checked?"Khung bao sẽ tính từ extents CAD thực tế; chưa mô phỏng tại đây."+Environment.NewLine:"")+sb.ToString();pending=data;if(provider.Text!="Demo"){if(hasAttachment)conversation.Clear();else if(provider.Text!="HNL Offline"||!IsOfflineProceed(requestText)){if(provider.Text=="HNL Offline")conversation.Clear();conversation.Add(requestText,"Kế hoạch đề xuất chưa vẽ: "+n+" đối tượng. "+DraftSummary(data)+" "+summary);}}if(summary.Length>0)Say(summary);Say(n+" hình gốc • "+DraftSummary(data)+" Chờ xác nhận. ("+planWatch.Elapsed.TotalSeconds.ToString("0.0")+"s)");if(!hasAttachment&&!inspectSelection&&provider.Text!="Demo")RememberReadableAnswer("Kế hoạch đề xuất "+n+" đối tượng. Chưa vẽ, chờ xác nhận. "+summary);voiceReplyReady=readableAnswer.Length>0;prompt.SelectAll();}catch(OperationCanceledException){InvalidatePlan();if(provider.Text=="HNL Offline")conversation.Clear();Say("Đã dừng yêu cầu. Chưa vẽ.");}catch(WinException e){InvalidatePlan();if(provider.Text=="HNL Offline")conversation.Clear();else if(!BuiltInMode())SetConnection("Lỗi yêu cầu");Say(provider.Text+" | "+e.Message);}finally{if(pending==null)StopRevisionWatch();planTimer.Stop();planWatch.Stop();if(planCancellation!=null){planCancellation.Dispose();planCancellation=null;}Busy(false);if(voiceTurns.Take(voiceTicket,voiceReplyReady&&autoReadVoice.Checked&&readCancellation==null&&Visible&&!IsDisposed&&!voiceDraft))ReadLatestAnswer();}}
  string DraftSummary(Dictionary<string,object> data){
   int rectangles=0,dims=0;foreach(object raw in (System.Collections.IEnumerable)data["shapes"]){string k=Convert.ToString(((Dictionary<string,object>)raw)["kind"]);if(k=="rectangle")rectangles++;else if(k=="dim")dims++;}
   int dimCount=dims+(autoDims.Checked&&dims==0?2*rectangles:0);
   return (autoLayers.Checked?"Layer/nét • ":"")+(dimCount>0?dimCount+" DIM • ":"")+((scaleText.Checked||makeLayout.Checked)&&(targetUnits==4||targetUnits==6)?"Chữ "+paperTextHeight.Value+"mm in • ":"")+(makeLayout.Checked?"Layout "+sheetSize.Text+" 1:"+sheetScale.Text+" • ":autoFrame.Checked?"Khung bao • ":"");
  }
  string Kind(string k){switch(k){case "rectangle":return "Hình chữ nhật";case "circle":return "Đường tròn";case "arc":return "Cung tròn";case "line":return "Đường thẳng";case "polyline":return "Đa tuyến";case "text":return "TEXT";case "mtext":return "MTEXT";case "dim":return "DIM";case "library_block":return "Block mẫu";default:return k;}}
  static double N(object o){double n=Convert.ToDouble(o,System.Globalization.CultureInfo.InvariantCulture);if(Double.IsNaN(n)||Double.IsInfinity(n)||Math.Abs(n)>1e9)throw new WinException("Tọa độ ngoài phạm vi.");return n;}
  static Point2d P(object o){var a=(System.Collections.IList)o;if(a.Count!=2)throw new WinException("Tọa độ không hợp lệ.");return new Point2d(N(a[0]),N(a[1]));}
  static Point3d P3(object o){var p=P(o);return new Point3d(p.X,p.Y,0);}
  static string PlainMText(string text){return text.Replace("\\","\\\\").Replace("{","\\{").Replace("}","\\}").Replace("\r\n","\n").Replace("\n","\\P");}
  // Reserve a Unicode TrueType style; never change existing project styles.
  static ObjectId UnicodeStyle(Database db,Transaction tr){
   var table=(TextStyleTable)tr.GetObject(db.TextStyleTableId,OpenMode.ForRead);
   for(int i=0;i<1000;i++){
    string name="HNL-AI-UNICODE"+(i==0?"":"-"+i);
    if(table.Has(name)){
     var existing=(TextStyleTableRecord)tr.GetObject(table[name],OpenMode.ForRead);
     if(String.Equals(Path.GetFileName(existing.FileName),"arial.ttf",StringComparison.OrdinalIgnoreCase)&&String.IsNullOrEmpty(existing.BigFontFileName)&&existing.TextSize==0&&existing.XScale==1&&!existing.IsVertical&&!existing.IsShapeFile)return table[name];
     continue;
    }
    if(!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),"arial.ttf")))throw new WinException("Thiếu font Arial Unicode của Windows.");
    if(!table.IsWriteEnabled)table.UpgradeOpen();
    using(var style=new TextStyleTableRecord{Name=name,FileName="arial.ttf",TextSize=0,XScale=1}){var id=table.Add(style);tr.AddNewlyCreatedDBObject(style,true);return id;}
   }
   throw new WinException("Không tạo được Text Style Unicode riêng.");
  }
  static void CheckLibraryUnits(Dictionary<string,object> s,int units){
   double scale=N(s["scale"]);if((units!=4&&units!=6)||scale!=(units==4?1.0:0.001))throw new WinException("Block thư viện cần DWG mm hoặc m và tỷ lệ đúng đơn vị.");
  }
  static BlockReference SampleBlock(Database db,Transaction tr,BlockTable bt,Dictionary<string,ObjectId> defs,Dictionary<string,object> s){
   CheckLibraryUnits(s,(int)db.Insunits);
   string id=Convert.ToString(s["id"]);if(!System.Text.RegularExpressions.Regex.IsMatch(id,@"^(toilet[123]|lavabo[123]|breakline|frame_a1)$"))throw new WinException("Mã block thư viện không hợp lệ.");
   var paths=LibraryGeometry.LocalPaths(s);
   string key=id+"|"+new JavaScriptSerializer().Serialize(paths);
   ObjectId bid;
   if(!defs.TryGetValue(key,out bid)){
    string name;int index=1;do{name="HNL-LIB-"+id+"-"+index++;if(index>100000)throw new WinException("Quá nhiều định nghĩa block.");}while(bt.Has(name));
    if(!bt.IsWriteEnabled)bt.UpgradeOpen();
    using(var def=new BlockTableRecord{Name=name,Origin=Point3d.Origin}){
     bid=bt.Add(def);tr.AddNewlyCreatedDBObject(def,true);
     foreach(var path in paths){
      using(var pl=new Polyline(path.Length)){
       pl.SetDatabaseDefaults(db);pl.Layer="0";pl.ColorIndex=0;pl.Linetype="ByBlock";pl.LineWeight=LineWeight.ByBlock;
       for(int j=0;j<path.Length;j++)pl.AddVertexAt(j,new Point2d(path[j][0],path[j][1]),0,0,0);
       def.AppendEntity(pl);tr.AddNewlyCreatedDBObject(pl,true);
      }
     }
    }
    defs.Add(key,bid);
   }
   return new BlockReference(P3(s["position"]),bid){ScaleFactors=new Scale3d(N(s["scale"])),Rotation=N(s["rotation"])*Math.PI/180};
  }
  // Reuse a fresh block definition per exact size, sweep and handedness within this plan.
  // Never redefine an existing block or infer arbitrary geometry from nearby entities.
  static BlockReference DoorBlock(Database db,Transaction tr,BlockTable table,Dictionary<string,ObjectId> definitions,Dictionary<string,object> leaf,Dictionary<string,object> arc){
   if(!leaf.ContainsKey("role")||!arc.ContainsKey("role")||Convert.ToString(leaf["role"])!="door"||Convert.ToString(arc["role"])!="door"||Convert.ToString(leaf["kind"])!="line"||Convert.ToString(arc["kind"])!="arc")return null;
   var origin=P3(leaf["start"]);var center=P3(arc["center"]);var end=P3(leaf["end"]);double r=N(arc["radius"]),a=N(arc["start_angle"])*Math.PI/180,s=N(arc["sweep"])*Math.PI/180;
   if(r<=0||s<=0||s>Math.PI||origin.DistanceTo(center)>1e-7)return null;
   var first=center+new Vector3d(r*Math.Cos(a),r*Math.Sin(a),0);var last=center+new Vector3d(r*Math.Cos(a+s),r*Math.Sin(a+s),0);
   double tol=Math.Max(1e-7,r*1e-10);bool atEnd=end.DistanceTo(last)<=tol;if(!atEnd&&end.DistanceTo(first)>tol)return null;
   string key=r.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+s.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+atEnd;
   ObjectId bid;
   if(!definitions.TryGetValue(key,out bid)){
    string name;int index=1;do{name="HNL-AI-DOOR-"+index++;if(index>100000)throw new WinException("Quá nhiều block HNL.");}while(table.Has(name));
    if(!table.IsWriteEnabled)table.UpgradeOpen();
    var block=new BlockTableRecord{Name=name,Origin=Point3d.Origin};bid=table.Add(block);tr.AddNewlyCreatedDBObject(block,true);
    double angle=atEnd?s:0;
    foreach(var e in new Entity[]{new Line(Point3d.Origin,new Point3d(r*Math.Cos(angle),r*Math.Sin(angle),0)),new Arc(Point3d.Origin,r,0,s)}){
     e.SetDatabaseDefaults(db);e.Layer="0";e.ColorIndex=0;e.Linetype="ByBlock";e.LineWeight=LineWeight.ByBlock;block.AppendEntity(e);tr.AddNewlyCreatedDBObject(e,true);
    }
    definitions.Add(key,bid);
   }
   return new BlockReference(center,bid){Rotation=a};
  }
  static Entity Make(Dictionary<string,object> s){string k=(string)s["kind"];switch(k){case "line":return new Line(P3(s["start"]),P3(s["end"]));case "circle":return new Circle(P3(s["center"]),Vector3d.ZAxis,N(s["radius"]));case "arc":{double a=N(s["start_angle"]),w=N(s["sweep"]),r=N(s["radius"]);if(a<0||a>=360||w<=0||w>=360||r<=0)throw new WinException("Cung tròn không hợp lệ.");return new Arc(P3(s["center"]),r,a*Math.PI/180,((a+w)%360)*Math.PI/180);}case "mtext":return new MText{Location=P3(s["position"]),TextHeight=N(s["height"]),Width=N(s["width"]),Contents=PlainMText((string)s["text"])};case "text":return new DBText{Position=P3(s["position"]),Height=N(s["height"]),TextString=(string)s["text"]};case "rectangle":{var a=P(s["start"]);var b=P(s["end"]);var pl=new Polyline(4);var pts=new[]{a,new Point2d(b.X,a.Y),b,new Point2d(a.X,b.Y)};for(int i=0;i<4;i++)pl.AddVertexAt(i,pts[i],0,0,0);pl.Closed=true;return pl;}case "polyline":{var a=(System.Collections.IList)s["points"];var pl=new Polyline(a.Count);for(int i=0;i<a.Count;i++)pl.AddVertexAt(i,P(a[i]),0,0,0);pl.Closed=(bool)s["closed"];return pl;}default:throw new WinException("Loại đối tượng không hỗ trợ.");}}
  static void FitNewObjects(Document doc, Extents3d bounds){
   using(var view=doc.Editor.GetCurrentView()){
    if(view.PerspectiveEnabled)throw new WinException("Không tự zoom trong chế độ phối cảnh.");
    var transform=Matrix3d.PlaneToWorld(view.ViewDirection);
    transform=Matrix3d.Displacement(view.Target-Point3d.Origin)*transform;
    transform=Matrix3d.Rotation(-view.ViewTwist,view.ViewDirection,view.Target)*transform;
    bounds.TransformBy(transform.Inverse());
    double ratio=view.Width/view.Height;if(ratio<=0||Double.IsNaN(ratio)||Double.IsInfinity(ratio))throw new WinException("Khung nhìn không hợp lệ.");
    var lo=bounds.MinPoint;var hi=bounds.MaxPoint;
    double w=Math.Max(hi.X-lo.X,1e-4),h=Math.Max(hi.Y-lo.Y,1e-4);
    view.Height=Math.Max(h,w/ratio)*1.2;view.Width=view.Height*ratio;
    view.CenterPoint=new Point2d((lo.X+hi.X)/2,(lo.Y+hi.Y)/2);doc.Editor.SetCurrentView(view);
   }
  }
  static Dictionary<string,object> DemoPlan(){
   return new Dictionary<string,object>{{"shapes",new object[]{
    new Dictionary<string,object>{{"kind","rectangle"},{"start",new double[]{0,0}},{"end",new double[]{6000,8000}}},
    new Dictionary<string,object>{{"kind","circle"},{"center",new double[]{3000,4000}},{"radius",500.0}}
   }}};
  }
  void CancelQueued(string message){queued=null;StopRevisionWatch();queueTimer.Stop();Busy(false);Say(message);}
  void QueueApply(){
   if(busy||pending==null)return;
   try{
    var doc=Context();
    if(!System.Object.ReferenceEquals(doc,target)||targetUnits!=(int)doc.Database.Insunits||targetLayer!=doc.Database.Clayer){InvalidatePlan();throw new WinException("Đã đổi bản vẽ, đơn vị hoặc layer. Tạo lại kế hoạch.");}
    if(!RevisionMatches(doc)){string reason=RevisionReason(doc);InvalidatePlan();conversation.Clear();throw new WinException("Ngữ cảnh bản vẽ đã đổi: "+reason+". Không vẽ; lập lại kế hoạch.");}
    // Check ordinary commands before queueing; do not use IsQuiescent from a modeless Palette callback.
    if((Convert.ToInt32(AcApp.GetSystemVariable("CMDACTIVE"))&127)!=0)throw new WinException("AutoCAD đang thực hiện lệnh. Nhấn Esc để kết thúc rồi xác nhận lại.");
    if(makeLayout.Checked&&targetUnits!=4&&targetUnits!=6)throw new WinException("Layout cần INSUNITS=4 (mm) hoặc 6 (m).");
    queuedNormalize=(scaleText.Checked||makeLayout.Checked)&&(targetUnits==4||targetUnits==6);queuedLayout=makeLayout.Checked;queuedScale=Int32.Parse(sheetScale.Text);queuedPaper=sheetSize.Text;queuedPaperText=(double)paperTextHeight.Value;
    queued=pending;pending=null;conversation.Clear();previewRoot.Visible=false;queuedZoom=zoomAfter.Checked;queuedLayers=autoLayers.Checked;queuedDims=autoDims.Checked;queuedFrame=autoFrame.Checked;queuedUntil=DateTime.UtcNow.AddSeconds(15);
    Busy(true);queueTimer.Start();Say("Đang gửi lệnh vẽ…");
    doc.SendStringToExecute("HNLCADAPPLY ",false,false,false);
   }catch(WinException e){if(queued!=null)CancelQueued("Không gửi được lệnh vẽ: "+e.Message);else Say(e.Message);}
  }
  internal void ApplyQueued(){
   if(queued==null)return;
   var data=queued;queued=null;queueTimer.Stop();
   try{
    var doc=Context();
    if(DateTime.UtcNow>queuedUntil||!System.Object.ReferenceEquals(doc,target)||targetUnits!=(int)doc.Database.Insunits||targetLayer!=doc.Database.Clayer)throw new WinException("Yêu cầu hết hạn hoặc DWG/đơn vị/layer đã đổi. Không vẽ; tạo lại kế hoạch.");
    if(!RevisionMatches(doc))throw new WinException("Bản vẽ đã thay đổi sau xác nhận. Không vẽ; lập lại kế hoạch.");
    // Running in a modal document command: AutoCAD holds the document command lock.
    StopRevisionWatch();
    DrawPlan(doc,data,targetLayer,queuedZoom,Say,queuedLayers,queuedDims,queuedFrame,queuedNormalize,queuedLayout,queuedScale,queuedPaper,queuedPaperText);
   }catch(WinException e){Say("Không vẽ: "+e.Message);var d=AcApp.DocumentManager.MdiActiveDocument;if(d!=null)d.Editor.WriteMessage("\nHNL AI: "+e.Message);}
   finally{StopRevisionWatch();Busy(false);}
  }
  internal static void TestNativeDrawing(){
   var doc=AcApp.DocumentManager.MdiActiveDocument;if(doc==null)return;
   try{
    doc=Context();
    var options=new Autodesk.AutoCAD.EditorInput.PromptKeywordOptions("\nHNL CAD TEST: Tạo hình chữ nhật 6000x8000 và đường tròn R510 tại gốc WCS trên layer hiện hành? [Yes/No] <No>: ");
    options.Keywords.Add("Yes");options.Keywords.Add("No");options.Keywords.Default="No";options.AllowNone=true;
    var answer=doc.Editor.GetKeywords(options);
    if(answer.Status!=Autodesk.AutoCAD.EditorInput.PromptStatus.OK||answer.StringResult!="Yes"){doc.Editor.WriteMessage("\nHNL CAD TEST: Đã hủy, không sửa DWG.");return;}
    DrawPlan(doc,DemoPlan(),doc.Database.Clayer,true,null);
   }catch(WinException e){doc.Editor.WriteMessage("\nHNL CAD TEST: "+e.Message);}
  }
  // Create only reserved HNL layers; never modify existing layer properties.
  static ObjectId DraftLayer(Database db,Transaction tr,LayerTable table,string name,short color,LineWeight weight){
   ObjectId id;
   if(table.Has(name))id=table[name];
   else{
    if(!table.IsWriteEnabled)table.UpgradeOpen();
    using(var rec=new LayerTableRecord{Name=name,Color=Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci,color),LineWeight=weight,LinetypeObjectId=db.ContinuousLinetype}){
     id=table.Add(rec);tr.AddNewlyCreatedDBObject(rec,true);
    }
   }
   var current=(LayerTableRecord)tr.GetObject(id,OpenMode.ForRead);
   if(current.IsLocked||current.IsOff||current.IsFrozen)throw new WinException("Layer "+name+" bị khóa, tắt hoặc đóng băng.");
   return id;
  }
  static ObjectId SheetViewportLayer(Database db,Transaction tr,LayerTable table){
   for(int i=0;i<1000;i++){
    string name="HNL-AI-VPORT"+(i==0?"":"-"+i);
    if(table.Has(name)){var r=(LayerTableRecord)tr.GetObject(table[name],OpenMode.ForRead);if(!r.IsPlottable&&!r.IsLocked&&!r.IsOff&&!r.IsFrozen)return table[name];continue;}
    if(!table.IsWriteEnabled)table.UpgradeOpen();
    using(var r=new LayerTableRecord{Name=name,IsPlottable=false,Color=Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci,8),LinetypeObjectId=db.ContinuousLinetype}){var id=table.Add(r);tr.AddNewlyCreatedDBObject(r,true);return id;}
   }
   throw new WinException("Không tạo được layer viewport không in.");
  }
  static string CreatePrintLayout(Document doc,Extents3d bounds,int scale,string paper){
   var db=doc.Database;double unit=PrintScale.ModelMillimetres((int)db.Insunits);
   var lo=bounds.MinPoint;var hi=bounds.MaxPoint;double pw,ph;PrintScale.Paper(paper,out pw,out ph);
   double vw=pw-30,vh=ph-55;
   if(!PrintScale.Fits(hi.X-lo.X,hi.Y-lo.Y,unit,scale,vw,vh))throw new WinException("Vùng bản vẽ không vừa "+paper+" 1:"+scale+". Chọn khổ lớn hoặc tỷ lệ nhỏ hơn; không tự đổi tỷ lệ.");
   string name;int index=1;var lm=LayoutManager.Current;
   using(var check=db.TransactionManager.StartTransaction()){var dict=(DBDictionary)check.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);do{name="HNL-AI-"+index++;}while(dict.Contains(name));check.Commit();}
   ObjectId id=lm.CreateLayout(name);
   try{
    using(var tr=db.TransactionManager.StartTransaction()){
     var layout=(Layout)tr.GetObject(id,OpenMode.ForWrite);var psv=PlotSettingsValidator.Current;
     using(var ps=new PlotSettings(false)){
      ps.CopyFrom(layout);psv.SetPlotConfigurationName(ps,"DWG To PDF.pc3",null);psv.RefreshLists(ps);
      string media=null;string token="("+pw.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+"_x_"+ph.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+"_MM)";
      string reverse="("+ph.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+"_x_"+pw.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+"_MM)";
      bool rotate=false;
      foreach(string m in psv.GetCanonicalMediaNameList(ps)){if(m.StartsWith("ISO_full_bleed_"+paper+"_")&&(m.Contains(token)||m.Contains(reverse))){media=m;rotate=m.Contains(reverse);break;}}
      if(media==null)throw new WinException("Máy in PDF không có đúng khổ ISO full bleed "+paper+".");
      psv.SetCanonicalMediaName(ps,media);psv.SetPlotPaperUnits(ps,PlotPaperUnit.Millimeters);psv.SetPlotRotation(ps,rotate?PlotRotation.Degrees090:PlotRotation.Degrees000);
      psv.SetPlotType(ps,Autodesk.AutoCAD.DatabaseServices.PlotType.Layout);psv.SetUseStandardScale(ps,true);psv.SetStdScaleType(ps,StdScaleType.StdScale1To1);layout.CopyFrom(ps);
     }
     var ms=(BlockTableRecord)tr.GetObject(layout.BlockTableRecordId,OpenMode.ForWrite);
     var layers=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);
     var fl=DraftLayer(db,tr,layers,"HNL-AI-SHEET",7,LineWeight.LineWeight025);
     // Only the newly created Layout may be edited.
     var oldViewports=new List<ObjectId>();foreach(ObjectId eid in ms){var old=tr.GetObject(eid,OpenMode.ForRead) as Viewport;if(old!=null&&old.Number!=1)oldViewports.Add(eid);}
     foreach(ObjectId eid in oldViewports)tr.GetObject(eid,OpenMode.ForWrite).Erase();
     var frame=new Polyline(4);frame.AddVertexAt(0,new Point2d(10,10),0,0,0);frame.AddVertexAt(1,new Point2d(pw-10,10),0,0,0);frame.AddVertexAt(2,new Point2d(pw-10,ph-10),0,0,0);frame.AddVertexAt(3,new Point2d(10,ph-10),0,0,0);frame.Closed=true;
     frame.SetDatabaseDefaults(db);frame.LayerId=fl;ms.AppendEntity(frame);tr.AddNewlyCreatedDBObject(frame,true);
     var separator=new Line(new Point3d(10,30,0),new Point3d(pw-10,30,0));separator.SetDatabaseDefaults(db);separator.LayerId=fl;ms.AppendEntity(separator);tr.AddNewlyCreatedDBObject(separator,true);
     var title=new DBText();title.SetDatabaseDefaults(db);title.TextStyleId=UnicodeStyle(db,tr);title.Height=3.5;title.Position=new Point3d(15,18,0);title.TextString="HNL | BẢN VẼ SƠ BỘ | "+paper+" | 1:"+scale;title.LayerId=fl;ms.AppendEntity(title);tr.AddNewlyCreatedDBObject(title,true);
     var vp=new Viewport();vp.SetDatabaseDefaults(db);vp.LayerId=SheetViewportLayer(db,tr,layers);vp.CenterPoint=new Point3d(pw/2,35+vh/2,0);vp.Width=vw;vp.Height=vh;ms.AppendEntity(vp);tr.AddNewlyCreatedDBObject(vp,true);
     vp.ViewDirection=Vector3d.ZAxis;vp.ViewTarget=Point3d.Origin;vp.ViewCenter=new Point2d((lo.X+hi.X)/2,(lo.Y+hi.Y)/2);vp.TwistAngle=0;vp.CustomScale=unit/scale;vp.On=true;vp.Locked=true;
     tr.Commit();
    }
    return "Đã tạo Layout "+name+" "+paper+" 1:"+scale+" (viewport khóa; viền viewport không in). Viewport có thể nhìn thấy đối tượng Model hiện hữu trong cùng vùng; kiểm tra Plot Preview trước khi in.";
   }catch(WinException original){try{lm.DeleteLayout(name);}catch(WinException cleanup){throw new WinException(original.Message+" | Không dọn được Layout mới "+name+": "+cleanup.Message);}throw;}
  }
  static AlignedDimension NewDim(Database db,Point3d a,Point3d b,Point3d pos){
   return new AlignedDimension(a,b,pos,"",db.Dimstyle);
  }
  static void AddDraftEntity(Database db,Transaction tr,BlockTableRecord ms,Entity ent,ObjectId lid,List<ObjectId> ids,ref int n,ref Extents3d? bounds,double dimHeight=0){
   bool registered=false;
   try{
    var text=ent as DBText;double h=text==null?0:text.Height;Point3d pos=text==null?Point3d.Origin:text.Position;
    ent.SetDatabaseDefaults(db);ent.LayerId=lid;ent.ColorIndex=256;ent.Linetype="ByLayer";ent.LineWeight=LineWeight.ByLayer;
    if(text!=null){text.TextStyleId=UnicodeStyle(db,tr);text.Height=h;text.Position=pos;}
    var dim=ent as AlignedDimension;
    if(dim!=null){if(dimHeight<=0)throw new WinException("Chiều cao DIM không hợp lệ.");dim.DimensionStyle=db.Dimstyle;using(var style=dim.GetDimstyleData()){style.Dimtxsty=UnicodeStyle(db,tr);dim.SetDimstyleData(style);}dim.Dimscale=1;dim.Dimlfac=1;dim.Dimtxt=dimHeight;dim.Dimasz=dimHeight*.8;dim.Dimexe=dimHeight*.6;dim.Dimexo=dimHeight*.4;dim.Dimgap=dimHeight*.3;}
    ids.Add(ms.AppendEntity(ent));tr.AddNewlyCreatedDBObject(ent,true);registered=true;n++;
    if(dim!=null)dim.RecomputeDimensionBlock(true);
    try{var e=ent.GeometricExtents;if(bounds.HasValue){var acc=bounds.Value;acc.AddExtents(e);bounds=acc;}else bounds=e;}catch(WinException){if(dim!=null)throw;}
   }finally{if(!registered)ent.Dispose();}
  }
  static void DrawPlan(Document doc,Dictionary<string,object> data,ObjectId defaultLayer,bool zoom,Action<string> report,bool layersOn=false,bool dimsOn=false,bool frameOn=false,bool normalize=false,bool layoutOn=false,int scale=100,string paper="A3",double paperText=2.5){
   bool committed=false;int n=0;var ids=new List<ObjectId>();var handles=new List<string>();Extents3d? extents=null;string stage="kiểm tra layer";ObjectId modelId=ObjectId.Null;
   string note;
   try{
    NativePlanPreflight.Validate(data);
    var shapes=data["shapes"] as System.Collections.IList;if(shapes==null||shapes.Count<1||shapes.Count>512)throw new WinException("Số đối tượng ngoài phạm vi.");
    using(var tr=doc.Database.TransactionManager.StartTransaction()){
     var db=doc.Database;string officeStage=data.ContainsKey("office_stage")?Convert.ToString(data["office_stage"]):"";double unit=normalize||layoutOn?PrintScale.ModelMillimetres((int)db.Insunits):1;double printHeight=paperText*scale/unit;var layers=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);ObjectId lid=defaultLayer;
     if(data.ContainsKey("layer")&&!String.IsNullOrEmpty(Convert.ToString(data["layer"]))){string name=Convert.ToString(data["layer"]);if(!layers.Has(name))throw new WinException("Layer không tồn tại: "+name);lid=layers[name];}
     var layer=(LayerTableRecord)tr.GetObject(lid,OpenMode.ForRead);if(layer.IsLocked||layer.IsOff||layer.IsFrozen)throw new WinException("Layer bị khóa, tắt hoặc đóng băng.");
     stage="mở ModelSpace";var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);modelId=bt[BlockTableRecord.ModelSpace];if(officeStage!=""&&(db.Insunits!=UnitsValue.Millimeters||officeStage!=NextOfficeStage(db,tr,modelId)))throw new WinException("Tiến độ hoặc đơn vị DWG đã đổi. Không vẽ; lập lại kế hoạch.");var ms=(BlockTableRecord)tr.GetObject(modelId,OpenMode.ForWrite);
     var autoDimSpecs=AutoDimensionRecipe.Build(shapes,dimsOn,normalize||layoutOn?printHeight:0,layoutOn);var doorDefinitions=new Dictionary<string,ObjectId>();var libraryDefinitions=new Dictionary<string,ObjectId>();int doorInserts=0,libraryInserts=0;
     bool explicitLayer=data.ContainsKey("layer")&&!String.IsNullOrEmpty(Convert.ToString(data["layer"]));
     for(int i=0;i<shapes.Count;i++){
      var raw=shapes[i];var shapeData=(Dictionary<string,object>)raw;
      if(Convert.ToString(shapeData["kind"])=="dim"){
       var dl=DraftLayer(db,tr,layers,"HNL-AI-DIM",2,LineWeight.LineWeight013);
       double dh=PrintScale.DimensionHeight(P3(shapeData["start"]).DistanceTo(P3(shapeData["end"])),normalize||layoutOn?printHeight:0,layoutOn);
       AddDraftEntity(db,tr,ms,NewDim(db,P3(shapeData["start"]),P3(shapeData["end"]),P3(shapeData["position"])),dl,ids,ref n,ref extents,dh);continue;
      }
      ObjectId entityLayer=lid;
      if(layersOn&&!explicitLayer){
       string role=shapeData.ContainsKey("role")?Convert.ToString(shapeData["role"]):"";
       if(Convert.ToString(shapeData["kind"])=="library_block")entityLayer=DraftLayer(db,tr,layers,"HNL-AI-LIBRARY",7,LineWeight.LineWeight018);
       else if(role=="wall")entityLayer=DraftLayer(db,tr,layers,"HNL-AI-WALL",7,LineWeight.LineWeight035);
       else if(role=="door")entityLayer=DraftLayer(db,tr,layers,"HNL-AI-DOOR",2,LineWeight.LineWeight018);
       else if(role=="ceiling_grid")entityLayer=DraftLayer(db,tr,layers,"HNL-AI-CEILING-GRID",4,LineWeight.LineWeight013);
       else if(role=="ceiling_board")entityLayer=DraftLayer(db,tr,layers,"HNL-AI-CEILING-BOARD",3,LineWeight.LineWeight013);
       else{bool isText=Convert.ToString(shapeData["kind"])=="text"||Convert.ToString(shapeData["kind"])=="mtext";entityLayer=DraftLayer(db,tr,layers,isText?"HNL-AI-TEXT":"HNL-AI-GEOM",isText?(short)7:(short)4,isText?LineWeight.LineWeight018:LineWeight.LineWeight025);}
      }
      stage="tạo đối tượng "+(n+1);Entity ent;if(Convert.ToString(shapeData["kind"])=="library_block"){ent=SampleBlock(db,tr,bt,libraryDefinitions,shapeData);libraryInserts++;}else{ent=i+1<shapes.Count?DoorBlock(db,tr,bt,doorDefinitions,shapeData,(Dictionary<string,object>)shapes[i+1]):null;if(ent!=null){i++;doorInserts++;}else ent=Make(shapeData);}bool registered=false;
      try{
       ent.SetDatabaseDefaults(db);var textEnt=ent as DBText;if(textEnt!=null){var shape=(Dictionary<string,object>)raw;textEnt.TextStyleId=UnicodeStyle(db,tr);textEnt.Height=N(shape["height"]);textEnt.Position=P3(shape["position"]);}var mt=ent as MText;if(mt!=null){mt.TextStyleId=UnicodeStyle(db,tr);mt.TextHeight=N(shapeData["height"]);mt.Width=N(shapeData["width"]);mt.Location=P3(shapeData["position"]);mt.Contents=PlainMText((string)shapeData["text"]);}ent.LayerId=entityLayer;if(layersOn){ent.ColorIndex=256;ent.Linetype="ByLayer";ent.LineWeight=LineWeight.ByLayer;}var id=ms.AppendEntity(ent);tr.AddNewlyCreatedDBObject(ent,true);registered=true;ids.Add(id);n++;
       try{var e=ent.GeometricExtents;if(extents.HasValue){var acc=extents.Value;acc.AddExtents(e);extents=acc;}else extents=e;}catch(WinException){}
      }finally{if(!registered)ent.Dispose();}
     }
     if(autoDimSpecs.Count>0){
      stage="tạo DIM";var dl=DraftLayer(db,tr,layers,"HNL-AI-DIM",2,LineWeight.LineWeight013);
      foreach(var dim in autoDimSpecs)AddDraftEntity(db,tr,ms,NewDim(db,P3(dim.Start),P3(dim.End),P3(dim.Position)),dl,ids,ref n,ref extents,dim.Height);
     }
     if(frameOn&&!layoutOn){
      stage="tạo khung bao";
      if(!extents.HasValue)throw new WinException("Không xác định được vùng bao hình học.");
      var lo=extents.Value.MinPoint;var hi=extents.Value.MaxPoint;double span=Math.Max(hi.X-lo.X,hi.Y-lo.Y);
      if(span<=1e-8||span>2e9)throw new WinException("Vùng bao không hợp lệ.");
      double pad=span*.06,h=Math.Min(span*.018,(hi.X-lo.X+2*pad)/36);var fl=DraftLayer(db,tr,layers,"HNL-AI-FRAME",7,LineWeight.LineWeight035);
      double l=lo.X-pad,r=hi.X+pad,b=lo.Y-pad-4*h,t=hi.Y+pad;
      var frame=new Polyline(4);frame.AddVertexAt(0,new Point2d(l,b),0,0,0);frame.AddVertexAt(1,new Point2d(r,b),0,0,0);frame.AddVertexAt(2,new Point2d(r,t),0,0,0);frame.AddVertexAt(3,new Point2d(l,t),0,0,0);frame.Closed=true;
      AddDraftEntity(db,tr,ms,frame,fl,ids,ref n,ref extents);
      AddDraftEntity(db,tr,ms,new Line(new Point3d(l,b+4*h,0),new Point3d(r,b+4*h,0)),fl,ids,ref n,ref extents);
      var title=new DBText{TextString="BẢN VẼ HÌNH HỌC",Position=new Point3d(l+h,b+h,0),Height=h};
      AddDraftEntity(db,tr,ms,title,fl,ids,ref n,ref extents);
     }
     stage="ghi tiến độ / commit giao dịch";if(officeStage!="")WriteOfficeStage(db,tr,officeStage,ids);tr.Commit();committed=true;if(libraryInserts>0&&report!=null)report("Thư viện: "+libraryInserts+" INSERT, "+libraryDefinitions.Count+" định nghĩa mới dùng chung.");if(doorInserts>0&&report!=null)report("Block cửa: "+doorInserts+" INSERT, "+doorDefinitions.Count+" định nghĩa mới dùng chung trong kế hoạch.");
    }
    stage="đọc lại đối tượng";
    using(var verify=doc.Database.TransactionManager.StartTransaction()){
     foreach(var id in ids){
      if(id.IsNull||id.IsErased)throw new WinException("ObjectId không còn hợp lệ.");
      var ent=verify.GetObject(id,OpenMode.ForRead) as Entity;
      if(ent==null||ent.OwnerId!=modelId)throw new WinException("Đối tượng không nằm trong ModelSpace.");
      handles.Add(ent.Handle.ToString());
     }
     verify.Commit();
    }
    note="Đã vẽ và đọc lại "+handles.Count+"/"+n+" đối tượng (gồm phần trình bày). Handle: "+String.Join(", ",handles.ToArray())+". DWG chưa tự lưu.";
    if(data.ContainsKey("office_stage"))note+=" Giai đoạn "+Convert.ToString(data["office_stage"])+" đã ghi trong Model. Lưu DWG; nhập lại lệnh triển khai để kiểm tra bước tiếp theo.";
    if(layoutOn){try{if(!extents.HasValue)throw new WinException("Thiếu vùng bao Model.");note+=" "+CreatePrintLayout(doc,extents.Value,scale,paper);}catch(WinException e){note+=" Model đã vẽ; Layout chưa hoàn thành: "+e.Message;}}
    try{if(zoom&&extents.HasValue)FitNewObjects(doc,extents.Value);doc.Editor.Regen();}catch(WinException){note+=" Không tự zoom được; dùng ZOOM Extents.";}
   }catch(WinException e){
    var cadError=e as Autodesk.AutoCAD.Runtime.Exception;
    string code=cadError!=null?cadError.ErrorStatus.ToString():e.GetType().Name;
    note=committed?"Đã commit "+n+" đối tượng, lỗi ở bước "+stage+" ["+code+"]: "+e.Message+". Kiểm tra DWG, không vẽ lại ngay.":"Không vẽ được ở bước "+stage+" ["+code+"]: "+e.Message+". Giao dịch chưa commit.";
   }
   if(report!=null)report(note);
   doc.Editor.WriteMessage("\nHNL AI: "+note);
  }
 }
 // BEGIN HNL_NATIVE_PLAN_PREFLIGHT
 public static class NativePlanPreflight {
  static System.Exception Bad(int index,string reason){return new ArgumentException("Đối tượng "+index+": "+reason+". Chưa ghi bản vẽ.");}
  static double Number(object v,int i,double max=1e9){
   if(!(v is double||v is float||v is decimal||v is int||v is long||v is uint||v is ulong||v is short||v is ushort||v is byte||v is sbyte))throw Bad(i,"Giá trị không phải số");
   double n=Convert.ToDouble(v,System.Globalization.CultureInfo.InvariantCulture);
   if(Double.IsNaN(n)||Double.IsInfinity(n)||Math.Abs(n)>max)throw Bad(i,"Số ngoài phạm vi");return n;
  }
  static object Get(Dictionary<string,object> s,string name,int i){object v;if(!s.TryGetValue(name,out v)||v==null)throw Bad(i,"Thiếu trường "+name);return v;}
  static double[] Point(object v,int i,double max=1e9){
   var a=v as System.Collections.IList;if(a==null||a.Count!=2)throw Bad(i,"Tọa độ cần hai số");
   return new[]{Number(a[0],i,max),Number(a[1],i,max)};
  }
  static bool Same(double[] a,double[] b){return a[0]==b[0]&&a[1]==b[1];}
  static double Positive(object v,int i){double n=Number(v,i);if(n<=0)throw Bad(i,"Kích thước phải lớn hơn 0");return n;}
  static void TextValue(object v,int i,bool multiline){
   string s=v as string;
   if(String.IsNullOrWhiteSpace(s)||System.Text.Encoding.UTF8.GetByteCount(s)>1000||s.IndexOf('\0')>=0||(!multiline&&(s.IndexOf('\r')>=0||s.IndexOf('\n')>=0))||(multiline&&s.Contains("%<")))throw Bad(i,"Nội dung chữ không hợp lệ");
  }
  public static void Validate(Dictionary<string,object> plan){
   object raw;
   if(plan==null||!plan.TryGetValue("shapes",out raw)||plan.ContainsKey("message"))throw Bad(0,"Thiếu danh sách hình");
   var items=raw as System.Collections.IList;if(items==null||items.Count<1||items.Count>512)throw Bad(0,"Số đối tượng ngoài phạm vi");
   object meta;
   if(plan.TryGetValue("layer",out meta)){string layer=meta as string;if(String.IsNullOrWhiteSpace(layer)||System.Text.Encoding.UTF8.GetByteCount(layer)>255||layer.IndexOfAny(new[]{'\0','\r','\n'})>=0)throw Bad(0,"Layer không hợp lệ");}
   if(plan.TryGetValue("office_stage",out meta)&&(!(meta is string)||((string)meta!="A01"&&(string)meta!="C01")))throw Bad(0,"Giai đoạn không hợp lệ");
   int total=0;
   for(int j=0;j<items.Count;j++){
    int i=j+1;var s=items[j] as Dictionary<string,object>;if(s==null)throw Bad(i,"Dữ liệu không phải đối tượng");
    string kind=Get(s,"kind",i) as string;
    if(s.TryGetValue("role",out meta)&&!(meta is string))throw Bad(i,"Vai trò không hợp lệ");
    switch(kind){
     case "line":case "rectangle":case "dim":{
      var a=Point(Get(s,"start",i),i);var b=Point(Get(s,"end",i),i);
      if(Same(a,b)||kind=="rectangle"&&(a[0]==b[0]||a[1]==b[1]))throw Bad(i,"Hình suy biến");
      if(kind=="dim"){var d=Point(Get(s,"position",i),i);double dx=b[0]-a[0],dy=b[1]-a[1];double offset=Math.Abs((d[0]-a[0])*dy-(d[1]-a[1])*dx)/Math.Sqrt(dx*dx+dy*dy);if(offset<=1e-8)throw Bad(i,"DIM không có khoảng cách");}
      total+=3;break;
     }
     case "circle":case "arc":{
      var c=Point(Get(s,"center",i),i);double radius=Positive(Get(s,"radius",i),i);
      if(Math.Abs(c[0])+radius>1e9||Math.Abs(c[1])+radius>1e9)throw Bad(i,"Đường tròn hoặc cung tròn ngoài phạm vi");
      if(kind=="arc"){double a=Number(Get(s,"start_angle",i),i),w=Number(Get(s,"sweep",i),i);if(a<0||a>=360||w<=0||w>=360)throw Bad(i,"Cung tròn không hợp lệ");}
      total+=3;break;
     }
     case "text":case "mtext":{
      var pos=Point(Get(s,"position",i),i);Positive(Get(s,"height",i),i);TextValue(Get(s,"text",i),i,kind=="mtext");
      if(kind=="mtext"&&Math.Abs(pos[0])+Positive(Get(s,"width",i),i)>1e9)throw Bad(i,"Chiều rộng MTEXT ngoài phạm vi");
      total+=3;break;
     }
     case "polyline":{
      var pts=Get(s,"points",i) as System.Collections.IList;object closed=Get(s,"closed",i);
      if(!(closed is bool)||pts==null||pts.Count<2||pts.Count>500||((bool)closed&&pts.Count<3))throw Bad(i,"Đa tuyến không hợp lệ");
      double[] first=null,previous=null;
      foreach(object v in pts){var pt=Point(v,i);if(previous!=null&&Same(previous,pt))throw Bad(i,"Đỉnh trùng liên tiếp");if(first==null)first=pt;previous=pt;}
      if((bool)closed&&Same(first,previous))throw Bad(i,"Đỉnh đóng trùng");total+=pts.Count;break;
     }
     case "library_block":{
      string id=Get(s,"id",i) as string;
      if(id==null||!System.Text.RegularExpressions.Regex.IsMatch(id,@"\A(toilet[123]|lavabo[123]|breakline|frame_a1)\z"))throw Bad(i,"Mã block không hợp lệ");
      var origin=Point(Get(s,"position",i),i);double scale=Number(Get(s,"scale",i),i),angle=Number(Get(s,"rotation",i),i);
      if((scale!=1&&scale!=.001)||angle<0||angle>=360)throw Bad(i,"Biến đổi block không hợp lệ");
      var paths=Get(s,"paths",i) as System.Collections.IList;if(paths==null||paths.Count<1||paths.Count>160)throw Bad(i,"Danh sách nét block không hợp lệ");
      int vertices=0;double a=angle*Math.PI/180,co=Math.Cos(a),si=Math.Sin(a);
      foreach(object path in paths){
       var pts=path as System.Collections.IList;if(pts==null||pts.Count<2||pts.Count>500||(vertices+=pts.Count)>5000)throw Bad(i,"Block vượt ngân sách đỉnh");
       double[] prev=null;foreach(object v in pts){var pt=Point(v,i,10000);if(prev!=null&&Same(prev,pt))throw Bad(i,"Đỉnh block trùng");prev=pt;
        double x=origin[0]+scale*(pt[0]*co-pt[1]*si),y=origin[1]+scale*(pt[0]*si+pt[1]*co);if(Math.Abs(x)>1e9||Math.Abs(y)>1e9)throw Bad(i,"Block ngoài phạm vi");}
      }
      total+=vertices;break;
     }
     default:throw Bad(i,"Loại hình chưa hỗ trợ");
    }
    if(total>15000)throw Bad(i,"Vượt ngân sách đỉnh của kế hoạch");
   }
  }
 }
// END HNL_NATIVE_PLAN_PREFLIGHT
// BEGIN HNL_WORKER_REPLY_GUARD
 public static class WorkerReplyGuard {
  // Same character budget as the existing JSON serializer, enforced during reading.
  public const int MaxChars=2097152;
  public static async Task<string> ReadBoundedAsync(TextReader reader,int limit){
   if(reader==null||limit<1||limit>MaxChars)throw new ArgumentException("Invalid reply read limit.");
   var output=new StringBuilder(Math.Min(8192,limit));var buffer=new char[4096];
   while(true){
    int remaining=limit-output.Length;
    int count=await reader.ReadAsync(buffer,0,Math.Min(buffer.Length,remaining+1)).ConfigureAwait(false);
    if(count==0)return output.ToString();
    if(count>remaining)throw new InvalidDataException("Phản hồi AI Engine vượt giới hạn. Chưa tạo kế hoạch.");
    output.Append(buffer,0,count);
   }
  }
  static InvalidDataException Bad(){return new InvalidDataException("Phản hồi AI Engine không đúng cấu trúc. Chưa thực hiện thay đổi.");}
  public static Dictionary<string,object> Parse(string raw,string action){
   if(String.IsNullOrWhiteSpace(raw)||raw.Length>MaxChars)throw Bad();
   Dictionary<string,object> reply;
   try{reply=new JavaScriptSerializer{MaxJsonLength=MaxChars,RecursionLimit=64}.Deserialize<Dictionary<string,object>>(raw);}
   catch(ArgumentException){throw Bad();}catch(InvalidOperationException){throw Bad();}
   object value,okValue;
   if(reply==null||!reply.TryGetValue("version",out value)||!(value is string)||((string)value)!="0.4.6-test")
    throw new InvalidDataException("AI Engine khác phiên bản hoặc không có thông tin phiên bản. Kiểm tra bản cài và nhật ký bảo mật.");
   if(!reply.TryGetValue("ok",out okValue)||!(okValue is bool))throw Bad();
   if(!(bool)okValue){
    string message=reply.TryGetValue("error",out value)?value as string:null;
    if(String.IsNullOrWhiteSpace(message)||message.Length>2048)throw Bad();
    foreach(char ch in message)if(Char.IsControl(ch)&&ch!='\r'&&ch!='\n'&&ch!='\t')throw Bad();
    throw new InvalidOperationException(message);
   }
   if(reply.ContainsKey("error"))throw Bad();
   if(reply.TryGetValue("provider_verified",out value)&&!(value is bool))throw Bad();
   if(!reply.TryGetValue("result",out value)||value==null)throw Bad();
   if(action=="models"){
    var items=value as System.Collections.IList;
    if(items==null||items.Count>5000)throw Bad();
    foreach(object item in items){string id=item as string;if(String.IsNullOrWhiteSpace(id)||id.Length>512)throw Bad();}
    object meta;
    if(reply.TryGetValue("model_source",out meta)&&(!(meta is string)||((string)meta).Length>32))throw Bad();
    if(reply.TryGetValue("model_notice",out meta)&&(!(meta is string)||((string)meta).Length>2048))throw Bad();
   }else if(action=="probe"){
    var result=value as Dictionary<string,object>;object verified;
    if(result==null||!result.TryGetValue("verified",out verified)||!(verified is bool)||!(bool)verified)throw Bad();
   }else if(action=="desktop_status"){
    string status=value as string;if(String.IsNullOrWhiteSpace(status)||status.Length>65536)throw Bad();
   }else if(action=="plan"){
    var result=value as Dictionary<string,object>;if(result==null)throw Bad();
    bool message=result.ContainsKey("message"),shapes=result.ContainsKey("shapes");
    if(message==shapes)throw Bad();
    if(message){string msg=result["message"] as string;if(result.Count!=1||String.IsNullOrWhiteSpace(msg)||msg.Length>4000)throw Bad();}
    else{
     var items=result["shapes"] as System.Collections.IList;
     if(items==null||items.Count<1||items.Count>512)throw Bad();
     foreach(object item in items){
      var shape=item as Dictionary<string,object>;object kind;
      if(shape==null||!shape.TryGetValue("kind",out kind)||!(kind is string)||String.IsNullOrWhiteSpace((string)kind)||((string)kind).Length>64)throw Bad();
     }
     // Structural gate only; existing geometry validation and revision/confirmation remain mandatory.
    }
   }else throw Bad();
   return reply;
  }
 }
// END HNL_WORKER_REPLY_GUARD
// BEGIN HNL_WORKER_PIPE
 public static class WorkerPipe {
  static void Stop(Process p){try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}
  public static string Run(ProcessStartInfo psi,byte[] data,int limitMs,System.Threading.CancellationToken token){
   token.ThrowIfCancellationRequested();
   using(var timeout=new System.Threading.CancellationTokenSource())
   using(var linked=System.Threading.CancellationTokenSource.CreateLinkedTokenSource(token,timeout.Token)){
    timeout.CancelAfter(limitMs);
    using(var p=Process.Start(psi)){
     if(p==null)throw new InvalidOperationException("Không khởi động được AI Engine.");
     using(linked.Token.Register(()=>Stop(p))){
      try{
       var read=WorkerReplyGuard.ReadBoundedAsync(p.StandardOutput,WorkerReplyGuard.MaxChars);
       p.StandardInput.BaseStream.Write(data,0,data.Length);p.StandardInput.Close();
       while(!p.WaitForExit(100)){linked.Token.ThrowIfCancellationRequested();if(read.IsFaulted)read.GetAwaiter().GetResult();}
       while(!read.IsCompleted){linked.Token.ThrowIfCancellationRequested();System.Threading.Thread.Sleep(20);}
       linked.Token.ThrowIfCancellationRequested();
       if(p.ExitCode!=0)throw new InvalidOperationException("AI Engine không phản hồi hợp lệ.");
       return read.GetAwaiter().GetResult();
      }catch(System.Exception){
       Stop(p);
       token.ThrowIfCancellationRequested();
       if(timeout.IsCancellationRequested)throw new TimeoutException("AI quá thời gian chờ. Thử model nhanh hơn hoặc chia yêu cầu nhỏ.");
       throw;
      }
     }
    }
   }
  }
 }
// END HNL_WORKER_PIPE
// BEGIN HNL_CHAT_MEMORY
 public sealed class ChatMemory {
  readonly Queue<Dictionary<string,string>> turns=new Queue<Dictionary<string,string>>();int total;
  static readonly Encoding StrictUtf8=new UTF8Encoding(false,true);
  static int Size(Dictionary<string,string> t){return StrictUtf8.GetByteCount(t["User"])+StrictUtf8.GetByteCount(t["Assistant"]);}
  public void Add(string user,string assistant){
   if(String.IsNullOrWhiteSpace(user)||String.IsNullOrWhiteSpace(assistant))return;
   // Engine rejects NUL and invalid UTF-8. Do not retain an older misleading pair
   // if the latest complete turn cannot be safely represented within the budget.
   if(user.Length>12000||assistant.Length>12000||user.IndexOf('\0')>=0||assistant.IndexOf('\0')>=0){Clear();return;}
   var t=new Dictionary<string,string>{{"User",user},{"Assistant",assistant}};int n;
   try{n=Size(t);}catch(EncoderFallbackException){Clear();return;}
   if(n>12000){Clear();return;}turns.Enqueue(t);total+=n;
   while(turns.Count>5||total>12000)total-=Size(turns.Dequeue());
  }
  public Dictionary<string,string>[] Snapshot(){
   var copy=new List<Dictionary<string,string>>(turns.Count);
   foreach(var turn in turns)copy.Add(new Dictionary<string,string>(turn,StringComparer.Ordinal));
   return copy.ToArray();
  }
  public void Clear(){turns.Clear();total=0;}
 }
// END HNL_CHAT_MEMORY
// BEGIN HNL_SESSION_FEED
 public sealed class SessionFeed : RichTextBox {
  sealed class Entry {public string Title,Message;public bool User;public int Cost;}
  readonly Queue<Entry> entries=new Queue<Entry>();
  int totalCost;
  const int FeedBudget=36000,EntryLimit=100;
  public SessionFeed(){ReadOnly=true;DetectUrls=false;WordWrap=true;ScrollBars=RichTextBoxScrollBars.Vertical;BackColor=Color.FromArgb(23,30,40);ForeColor=Color.FromArgb(241,245,249);BorderStyle=BorderStyle.FixedSingle;HideSelection=false;}
  static string Clean(string value,int limit){
   string s=(value??"").Replace("\r\n","\n").Replace('\r','\n').Replace("\0","");
   if(s.Length>limit){int end=limit;if(Char.IsHighSurrogate(s[end-1]))end--;s=s.Substring(0,end)+"…";}return s;
  }
  static int NativeCost(string s){int n=s.Length;foreach(char ch in s)if(ch=='\n')n++;return n;}
  void PaintEntry(Entry e){
   Select(TextLength,0);SelectionColor=e.User?Color.FromArgb(250,204,21):Color.FromArgb(56,189,248);SelectedText=e.Title+Environment.NewLine;
   SelectionColor=ForeColor;SelectedText=e.Message+Environment.NewLine+Environment.NewLine;
  }
  public new void Clear(){entries.Clear();totalCost=0;base.Clear();}
  public void AppendEntry(string title,string message,bool user){
   if(String.IsNullOrWhiteSpace(message))return;
   var entry=new Entry{Title=Clean(title,128),Message=Clean(message,12000),User=user};
   entry.Cost=NativeCost(entry.Title)+NativeCost(entry.Message)+6;
   entries.Enqueue(entry);totalCost+=entry.Cost;
   bool rebuild=false;
   while(totalCost>FeedBudget||entries.Count>EntryLimit){totalCost-=entries.Dequeue().Cost;rebuild=true;}
   if(rebuild){base.Clear();foreach(var e in entries)PaintEntry(e);}else PaintEntry(entry);
   Select(TextLength,0);SelectionColor=ForeColor;ScrollToCaret();
  }
 }
 public static class ModelFilter {
  public static List<string> Match(IEnumerable<string> models,string query){
   var result=new List<string>();var seen=new HashSet<string>(StringComparer.Ordinal);string q=(query??"").Trim();
   foreach(string name in models)if(!String.IsNullOrWhiteSpace(name)&&name.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0&&seen.Add(name))result.Add(name);
   return result;
  }
 }
// END HNL_SESSION_FEED
// BEGIN HNL_CONTRAST_BUTTON
 // Locally painted glass-like surfaces. No WS_EX_LAYERED, DWM or backdrop capture.
 public static class RoundedSurface {
  public const float CardDiameter=12f,ButtonDiameter=10f;
  // Compose the real parent background under antialiased curves. Do not use
  // a binary HWND region: it removes partially covered edge pixels.
  public static void PaintParent(Control child,PaintEventArgs e,Color fallback,Action<Control,PaintEventArgs> paint){
   Control parent=child.Parent;
   if(parent==null){e.Graphics.Clear(fallback);return;}
   var state=e.Graphics.Save();
   try{
    e.Graphics.Clear(parent.BackColor);
    e.Graphics.TranslateTransform(-child.Left,-child.Top);
    using(var pe=new PaintEventArgs(e.Graphics,new Rectangle(child.Left,child.Top,child.Width,child.Height)))paint(parent,pe);
   }finally{e.Graphics.Restore(state);}
  }
 }
 public sealed class GlassCard : TableLayoutPanel {
  public GlassCard(){DoubleBuffered=true;ResizeRedraw=true;}
  protected override void OnPaintBackground(PaintEventArgs e){
   var g=e.Graphics;RoundedSurface.PaintParent(this,e,Color.FromArgb(22,27,34),InvokePaintBackground);
   if(Width<3||Height<3)return;
   float w=Width-1,h=Height-1,d=Math.Min(Math.Min(w,h),RoundedSurface.CardDiameter*g.DpiX/96f);
   var old=g.SmoothingMode;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   using(var p=new System.Drawing.Drawing2D.GraphicsPath())using(var b=new System.Drawing.Drawing2D.LinearGradientBrush(ClientRectangle,Color.FromArgb(46,55,67),BackColor,90f))using(var edge=new Pen(Color.FromArgb(67,82,99))){
    p.AddArc(0,0,d,d,180,90);p.AddArc(w-d,0,d,d,270,90);p.AddArc(w-d,h-d,d,d,0,90);p.AddArc(0,h-d,d,d,90,90);p.CloseFigure();g.FillPath(b,p);g.DrawPath(edge,p);
   }
   g.SmoothingMode=old;
  }
 }
 // Dedicated header spacing; WinForms scales these logical dimensions with DPI.
 // Explicit row sizing prevents AutoSize feedback between nested tables in AutoCAD docking.
 public static class GlassPaletteLayout {
  public static void Configure(TableLayoutPanel root){
   root.RowCount=4;root.RowStyles.Clear();
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,52));
   root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,10));
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,234));
  }
  public static int ClampComposerHeight(int available,int desired,int minComposer,int minChat){
   available=Math.Max(0,available);
   int lower=Math.Min(available,Math.Max(0,minComposer));
   int upper=Math.Max(lower,available-Math.Max(0,minChat));
   return Math.Max(lower,Math.Min(upper,desired));
  }
  static int Pixels(Control c,int logical){return Math.Max(1,(int)Math.Round(logical*c.DeviceDpi/96.0));}
  public static void BindResize(TableLayoutPanel root,GlassResizeGrip grip){
   int preferred=234;
   Action apply=()=>{
    int available=root.ClientSize.Height-root.Padding.Vertical-(int)root.RowStyles[0].Height-(int)root.RowStyles[2].Height;
    int h=ClampComposerHeight(available,Pixels(root,preferred),Pixels(root,156),Pixels(root,88));
    if(Math.Abs(root.RowStyles[3].Height-h)>0.5f)root.RowStyles[3].Height=h;
   };
   grip.ResizeRequested+=delta=>{
    preferred=Math.Max(156,(int)Math.Round((root.RowStyles[3].Height+delta)*96.0/root.DeviceDpi));
    apply();
    preferred=Math.Max(156,(int)Math.Round(root.RowStyles[3].Height*96.0/root.DeviceDpi));
   };
   grip.ResetRequested+=()=>{preferred=234;apply();};
   root.SizeChanged+=(s,e)=>apply();root.DpiChangedAfterParent+=(s,e)=>apply();
   root.HandleCreated+=(s,e)=>apply();apply();
  }
  public static void ConfigureRequest(TableLayoutPanel request,TextBox text){
   int row=request.GetRow(text);request.RowStyles[row].SizeType=SizeType.Percent;request.RowStyles[row].Height=100;
   text.Dock=DockStyle.Fill;text.MinimumSize=new Size(0,44);
  }
  public static void ConfigureComposer(TableLayoutPanel composer){
   composer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   composer.RowStyles.Clear();
   composer.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   composer.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
  }
  public static void ConfigureSettings(TableLayoutPanel shell){
   shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   shell.RowStyles.Clear();
   shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   shell.RowStyles.Add(new RowStyle(SizeType.Absolute,40));
  }
 }
 // R37 adjustable splitter, local paint only; no host command or DWG state.
 public sealed class GlassResizeGrip : Control {
  public event Action<int> ResizeRequested;
  public event Action ResetRequested;
  bool dragging,hover;int lastY;
  public GlassResizeGrip(){Cursor=Cursors.HSplit;TabStop=true;SetStyle(ControlStyles.Selectable|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);}
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;Focus();dragging=true;lastY=PointToScreen(e.Location).Y;Capture=true;Invalidate();
  }
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);if(!dragging)return;
   int y=PointToScreen(e.Location).Y,delta=lastY-y;lastY=y;
   if(delta!=0&&ResizeRequested!=null)ResizeRequested(delta);
  }
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);dragging=false;Capture=false;Invalidate();}
  protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture){dragging=false;Invalidate();}}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
  protected override void OnMouseDoubleClick(MouseEventArgs e){base.OnMouseDoubleClick(e);if(e.Button==MouseButtons.Left){dragging=false;Capture=false;if(ResetRequested!=null)ResetRequested();}}
  protected override bool IsInputKey(Keys keyData){var k=keyData&Keys.KeyCode;return k==Keys.Up||k==Keys.Down||k==Keys.Home||base.IsInputKey(keyData);}
  protected override void OnKeyDown(KeyEventArgs e){
   base.OnKeyDown(e);int step=Math.Max(1,(int)Math.Round(12*DeviceDpi/96.0));
   if(e.KeyCode==Keys.Up){if(ResizeRequested!=null)ResizeRequested(step);e.Handled=true;}
   else if(e.KeyCode==Keys.Down){if(ResizeRequested!=null)ResizeRequested(-step);e.Handled=true;}
   else if(e.KeyCode==Keys.Home){if(ResetRequested!=null)ResetRequested();e.Handled=true;}
  }
  protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
  protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);int w=Math.Min(42,Math.Max(0,Width-4));if(w<2||Height<2)return;
   using(var pen=new Pen(hover||dragging||Focused?Color.FromArgb(125,211,252):Color.FromArgb(100,119,140),2f)){
    pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;e.Graphics.DrawLine(pen,(Width-w)/2,Height/2,(Width+w)/2,Height/2);
   }
  }
 }
 // R38: explicit user-triggered Windows voice typing. No audio capture,
 // no arbitrary key sequences, no model-driven input. Win+H only, guarded focus.
 internal static class VoiceTyping {
  internal const ushort WinKey=0x5B,HKey=0x48;
  const uint KeyboardType=1,ExtendedKey=1,KeyUp=2;
  [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
  internal struct KeyboardInput {public ushort Vk,Scan;public uint Flags,Time;public UIntPtr Extra;}
  [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
  internal struct MouseInput {public int X,Y;public uint Data,Flags,Time;public UIntPtr Extra;}
  [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
  internal struct HardwareInput {public uint Message;public ushort Low,High;}
  [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
  internal struct InputUnion {
   [System.Runtime.InteropServices.FieldOffset(0)]public KeyboardInput Keyboard;
   [System.Runtime.InteropServices.FieldOffset(0)]public MouseInput Mouse;
   [System.Runtime.InteropServices.FieldOffset(0)]public HardwareInput Hardware;
  }
  [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
  internal struct NativeInput {public uint Type;public InputUnion Value;}
  [System.Runtime.InteropServices.DllImport("user32.dll",SetLastError=true)]
  static extern uint SendInput(uint count,NativeInput[] inputs,int size);
  [System.Runtime.InteropServices.DllImport("user32.dll")]
  static extern IntPtr GetFocus();
  [System.Runtime.InteropServices.DllImport("user32.dll")]
  static extern IntPtr GetForegroundWindow();
  [System.Runtime.InteropServices.DllImport("user32.dll")]
  static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
  [System.Runtime.InteropServices.DllImport("user32.dll")]
  static extern short GetAsyncKeyState(int key);
  internal static bool EnterSends(bool dictation,bool enter,bool shift,bool ctrl,bool alt){return !dictation&&enter&&!shift&&!ctrl&&!alt;}
  internal static bool CanLaunch(bool focused,bool ownForeground,bool heldKey){return focused&&ownForeground&&!heldKey;}
  static NativeInput Key(ushort key,bool up){
   var input=new NativeInput{Type=KeyboardType};
   input.Value.Keyboard=new KeyboardInput{Vk=key,Flags=(key==WinKey?ExtendedKey:0u)|(up?KeyUp:0u)};
   return input;
  }
  internal static NativeInput[] Chord(){return new[]{Key(WinKey,false),Key(HKey,false),Key(HKey,true),Key(WinKey,true)};}
  internal static NativeInput[] ReleasePartial(uint sent){
   if(sent==2)return new[]{Key(HKey,true),Key(WinKey,true)};
   if(sent==1||sent==3)return new[]{Key(WinKey,true)};
   return new NativeInput[0];
  }
  static bool Held(){foreach(int key in new[]{0x10,0x11,0x12,0x5B,0x5C,0x48})if((GetAsyncKeyState(key)&0x8000)!=0)return true;return false;}
  internal static bool TryOpen(TextBox text){
   if(text==null||text.IsDisposed||!text.IsHandleCreated||text.ReadOnly||!text.Enabled||!text.Visible)return false;
   uint owner;IntPtr foreground=GetForegroundWindow();
   if(foreground==IntPtr.Zero||GetWindowThreadProcessId(foreground,out owner)==0)return false;
   uint process;using(var current=System.Diagnostics.Process.GetCurrentProcess())process=(uint)current.Id;
   if(!CanLaunch(text.Focused&&GetFocus()==text.Handle,owner==process,Held()))return false;
   int size=System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeInput));
   if(size!=(IntPtr.Size==8?40:28))return false;
   var chord=Chord();uint sent=SendInput((uint)chord.Length,chord,size);
   if(sent==(uint)chord.Length)return true;
   // Release only the keys we may have inserted; never retry the launch.
   var release=ReleasePartial(sent);if(release.Length>0)SendInput((uint)release.Length,release,size);
   return false;
  }
 }
 // R40 one-shot playback ticket, UI thread only. A context change invalidates
 // pending playback even if the original document becomes active again.
 internal sealed class VoiceTurnGate {
  long epoch;bool armed;
  internal static bool CanSubmit(bool sameContext,bool stableText,bool confirmed){return sameContext&&stableText&&confirmed;}
  internal long Arm(bool enabled){Invalidate();armed=enabled;return enabled?epoch:0;}
  internal void Invalidate(){unchecked{epoch++;if(epoch==0)epoch++;}armed=false;}
  internal bool Take(long ticket,bool eligible){
   if(!armed||ticket==0||ticket!=epoch)return false;
   armed=false;return eligible;
  }
 }
 // R39 read-only local speech. No SSML, external URL, audio file or AI request.
 internal static class ReadAloudText {
  internal const int MaxChars=1600;
  internal static bool Vietnamese(string language){return String.Equals(language,"vi",StringComparison.OrdinalIgnoreCase)||(language!=null&&language.StartsWith("vi-",StringComparison.OrdinalIgnoreCase));}
  // BEGIN HNL_READ_TEXT_PREPARE
  internal static string Prepare(string input){
   if(String.IsNullOrWhiteSpace(input))return "";
   var b=new System.Text.StringBuilder(Math.Min(input.Length,MaxChars));bool clipped=false;
   for(int i=0;i<input.Length;i++){
    char ch=input[i];
    if(Char.IsHighSurrogate(ch)){
     if(i+1>=input.Length||!Char.IsLowSurrogate(input[i+1]))continue;
     if(b.Length>MaxChars-2){clipped=true;break;}
     b.Append(ch);b.Append(input[++i]);continue;
    }
    if(Char.IsLowSurrogate(ch)||(Char.IsControl(ch)&&!Char.IsWhiteSpace(ch)))continue;
    if(b.Length>=MaxChars){clipped=true;break;}
    b.Append(Char.IsWhiteSpace(ch)?' ':ch);
   }
   string text=b.ToString().Trim();
   return text.Length==0?"":text+(clipped?" … Phần còn lại xem trong hội thoại.":"");
  }
  // END HNL_READ_TEXT_PREPARE
  internal const string OneCoreScript=@"$ErrorActionPreference='Stop'
try {
  $mode=[Console]::ReadLine()
  if($mode -ne 'probe' -and $mode -ne 'speak'){throw 'mode'}
  Add-Type -AssemblyName System.Runtime.WindowsRuntime
  $null=[Windows.Media.SpeechSynthesis.SpeechSynthesizer,Windows.Media.SpeechSynthesis,ContentType=WindowsRuntime]
  $null=[Windows.Media.SpeechSynthesis.SpeechSynthesisStream,Windows.Media.SpeechSynthesis,ContentType=WindowsRuntime]
  $voice=[Windows.Media.SpeechSynthesis.SpeechSynthesizer]::AllVoices | Where-Object {$_.Language -eq 'vi' -or $_.Language -like 'vi-*'} | Select-Object -First 1
  if($null -eq $voice){[Console]::WriteLine('NO_VI');exit 0}
  if($mode -eq 'probe'){[Console]::WriteLine('AVAILABLE');exit 0}
  $encoded=[Console]::ReadLine()
  if([string]::IsNullOrWhiteSpace($encoded) -or $encoded.Length -gt 10000){throw 'text length'}
  $text=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($encoded))
  if($text.Length -gt 1650){throw 'text length'}
  $synth=New-Object Windows.Media.SpeechSynthesis.SpeechSynthesizer
  try {
    $synth.Voice=$voice
    $asTask=[System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {$_.Name -eq 'AsTask' -and $_.IsGenericMethodDefinition -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name.StartsWith('IAsyncOperation')} | Select-Object -First 1
    if($null -eq $asTask){throw 'WinRT async'}
    $op=$synth.SynthesizeTextToStreamAsync($text)
    $task=$asTask.MakeGenericMethod([Windows.Media.SpeechSynthesis.SpeechSynthesisStream]).Invoke($null,@($op))
    if(-not $task.Wait(30000)){throw 'synthesis timeout'}
    $stream=$task.Result
    try {
      $input=$stream.GetInputStreamAt(0)
      $managed=[System.IO.WindowsRuntimeStreamExtensions]::AsStreamForRead($input)
      try{
        $memory=New-Object System.IO.MemoryStream
        try {
          $managed.CopyTo($memory);if($memory.Length -lt 44 -or $memory.Length -gt 33554432){throw 'audio length'}
          $memory.Position=0
          $player=New-Object System.Media.SoundPlayer($memory)
          try{$player.Load();$player.PlaySync()}finally{$player.Dispose()}
        }finally{$memory.Dispose()}
      }finally{$managed.Dispose()}
    }finally{$stream.Dispose()}
  }finally{$synth.Dispose()}
  [Console]::WriteLine('OK')
}catch{[Console]::WriteLine('FAILED');exit 1}
";
  internal static string OneCore(string text,bool probe,System.Threading.CancellationToken cancel){
   cancel.ThrowIfCancellationRequested();
   string shell=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"WindowsPowerShell","v1.0","powershell.exe");
   if(!System.IO.File.Exists(shell))return "FAILED";
   string code=Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(OneCoreScript));
   var psi=new System.Diagnostics.ProcessStartInfo(shell,"-NoLogo -NoProfile -NonInteractive -EncodedCommand "+code){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.UTF8};
   using(var process=System.Diagnostics.Process.Start(psi)){
    if(process==null)return "FAILED";
    var output=process.StandardOutput.ReadToEndAsync();var errors=process.StandardError.ReadToEndAsync();
    try{
     process.StandardInput.WriteLine(probe?"probe":"speak");
     if(!probe)process.StandardInput.WriteLine(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text)));
     process.StandardInput.Close();
     var clock=System.Diagnostics.Stopwatch.StartNew();
     while(!process.WaitForExit(80)){cancel.ThrowIfCancellationRequested();if(clock.Elapsed.TotalSeconds>(probe?15:240))return "FAILED";}
     cancel.ThrowIfCancellationRequested();
     if(!output.Wait(2000)||!errors.Wait(2000)||process.ExitCode!=0)return "FAILED";
     string value=output.Result.Trim();
     return value=="OK"||value=="AVAILABLE"||value=="NO_VI"?value:"FAILED";
    }finally{if(!process.HasExited){try{process.Kill();}catch(System.InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}}
   }
  }
  internal static string SpeakOneCore(string text,System.Threading.CancellationToken cancel){
   string result=OneCore(text,false,cancel);
   if(result=="OK")return "";
   if(result=="NO_VI")return "Windows chưa có giọng tiếng Việt. Cài giọng An (Vietnamese) trong Cài đặt Windows > Thời gian và ngôn ngữ > Giọng nói, rồi thử đọc lại.";
   return "Không phát được giọng Windows (OneCore). Kiểm tra giọng tiếng Việt, thiết bị âm thanh và quyền chạy PowerShell.";
  }
  internal static string Speak(string text,System.Threading.CancellationToken cancel){
   cancel.ThrowIfCancellationRequested();
   System.Speech.Synthesis.SpeechSynthesizer legacy=null;string name=null;
   try{legacy=new System.Speech.Synthesis.SpeechSynthesizer();
    foreach(var voice in legacy.GetInstalledVoices()){
     if(voice.Enabled&&Vietnamese(voice.VoiceInfo.Culture.Name)){name=voice.VoiceInfo.Name;break;}
    }
    if(name!=null)legacy.SelectVoice(name);
   }catch(System.Exception ex){if(ex is OperationCanceledException)throw;if(legacy!=null)legacy.Dispose();legacy=null;name=null;}
   if(name==null){if(legacy!=null)legacy.Dispose();return SpeakOneCore(text,cancel);}
   using(var synth=legacy){
    cancel.ThrowIfCancellationRequested();synth.Rate=0;synth.Volume=85;synth.SetOutputToDefaultAudioDevice();
    var completed=new System.Threading.Tasks.TaskCompletionSource<System.Speech.Synthesis.SpeakCompletedEventArgs>();
    EventHandler<System.Speech.Synthesis.SpeakCompletedEventArgs> handler=(s,e)=>completed.TrySetResult(e);
    synth.SpeakCompleted+=handler;
    try{
     cancel.ThrowIfCancellationRequested();
     synth.SpeakAsync(text);
     var watch=System.Diagnostics.Stopwatch.StartNew();
     while(!completed.Task.IsCompleted){
      if(cancel.WaitHandle.WaitOne(80)){synth.SpeakAsyncCancelAll();cancel.ThrowIfCancellationRequested();}
      if(watch.Elapsed.TotalSeconds>240){synth.SpeakAsyncCancelAll();return "Đã dừng đọc do giới hạn thời gian 4 phút.";}
     }
     cancel.ThrowIfCancellationRequested();
     var result=completed.Task.Result;
     if(result.Error!=null)throw new System.InvalidOperationException("Speech synthesis failed",result.Error);
     return result.Cancelled?"Đã dừng đọc.":"";
    }finally{synth.SpeakCompleted-=handler;}
   }
  }
 }
 // R36 compact attachment strip and bounded clipboard bitmap encoder.
 public static class AttachmentInput {
  public static void Arrange(TableLayoutPanel row,Control add,Label label,Control remove,Control voice=null,Control read=null){
   row.ColumnCount=3+(voice==null?0:1)+(read==null?0:1);row.RowCount=1;
   row.ColumnStyles.Clear();row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,34));
   if(voice!=null)row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,48));
   if(read!=null)row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,52));
   row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,30));
   row.RowStyles.Clear();row.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   add.Dock=DockStyle.Fill;remove.Dock=DockStyle.Fill;label.Dock=DockStyle.Fill;
   add.Margin=new Padding(0,1,3,1);remove.Margin=new Padding(3,1,0,1);label.Margin=new Padding(4,0,4,0);label.TextAlign=ContentAlignment.MiddleLeft;
   int labelCol=1;row.Controls.Add(add,0,0);
   if(voice!=null){voice.Dock=DockStyle.Fill;voice.Margin=new Padding(0,1,3,1);row.Controls.Add(voice,labelCol++,0);}
   if(read!=null){read.Dock=DockStyle.Fill;read.Margin=new Padding(0,1,3,1);row.Controls.Add(read,labelCol++,0);}
   row.Controls.Add(label,labelCol,0);row.Controls.Add(remove,labelCol+1,0);
  }
  public static bool HasPayload(System.Windows.Forms.IDataObject data){
   return data!=null&&(data.GetDataPresent(DataFormats.FileDrop,false)||data.GetDataPresent(DataFormats.Bitmap,true));
  }
  public static byte[] EncodePng(System.Drawing.Image image,out int width,out int height){
   if(image==null||image.Width<1||image.Height<1||image.Width>16000||image.Height>16000||(long)image.Width*image.Height>64000000L)throw new System.ArgumentException("Ảnh clipboard quá lớn hoặc không hợp lệ.");
   double scale=Math.Min(1.0,2400.0/Math.Max(image.Width,image.Height));
   width=height=0;
   for(int i=0;i<7;i++){
    width=Math.Max(1,(int)Math.Round(image.Width*scale));height=Math.Max(1,(int)Math.Round(image.Height*scale));
    using(var bitmap=new System.Drawing.Bitmap(width,height,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
    using(var g=System.Drawing.Graphics.FromImage(bitmap)){
     g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
     g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
     g.DrawImage(image,new System.Drawing.Rectangle(0,0,width,height),0,0,image.Width,image.Height,System.Drawing.GraphicsUnit.Pixel);
     using(var stream=new System.IO.MemoryStream()){
      bitmap.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
      if(stream.Length<=1048576)return stream.ToArray();
     }
    }
    scale*=0.7;
   }
   throw new System.InvalidOperationException("Không thể đưa ảnh clipboard về giới hạn 1 MB.");
  }
 }
 // R41 typed name filter. Never interpret arbitrary design/edit requests as read operations.
 public sealed class BlockNameQuery {
  public readonly bool Selected;
  public readonly string Term;
  readonly int mode; // 1 exact; 2 contains; 3 access-panel name candidates
  BlockNameQuery(int kind,string term,bool selected){mode=kind;Term=term;Selected=selected;}
  public bool Candidates{get{return mode==3;}}
  public static BlockNameQuery Parse(string text){
   if(String.IsNullOrWhiteSpace(text)||text.Length>300||text.IndexOfAny(new[]{'\r','\n',';'})>=0)return null;
   string q=System.Text.RegularExpressions.Regex.Replace(text.Trim(),@"[ \t]+"," ").TrimEnd(' ','.','?','!');
   foreach(string prefix in new[]{"hãy ","giúp tôi "})if(q.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))q=q.Substring(prefix.Length);
   var m=System.Text.RegularExpressions.Regex.Match(q,"^(?:thống kê|đếm|liệt kê) (?:số lượng )?block tên (chứa )?\"([^\"\\r\\n;]{1,128})\"( trong vùng chọn| vùng chọn| trong bản vẽ)?$",System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
   if(m.Success&&!String.IsNullOrWhiteSpace(m.Groups[2].Value)){
    string term=m.Groups[2].Value;
    foreach(char ch in term)if(Char.IsControl(ch))return null;
    return new BlockNameQuery(m.Groups[1].Success?2:1,term,m.Groups[3].Value.IndexOf("vùng chọn",StringComparison.OrdinalIgnoreCase)>=0);
   }
   q=q.ToLowerInvariant();
   bool selected=false;
   foreach(string suffix in new[]{" trong vùng chọn"," vùng chọn"," trong bản vẽ"," trong bản vẽ này"," hiện có trong bản vẽ"}){
    if(q.EndsWith(suffix,StringComparison.Ordinal)){selected=suffix.Contains("vùng chọn");q=q.Substring(0,q.Length-suffix.Length);break;}
   }
   foreach(string prefix in new[]{"thống kê số lượng các block ","thống kê số lượng block ","thống kê các block ","thống kê block ","đếm số lượng block ","đếm các block ","đếm block ","liệt kê các block ","liệt kê block ","có bao nhiêu block ","bản vẽ có bao nhiêu block "}){
    if(q.StartsWith(prefix,StringComparison.Ordinal)){
     string term=q.Substring(prefix.Length);
     if(term=="nắp thăm trần"||term=="cửa thăm trần"||term=="nắp thăm"||term=="cửa thăm"||term=="access panel"||term=="nap tham tran"||term=="cua tham tran")return new BlockNameQuery(3,term,selected);
     return null;
    }
   }
   return null;
  }
  static string NormalizeName(string name){
   var b=new System.Text.StringBuilder();bool space=true;
   foreach(char raw in (name??"").Normalize(System.Text.NormalizationForm.FormD)){
    if(System.Globalization.CharUnicodeInfo.GetUnicodeCategory(raw)==System.Globalization.UnicodeCategory.NonSpacingMark)continue;
    char ch=Char.ToLowerInvariant(raw);if(ch=='đ')ch='d';
    if(Char.IsLetterOrDigit(ch)){b.Append(ch);space=false;}
    else if(!space){b.Append(' ');space=true;}
   }
   return b.ToString().Trim();
  }
  public bool Matches(string actual){
   if(actual==null)return false;
   if(mode==1)return String.Equals(actual,Term,StringComparison.OrdinalIgnoreCase);
   if(mode==2)return actual.IndexOf(Term,StringComparison.OrdinalIgnoreCase)>=0;
   string name=" "+NormalizeName(actual)+" ";
   foreach(string alias in new[]{"nap tham tran","cua tham tran","nap tham","cua tham","napthamtran","cuathamtran","naptham","cuatham","access panel","access hatch","accesspanel","accesshatch","hnl mep access"}){
    if(name.IndexOf(" "+alias+" ",StringComparison.Ordinal)>=0)return true;
   }
   return false;
  }
 }
 public static class SelectionIntent {
  public static bool NeedsSelection(string text){
   if(String.IsNullOrWhiteSpace(text))return false;
   string decomposed=text.Normalize(System.Text.NormalizationForm.FormD).ToLowerInvariant();
   var chars=new System.Text.StringBuilder();
   foreach(char c in decomposed){if(System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.NonSpacingMark)chars.Append(c=='đ'?'d':c);}
   string q=" "+System.Text.RegularExpressions.Regex.Replace(chars.ToString(),@"[^a-z0-9]+"," ").Trim()+" ";
   foreach(string no in new[]{" khong doc "," khong gui "," khong dung "," khong su dung "," bo qua "," do not "," without "," no selection "})if(q.Contains(no))return false;
   foreach(string phrase in new[]{" vung chon "," vung nay "," khu vuc nay "," doi tuong nay "," doi tuong dang chon "," doi tuong da chon "," dang chon "," da chon "," mat bang nay "," hatch nay "," hatch dang chon "," selected entities "," selected objects "," selection "," this area "," these objects "})if(q.Contains(phrase))return true;
   return false;
  }
 }
 public sealed class LayerMeasureQuery {
  public string Name {get;private set;}
  public bool Area {get;private set;}
  public bool HatchOnly {get;private set;}
  public static LayerMeasureQuery Parse(string text){
   if(String.IsNullOrWhiteSpace(text)||text.Length>512||text.IndexOfAny(new[]{'\r','\n',';'})>=0)return null;
   // Explicit read-only requests; preserve the original exact layer name including accents.
   var m=System.Text.RegularExpressions.Regex.Match(text.Trim(),@"^(?:(?:hãy|giúp tôi|cho tôi)\s+)?(?:tính|thống kê|đo|cho biết)\s+(?:tổng\s+)?(?<measure>diện tích|chiều dài)\s+(?:(?:của|các|toàn bộ|tất cả|đối tượng|hatch|thuộc|trong|trên|theo)\s+)*layer\s+(?:tên\s+)?(?<name>.+)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
   if(!m.Success)return null;
   string name=m.Groups["name"].Value.Trim();
   if(name.EndsWith("?"))name=name.Substring(0,name.Length-1).TrimEnd();
   bool quoted=name.Length>=2&&((name[0]=='\''&&name[name.Length-1]=='\'')||(name[0]=='"'&&name[name.Length-1]=='"')||(name[0]=='“'&&name[name.Length-1]=='”'));
   if(quoted)name=name.Substring(1,name.Length-2);
   else if(System.Text.RegularExpressions.Regex.IsMatch(name,@"(?:^|\s)(?:rồi|sau đó|và|xóa|vẽ|sửa|đổi|không|chỉ|vùng chọn|đang chọn)(?:\s|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))return null;
   if(String.IsNullOrWhiteSpace(name)||name.Length>255||name.IndexOfAny(new[]{'"','\'','“','”','*','?','|','<','>'})>=0)return null;
   bool area=String.Equals(m.Groups["measure"].Value,"diện tích",StringComparison.OrdinalIgnoreCase);
   bool hatch=System.Text.RegularExpressions.Regex.IsMatch(text.Substring(0,m.Groups["name"].Index),@"\bhatch\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
   if(hatch&&!area)return null;
   return new LayerMeasureQuery{Name=name,Area=area,HatchOnly=hatch};
  }
  public static bool Matches(string actual,string name){return String.Equals(actual,name,StringComparison.OrdinalIgnoreCase);}
 }
 public static class LocalBlockQuery {
  // Explicit read-only intents only; never silently drop a requested filter or edit.
  public static int Scope(string text){
   string q=System.Text.RegularExpressions.Regex.Replace((text??"").Trim().ToLowerInvariant(),@"\s+"," ").TrimEnd(' ','.','?','!');
   foreach(string prefix in new[]{"hãy ","giúp tôi "})if(q.StartsWith(prefix))q=q.Substring(prefix.Length);
   switch(q){
    case "đếm block":case "thống kê block":case "thống kê số lượng block":case "đếm số lượng block":case "liệt kê block":case "thống kê các block trong bản vẽ":case "thống kê block trong bản vẽ":case "thống kê block hiện có trong bản vẽ":case "thống kê tất cả block trong bản vẽ":case "đếm tất cả block trong bản vẽ":case "thống kê toàn bộ block trong bản vẽ":case "thống kê số lượng block trong bản vẽ":case "đếm số lượng block trong bản vẽ":case "bản vẽ có bao nhiêu block":case "trong bản vẽ có bao nhiêu block":case "thống kê block theo tên":case "thống kê block theo tên trong model":return 1;
    case "đếm block vùng chọn":case "thống kê block vùng chọn":case "thống kê block trong vùng chọn":case "đếm block trong vùng chọn":case "thống kê số lượng block trong vùng chọn":case "đếm số lượng block trong vùng chọn":return 2;
    case "phân tích bản vẽ":case "phân tích bản vẽ này":case "thống kê đối tượng":case "thống kê đối tượng trong bản vẽ":case "đếm đối tượng":case "đếm đối tượng trong bản vẽ":case "bản vẽ có bao nhiêu đối tượng":return 3;
    case "thống kê đối tượng vùng chọn":case "thống kê đối tượng trong vùng chọn":case "đếm đối tượng vùng chọn":case "đếm đối tượng trong vùng chọn":return 4;
    case "thống kê theo layer":case "thống kê layer":case "thống kê đối tượng theo layer":case "phân tích layer":case "phân tích các layer":return 5;
    case "thống kê layer vùng chọn":case "thống kê layer trong vùng chọn":case "thống kê theo layer vùng chọn":return 6;
    case "tính diện tích vùng chọn":case "tính diện tích vùng này":case "thống kê diện tích vùng chọn":return 7;
    case "tính tổng chiều dài vùng chọn":case "tính chiều dài vùng chọn":case "thống kê chiều dài vùng chọn":return 8;
    default:return 0;
   }
  }
  public static bool IsSelected(int scope){return scope==2||scope==4||scope==6||scope==7||scope==8;}
 }
 // Bounded deterministic aggregation, independent of AutoCAD or AI.
 public sealed class LocalReadStats {
  public sealed class Row {public int Count;public double Sum;}
  readonly System.Collections.Generic.SortedDictionary<string,Row> rows=new System.Collections.Generic.SortedDictionary<string,Row>(StringComparer.OrdinalIgnoreCase);
  public int Count {get;private set;}
  public System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string,Row>> Rows {get{return rows;}}
  public int Groups {get{return rows.Count;}}
  public bool Add(string name,double value){
   if(Double.IsNaN(value)||Double.IsInfinity(value)||value<0)return false;
   Row row;if(!rows.TryGetValue(name,out row)){
    if(rows.Count>=2000)throw new System.InvalidOperationException("Vượt 2.000 nhóm; chọn vùng nhỏ hơn.");
    row=new Row();rows.Add(name,row);
   }
   double next=row.Sum+value;if(Double.IsNaN(next)||Double.IsInfinity(next))return false;
   row.Count++;row.Sum=next;Count++;return true;
  }
 }
 public static class GlassHeader {
  public static void Arrange(GlassCard header,Control status,Control newChat,Control settings){
   header.ColumnCount=4;header.RowCount=1;
   header.ColumnStyles.Clear();
   header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,80));
   header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,10));
   header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,80));
   newChat.Margin=new Padding(0,1,0,1);settings.Margin=new Padding(0,1,0,1);
   newChat.Dock=DockStyle.Fill;settings.Dock=DockStyle.Fill;
   header.Controls.Add(status,0,0);header.Controls.Add(newChat,1,0);header.Controls.Add(settings,3,0);
  }
 }
 public sealed class GlassStatus : Label {
  public bool Active {get;set;}
  public GlassStatus(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;RoundedSurface.PaintParent(this,e,BackColor,InvokePaintBackground);if(Width<8||Height<8)return;
   float w=Width-1,h=Height-1,d=Math.Min(Math.Min(w,h),RoundedSurface.ButtonDiameter*g.DpiX/96f);var old=g.SmoothingMode;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   using(var p=new System.Drawing.Drawing2D.GraphicsPath())using(var b=new System.Drawing.Drawing2D.LinearGradientBrush(ClientRectangle,Active?Color.FromArgb(27,64,49):Color.FromArgb(49,59,73),Active?Color.FromArgb(17,42,31):Color.FromArgb(31,39,50),90f))using(var pen=new Pen(Active?Color.FromArgb(63,133,94):Color.FromArgb(72,88,105))){
    p.AddArc(0,0,d,d,180,90);p.AddArc(w-d,0,d,d,270,90);p.AddArc(w-d,h-d,d,d,0,90);p.AddArc(0,h-d,d,d,90,90);p.CloseFigure();g.FillPath(b,p);g.DrawPath(pen,p);
   }
   g.SmoothingMode=old;var r=new Rectangle(7,0,Math.Max(0,Width-14),Height);TextRenderer.DrawText(g,Text,Font,r,ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
  }
 }
 public sealed class ContrastButton : Button {
  readonly bool primary; bool over,down;
  public ContrastButton(bool main){primary=main;FlatStyle=FlatStyle.Flat;UseVisualStyleBackColor=false;BackColor=Color.FromArgb(30,35,40);ForeColor=Color.FromArgb(241,245,249);SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
  protected override void OnMouseEnter(EventArgs e){over=true;base.OnMouseEnter(e);Invalidate();}
  protected override void OnMouseLeave(EventArgs e){over=false;down=false;base.OnMouseLeave(e);Invalidate();}
  protected override void OnMouseDown(MouseEventArgs e){down=e.Button==MouseButtons.Left;base.OnMouseDown(e);Invalidate();}
  protected override void OnMouseUp(MouseEventArgs e){down=false;base.OnMouseUp(e);Invalidate();}
  protected override void OnEnabledChanged(EventArgs e){down=false;base.OnEnabledChanged(e);Invalidate();}
  public Color TextColor {get{return !Enabled?Color.FromArgb(178,191,205):primary?Color.FromArgb(160,231,255):Color.FromArgb(241,245,249);}}
  public Color Surface {get{return !Enabled?Color.FromArgb(34,41,51):down?Color.FromArgb(18,38,52):over?Color.FromArgb(43,56,70):primary?Color.FromArgb(19,45,63):Color.FromArgb(34,43,55);}}
  public Color Highlight {get{return !Enabled?Color.FromArgb(46,54,64):primary?Color.FromArgb(30,72,94):Color.FromArgb(55,67,82);}}
  protected override void OnPaint(PaintEventArgs e){
   RoundedSurface.PaintParent(this,e,Color.FromArgb(27,31,35),InvokePaintBackground);
   if(Width<3||Height<3)return;
   float w=Width-1,h=Height-1,d=Math.Min(Math.Min(w,h),RoundedSurface.ButtonDiameter*e.Graphics.DpiX/96f);
   var old=e.Graphics.SmoothingMode;e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   using(var path=new System.Drawing.Drawing2D.GraphicsPath())using(var brush=new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0,0,Width,Height),Highlight,Surface,90f))using(var pen=new Pen(primary&&Enabled?Color.FromArgb(74,149,182):Color.FromArgb(82,99,117))){
    path.AddArc(0,0,d,d,180,90);path.AddArc(w-d,0,d,d,270,90);path.AddArc(w-d,h-d,d,d,0,90);path.AddArc(0,h-d,d,d,90,90);path.CloseFigure();
    e.Graphics.FillPath(brush,path);e.Graphics.DrawPath(pen,path);
    using(var sheen=new Pen(Color.FromArgb(Enabled?105:45,255,255,255)))e.Graphics.DrawLine(sheen,d*.6f,1,w-d*.6f,1);
   }
   e.Graphics.SmoothingMode=old;
   TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,TextColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
   if(Focused&&Enabled&&Width>8&&Height>8)ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(3,3,Width-6,Height-6),TextColor,Surface);
  }
 }
// END HNL_CONTRAST_BUTTON
// BEGIN HNL_STANDALONE_PREVIEW
 internal static class LibraryGeometry {
  internal static double[][][] LocalPaths(Dictionary<string,object> s){
   var raw=s["paths"] as System.Collections.IList;if(raw==null||raw.Count<1||raw.Count>160)throw new ArgumentException("Đường nét block mẫu không hợp lệ.");
   var all=new double[raw.Count][][];int vertices=0;
   for(int i=0;i<raw.Count;i++){var path=raw[i] as System.Collections.IList;if(path==null||path.Count<2||path.Count>500||(vertices+=path.Count)>5000)throw new ArgumentException("Vượt ngân sách block mẫu.");all[i]=new double[path.Count][];
    for(int j=0;j<path.Count;j++){var p=path[j] as System.Collections.IList;if(p==null||p.Count!=2)throw new ArgumentException("Điểm block mẫu lỗi.");double x=Convert.ToDouble(p[0],System.Globalization.CultureInfo.InvariantCulture),y=Convert.ToDouble(p[1],System.Globalization.CultureInfo.InvariantCulture);if(Double.IsNaN(x)||Double.IsInfinity(x)||Double.IsNaN(y)||Double.IsInfinity(y)||Math.Abs(x)>10000||Math.Abs(y)>10000)throw new ArgumentException("Điểm block mẫu vượt phạm vi.");all[i][j]=new[]{x,y};}
   }return all;
  }
 }
 public static class PrintScale{
  public static double ModelMillimetres(int units){if(units==4)return 1;if(units==6)return 1000;throw new ArgumentException("Chỉ hỗ trợ mm/m cho tỷ lệ in.");}
  public static double LabelHeight(string label,double height){string t=(label??"").Trim().ToUpperInvariant();return t.StartsWith("MẶT BẰNG")||t.StartsWith("MẶT CẮT")||t.StartsWith("MẶT ĐỨNG")?height*1.4:height;}
  public static double PreviewLabelHeight(string label,double requested,double original,bool layout){double target=LabelHeight(label,requested);return layout?target:Math.Min(target,original);}
  public static double DimensionHeight(double span,double requested,bool layout){double natural=Math.Max(1e-6,span*.025);return requested>0?(layout?requested:Math.Min(requested,natural)):natural;}
  // Approximate annotation footprints; actual CAD font and dimension styles can differ.
  public static int AnnotationClashes(System.Collections.IEnumerable shapes,double dimHeight,bool layout){
   var boxes=new List<double[]>();int hits=0;
   foreach(object raw in shapes){
    var s=(Dictionary<string,object>)raw;string k=Convert.ToString(s["kind"]);
    Func<object,double[]> point=v=>{var a=(System.Collections.IList)v;return new[]{Convert.ToDouble(a[0]),Convert.ToDouble(a[1])};};
    if(k=="text"||k=="mtext"){
     var p=point(s["position"]);double h=Convert.ToDouble(s["height"]);string t=Convert.ToString(s["text"]);string[] lines=t.Split('\n');int longest=0;foreach(string line in lines)longest=Math.Max(longest,line.Length);
     double w=Math.Max(h,longest*h*.72),height=h*1.3*lines.Length;if(k=="mtext"){double width=Convert.ToDouble(s["width"]);height=Math.Max(height,Math.Ceiling(w/width)*h*1.3);w=Math.Min(w,width);}
     boxes.Add(k=="mtext"?new[]{p[0],p[1]-height,p[0]+w,p[1]}:new[]{p[0],p[1],p[0]+w,p[1]+height});
    }else if(k=="dim"){
     var a=point(s["start"]);var b=point(s["end"]);var p=point(s["position"]);double dx=b[0]-a[0],dy=b[1]-a[1],len=Math.Sqrt(dx*dx+dy*dy);if(len<=0)continue;
     double nx=-dy/len,ny=dx/len,d=(p[0]-a[0])*nx+(p[1]-a[1])*ny,h=DimensionHeight(len,dimHeight,layout),cx=(a[0]+b[0])/2+nx*d,cy=(a[1]+b[1])/2+ny*d;
     double width=Math.Max(3,len.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture).Length)*h*.72,ex=Math.Abs(dx/len)*width/2+Math.Abs(nx)*h,ey=Math.Abs(dy/len)*width/2+Math.Abs(ny)*h;
     boxes.Add(new[]{cx-ex,cy-ey,cx+ex,cy+ey});
    }
   }
   for(int i=0;i<boxes.Count;i++)for(int j=0;j<i;j++){var a=boxes[i];var b=boxes[j];if(a[0]<b[2]&&a[2]>b[0]&&a[1]<b[3]&&a[3]>b[1])hits++;}
   return hits;
  }
  public static void Paper(string p,out double w,out double h){if(p=="A3"){w=420;h=297;}else if(p=="A2"){w=594;h=420;}else if(p=="A1"){w=841;h=594;}else throw new ArgumentException("Khổ giấy không hỗ trợ.");}
  public static bool Fits(double w,double h,double mm,int scale,double vw,double vh){return w>=0&&h>=0&&scale>0&&mm>0&&w*mm/scale<=vw*.95&&h*mm/scale<=vh*.95;}
 }
 // BEGIN HNL_AUTO_DIM_RECIPE
 // Shared derived geometry for preview and DWG. Keep explicit DIM precedence.
 public static class AutoDimensionRecipe {
  public sealed class Spec {
   public readonly double[] Start,End,Position;
   public readonly double Height;
   internal Spec(double[] start,double[] end,double[] position,double height){Start=start;End=end;Position=position;Height=height;}
   public Dictionary<string,object> PreviewShape(){return new Dictionary<string,object>{{"kind","dim"},{"start",Start},{"end",End},{"position",Position}};}
  }
  static double[] Point(object v){
   var a=v as System.Collections.IList;
   if(a==null||a.Count!=2)throw new ArgumentException("Invalid rectangle point.");
   return new[]{Convert.ToDouble(a[0],System.Globalization.CultureInfo.InvariantCulture),Convert.ToDouble(a[1],System.Globalization.CultureInfo.InvariantCulture)};
  }
  public static List<Spec> Build(System.Collections.IEnumerable shapes,bool enabled,double requestedHeight,bool layout){
   var result=new List<Spec>();if(!enabled)return result;
   var rectangles=new List<Dictionary<string,object>>();
   foreach(object raw in shapes){var s=(Dictionary<string,object>)raw;string kind=(string)s["kind"];if(kind=="dim")return result;if(kind=="rectangle")rectangles.Add(s);}
   foreach(var rect in rectangles){
    var a=Point(rect["start"]);var b=Point(rect["end"]);double l=Math.Min(a[0],b[0]),r=Math.Max(a[0],b[0]),bottom=Math.Min(a[1],b[1]),top=Math.Max(a[1],b[1]);
    double size=Math.Min(r-l,top-bottom),h=PrintScale.DimensionHeight(size,requestedHeight,layout),offset=requestedHeight>0?3*h:size*.12;
    if(size<=0||h<=0||offset<=0||Double.IsNaN(h)||Double.IsInfinity(h)||Double.IsNaN(offset)||Double.IsInfinity(offset))throw new ArgumentException("Invalid automatic dimension.");
    var p1=new[]{l,bottom};var p2=new[]{r,bottom};var p3=new[]{l,top};
    result.Add(new Spec(p1,p2,new[]{(l+r)/2,bottom-offset},h));
    result.Add(new Spec(p1,p3,new[]{l-offset,(bottom+top)/2},h));
   }
   return result;
  }
 }
 // END HNL_AUTO_DIM_RECIPE
 // Pure UI renderer; no document, editor or database access.
 internal sealed class PlanPreviewCanvas : System.Windows.Forms.Panel {
  sealed class Shape {
   public string Kind,Text;
   public double TextHeight;
   public double[][] Points;
   public double Radius,StartAngle,Sweep;
   public bool Closed;
  }
  List<Shape> shapes=new List<Shape>();
  double loX,loY,hiX,hiY;
  public PlanPreviewCanvas(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.FromArgb(30,35,40);BorderStyle=BorderStyle.FixedSingle;}
  static double Number(object v){double n=Convert.ToDouble(v,System.Globalization.CultureInfo.InvariantCulture);if(Double.IsNaN(n)||Double.IsInfinity(n)||Math.Abs(n)>1e9)throw new ArgumentException("Tọa độ xem trước ngoài phạm vi.");return n;}
  static double[] PointOf(object v){var a=v as System.Collections.IList;if(a==null||a.Count!=2)throw new ArgumentException("Tọa độ xem trước không hợp lệ.");return new[]{Number(a[0]),Number(a[1])};}
  public void ClearPlan(){shapes.Clear();Invalidate();}
  public void SetPlan(Dictionary<string,object> plan){SetPlan(plan,null);}
  public void SetPlan(Dictionary<string,object> plan,List<AutoDimensionRecipe.Spec> extra){
   ClearPlan();var raw=plan["shapes"] as System.Collections.IList;
   if(raw==null||raw.Count<1||raw.Count>512||extra!=null&&extra.Count>1024)throw new ArgumentException("Số hình xem trước không hợp lệ.");
   var display=new List<object>();foreach(object item in raw)display.Add(item);
   if(extra!=null)foreach(var dim in extra)display.Add(dim.PreviewShape());
   var next=new List<Shape>();double x0=Double.PositiveInfinity,y0=x0,x1=Double.NegativeInfinity,y1=x1;
   Action<double,double> include=(x,y)=>{x0=Math.Min(x0,x);y0=Math.Min(y0,y);x1=Math.Max(x1,x);y1=Math.Max(y1,y);};
   foreach(object item in display){
    var d=(Dictionary<string,object>)item;var shape=new Shape{Kind=(string)d["kind"]};
    if(shape.Kind=="library_block"){
     var origin=PointOf(d["position"]);double scale=Number(d["scale"]),angle=Number(d["rotation"]);if((scale!=1&&scale!=.001)||angle<0||angle>=360)throw new ArgumentException("Biến đổi block mẫu lỗi.");double a=angle*Math.PI/180,co=Math.Cos(a),si=Math.Sin(a);
     foreach(var path in LibraryGeometry.LocalPaths(d)){var pts=new double[path.Length][];for(int j=0;j<path.Length;j++){double x=origin[0]+scale*(path[j][0]*co-path[j][1]*si),y=origin[1]+scale*(path[j][0]*si+path[j][1]*co);if(Math.Abs(x)>1e9||Math.Abs(y)>1e9)throw new ArgumentException("Block mẫu vượt phạm vi.");pts[j]=new[]{x,y};include(x,y);}next.Add(new Shape{Kind="polyline",Points=pts,Closed=false});}continue;
    }
    switch(shape.Kind){
     case "line":case "rectangle":shape.Points=new[]{PointOf(d["start"]),PointOf(d["end"])};break;
     case "dim":{var u=PointOf(d["start"]);var v=PointOf(d["end"]);var p=PointOf(d["position"]);double dx=v[0]-u[0],dy=v[1]-u[1],len=Math.Sqrt(dx*dx+dy*dy);if(len<=0)throw new ArgumentException("DIM trùng điểm.");double nx=-dy/len,ny=dx/len,dist=(p[0]-u[0])*nx+(p[1]-u[1])*ny;shape.Points=new[]{u,new[]{u[0]+nx*dist,u[1]+ny*dist},new[]{v[0]+nx*dist,v[1]+ny*dist},v};shape.Text=len.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);break;}
     case "circle":shape.Points=new[]{PointOf(d["center"])};shape.Radius=Number(d["radius"]);if(shape.Radius<=0)throw new ArgumentException("Bán kính không hợp lệ.");break;
     case "arc":shape.Points=new[]{PointOf(d["center"])};shape.Radius=Number(d["radius"]);shape.StartAngle=Number(d["start_angle"]);shape.Sweep=Number(d["sweep"]);if(shape.Radius<=0||shape.StartAngle<0||shape.StartAngle>=360||shape.Sweep<=0||shape.Sweep>=360)throw new ArgumentException("Cung tròn không hợp lệ.");break;
     case "text":case "mtext":shape.Points=new[]{PointOf(d["position"])};shape.Text=d.ContainsKey("text")?Convert.ToString(d["text"]):"";shape.TextHeight=d.ContainsKey("height")?Number(d["height"]):0;break;
     case "polyline":var pts=d["points"] as System.Collections.IList;if(pts==null||pts.Count<2||pts.Count>500)throw new ArgumentException("Đa tuyến không hợp lệ.");shape.Closed=(bool)d["closed"];if(shape.Closed&&pts.Count<3)throw new ArgumentException("Đa tuyến kín thiếu đỉnh.");shape.Points=new double[pts.Count][];for(int i=0;i<pts.Count;i++)shape.Points[i]=PointOf(pts[i]);break;
     default:throw new ArgumentException("Loại hình xem trước chưa hỗ trợ.");
    }
    foreach(var pt in shape.Points){include(pt[0],pt[1]);if(shape.Kind=="circle"||shape.Kind=="arc"){include(pt[0]-shape.Radius,pt[1]-shape.Radius);include(pt[0]+shape.Radius,pt[1]+shape.Radius);}}
    next.Add(shape);
   }
   loX=x0;loY=y0;hiX=x1;hiY=y1;shapes=next;Invalidate();
  }
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);Render(e.Graphics,ClientRectangle);}
  // Render an independent schematic. Text is shown as an insertion marker, not CAD font metrics.
  public void Render(Graphics g,Rectangle area){
   g.Clear(BackColor);if(area.Width<64||area.Height<64)return;
   if(shapes.Count==0){TextRenderer.DrawText(g,"Chưa có kế hoạch vẽ",Font,area,Color.FromArgb(174,184,196),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;}
   double spanX=Math.Max(hiX-loX,1e-6),spanY=Math.Max(hiY-loY,1e-6);
   double scale=Math.Min((area.Width-32)/spanX,(area.Height-54)/spanY);
   double cx=loX+(hiX-loX)/2,cy=loY+(hiY-loY)/2;
   Func<double[],PointF> project=p=>new PointF((float)(area.Left+area.Width/2.0+(p[0]-cx)*scale),(float)(area.Top+(area.Height-22)/2.0-(p[1]-cy)*scale));
   var old=g.SmoothingMode;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   using(var pen=new Pen(Color.FromArgb(56,189,248),1.6f))using(var circlePen=new Pen(Color.FromArgb(250,204,21),1.5f)){
    foreach(var s in shapes){
     var a=project(s.Points[0]);
     switch(s.Kind){
      case "line":g.DrawLine(pen,a,project(s.Points[1]));break;
      case "dim":{var p1=project(s.Points[1]);var p2=project(s.Points[2]);g.DrawLines(circlePen,new[]{a,p1,p2,project(s.Points[3])});g.DrawString(s.Text,Font,Brushes.White,(p1.X+p2.X)/2,(p1.Y+p2.Y)/2);break;}
      case "rectangle":var b=project(s.Points[1]);g.DrawRectangle(pen,Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));break;
      case "circle":float r=(float)(s.Radius*scale);if(r>=0.5f)g.DrawEllipse(circlePen,a.X-r,a.Y-r,2*r,2*r);else g.DrawLine(circlePen,a.X-2,a.Y,a.X+2,a.Y);break;
      case "arc":float ar=(float)(s.Radius*scale);if(ar>=.5f)g.DrawArc(circlePen,a.X-ar,a.Y-ar,2*ar,2*ar,(float)-s.StartAngle,(float)-s.Sweep);else g.DrawLine(circlePen,a.X-2,a.Y,a.X+2,a.Y);break;
      case "polyline":var pts=new PointF[s.Points.Length];for(int i=0;i<pts.Length;i++)pts[i]=project(s.Points[i]);if(s.Closed)g.DrawPolygon(pen,pts);else g.DrawLines(pen,pts);break;
      case "text":case "mtext":g.DrawLine(pen,a.X-2,a.Y,a.X+2,a.Y);if(!String.IsNullOrEmpty(s.Text)){using(var f=new System.Drawing.Font("Segoe UI",(float)Math.Max(7,Math.Min(22,s.TextHeight*scale)),FontStyle.Regular,GraphicsUnit.Pixel))using(var brush=new SolidBrush(Color.FromArgb(241,245,249))){g.DrawString(s.Text,f,brush,a.X+2,a.Y-f.Height);}}break;
     }
    }
   }
   g.SmoothingMode=old;
   var label=new Rectangle(area.Left+4,area.Bottom-21,area.Width-8,20);
   TextRenderer.DrawText(g,shapes.Count+" nét/hình xem trước | Fit theo tỷ lệ | Chữ/DIM: gần đúng",Font,label,Color.FromArgb(174,184,196),TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
  }
 }
 // END HNL_STANDALONE_PREVIEW
}
