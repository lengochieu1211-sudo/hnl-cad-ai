using System;
using System.Collections.Generic;
using System.Drawing;
using Font = System.Drawing.Font;
using Image = System.Drawing.Image;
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
 public class Commands {
  static PaletteSet palette;
  [CommandMethod("HNLCADAI", CommandFlags.Session)] public void Open() {
   if(palette==null) {
    palette=new PaletteSet("HNL Tool – CAD MCP Pro | 0.4.6 TEST R3",new Guid("72abf614-7fc3-4294-a4f8-2d752560690f"));
    palette.MinimumSize=new Size(380,420); palette.Size=new Size(455,760);
    palette.DockEnabled=DockSides.Left|DockSides.Right;
    palette.Style=PaletteSetStyles.ShowAutoHideButton|PaletteSetStyles.ShowCloseButton|PaletteSetStyles.ShowPropertiesMenu;
    palette.Add("Trợ lý AI",new PanelAI());
   }
   palette.Visible=true;
  }
  [CommandMethod("HNLAI",CommandFlags.Session)] public void Alias(){Open();}
 }
 class PanelAI:UserControl {
  // HCF dark theme tokens (VxtPaletteView.xaml.cs, reference 02ff90c5).
  static readonly Color background=Color.FromArgb(27,31,35), card=Color.FromArgb(37,42,48),
   border=Color.FromArgb(59,66,74), ink=Color.FromArgb(241,245,249),
   muted=Color.FromArgb(174,184,196), input=Color.FromArgb(30,35,40),
   inputBorder=Color.FromArgb(74,83,93), hover=Color.FromArgb(50,57,65),
   accent=Color.FromArgb(56,189,248), accentSoft=Color.FromArgb(16,47,62),
   accentBorder=Color.FromArgb(21,94,117), headerColor=Color.FromArgb(11,17,24);
  ComboBox provider,model; TextBox key,prompt,status,preview; Button fetch,probe,plan,draw; CheckBox zoomAfter; Label docLabel; Timer debounce; bool busy;
  Dictionary<string,object> pending; Document target; int targetUnits; ObjectId targetLayer;
  readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=2097152};
  public PanelAI(){
   Font=new Font("Segoe UI",10); BackColor=background; ForeColor=ink; Dock=DockStyle.Fill;
   var root=new TableLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,ColumnCount=1,Padding=new Padding(8),BackColor=background};root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Controls.Add(root);
   var header=new TableLayoutPanel{ColumnCount=2,Dock=DockStyle.Top,Height=70,BackColor=headerColor,Padding=new Padding(8),Margin=new Padding(0,0,0,8)};header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,56));header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   var logo=new PictureBox{Size=new Size(48,48),SizeMode=PictureBoxSizeMode.Zoom};try{using(var stream=typeof(PanelAI).Assembly.GetManifestResourceStream("HNL.Logo.png")){if(stream!=null)using(var im=Image.FromStream(stream))logo.Image=new Bitmap(im);}}catch{}
   header.Controls.Add(logo,0,0);header.Controls.Add(new Label{Text="HNL Tool – CAD MCP Pro\nTrợ lý thiết kế AutoCAD • R3 TEST",ForeColor=Color.White,Font=new Font("Segoe UI",11,FontStyle.Bold),Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},1,0);Add(root,header);
   var connection=Section(root,"01  •  KẾT NỐI AI");
   docLabel=Label("Bản vẽ hiện hành");docLabel.ForeColor=muted;Add(connection,docLabel);
   Add(connection,Label("Nhà cung cấp AI"));provider=DarkCombo(ComboBoxStyle.DropDownList);provider.Items.AddRange(new object[]{"Demo","Gemini","OpenAI","Claude","Grok","DeepSeek","Ollama"});Add(connection,provider);
   Add(connection,Label("API key (không lưu, có thể dùng biến môi trường)"));key=new TextBox{UseSystemPasswordChar=true,Dock=DockStyle.Top};StyleText(key);Add(connection,key);
   Add(connection,Label("Model khả dụng"));model=DarkCombo(ComboBoxStyle.DropDown);Add(connection,model);
   fetch=Button("Tải / kiểm tra danh sách model",false);Add(connection,fetch);
   probe=Button("Kiểm tra model AI (không vẽ)",false);Add(connection,probe);
   var request=Section(root,"02  •  YÊU CẦU VẼ");
   prompt=new TextBox{Multiline=true,Height=96,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Top,Text="Vẽ hình chữ nhật 6000 × 8000 từ (0,0), đường tròn tâm (3000,4000), bán kính 500 theo đơn vị bản vẽ."};StyleText(prompt);Add(request,prompt);
   plan=Button("Tạo kế hoạch / Demo",true);Add(request,plan);
   var result=Section(root,"03  •  XEM TRƯỚC VÀ THỰC HIỆN");
   preview=new TextBox{ReadOnly=true,Multiline=true,Height=145,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Top};StyleText(preview);Add(result,preview);
   zoomAfter=new CheckBox{Text="Hiển thị vùng vừa vẽ",Checked=true,AutoSize=true,ForeColor=ink,BackColor=card,FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false};zoomAfter.FlatAppearance.BorderColor=inputBorder;zoomAfter.FlatAppearance.CheckedBackColor=accentSoft;Add(result,zoomAfter);
   draw=Button("Xác nhận vẽ vào AutoCAD",true);draw.Enabled=false;Add(result,draw);
   var report=Section(root,"04  •  TRẠNG THÁI");
   status=new TextBox{ReadOnly=true,Multiline=true,Height=76,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Top};StyleText(status);Add(report,status);
   var footer=Label("Không tự lưu DWG • Không thực thi mã AI • Chỉ tạo hình 2D");footer.ForeColor=muted;Add(root,footer);
   debounce=new Timer{Interval=1600};debounce.Tick+=(s,e)=>{debounce.Stop();if(!busy && provider.Text!="Demo") LoadModels();};
   provider.SelectedIndexChanged+=(s,e)=>{InvalidatePlan();key.Clear();model.Items.Clear();model.Text="";key.Enabled=provider.Text!="Demo"&&provider.Text!="Ollama";model.Enabled=provider.Text!="Demo";fetch.Enabled=provider.Text!="Demo";probe.Enabled=provider.Text!="Demo";if(provider.Text=="Demo"){model.Text="offline-test";Say("Demo tạo hai hình mẫu, không cần API key hoặc Internet.");}else{Say("Nhập API key hoặc dùng biến môi trường. Đang chuẩn bị tải model.");Schedule();}};
   key.TextChanged+=(s,e)=>{InvalidatePlan();model.Items.Clear();model.Text="";debounce.Stop();if(!String.IsNullOrWhiteSpace(key.Text))Schedule();};model.TextChanged+=(s,e)=>InvalidatePlan();prompt.TextChanged+=(s,e)=>InvalidatePlan();fetch.Click+=(s,e)=>{debounce.Stop();LoadModels();};probe.Click+=(s,e)=>{debounce.Stop();Probe();};plan.Click+=(s,e)=>{debounce.Stop();Plan();};draw.Click+=(s,e)=>Apply();provider.SelectedIndex=0;
   RefreshDocument();VisibleChanged+=(s,e)=>{if(Visible)RefreshDocument();};
  }
  TableLayoutPanel Section(TableLayoutPanel root,string title){
   var frame=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=1,BackColor=border,Padding=new Padding(1),Margin=new Padding(0,0,0,8)};
   frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   var body=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=1,BackColor=card,Padding=new Padding(9),Margin=new Padding(0)};
   body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   Add(frame,body);Add(root,frame);
   var heading=Label(title);heading.ForeColor=accent;heading.Margin=new Padding(0,0,0,7);Add(body,heading);
   return body;
  }
  Label Label(string text){return new Label{Text=text,AutoSize=true,Dock=DockStyle.Top,ForeColor=ink,Font=new Font("Segoe UI",9,FontStyle.Bold),Margin=new Padding(0,6,0,3)};}
  void StyleText(TextBox t){t.BackColor=input;t.ForeColor=ink;t.BorderStyle=BorderStyle.FixedSingle;t.Margin=new Padding(0,2,0,4);}
  ComboBox DarkCombo(ComboBoxStyle style){
   var c=new ComboBox{DropDownStyle=style,Dock=DockStyle.Top,BackColor=input,ForeColor=ink,FlatStyle=FlatStyle.Flat,DrawMode=DrawMode.OwnerDrawFixed,IntegralHeight=false,MaxDropDownItems=12,Margin=new Padding(0,2,0,4)};
   c.ItemHeight=Math.Max(c.Font.Height+6,22);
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
   var b=new Button{Text=text,Height=36,Dock=DockStyle.Top,FlatStyle=FlatStyle.Flat,BackColor=primary?accentSoft:input,ForeColor=primary?accent:ink,Font=new Font("Segoe UI",10,FontStyle.Bold),Margin=new Padding(0,5,0,3),UseVisualStyleBackColor=false};
   b.FlatAppearance.BorderColor=primary?accentBorder:inputBorder;
   b.FlatAppearance.MouseOverBackColor=hover;b.FlatAppearance.MouseDownBackColor=accentSoft;
   b.EnabledChanged+=(s,e)=>{b.BackColor=b.Enabled?(primary?accentSoft:input):card;b.ForeColor=b.Enabled?(primary?accent:ink):muted;b.FlatAppearance.BorderColor=b.Enabled?(primary?accentBorder:inputBorder):border;};
   return b;
  }
  void Add(TableLayoutPanel p,Control c){int n=p.RowCount;p.RowCount=n+1;p.RowStyles.Add(new RowStyle(SizeType.AutoSize));p.Controls.Add(c,0,n);}
  void RefreshDocument(){var d=AcApp.DocumentManager.MdiActiveDocument;docLabel.Text=d==null?"Chưa có bản vẽ":"Bản vẽ: "+Path.GetFileName(d.Name)+" | INSUNITS="+(int)d.Database.Insunits;}
  void Say(string s){status.Text=s;}
  void Schedule(){debounce.Stop();if(!busy&&provider.Text!="Demo")debounce.Start();}
  void InvalidatePlan(){pending=null;draw.Enabled=false;preview.Clear();}
  void Busy(bool b){busy=b;provider.Enabled=!b;key.Enabled=!b&&provider.Text!="Demo"&&provider.Text!="Ollama";model.Enabled=!b&&provider.Text!="Demo";prompt.Enabled=!b;fetch.Enabled=!b&&provider.Text!="Demo";probe.Enabled=!b&&provider.Text!="Demo";plan.Enabled=!b;draw.Enabled=!b&&pending!=null;}
  Dictionary<string,object> Input(string action,int units){return new Dictionary<string,object>{{"Action",action},{"Provider",provider.Text},{"Model",model.Text.Trim()},{"Key",key.Text.Trim()},{"Prompt",action=="plan"?prompt.Text:""},{"Units",units}};}
  static Dictionary<string,object> Call(Dictionary<string,object> input){
   string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HNL","CAD MCP Pro","HNL-CAD-MCP.exe");if(!File.Exists(exe))throw new WinException("Thiếu AI Engine. Chạy lại bộ cài.");
   var serializer=new JavaScriptSerializer{MaxJsonLength=2097152};var psi=new ProcessStartInfo(exe,"--palette"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
   using(var p=Process.Start(psi)){byte[] data=Encoding.UTF8.GetBytes(serializer.Serialize(input));p.StandardInput.BaseStream.Write(data,0,data.Length);p.StandardInput.Close();var read=p.StandardOutput.ReadToEndAsync();if(!p.WaitForExit(120000)){try{p.Kill();}catch{}throw new WinException("AI quá thời gian chờ.");}string raw=read.GetAwaiter().GetResult();if(p.ExitCode!=0)throw new WinException("AI Engine không phản hồi hợp lệ.");var reply=serializer.Deserialize<Dictionary<string,object>>(raw);if(reply==null||!reply.ContainsKey("version")||Convert.ToString(reply["version"])!="0.4.6-test")throw new WinException("AI Engine khác phiên bản Palette. Cài / sửa chữa lại bộ cài 0.4.6.");if(!(bool)reply["ok"])throw new WinException(Convert.ToString(reply["error"]));return reply;}
  }
  async void LoadModels(){if(busy||provider.Text=="Demo")return;var input=Input("models",0);string old=model.Text;InvalidatePlan();Busy(true);Say("Đang tải danh sách model…");try{var reply=await Task.Run(()=>Call(input));var ids=(System.Collections.IEnumerable)reply["result"];model.Items.Clear();foreach(object id in ids)model.Items.Add(Convert.ToString(id));if(model.Items.Count>0){int i=model.Items.IndexOf(old);if(i<0&&provider.Text=="OpenAI"){for(int j=0;j<model.Items.Count;j++){string n=model.Items[j].ToString();if(n.StartsWith("gpt-")&&!n.Contains("audio")&&!n.Contains("realtime")&&!n.Contains("image")&&!n.Contains("transcribe")&&!n.Contains("tts")){i=j;break;}}}if(i<0&&provider.Text=="Gemini"){for(int j=0;j<model.Items.Count;j++){string n=model.Items[j].ToString();if(n.Contains("flash")&&!n.Contains("image")&&!n.Contains("tts")&&!n.Contains("live")){i=j;break;}}}if(i<0&&(provider.Text=="Gemini"||provider.Text=="OpenAI")){for(int j=0;j<model.Items.Count;j++){string n=model.Items[j].ToString().ToLowerInvariant();if((provider.Text=="Gemini"?n.StartsWith("gemini-"):(n.StartsWith("gpt-")||n.StartsWith("o1")||n.StartsWith("o3")||n.StartsWith("o4")))&&!n.Contains("image")&&!n.Contains("audio")&&!n.Contains("live")&&!n.Contains("tts")&&!n.Contains("realtime")&&!n.Contains("embedding")&&!n.Contains("transcribe")){i=j;break;}}}if(i>=0)model.SelectedIndex=i;else if(provider.Text!="Gemini"&&provider.Text!="OpenAI")model.SelectedIndex=0;else model.Text="";Say("Đã nhận "+model.Items.Count+" model. Nhấn Kiểm tra model AI để xác nhận quyền tạo nội dung.");}else{model.Text="";Say("Không có model. Ollama cần cài/tải model trước; API cần quyền truy cập.");}}catch(WinException e){model.Items.Clear();model.Text="";Say(e.Message);}finally{Busy(false);}}
  async void Probe(){if(busy||provider.Text=="Demo")return;if(String.IsNullOrWhiteSpace(model.Text)){Say("Tải danh sách và chọn model trước khi kiểm tra.");return;}InvalidatePlan();var input=Input("probe",4);Busy(true);Say("Đang thử tạo hình học bằng model đã chọn; không chỉnh sửa DWG…");try{await Task.Run(()=>Call(input));Say("Model AI đã trả đúng đường thẳng kiểm tra. Có thể tạo kế hoạch vẽ; chưa chỉnh sửa DWG.");}catch(WinException e){Say(e.Message);}finally{Busy(false);}}
  Document Context(){var d=AcApp.DocumentManager.MdiActiveDocument;if(d==null)throw new WinException("Mở bản vẽ trước khi vẽ.");if(!d.Editor.IsQuiescent)throw new WinException("AutoCAD đang chạy lệnh. Kết thúc lệnh rồi thử lại.");if(!d.Database.TileMode)throw new WinException("Chuyển sang Model trước khi vẽ.");if(!d.Editor.CurrentUserCoordinateSystem.IsEqualTo(Matrix3d.Identity))throw new WinException("Chuyển UCS về World trước khi vẽ.");return d;}
  async void Plan(){if(busy)return;InvalidatePlan();try{target=Context();targetUnits=(int)target.Database.Insunits;targetLayer=target.Database.Clayer;RefreshDocument();if(provider.Text!="Demo"&&String.IsNullOrWhiteSpace(model.Text))throw new WinException("Tải danh sách model và chọn model trước.");var input=Input("plan",targetUnits);Busy(true);Say("Đang tạo kế hoạch; chưa chỉnh sửa bản vẽ…");var reply=await Task.Run(()=>Call(input));if(!System.Object.ReferenceEquals(AcApp.DocumentManager.MdiActiveDocument,target)){RefreshDocument();Say("Đã chuyển bản vẽ trong lúc AI xử lý. Tạo lại kế hoạch trên bản vẽ hiện hành.");return;}var data=(Dictionary<string,object>)reply["result"];if(data.ContainsKey("message")){Say(Convert.ToString(data["message"]));return;}var shapes=(System.Collections.IEnumerable)data["shapes"];var sb=new StringBuilder();int n=0;foreach(object raw in shapes){var s=(Dictionary<string,object>)raw;sb.AppendLine((++n)+". "+Kind(Convert.ToString(s["kind"]))+"  "+json.Serialize(s));}preview.Text=sb.ToString();pending=data;Say("Kế hoạch có "+n+" đối tượng. Kiểm tra rồi xác nhận vẽ.");}catch(WinException e){Say(e.Message);}finally{Busy(false);}}
  string Kind(string k){switch(k){case "rectangle":return "Hình chữ nhật";case "circle":return "Đường tròn";case "line":return "Đường thẳng";case "polyline":return "Đa tuyến";case "text":return "Văn bản";default:return k;}}
  static double N(object o){double n=Convert.ToDouble(o,System.Globalization.CultureInfo.InvariantCulture);if(Double.IsNaN(n)||Double.IsInfinity(n)||Math.Abs(n)>1e9)throw new WinException("Tọa độ ngoài phạm vi.");return n;}
  static Point2d P(object o){var a=(System.Collections.IList)o;if(a.Count!=2)throw new WinException("Tọa độ không hợp lệ.");return new Point2d(N(a[0]),N(a[1]));}
  static Point3d P3(object o){var p=P(o);return new Point3d(p.X,p.Y,0);}
  Entity Make(Dictionary<string,object> s){string k=(string)s["kind"];switch(k){case "line":return new Line(P3(s["start"]),P3(s["end"]));case "circle":return new Circle(P3(s["center"]),Vector3d.ZAxis,N(s["radius"]));case "text":return new DBText{Position=P3(s["position"]),Height=N(s["height"]),TextString=(string)s["text"]};case "rectangle":{var a=P(s["start"]);var b=P(s["end"]);var pl=new Polyline(4);var pts=new[]{a,new Point2d(b.X,a.Y),b,new Point2d(a.X,b.Y)};for(int i=0;i<4;i++)pl.AddVertexAt(i,pts[i],0,0,0);pl.Closed=true;return pl;}case "polyline":{var a=(System.Collections.IList)s["points"];var pl=new Polyline(a.Count);for(int i=0;i<a.Count;i++)pl.AddVertexAt(i,P(a[i]),0,0,0);pl.Closed=(bool)s["closed"];return pl;}default:throw new WinException("Loại đối tượng không hỗ trợ.");}}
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
  void Apply(){if(busy||pending==null)return;var data=pending;pending=null;draw.Enabled=false;bool committed=false;int n=0;var handles=new List<string>();Extents3d? extents=null;try{
    var doc=Context();if(!System.Object.ReferenceEquals(doc,target)||targetUnits!=(int)doc.Database.Insunits||targetLayer!=doc.Database.Clayer)throw new WinException("Đã đổi bản vẽ, đơn vị hoặc layer. Tạo lại kế hoạch.");
    using(doc.LockDocument()){
     using(var tr=doc.Database.TransactionManager.StartTransaction()){
      var db=doc.Database;var layers=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);ObjectId lid=targetLayer;
      if(data.ContainsKey("layer")&&!String.IsNullOrEmpty(Convert.ToString(data["layer"]))){string name=Convert.ToString(data["layer"]);if(!layers.Has(name))throw new WinException("Layer không tồn tại: "+name);lid=layers[name];}
      var layer=(LayerTableRecord)tr.GetObject(lid,OpenMode.ForRead);if(layer.IsLocked||layer.IsOff||layer.IsFrozen)throw new WinException("Layer bị khóa, tắt hoặc đóng băng.");
      var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);var ms=(BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace],OpenMode.ForWrite);
      foreach(object raw in (System.Collections.IEnumerable)data["shapes"]){using(Entity ent=Make((Dictionary<string,object>)raw)){
       ent.SetDatabaseDefaults(db);ent.LayerId=lid;ms.AppendEntity(ent);tr.AddNewlyCreatedDBObject(ent,true);handles.Add(ent.Handle.ToString());n++;
       try{var e=ent.GeometricExtents;if(extents.HasValue){var acc=extents.Value;acc.AddExtents(e);extents=acc;}else extents=e;}catch(WinException){}
      }}
      tr.Commit();committed=true;
     }
     string note="Đã tạo "+n+" đối tượng trong Model. Handle: "+String.Join(", ",handles.ToArray())+". DWG chưa tự lưu.";
     try{if(zoomAfter.Checked&&extents.HasValue)FitNewObjects(doc,extents.Value);doc.Editor.Regen();}catch(WinException){note+=" Không tự zoom được; dùng ZOOM Extents.";}
     Say(note);doc.Editor.WriteMessage("\nHNL AI: "+note);
    }
   }catch(WinException e){Say(committed?"Đã commit "+n+" đối tượng; lỗi hiển thị sau khi vẽ: "+e.Message+". Không vẽ lại trước khi kiểm tra DWG.":"Không vẽ được: "+e.Message+". Giao dịch chưa xác nhận thành công; kiểm tra DWG.");}}
 }
}
