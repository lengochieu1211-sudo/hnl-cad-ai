$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$src=[IO.File]::ReadAllText((Join-Path $PWD 'Palette.cs'),[Text.Encoding]::UTF8)
$revision=[regex]::Match($src,'(?s)// BEGIN HNL_DRAWING_REVISION_GATE\s*(.*?)\s*// END HNL_DRAWING_REVISION_GATE')
if(!$revision.Success){throw 'Drawing revision gate missing'}
$revCode="using System; namespace Hnl.CadMcp {"+$revision.Groups[1].Value+@'
public static class DrawingRevisionRegression {
 public static void Run(){
  var g=new DrawingRevisionGate();
  if(g.Matches(0))throw new Exception("Zero revision accepted");
  long a=g.Begin();if(!g.Matches(a))throw new Exception("Current revision rejected");
  g.Invalidate();if(g.Matches(a))throw new Exception("Modified revision accepted");
  long b=g.Begin();if(g.Matches(a)||!g.Matches(b))throw new Exception("Old revision reused");
  g.Invalidate();g.Invalidate();if(g.Matches(b))throw new Exception("Undo/redo revision reused");
  long c=g.Begin();if(!g.Matches(c))throw new Exception("New plan rejected");
  Console.WriteLine("R58 drawing revision token lifecycle PASS (synthetic, not CAD event runtime)");
 }
}
}
'@
Add-Type -TypeDefinition $revCode
[Hnl.CadMcp.DrawingRevisionRegression]::Run()
$m=[regex]::Match($src,'(?s)// BEGIN HNL_CONTRAST_BUTTON\s*(.*?)\s*// END HNL_CONTRAST_BUTTON')
if(-not $m.Success){throw 'Contrast button class missing'}
$code="using System; using System.Drawing; using System.Windows.Forms; namespace Hnl.CadMcp {`n"+$m.Groups[1].Value+@'
public static class ContrastRegression {
 static double Linear(int v){double s=v/255.0;return s<=0.04045?s/12.92:Math.Pow((s+0.055)/1.055,2.4);}
 static double L(Color c){return .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);}
 public static void Run(){
  var measure=LayerMeasureQuery.Parse("Tính tổng diện tích layer 'trần thạch cao khung nổi'");
  if(measure==null||!measure.Area||measure.HatchOnly||measure.Name!="trần thạch cao khung nổi")throw new Exception("R48 layer area intent");
  var hatch=LayerMeasureQuery.Parse("Tính diện tích các Hatch thuộc layer TRAN_NOI");
  if(hatch==null||!hatch.HatchOnly||hatch.Name!="TRAN_NOI")throw new Exception("R48 hatch filter");
  var length=LayerMeasureQuery.Parse("Thống kê tổng chiều dài theo layer XA_CHINH");
  if(length==null||length.Area||length.Name!="XA_CHINH")throw new Exception("R48 length");
  if(!LayerMeasureQuery.Matches("TRAN_NOI","tran_noi")||LayerMeasureQuery.Matches("TRAN_NOI_2","TRAN_NOI"))throw new Exception("R48 exact layer");
  foreach(string q in new[]{"Tính diện tích vùng chọn","Vẽ layer A","Tính diện tích layer A rồi xóa","Tính diện tích layer A; vẽ","Tính diện tích layer A và B","Tính diện tích layer *","Tính diện tích layer 'A' rồi xóa"})if(LayerMeasureQuery.Parse(q)!=null)throw new Exception("R48 unsafe or ambiguous intent "+q);
  Console.WriteLine("R48 layer measurement intent, exact filter and rejection PASS (not DWG runtime)");
  foreach(string q in new[]{"Phân tích vùng chọn","Bố trí trần thạch cao trong vùng này","Chỉnh sửa các đối tượng này","Đếm các Hatch đang chọn","bo tri tran trong vung nay","Read selected objects","Đề xuất cho mặt bằng này"})if(!SelectionIntent.NeedsSelection(q))throw new Exception("Selection intent missed: "+q);
  foreach(string q in new[]{"Vẽ nhà cấp 4 5x15m","Vẽ đường tròn","Phân tích bản vẽ hiện tại","Không gửi vùng chọn","Vẽ nhà không dùng vùng chọn","Draw without selection","",null})if(SelectionIntent.NeedsSelection(q))throw new Exception("Selection intent overreach: "+q);
  if(LocalBlockQuery.Scope("Tính diện tích vùng chọn")!=7||LocalBlockQuery.Scope("Tính chiều dài vùng chọn")!=8||LocalBlockQuery.Scope("Phân tích bản vẽ này")!=3)throw new Exception("Local selection routes");
  Console.WriteLine("R46 automatic selection intent and local routing PASS (synthetic, no DWG/cloud runtime)");
  foreach(string q in new[]{"Thống kê các block nắp thăm trần","Đếm block cửa thăm trần trong bản vẽ","Có bao nhiêu block nắp thăm trần?","Thống kê block nap tham tran"}){
   var f=BlockNameQuery.Parse(q);if(f==null||!f.Candidates||f.Selected)throw new Exception("Access panel intent "+q);
   foreach(string name in new[]{"HNL_NẮP_THĂM_TRẦN_600","CUA-THAM-TRAN","NAPTHAMTRAN_450","MEP_ACCESS_PANEL_600","HNL_MEP_ACCESS"})if(!f.Matches(name))throw new Exception("Access alias "+name);
   foreach(string name in new[]{"PANEL_LED","DOOR_900","ACCESSORY","TAM_TRAN"})if(f.Matches(name))throw new Exception("False name match "+name);
  }
  var selected=BlockNameQuery.Parse("Đếm block cửa thăm trong vùng chọn");if(selected==null||!selected.Selected)throw new Exception("Filtered selection");
  var exact=BlockNameQuery.Parse("Thống kê block tên \"A-01\"");if(exact==null||exact.Candidates||!exact.Matches("a-01")||exact.Matches("A-010"))throw new Exception("Exact name");
  var contains=BlockNameQuery.Parse("Đếm block tên chứa \"THAM\" trong vùng chọn");if(contains==null||!contains.Selected||!contains.Matches("NAP_THAM_600")||contains.Matches("PANEL"))throw new Exception("Contains name");
  foreach(string q in new[]{"Thống kê block nắp thăm trần rồi xóa","Đếm block cửa thăm; vẽ tròn","Thống kê block tên \"A\" rồi xóa","Thống kê block cửa","Thống kê block tên \"\"","Thống kê block nắp thăm trần\nVẽ hình"})if(BlockNameQuery.Parse(q)!=null)throw new Exception("Mixed or invalid name query");
  Console.WriteLine("R41 named-block parser and access-panel candidate matching PASS (no DWG runtime)");
  var turns=new VoiceTurnGate();
  if(VoiceTurnGate.CanSubmit(true,true,false)||VoiceTurnGate.CanSubmit(false,true,true)||VoiceTurnGate.CanSubmit(true,false,true)||!VoiceTurnGate.CanSubmit(true,true,true))throw new Exception("Voice confirmation guard");
  if(turns.Arm(false)!=0||turns.Take(0,true))throw new Exception("Voice auto read default off");
  long first=turns.Arm(true);if(!turns.Take(first,true)||turns.Take(first,true))throw new Exception("Voice playback one shot");
  long second=turns.Arm(true);if(turns.Take(second,false)||turns.Take(second,true))throw new Exception("Ineligible answer consumed");
  long stale=turns.Arm(true);turns.Invalidate();long fresh=turns.Arm(true);
  if(turns.Take(stale,true)||!turns.Take(fresh,true))throw new Exception("Voice context invalidation");
  for(int i=0;i<20;i++){long turn=turns.Arm(true);if(!turns.Take(turn,true)||turns.Take(turn,true))throw new Exception("Multi-turn ticket");}
  Console.WriteLine("R40 voice consent and 20 sequential one-shot turns, stale and ineligible response guards PASS (synthetic; not microphone, AI or CAD runtime)");
  if(!ReadAloudText.Vietnamese("vi-VN")||!ReadAloudText.Vietnamese("VI")||ReadAloudText.Vietnamese("en-US")||ReadAloudText.Vietnamese("viv")||ReadAloudText.Vietnamese(null))throw new Exception("Voice locale");
  if(ReadAloudText.Prepare(null)!=""||ReadAloudText.Prepare("  ")!=""||ReadAloudText.Prepare("a\0b\nc")!="ab c")throw new Exception("Read text normalization");
  var longText=ReadAloudText.Prepare(new string('x',1599)+"\U0001F600 more");
  if(longText.Length>1650||!longText.EndsWith("hội thoại.")||Char.IsHighSurrogate(longText[1598]))throw new Exception("Read text cap");
  using(var stop=new System.Threading.CancellationTokenSource()){
   stop.Cancel();bool cancelled=false;try{ReadAloudText.Speak("test",stop.Token);}catch(OperationCanceledException){cancelled=true;}
   if(!cancelled)throw new Exception("Cancelled speech must not open audio");
  }
  foreach(int width in new[]{250,318,388,500})using(var row=new TableLayoutPanel{Size=new Size(width,30)})using(var add=new ContrastButton(false){Text="+"})using(var voice=new ContrastButton(false){Text="Nói"})using(var read=new ContrastButton(false){Text="Đọc"})using(var label=new Label{Text="Ctrl+V / kéo thả ảnh",AutoEllipsis=true})using(var remove=new ContrastButton(false){Text="×"}){
   AttachmentInput.Arrange(row,add,label,remove,voice,read);row.PerformLayout();
   if(add.Width!=31||voice.Width!=45||read.Width!=49||remove.Width!=27||label.Width<75||add.Right>voice.Left||voice.Right>read.Left||read.Right>label.Left||label.Right>remove.Left||remove.Right>row.Width)throw new Exception("Read aloud strip clipping "+width);
  }
  Console.WriteLine("R39 Vietnamese voice filter, bounded text, cancellation before audio, compact read controls PASS (no actual audio output in CI)");
  if(VoiceTyping.EnterSends(true,true,false,false,false)||!VoiceTyping.EnterSends(false,true,false,false,false)||VoiceTyping.EnterSends(false,true,true,false,false)||VoiceTyping.EnterSends(false,false,false,false,false))throw new Exception("Voice Enter guard");
  if(!VoiceTyping.CanLaunch(true,true,false)||VoiceTyping.CanLaunch(false,true,false)||VoiceTyping.CanLaunch(true,false,false)||VoiceTyping.CanLaunch(true,true,true))throw new Exception("Voice focus guard");
  var chord=VoiceTyping.Chord();if(chord.Length!=4||System.Runtime.InteropServices.Marshal.SizeOf(typeof(VoiceTyping.NativeInput))!=(IntPtr.Size==8?40:28))throw new Exception("Native shortcut ABI");
  if(chord[0].Value.Keyboard.Vk!=0x5B||chord[0].Value.Keyboard.Flags!=1||chord[1].Value.Keyboard.Vk!=0x48||chord[1].Value.Keyboard.Flags!=0||chord[2].Value.Keyboard.Vk!=0x48||chord[2].Value.Keyboard.Flags!=2||chord[3].Value.Keyboard.Vk!=0x5B||chord[3].Value.Keyboard.Flags!=3)throw new Exception("Only Win+H chord allowed");
  foreach(var k in chord)if(k.Type!=1)throw new Exception("Voice keyboard type");
  if(VoiceTyping.ReleasePartial(0).Length!=0||VoiceTyping.ReleasePartial(1).Length!=1||VoiceTyping.ReleasePartial(2).Length!=2||VoiceTyping.ReleasePartial(3).Length!=1||VoiceTyping.ReleasePartial(4).Length!=0)throw new Exception("Partial release");
  foreach(int width in new[]{250,318,388,500})using(var row=new TableLayoutPanel{Size=new Size(width,30)})using(var add=new ContrastButton(false){Text="+"})using(var voice=new ContrastButton(false){Text="Nói"})using(var label=new Label{Text="Ctrl+V / kéo thả ảnh",AutoEllipsis=true})using(var remove=new ContrastButton(false){Text="×"}){
   AttachmentInput.Arrange(row,add,label,remove,voice);row.PerformLayout();
   if(add.Width!=31||voice.Width!=45||remove.Width!=27||label.Width<125||add.Right>voice.Left||voice.Right>label.Left||label.Right>remove.Left||remove.Right>row.Width||voice.Height<26)throw new Exception("Voice strip clipping "+width);
  }
  Console.WriteLine("R38 voice consent/input contract, native chord ABI, explicit-send guard and compact layout PASS (no microphone/Win+H activation in CI)");
  if(GlassPaletteLayout.ClampComposerHeight(400,999,156,88)!=312||GlassPaletteLayout.ClampComposerHeight(400,-1,156,88)!=156||GlassPaletteLayout.ClampComposerHeight(100,999,156,88)!=100)throw new Exception("Resize clamp");
  using(var req=new TableLayoutPanel{ColumnCount=1,RowCount=3,Size=new Size(300,200)})using(var title=new Label{Text="Request",Dock=DockStyle.Top})using(var text=new TextBox{Multiline=true})using(var footer=new Panel{Height=30,Dock=DockStyle.Top}){
   req.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));req.RowStyles.Add(new RowStyle(SizeType.AutoSize));req.RowStyles.Add(new RowStyle(SizeType.AutoSize));req.RowStyles.Add(new RowStyle(SizeType.AutoSize));
   req.Controls.Add(title,0,0);req.Controls.Add(text,0,1);req.Controls.Add(footer,0,2);GlassPaletteLayout.ConfigureRequest(req,text);req.PerformLayout();int h=text.Height;req.Height=320;req.PerformLayout();if(text.Height<h+100||footer.Bottom>req.Height)throw new Exception("Prompt not growing");
  }
  Console.WriteLine("R37 resize bounds and expandable prompt PASS (not AutoCAD host)");
  foreach(int width in new[]{250,318,388,500})using(var row=new TableLayoutPanel{Size=new Size(width,30)})using(var add=new ContrastButton(false){Text="+"})using(var label=new Label{Text="Ctrl+V / kéo thả ảnh",AutoEllipsis=true})using(var remove=new ContrastButton(false){Text="×"}){
   AttachmentInput.Arrange(row,add,label,remove);row.PerformLayout();
   if(add.Width!=31||remove.Width!=27||label.Width<150||add.Right>label.Left||label.Right>remove.Left||remove.Right>row.Width||add.Height<26)throw new Exception("Attachment strip clipping "+width);
  }
  var plain=new DataObject();plain.SetData(DataFormats.UnicodeText,"plain text");
  if(AttachmentInput.HasPayload(plain)||AttachmentInput.HasPayload(null))throw new Exception("Text paste intercepted");
  var file=new DataObject();file.SetData(DataFormats.FileDrop,new string[]{@"C:\temp\test.png"});
  if(!AttachmentInput.HasPayload(file))throw new Exception("File drop unsupported");
  using(var image=new Bitmap(320,200)){
   var data=new DataObject();data.SetData(DataFormats.Bitmap,image);if(!AttachmentInput.HasPayload(data))throw new Exception("Bitmap paste unsupported");
   int w,h;byte[] bytes=AttachmentInput.EncodePng(image,out w,out h);
   using(var stream=new System.IO.MemoryStream(bytes))using(var decoded=Image.FromStream(stream)){if(w!=320||h!=200||decoded.Width!=w||decoded.Height!=h||bytes.Length>1048576)throw new Exception("PNG encode");}
  }
  using(var image=new Bitmap(3000,100)){int w,h;byte[] bytes=AttachmentInput.EncodePng(image,out w,out h);if(w!=2400||h!=80||bytes.Length>1048576)throw new Exception("Clipboard size cap");}
  Console.WriteLine("R36 compact attachment strip, bitmap encoding and payload detection PASS (not AutoCAD drag/drop runtime)");
  foreach(string q in new[]{"Phân tích bản vẽ này","Đếm đối tượng trong bản vẽ"})if(LocalBlockQuery.Scope(q)!=3)throw new Exception("type route");
  if(LocalBlockQuery.Scope("Đếm đối tượng vùng chọn")!=4||LocalBlockQuery.Scope("Thống kê theo layer")!=5||LocalBlockQuery.Scope("Thống kê layer vùng chọn")!=6||LocalBlockQuery.Scope("Tính diện tích vùng này")!=7||LocalBlockQuery.Scope("Tính chiều dài vùng chọn")!=8)throw new Exception("read route");
  if(!LocalBlockQuery.IsSelected(7)||!LocalBlockQuery.IsSelected(8)||LocalBlockQuery.IsSelected(5)||LocalBlockQuery.Scope("Tính diện tích vùng này rồi xóa")==7)throw new Exception("scope guard");
  var stats=new LocalReadStats();var clock=System.Diagnostics.Stopwatch.StartNew();
  for(int i=0;i<50000;i++)if(!stats.Add(i%2==0?"Hatch":"Polyline",2.5))throw new Exception("aggregate failed");
  if(stats.Count!=50000||stats.Groups!=2||stats.Add("Hatch",Double.NaN)||stats.Add("Hatch",-1))throw new Exception("aggregate count");
  foreach(var kv in stats.Rows)if(kv.Value.Count!=25000||kv.Value.Sum!=62500)throw new Exception("aggregate sum");
  var bounded=new LocalReadStats();for(int i=0;i<2000;i++)bounded.Add("L"+i,0);bool rejected=false;try{bounded.Add("overflow",0);}catch(InvalidOperationException){rejected=true;}if(!rejected||bounded.Count!=2000)throw new Exception("group limit");
  Console.WriteLine("R35 local aggregation synthetic 50000 rows PASS; "+clock.ElapsedMilliseconds+" ms including group guard; not DWG runtime");
  foreach(int height in new[]{420,530,740})using(var root=new TableLayoutPanel{ColumnCount=1,RowCount=4,Size=new Size(350,height),Padding=new Padding(8)})using(var top=new GlassCard{Dock=DockStyle.Fill,Margin=new Padding(0,0,0,6)})using(var feed=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0)})using(var grip=new GlassResizeGrip{Dock=DockStyle.Fill,Margin=new Padding(0)})using(var composer=new GlassCard{ColumnCount=1,RowCount=2,Dock=DockStyle.Fill,Padding=new Padding(8),Margin=new Padding(0,5,0,0)})using(var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true})using(var send=new ContrastButton(true){Dock=DockStyle.Fill,Text="Lập kế hoạch",Margin=new Padding(0,2,0,2)}){
   root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));GlassPaletteLayout.Configure(root);GlassPaletteLayout.ConfigureComposer(composer);
   root.Controls.Add(top,0,0);root.Controls.Add(feed,0,1);root.Controls.Add(grip,0,2);root.Controls.Add(composer,0,3);composer.Controls.Add(scroll,0,0);composer.Controls.Add(send,0,1);GlassPaletteLayout.BindResize(root,grip);
   root.PerformLayout();composer.PerformLayout();
   if(composer.Height<225||composer.Bottom>root.ClientSize.Height-8||feed.Height<75||scroll.Height<150||send.Height<30||send.Bottom>composer.ClientSize.Height-8||grip.Height!=10)throw new Exception("Docked composer not visible: "+height);
   int initial=composer.Height;root.RowStyles[3].Height=GlassPaletteLayout.ClampComposerHeight(height-78,160,156,88);root.PerformLayout();composer.PerformLayout();
   if(composer.Height>=initial||send.Height<30||feed.Height<75)throw new Exception("Smaller composer");
   root.RowStyles[3].Height=GlassPaletteLayout.ClampComposerHeight(height-78,900,156,88);root.PerformLayout();composer.PerformLayout();
   if(composer.Height<initial||feed.Height<88||send.Height<30)throw new Exception("Larger composer");
  }
  using(var shell=new TableLayoutPanel{ColumnCount=1,RowCount=2,Size=new Size(380,280),Padding=new Padding(8)})using(var body=new Panel{Dock=DockStyle.Fill,AutoScroll=true})using(var done=new ContrastButton(true){Dock=DockStyle.Fill,Margin=new Padding(0,2,0,2)}){
   GlassPaletteLayout.ConfigureSettings(shell);shell.Controls.Add(body,0,0);shell.Controls.Add(done,0,1);shell.PerformLayout();
   if(done.Height<30||done.Bottom>shell.ClientSize.Height-8||body.Bottom>done.Top)throw new Exception("Settings footer clipped");
  }
  foreach(string q in new[]{"Thống kê block","  Hãy thống kê block trong bản vẽ? ","ĐẾM SỐ LƯỢNG BLOCK TRONG BẢN VẼ","Bản vẽ có bao nhiêu block?"})if(LocalBlockQuery.Scope(q)!=1)throw new Exception("Local query: "+q);
  foreach(string q in new[]{"Thống kê block vùng chọn","Đếm block trong vùng chọn"})if(LocalBlockQuery.Scope(q)!=2)throw new Exception("Selected query: "+q);
  foreach(string q in new[]{"Vẽ block","Thống kê block rồi xóa","Thống kê block cửa","Thống kê block; vẽ đường tròn","Thống kê diện tích"})if(LocalBlockQuery.Scope(q)!=0)throw new Exception("Mixed/unsupported query: "+q);
  foreach(int width in new[]{318,388,500})using(var header=new GlassCard{Size=new Size(width,46),Padding=new Padding(6),BackColor=Color.FromArgb(34,41,51)})using(var status=new GlassStatus{Text="Offline",Dock=DockStyle.Fill,Margin=new Padding(0,2,4,2)})using(var chat=new ContrastButton(false){Text="Chat mới",Font=new Font("Segoe UI",9,FontStyle.Bold)})using(var settings=new ContrastButton(false){Text="Cài đặt",Font=new Font("Segoe UI",9,FontStyle.Bold)}){
   GlassHeader.Arrange(header,status,chat,settings);header.PerformLayout();
   if(settings.Left-chat.Right!=10||chat.Width!=80||settings.Width!=80||status.Width<70||settings.Right>header.ClientSize.Width-6||chat.Height<30||settings.Height!=chat.Height)throw new Exception("Header spacing or clipping at width "+width);
   if(TextRenderer.MeasureText(chat.Text,chat.Font).Width>chat.Width||TextRenderer.MeasureText(settings.Text,settings.Font).Width>settings.Width)throw new Exception("Header button text clipped");
   using(var bmp=new Bitmap(width,46))header.DrawToBitmap(bmp,new Rectangle(0,0,width,46));
  }
  using(var card=new GlassCard{Size=new Size(220,100),BackColor=Color.FromArgb(34,41,51)})using(var bmp=new Bitmap(220,100)){card.DrawToBitmap(bmp,new Rectangle(0,0,220,100));if(bmp.GetPixel(110,5).ToArgb()==bmp.GetPixel(110,94).ToArgb())throw new Exception("Glass gradient absent");}
  using(var badge=new GlassStatus{Text="AI OK",Active=true,Size=new Size(180,30),ForeColor=Color.FromArgb(74,222,128),BackColor=Color.FromArgb(34,41,51)})using(var bmp=new Bitmap(180,30)){badge.DrawToBitmap(bmp,new Rectangle(0,0,180,30));int green=0;for(int y=0;y<30;y++)for(int x=0;x<180;x++){var px=bmp.GetPixel(x,y);if(px.G>150&&px.G>px.R+50&&px.G>px.B+30)green++;}if(green<8)throw new Exception("Verified status not visible");}
  // Check real parent pixels, not a binary clipping mask. A gradient parent
  // deliberately differs from its BackColor; this catches opaque square corners.
  using(var card=new GlassCard{Size=new Size(220,100),BackColor=Color.FromArgb(23,29,37)})
  using(var badge=new GlassStatus{Size=new Size(180,30),Location=new Point(20,30)})
  using(var parentImage=new Bitmap(220,100))using(var childImage=new Bitmap(180,30)){
   card.DrawToBitmap(parentImage,new Rectangle(0,0,220,100));card.Controls.Add(badge);
   badge.Location=new Point(20,30);badge.DrawToBitmap(childImage,new Rectangle(0,0,180,30));
   if(badge.Region!=null||card.Region!=null)throw new Exception("Binary clip still applied");
   var expected=parentImage.GetPixel(badge.Left,badge.Top);
   var actual=childImage.GetPixel(0,0);
   if(Math.Abs(expected.R-actual.R)+Math.Abs(expected.G-actual.G)+Math.Abs(expected.B-actual.B)>12)throw new Exception("Gradient parent corner mismatch");
  }
  using(var stop2=new System.Threading.CancellationTokenSource()){stop2.Cancel();bool cancelled=false;try{ReadAloudText.OneCore("test",false,stop2.Token);}catch(OperationCanceledException){cancelled=true;}if(!cancelled)throw new Exception("Cancelled OneCore must not start process");}
  if(RoundedSurface.CardDiameter!=12f||RoundedSurface.ButtonDiameter!=10f)throw new Exception("Compact corner diameter");
  foreach(bool primary in new[]{true,false})using(var b=new ContrastButton(primary)){
   b.Text="Test";b.Size=new Size(150,32);
   foreach(bool enabled in new[]{true,false}){
    b.Enabled=enabled;
    double ratio=(L(b.TextColor)+.05)/(L(b.Surface)+.05);
    if(ratio<4.5||(L(b.TextColor)+.05)/(L(b.Highlight)+.05)<4.5)throw new Exception("Insufficient glass contrast");
    using(var bmp=new Bitmap(150,32)){
     b.DrawToBitmap(bmp,new Rectangle(0,0,150,32));
     int bright=0;for(int y=3;y<29;y++)for(int x=5;x<145;x++){var c=bmp.GetPixel(x,y);if(c.G>135&&c.B>150)bright++;}
     if(bright<10)throw new Exception("Text render missing");
     if(b.Region!=null)throw new Exception("Binary rounded clip remains");
     var background=Color.FromArgb(27,31,35);
     foreach(var pt in new[]{new Point(0,0),new Point(149,0),new Point(0,31),new Point(149,31)}){
      var px=bmp.GetPixel(pt.X,pt.Y);if(Math.Abs(px.R-background.R)+Math.Abs(px.G-background.G)+Math.Abs(px.B-background.B)>30)throw new Exception("Opaque square corner");
     }
     int blended=0;for(int y=0;y<6;y++)for(int x=0;x<6;x++){var px=bmp.GetPixel(x,y);if(px.ToArgb()!=background.ToArgb()&&px.ToArgb()!=b.Highlight.ToArgb())blended++;}
     if(blended<3)throw new Exception("Missing antialiased edge");
     if(bmp.GetPixel(75,2).ToArgb()==Color.FromArgb(27,31,35).ToArgb())throw new Exception("Rounded fill missing");
    }
   }
  }
 }
}
}
'@
# Resolve the actual .NET Framework GAC assembly, not a relative DLL name.
Add-Type -AssemblyName System.Speech
$speechAssembly=[System.Speech.Synthesis.SpeechSynthesizer].Assembly.Location
if (-not (Test-Path -LiteralPath $speechAssembly)) { throw 'System.Speech framework assembly unavailable' }
Add-Type -TypeDefinition $code -ReferencedAssemblies @('System.dll','System.Drawing.dll','System.Windows.Forms.dll',$speechAssembly) -Language CSharp
[Hnl.CadMcp.ContrastRegression]::Run()
$script=[regex]::Match($src,'(?s)internal const string OneCoreScript=@"(.*?)";').Groups[1].Value.Replace('""','"')
if([string]::IsNullOrWhiteSpace($script)){throw 'OneCore script missing'}
$tokens=$null;$parseErrors=$null;[void][System.Management.Automation.Language.Parser]::ParseInput($script,[ref]$tokens,[ref]$parseErrors)
if($parseErrors.Count){throw 'OneCore PowerShell parser failed'}
Write-Host 'R51 composited rounded edges and OneCore script syntax/cancellation PASS (not actual audio)'
Write-Host 'Standalone glass header spacing / dark button contrast/render PASS (not AutoCAD runtime)'
