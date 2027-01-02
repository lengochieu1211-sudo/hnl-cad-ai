using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using CadApp=Autodesk.AutoCAD.ApplicationServices.Application;
#if HGP_NATIVE_ONLY
[assembly:ExtensionApplication(typeof(HNL.HGP.ShortcutHost))]
#endif
[assembly:CommandClass(typeof(HNL.HGP.Commands))]
namespace HNL.HGP
{
#if HGP_NATIVE_ONLY
    // No unprefixed command registration. AutoCAD's normal resolver always runs first.
    public sealed class ShortcutHost:IExtensionApplication {
        static readonly string FilePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HNL","GeometryPropertiesPro","shortcuts-v1.txt");
        internal static ShortcutChoices Choices=ShortcutChoices.Load(FilePath);
        readonly HashSet<Document> attached=new HashSet<Document>();
        Document pendingDoc;string pendingCommand;DateTime pendingTime;long revision;bool prompting;
        internal static void Save(ShortcutChoices choices){try{choices.Save(FilePath);Choices=choices;}catch{Choices.SetAll(false);throw;}}
        public void Initialize(){try{var docs=CadApp.DocumentManager;Commands.WriteRuntimeIdentity(docs.MdiActiveDocument,false);docs.DocumentCreated+=Created;docs.DocumentToBeDestroyed+=Destroyed;docs.DocumentToBeDeactivated+=Deactivated;foreach(Document doc in docs)Attach(doc);CadApp.Idle+=Idle;}catch{Terminate();}}
        public void Terminate(){try{Commands.ReleasePalette();}catch{}try{CadApp.Idle-=Idle;}catch{}try{var docs=CadApp.DocumentManager;docs.DocumentCreated-=Created;docs.DocumentToBeDestroyed-=Destroyed;docs.DocumentToBeDeactivated-=Deactivated;}catch{}foreach(var doc in attached.ToArray())Detach(doc);Cancel();}
        void Attach(Document doc){if(doc==null||!attached.Add(doc))return;doc.UnknownCommand+=Unknown;doc.CommandWillStart+=CommandStarted;doc.LispWillStart+=LispStarted;doc.CommandEnded+=CommandFinished;doc.CommandCancelled+=CommandFinished;doc.CommandFailed+=CommandFinished;}
        void Detach(Document doc){if(doc==null||!attached.Remove(doc))return;try{doc.UnknownCommand-=Unknown;doc.CommandWillStart-=CommandStarted;doc.LispWillStart-=LispStarted;doc.CommandEnded-=CommandFinished;doc.CommandCancelled-=CommandFinished;doc.CommandFailed-=CommandFinished;}catch{}}
        void Created(object sender,DocumentCollectionEventArgs e){try{Attach(e.Document);}catch{}}
        void Destroyed(object sender,DocumentCollectionEventArgs e){Cancel();Commands.PaletteDocChanged(e.Document);Detach(e.Document);}
        void Deactivated(object sender,DocumentCollectionEventArgs e){Cancel();Commands.PaletteDocChanged(e.Document);}
        void Cancel(){pendingDoc=null;pendingCommand=null;revision++;}
        void CommandStarted(object sender,CommandEventArgs e){Cancel();Commands.PaletteCommandStart(sender as Document,e.GlobalCommandName);}
        void CommandFinished(object sender,CommandEventArgs e){Commands.PaletteCommandEnd(sender as Document);}
        void LispStarted(object sender,LispWillStartEventArgs e){Cancel();Commands.PaletteCommandStart(sender as Document,"");}
        void Unknown(object sender,UnknownCommandEventArgs e){try{Cancel();var doc=sender as Document;var name=e.GlobalCommandName;if(prompting||doc==null||!ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument)||!Choices.Enabled(name))return;pendingDoc=doc;pendingCommand=name;pendingTime=DateTime.UtcNow;}catch{Cancel();}}
        static bool IsIdle(){try{return Convert.ToInt32(CadApp.GetSystemVariable("CMDACTIVE"),CultureInfo.InvariantCulture)==0;}catch{return false;}}
        void Idle(object sender,EventArgs e){
            if(prompting||pendingDoc==null)return;
            try{
                if(DateTime.UtcNow-pendingTime>TimeSpan.FromSeconds(5)||!ReferenceEquals(pendingDoc,CadApp.DocumentManager.MdiActiveDocument)||!Choices.Enabled(pendingCommand)){Cancel();return;}
                if(!IsIdle())return;
                var doc=pendingDoc;var name=pendingCommand;Cancel();long token=revision;prompting=true;
                try{
                    var answer=System.Windows.MessageBox.Show(HgpText.T("AutoCAD chưa nhận lệnh ","AutoCAD did not recognize ")+name+HgpText.T(". Dùng HGP_",". Run HGP_")+name.ToUpperInvariant()+HgpText.T(" thay thế?"," instead?"),HgpText.T("HGP – Lệnh tắt","HGP – Shortcuts"),System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question,System.Windows.MessageBoxResult.No);
                    string target=Choices.Fallback(name,revision==token&&ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument),IsIdle(),answer==System.Windows.MessageBoxResult.Yes);
                    if(target!=null)doc.SendStringToExecute(target+" ",false,false,true);
                }finally{prompting=false;}
            }catch{Cancel();prompting=false;}
        }
    }
#endif
    public sealed class Commands
    {
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Database,HgpPreferences> preferences=new System.Runtime.CompilerServices.ConditionalWeakTable<Database,HgpPreferences>();

#if HGP_NATIVE_ONLY
        static Autodesk.AutoCAD.Windows.PaletteSet palette;
        static System.Windows.Controls.ContentControl paletteHost;
        static HgpWindow paletteView;static Document viewDoc;static Database watchedDb;static bool refreshDue,runningAction,refreshFailed;
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Database,HashSet<ObjectId>> pickedByDoc=new System.Runtime.CompilerServices.ConditionalWeakTable<Database,HashSet<ObjectId>>();
        static HgpAction pendingAction=HgpAction.Close;static Document pendingDocument;static HgpWindow pendingView;static string pendingRoute;static DateTime pendingAt;static bool pendingStarted;static readonly TimeSpan PendingLifetime=TimeSpan.FromSeconds(10);
        static bool IdleCad(){try{return Convert.ToInt32(CadApp.GetSystemVariable("CMDACTIVE"),CultureInfo.InvariantCulture)==0;}catch{return false;}}
        static void StopWatching(){if(watchedDb!=null){try{watchedDb.ObjectModified-=OnChanged;watchedDb.ObjectAppended-=OnChanged;watchedDb.ObjectErased-=OnErased;}catch{}watchedDb=null;}refreshDue=false;refreshFailed=false;}
        static void StartWatching(Database db){if(ReferenceEquals(watchedDb,db))return;StopWatching();watchedDb=db;db.ObjectModified+=OnChanged;db.ObjectAppended+=OnChanged;db.ObjectErased+=OnErased;}
        static void MarkDirty(object sender){if(!ReferenceEquals(sender,watchedDb)||refreshDue)return;refreshDue=true;if(paletteHost!=null&&paletteHost.Dispatcher.CheckAccess())paletteHost.IsEnabled=false;}
        static void OnChanged(object sender,ObjectEventArgs e){MarkDirty(sender);}
        static void OnErased(object sender,ObjectErasedEventArgs e){MarkDirty(sender);}
        internal static void PaletteCommandStart(Document doc,string command){if(ReferenceEquals(doc,pendingDocument)){if(NativeRoutePolicy.IsRelay(command)){pendingStarted=true;RouteMessage(doc,HgpText.T("Bắt đầu lệnh chờ: ","Queued command started: ")+PendingName());}else CancelPaletteAction(HgpText.T("Lệnh CAD khác bắt đầu.","Another CAD command started."));}if(ReferenceEquals(doc,viewDoc)&&paletteHost!=null)paletteHost.IsEnabled=false;}
        internal static void PaletteCommandEnd(Document doc){if(ReferenceEquals(doc,pendingDocument)&&pendingStarted)CancelPaletteAction(HgpText.T("CAD kết thúc lệnh trước khi chuyển chức năng.","CAD command ended before dispatch."));if(ReferenceEquals(doc,viewDoc)&&paletteHost!=null&&!runningAction&&pendingDocument==null&&!refreshDue&&!refreshFailed)paletteHost.IsEnabled=true;}
        internal static void PaletteDocChanged(Document doc){if(ReferenceEquals(pendingDocument,doc))CancelPaletteAction(HgpText.T("Bản vẽ đã thay đổi.","Drawing changed."));if(ReferenceEquals(viewDoc,doc)){StopWatching();if(paletteView!=null)paletteView.PaletteAction=null;paletteView=null;viewDoc=null;if(paletteHost!=null){paletteHost.Content=null;paletteHost.IsEnabled=false;}}}
        // Focus is available in modern SDKs, but AutoCAD 2013 exposes no such managed member.
        static bool TryDrawingFocus(Document doc){try{var window=doc.Window;if(window==null)return false;var focus=window.GetType().GetMethod("Focus",Type.EmptyTypes);return focus!=null&&focus.ReturnType==typeof(bool)&&(bool)focus.Invoke(window,null);}catch(System.Reflection.TargetInvocationException){return false;}catch(System.Reflection.AmbiguousMatchException){return false;}}
        static void RouteMessage(Document doc,string message){try{if(doc!=null)doc.Editor.WriteMessage("\nHGP: "+message);}catch{}}
        static string PendingName(){return pendingAction==HgpAction.Native?pendingRoute:pendingAction.ToString();}
        static void CancelPaletteAction(string reason=null){var doc=pendingDocument;var route=PendingName();pendingDocument=null;pendingView=null;pendingRoute=null;pendingAction=HgpAction.Close;pendingStarted=false;if(doc!=null&&!string.IsNullOrEmpty(reason))RouteMessage(doc,HgpText.T("Đã hủy lệnh chờ ","Queued action cancelled ")+route+": "+reason);}
        internal static void ReleasePalette(){paletteNamePending=false;CancelPaletteAction(HgpText.T("Đóng palette.","Palette closed."));StopWatching();try{CadApp.Idle-=PaletteIdle;}catch{}if(paletteView!=null)paletteView.PaletteAction=null;paletteView=null;viewDoc=null;if(paletteHost!=null)paletteHost.Content=null;if(palette!=null){try{palette.Visible=false;palette.Dispose();}catch{}palette=null;}paletteHost=null;}
        static DateTime lastThemeCheck;static bool paletteNamePending;
        static void RefreshPaletteTitle(Document doc,string phase){if(palette==null||!palette.Visible)return;try{string before=palette.Name;palette.Name=BuildInfo.Title;string after=palette.Name;if(!string.Equals(before,after,StringComparison.Ordinal)||!string.Equals(after,BuildInfo.Title,StringComparison.Ordinal))doc.Editor.WriteMessage("\nHGP palette title "+phase+": "+before+" -> "+after);}catch(System.Exception ex){doc.Editor.WriteMessage("\nHGP palette title: "+ex.Message);}}
        static void PaletteIdle(object sender,EventArgs e){if(palette==null)return;if(!palette.Visible){paletteNamePending=false;if(pendingDocument!=null&&!pendingStarted)CancelPaletteAction(HgpText.T("Palette đã ẩn trước khi lệnh bắt đầu.","Palette hidden before command start."));return;}var doc=CadApp.DocumentManager.MdiActiveDocument;if(pendingDocument!=null&&(!ReferenceEquals(doc,pendingDocument)||!pendingStarted&&DateTime.UtcNow-pendingAt>PendingLifetime)){CancelPaletteAction(HgpText.T("Hết thời gian chờ hoặc đổi bản vẽ; bấm lại.","Queue expired or drawing changed; click again."));if(paletteHost!=null)paletteHost.IsEnabled=true;}if(doc==null||!IdleCad()||runningAction)return;if(paletteNamePending){paletteNamePending=false;RefreshPaletteTitle(doc,"Idle");}if(ReferenceEquals(doc,viewDoc)){if(refreshDue&&pendingDocument==null&&paletteView!=null){try{paletteHost.IsEnabled=false;paletteView.MarkRowsStale();using(doc.LockDocument()){var ids=pickedByDoc.GetValue(doc.Database,_=>new HashSet<ObjectId>());ids.RemoveWhere(id=>id.IsNull||!id.IsValid||id.Database!=doc.Database);paletteView.RefreshRows(ReadRows(doc.Database,ids.Where(id=>!id.IsErased)));}refreshDue=false;}catch(System.Exception ex){refreshDue=false;refreshFailed=true;doc.Editor.WriteMessage("\nHGP: "+ex.Message);return;}}if(pendingDocument==null&&paletteHost!=null&&!refreshFailed)paletteHost.IsEnabled=true;if(DateTime.UtcNow-lastThemeCheck>TimeSpan.FromSeconds(1)){lastThemeCheck=DateTime.UtcNow;if(paletteView!=null)paletteView.RefreshCadTheme(CadDark());}return;}try{using(doc.LockDocument())PaintPalette(doc);}catch(System.Exception ex){doc.Editor.WriteMessage("\nHGP: "+ex.Message);}}
        static void PaintPalette(Document doc){
            var db=doc.Database;var prefs=preferences.GetValue(db,_=>new HgpPreferences());prefs.CadDark=CadDark();HgpSkins.Load(prefs);prefs.SaveAppearance=HgpSkins.Save;prefs.SaveLanguage=HgpText.SavePreference;prefs.Shortcuts=ShortcutHost.Choices;prefs.SaveShortcuts=ShortcutHost.Save;
            try{int d=Convert.ToInt32(CadApp.GetSystemVariable("DIMDSEP"),CultureInfo.InvariantCulture);if(d==44||d==46)prefs.Decimal=(char)d;}catch{}
            var ids=pickedByDoc.GetValue(db,_=>new HashSet<ObjectId>());ids.RemoveWhere(id=>id.IsNull||!id.IsValid||id.Database!=db);
            if(paletteView!=null)paletteView.PaletteAction=null;
            var window=new HgpWindow(ReadRows(db,ids.Where(id=>!id.IsErased)),prefs.Scale,false,"",prefs);
            window.PaletteAction=action=>{
                if(!ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument)||!ReferenceEquals(window,paletteView)){RouteMessage(CadApp.DocumentManager.MdiActiveDocument,HgpText.T("Palette đã đổi bản vẽ; mở lại HGP.","Palette drawing changed; reopen HGP."));return;}if(pendingDocument!=null){RouteMessage(doc,HgpText.T("Đang chờ lệnh trước.","Another action is queued."));return;}
                if(window.Current!=null)prefs.Scale=window.Scale;
                if(action==HgpAction.Close){palette.Visible=false;CancelPaletteAction(HgpText.T("Đóng palette.","Palette closed."));return;}if(refreshDue||refreshFailed){doc.Editor.WriteMessage("\n"+HgpText.T("Đang chờ cập nhật số đo; thử lại.","Waiting for measurement refresh; retry."));return;}
                if(action==HgpAction.Reopen){using(doc.LockDocument())PaintPalette(doc);return;}
                if(!NativeRoutePolicy.Allowed(action,window.LegacyCommand)){RouteMessage(doc,HgpText.T("Lệnh chưa hợp lệ: ","Action not allowed: ")+window.LegacyCommand);return;}
                if(!IdleCad()){doc.Editor.WriteMessage("\n"+HgpText.T("Kết thúc lệnh CAD hiện tại trước.","Finish the active CAD command first."));return;}
                pendingDocument=doc;pendingView=window;pendingAction=action;pendingRoute=window.LegacyCommand;pendingAt=DateTime.UtcNow;pendingStarted=false;paletteHost.IsEnabled=false;
                RouteMessage(doc,HgpText.T("Đã xếp lệnh: ","Action queued: ")+PendingName());
                try{bool focused=TryDrawingFocus(doc);if(!focused)RouteMessage(doc,HgpText.T("CAD chưa xác nhận focus; thử chuyển lệnh vào bản vẽ hiện tại.","CAD focus not confirmed; attempting the current drawing relay."));
                    if(!ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument)||!ReferenceEquals(doc,pendingDocument)||!IdleCad()){CancelPaletteAction(HgpText.T("Bản vẽ hoặc trạng thái lệnh đã đổi.","Drawing or command state changed."));paletteHost.IsEnabled=true;return;}
                    doc.SendStringToExecute("HGP ",false,false,true);
                }catch(System.Exception ex){CancelPaletteAction(ex.Message);paletteHost.IsEnabled=true;}
            };
            paletteView=window;viewDoc=doc;StartWatching(db);refreshDue=false;refreshFailed=false;paletteHost.Content=window.TakePaletteContent();paletteHost.IsEnabled=true;
        }
        static void ShowPalette(Document doc){
            if(palette==null){paletteHost=new System.Windows.Controls.ContentControl();palette=new Autodesk.AutoCAD.Windows.PaletteSet(BuildInfo.Title,new Guid("D9DDF44E-9D7D-4A9C-AF84-2DBBAA4E137C")){Style=Autodesk.AutoCAD.Windows.PaletteSetStyles.ShowAutoHideButton|Autodesk.AutoCAD.Windows.PaletteSetStyles.ShowCloseButton|Autodesk.AutoCAD.Windows.PaletteSetStyles.ShowPropertiesMenu,DockEnabled=Autodesk.AutoCAD.Windows.DockSides.Left|Autodesk.AutoCAD.Windows.DockSides.Right,MinimumSize=new System.Drawing.Size(540,420),Size=new System.Drawing.Size(620,710),KeepFocus=false};palette.AddVisual("HGP",paletteHost);CadApp.Idle+=PaletteIdle;}
            if(!ReferenceEquals(viewDoc,doc)||paletteHost.Content==null||refreshFailed)PaintPalette(doc);
            palette.Visible=true;RefreshPaletteTitle(doc,"Visible");paletteNamePending=true;if(paletteHost!=null&&pendingDocument==null&&!runningAction)paletteHost.IsEnabled=true;
        }
        static void OpenPaletteCommand(Document doc){
            var db=doc.Database;var ed=doc.Editor;var ids=pickedByDoc.GetValue(db,_=>new HashSet<ObjectId>());
            if(pendingDocument!=null){
                var action=pendingAction;var route=pendingRoute;string label=PendingName();
                bool valid=NativeRoutePolicy.CanRun(action,route,ReferenceEquals(pendingDocument,doc),ReferenceEquals(pendingView,paletteView)&&ReferenceEquals(viewDoc,doc),palette!=null&&(palette.Visible||pendingStarted),pendingStarted||DateTime.UtcNow-pendingAt<=PendingLifetime);
                if(!valid){CancelPaletteAction(HgpText.T("Lệnh chờ không còn hợp lệ; bấm lại.","Queued action is no longer valid; click again."));if(paletteHost!=null&&!refreshDue&&!refreshFailed)paletteHost.IsEnabled=true;return;}
                CancelPaletteAction();if(paletteHost!=null)paletteHost.IsEnabled=false;runningAction=true;RouteMessage(doc,HgpText.T("Thực hiện: ","Running: ")+label);
                var prefs=preferences.GetValue(db,_=>new HgpPreferences());
                try{
                    if(action==HgpAction.Native){RunNative(doc,route,prefs.Dark,prefs.Scale,route=="TKT"?ids.ToArray():null,route=="TKT"?(Action<ObjectId[]>)(changed=>{ids.Clear();foreach(var id in changed)ids.Add(id);}):null);RouteMessage(doc,HgpText.T("Đã kết thúc giao diện/lệnh: ","Action returned: ")+label+HgpText.T("; xem kết quả ở trên.",": see preceding result."));}
                    else if(action==HgpAction.Add||action==HgpAction.Remove){var pick=ed.GetSelection();if(pick.Status==PromptStatus.OK&&pick.Value!=null){foreach(var id in pick.Value.GetObjectIds())if(action==HgpAction.Add)ids.Add(id);else ids.Remove(id);RouteMessage(doc,HgpText.T("Đối tượng hiện có: ","Current objects: ")+ids.Count);}else RouteMessage(doc,HgpText.T("Đã hủy chọn đối tượng.","Object selection cancelled."));}
                }catch(System.Exception ex){RouteMessage(doc,HgpText.T("Lệnh lỗi ","Action failed ")+label+": "+ex.Message);throw;}
                finally{runningAction=false;if(ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument)&&palette!=null&&palette.Visible){try{if(paletteView!=null&&ReferenceEquals(viewDoc,doc)){ids.RemoveWhere(id=>id.IsNull||!id.IsValid||id.IsErased||id.Database!=db);paletteView.RefreshRows(ReadRows(db,ids.Where(id=>!id.IsErased)));refreshDue=false;paletteHost.IsEnabled=true;}else PaintPalette(doc);}catch{refreshDue=true;if(paletteHost!=null)paletteHost.IsEnabled=false;throw;}}}
                return;
            }
            WriteRuntimeIdentity(doc,false);var initial=ed.SelectImplied();if(initial.Status==PromptStatus.OK&&initial.Value!=null){ids.Clear();foreach(var id in initial.Value.GetObjectIds())ids.Add(id);if(ReferenceEquals(doc,viewDoc))PaintPalette(doc);}ShowPalette(doc);
        }
#endif
        internal static void WriteRuntimeIdentity(Document doc,bool detailed){
            if(doc==null)return;
            var ed=doc.Editor;var asm=typeof(Commands).Assembly;
            try{
                string loc=asm.Location;
                ed.WriteMessage("\nHGP runtime: "+BuildInfo.Version+" | "+BuildInfo.Stamp+" | assembly "+asm.GetName().Version+" | "+loc);
                if(!detailed)return;
                ed.WriteMessage("\nHGP MVID: "+asm.ManifestModule.ModuleVersionId);
                try{ed.WriteMessage("\nHGP ACADVER: "+Convert.ToString(CadApp.GetSystemVariable("ACADVER"),CultureInfo.InvariantCulture));}catch{}
#if HGP_NATIVE_ONLY
                ed.WriteMessage("\nHGP palette actual: "+(palette==null?"(not created)":palette.Name));
                ed.WriteMessage("\nHGP palette expected: "+BuildInfo.Title);
#endif
                if(!string.IsNullOrEmpty(loc)&&File.Exists(loc)){
                    ed.WriteMessage("\nHGP on-disk file version: "+System.Diagnostics.FileVersionInfo.GetVersionInfo(loc).FileVersion);
                    using(var hash=System.Security.Cryptography.SHA256.Create())using(var stream=File.OpenRead(loc))ed.WriteMessage("\nHGP on-disk SHA256: "+BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant());
                    var parent=Directory.GetParent(Path.GetDirectoryName(loc));if(parent!=null&&parent.Parent!=null){
                        var manifest=Path.Combine(parent.Parent.FullName,"PackageContents.xml");if(File.Exists(manifest)){ed.WriteMessage("\nHGP manifest: "+manifest);if(new FileInfo(manifest).Length<1024*1024){var match=System.Text.RegularExpressions.Regex.Match(File.ReadAllText(manifest),"AppVersion=\"([^\"]+)\"");if(match.Success)ed.WriteMessage("\nHGP manifest version: "+match.Groups[1].Value);}}
                    }
                }
                foreach(var other in AppDomain.CurrentDomain.GetAssemblies()){
                    if(ReferenceEquals(other,asm)||!string.Equals(other.GetName().Name,asm.GetName().Name,StringComparison.OrdinalIgnoreCase))continue;
                    try{ed.WriteMessage("\nHGP other loaded assembly: "+other.GetName().Version+" | "+other.ManifestModule.ModuleVersionId+" | "+other.Location);}catch(System.Exception ex){ed.WriteMessage("\nHGP other loaded assembly: "+ex.Message);}
                }
#if HGP_NATIVE_ONLY
                RefreshPaletteTitle(doc,"Diagnostic");
#endif
            }catch(System.Exception ex){ed.WriteMessage("\nHGP runtime diagnostic: "+ex.Message);}
        }
        [CommandMethod("HGP_DIAG",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)]
        public void DiagnoseInstall(){WriteRuntimeIdentity(CadApp.DocumentManager.MdiActiveDocument,true);}
        [CommandMethod("HGP",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)]
        public void Open(){
            var doc=CadApp.DocumentManager.MdiActiveDocument;if(doc==null)return;
#if HGP_NATIVE_ONLY
            try{OpenPaletteCommand(doc);}catch(System.Exception ex){doc.Editor.WriteMessage("\nHGP: "+ex.Message);}return;
#else
            var db=doc.Database;var ed=doc.Editor;
            var ids=new HashSet<ObjectId>();var prefs=preferences.GetValue(db,_=>new HgpPreferences());prefs.CadDark=CadDark();HgpSkins.Load(prefs);prefs.SaveAppearance=HgpSkins.Save;prefs.SaveLanguage=HgpText.SavePreference;double scale=prefs.Scale;try{var d=Convert.ToInt32(CadApp.GetSystemVariable("DIMDSEP"),CultureInfo.InvariantCulture);if(d==44||d==46)prefs.Decimal=(char)d;}catch{}
            try{
                var initial=ed.SelectImplied();if(initial.Status==PromptStatus.OK&&initial.Value!=null)foreach(var id in initial.Value.GetObjectIds())ids.Add(id);
#if !HGP_NATIVE_ONLY
                string resource=Resources();
#endif
                while(true){
                    var rows=ReadRows(db,ids);
#if HGP_NATIVE_ONLY
                    prefs.Shortcuts=ShortcutHost.Choices;prefs.SaveShortcuts=ShortcutHost.Save;var window=new HgpWindow(rows,scale,false,"",prefs);
#else
                    string exec=null,error="";
                    try{foreach(var m in Payload.Modules)exec=Payload.VerifyInstalled(resource,m.Commands[0]);}catch(System.Exception ex){exec=null;error=ex.Message;}
                    var window=new HgpWindow(rows,scale,exec!=null,error,prefs);
#endif
                    CadApp.ShowModalWindow(window);if(window.Current!=null){scale=window.Scale;prefs.Scale=scale;}
                    if(!ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument))return;
                    if(window.Action==HgpAction.Close)return;if(window.Action==HgpAction.Reopen)continue;
                    if(window.Action==HgpAction.Native){
                        RunNative(doc,window.LegacyCommand,prefs.Dark,scale,window.LegacyCommand=="TKT"?ids.ToArray():null);return;
                    }
#if !HGP_NATIVE_ONLY
                    if(window.Action==HgpAction.Legacy){
                        if(window.LegacyCommand=="TKT"){
                            var eligible=new HashSet<string>(rows.Where(x=>x.Included).Select(x=>x.Handle));
                            ed.SetImpliedSelection(ids.Where(x=>eligible.Contains(x.Handle.ToString())).ToArray());
                        }
                        Route(doc,window.LegacyCommand,scale);
                        return;
                    }
#endif
                    var pick=ed.GetSelection();if(pick.Status!=PromptStatus.OK||pick.Value==null)continue;
                    foreach(var id in pick.Value.GetObjectIds())if(window.Action==HgpAction.Add)ids.Add(id);else ids.Remove(id);
                }
            }catch(System.Exception ex){ed.WriteMessage("\nHGP: "+ex.Message);}
#endif
        }
        static bool CadDark(){try{return Convert.ToInt32(CadApp.GetSystemVariable("COLORTHEME"),CultureInfo.InvariantCulture)==0;}catch{return true;}}
        static void RunNative(Document doc,string command,bool dark=true,double scale=0.001,IEnumerable<ObjectId> measuredSource=null,Action<ObjectId[]> updateMeasured=null){switch(command){case "TKT":NativeTktCad.Run(doc,dark,scale,measuredSource,updateMeasured);break;case "AF":NativeFieldCad.Run(doc,FieldMeasure.AreaConverted);break;case "AFM":NativeFieldCad.Run(doc,FieldMeasure.AreaRaw);break;case "LF":NativeFieldCad.Run(doc,FieldMeasure.LengthConverted);break;case "LFM":NativeFieldCad.Run(doc,FieldMeasure.LengthRaw);break;case "BF":NativeFieldCad.Run(doc,FieldMeasure.BlockCount);break;case "BAS":case "HNLATTSEL":case "HNLSEL":NativeBasCad.Run(doc,false);break;case "BASC":NativeBasCad.RunCell(doc);break;case "BASD":NativeBasCad.Run(doc,true);break;case "CFM":case "APFIELD":case "CFA":case "CFE":case "CFL":case "CFB":case "CFS":NativeFieldAuditCad.Run(doc,command,dark);break;case "OFT":NativeOftCad.Run(doc);break;case "FIELDOBJECTS":NativeFieldObjectsCad.Run(doc);break;default:throw new InvalidOperationException(HgpText.T("Lệnh không hợp lệ.","Invalid command."));}}
#if !HGP_NATIVE_ONLY
        static string Resources(){return Path.Combine(Directory.GetParent(Path.GetDirectoryName(typeof(Commands).Assembly.Location)).Parent.FullName,"Resources");}
        static void Route(Document doc,string command,double scale){
            var module=Payload.Resolve(command);var exe=Payload.VerifyInstalled(Resources(),command);
            if(module.Key!="BAS"){
                int ctl=Convert.ToInt32(CadApp.GetSystemVariable("UNDOCTL"),CultureInfo.InvariantCulture);
                if((ctl&1)==0||(ctl&2)!=0||(ctl&8)!=0)throw new InvalidOperationException(HgpText.T("Cần UNDO đầy đủ; kết thúc nhóm UNDO hiện tại trước.","Full UNDO is required. Close the current UNDO group first."));
            }
            if(command=="OFT"&&System.Windows.MessageBox.Show(HgpText.T("OFT tạo đối tượng offset, cập nhật Field và xóa đối tượng gốc. Kiểm tra bản sao DWG trước. Tiếp tục?","OFT creates offset geometry, updates fields and deletes the original. Test on a copy of the DWG first. Continue?"),HgpText.T("HGP – Xác nhận","HGP – Confirmation"),System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Warning,System.Windows.MessageBoxResult.No)!=System.Windows.MessageBoxResult.Yes)return;
            string lp=exe.Replace('\\','/').Replace("\"","\\\"");
            string argument=command=="TKT"?" "+scale.ToString("G17",CultureInfo.InvariantCulture):"";
            doc.SendStringToExecute("(progn (load \""+lp+"\") ("+module.Call(command)+argument+")) ",true,false,false);
        }
#endif
        static void Direct(string command){var doc=CadApp.DocumentManager.MdiActiveDocument;if(doc==null)return;try{if(command=="FIELDOBJECTS"){NativeFieldObjectsCad.Run(doc);return;}if(command=="BASC"){NativeBasCad.RunCell(doc);return;}
#if HGP_NATIVE_ONLY
            var prefs=preferences.GetValue(doc.Database,_=>new HgpPreferences());prefs.CadDark=CadDark();HgpSkins.Load(prefs);prefs.Dark=prefs.ThemeMode=="auto"?prefs.CadDark:prefs.ThemeMode=="dark";HgpSkins.Current=prefs.Skin;RunNative(doc,command,prefs.Dark,prefs.Scale);
#else
            Route(doc,command,0.001);
#endif
        }catch(System.Exception ex){doc.Editor.WriteMessage("\nHGP: "+ex.Message);}}
        [CommandMethod("HGP_TKT",CommandFlags.Modal|CommandFlags.UsePickSet)] public void RunTKT(){Direct("TKT");}
        [CommandMethod("HGP_CFE",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void RunCFE(){Direct("CFE");}
        [CommandMethod("HGP_CFA",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void RunCFA(){Direct("CFA");}
        [CommandMethod("HGP_CFL",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void RunCFL(){Direct("CFL");}
        [CommandMethod("HGP_CFB",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void RunCFB(){Direct("CFB");}
        [CommandMethod("HGP_CFS",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void RunCFS(){Direct("CFS");}
        [CommandMethod("HGP_CFM",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void RunCFM(){Direct("CFM");}
        [CommandMethod("HGP_APFIELD",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void RunAPFIELD(){Direct("APFIELD");}
        [CommandMethod("HGP_HNLATTSEL",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void RunHNLATTSEL(){Direct("HNLATTSEL");}
        [CommandMethod("HGP_BASC",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void RunBASC(){Direct("BASC");}
        [CommandMethod("HGP_NATIVE_BASC",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void NativeBASC(){Direct("BASC");}
        [CommandMethod("HGP_BASD",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void RunBASD(){Direct("BASD");}
        [CommandMethod("HGP_BAS",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void RunBAS(){Direct("BAS");}
        [CommandMethod("HGP_HNLSEL",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void RunHNLSEL(){Direct("HNLSEL");}
        [CommandMethod("HGP_LFM",CommandFlags.Modal|CommandFlags.UsePickSet)] public void RunLFM(){Direct("LFM");}
        [CommandMethod("HGP_LF",CommandFlags.Modal|CommandFlags.UsePickSet)] public void RunLF(){Direct("LF");}
        [CommandMethod("HGP_AFM",CommandFlags.Modal|CommandFlags.UsePickSet)] public void RunAFM(){Direct("AFM");}
        [CommandMethod("HGP_AF",CommandFlags.Modal|CommandFlags.UsePickSet)] public void RunAF(){Direct("AF");}
        [CommandMethod("HGP_BF",CommandFlags.Modal|CommandFlags.UsePickSet)] public void RunBF(){Direct("BF");}
        [CommandMethod("HGP_FIELDOBJECTS",CommandFlags.Modal|CommandFlags.UsePickSet)] public void RunFieldObjects(){Direct("FIELDOBJECTS");}
        [CommandMethod("HGP_NATIVE_FIELDOBJECTS",CommandFlags.Modal|CommandFlags.UsePickSet)] public void NativeFieldObjects(){Direct("FIELDOBJECTS");}
        [CommandMethod("HGP_OFT",CommandFlags.Modal|CommandFlags.UsePickSet)] public void RunOFT(){Direct("OFT");}
        static void NativeMeasure(FieldMeasure mode){var doc=CadApp.DocumentManager.MdiActiveDocument;if(doc==null)return;try{NativeFieldCad.Run(doc,mode);}catch(System.Exception ex){doc.Editor.WriteMessage("\nHGP C# TEST: "+ex.Message);}}
        static void NativeSelect(bool diag){var doc=CadApp.DocumentManager.MdiActiveDocument;if(doc==null)return;try{NativeBasCad.Run(doc,diag);}catch(System.Exception ex){doc.Editor.WriteMessage("\nHGP C# TEST: "+ex.Message);}}
        [CommandMethod("HGP_NATIVE_TKT",CommandFlags.Modal|CommandFlags.UsePickSet)] public void NativeTKT(){var doc=CadApp.DocumentManager.MdiActiveDocument;if(doc==null)return;try{NativeTktCad.Run(doc);}catch(System.Exception ex){doc.Editor.WriteMessage("\nHGP C# TEST: "+ex.Message);}}
        [CommandMethod("HGP_NATIVE_AF",CommandFlags.Modal|CommandFlags.UsePickSet)] public void NativeAF(){NativeMeasure(FieldMeasure.AreaConverted);}
        [CommandMethod("HGP_NATIVE_AFM",CommandFlags.Modal|CommandFlags.UsePickSet)] public void NativeAFM(){NativeMeasure(FieldMeasure.AreaRaw);}
        [CommandMethod("HGP_NATIVE_LF",CommandFlags.Modal|CommandFlags.UsePickSet)] public void NativeLF(){NativeMeasure(FieldMeasure.LengthConverted);}
        [CommandMethod("HGP_NATIVE_LFM",CommandFlags.Modal|CommandFlags.UsePickSet)] public void NativeLFM(){NativeMeasure(FieldMeasure.LengthRaw);}
        [CommandMethod("HGP_NATIVE_BF",CommandFlags.Modal|CommandFlags.UsePickSet)] public void NativeBF(){NativeMeasure(FieldMeasure.BlockCount);}
        [CommandMethod("HGP_NATIVE_BAS",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void NativeBAS(){NativeSelect(false);}
        [CommandMethod("HGP_NATIVE_HNLATTSEL",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void NativeHNLATTSEL(){NativeSelect(false);}
        [CommandMethod("HGP_NATIVE_HNLSEL",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void NativeHNLSEL(){NativeSelect(false);}
        [CommandMethod("HGP_NATIVE_BASD",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void NativeBASD(){NativeSelect(true);}
        static void NativeAudit(string entry){var doc=CadApp.DocumentManager.MdiActiveDocument;if(doc==null)return;try{NativeFieldAuditCad.Run(doc,entry);}catch(System.Exception ex){doc.Editor.WriteMessage("\nHGP C# TEST: "+ex.Message);}}
        [CommandMethod("HGP_NATIVE_CFM",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void NativeCFM(){NativeAudit("CFM");}
        [CommandMethod("HGP_NATIVE_APFIELD",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void NativeAPFIELD(){NativeAudit("APFIELD");}
        [CommandMethod("HGP_NATIVE_CFE",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void NativeCFE(){NativeAudit("CFE");}
        [CommandMethod("HGP_NATIVE_CFA",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void NativeCFA(){NativeAudit("CFA");}
        [CommandMethod("HGP_NATIVE_CFL",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void NativeCFL(){NativeAudit("CFL");}
        [CommandMethod("HGP_NATIVE_CFB",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void NativeCFB(){NativeAudit("CFB");}
        [CommandMethod("HGP_NATIVE_CFS",CommandFlags.Modal|CommandFlags.UsePickSet|CommandFlags.Redraw)] public void NativeCFS(){NativeAudit("CFS");}
        [CommandMethod("HGP_NATIVE_OFT",CommandFlags.Modal|CommandFlags.UsePickSet)] public void NativeOFT(){var doc=CadApp.DocumentManager.MdiActiveDocument;if(doc==null)return;try{NativeOftCad.Run(doc);}catch(System.Exception ex){doc.Editor.WriteMessage("\nHGP OFT C# TEST: "+ex.Message);}}
        [CommandMethod("HGP_NATIVE_CFE_PREVIEW",CommandFlags.Modal|CommandFlags.UsePickSet)] public void NativeCFEPreview(){var doc=CadApp.DocumentManager.MdiActiveDocument;if(doc==null)return;try{NativeRepairPreviewCad.Run(doc);}catch(System.Exception ex){doc.Editor.WriteMessage("\nHGP CFE C# TEST: "+ex.Message);}}
        [CommandMethod("HGP_NATIVE_EXCEL",CommandFlags.Modal|CommandFlags.UsePickSet)] public void NativeExcel(){var doc=CadApp.DocumentManager.MdiActiveDocument;if(doc==null)return;try{NativeExcelCad.Run(doc);}catch(System.Exception ex){doc.Editor.WriteMessage("\nHGP Excel C# TEST: "+ex.Message);}}
        internal static List<MeasureRow> ReadRows(Database db,IEnumerable<ObjectId> ids){
            var list=new List<MeasureRow>();
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in ids){
                    try{
                        var e=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(e==null)continue;
                        string kind=e.GetRXClass().DxfName??e.GetType().Name;string handle=id.Handle.ToString();
                        double? length=null,area=null,volume=null,fieldLength=null;string lengthProperty=null;bool curveExists=false;object com=null;
                        var curve=e as Curve;
                        if(curve!=null){try{double end=curve.EndParam;curveExists=true;length=curve.GetDistanceAtParameter(end);}catch{}}
                        try{com=e.AcadObject;}catch{}
                        try{if(com!=null)foreach(var p in new[]{"Length","Circumference","ArcLength","Perimeter"}){fieldLength=Number(com,p);if(fieldLength.HasValue){lengthProperty=p;break;}}if(!length.HasValue)length=fieldLength;
                        if(com!=null){area=Number(com,"Area");volume=Number(com,"Volume");}}finally{if(com!=null&&System.Runtime.InteropServices.Marshal.IsComObject(com))try{System.Runtime.InteropServices.Marshal.ReleaseComObject(com);}catch{}}
                        bool include=curveExists||area.HasValue||volume.HasValue||new[]{"HATCH","REGION","TEXT","MTEXT","INSERT"}.Contains(kind,StringComparer.OrdinalIgnoreCase);
                        list.Add(new MeasureRow(handle,kind,area,length,volume,include,fieldLength,lengthProperty,true));
                    }catch{try{list.Add(new MeasureRow(id.Handle.ToString(),"?",null,null,null,false));}catch{}}
                }
                tr.Commit();
            }return list;
        }
        static double? Number(object o,string name){
            try{
                var v=o.GetType().InvokeMember(name,BindingFlags.GetProperty,null,o,null,CultureInfo.InvariantCulture);
                if(v is double||v is float||v is decimal||v is int||v is long||v is short){double d=Convert.ToDouble(v,CultureInfo.InvariantCulture);if(!double.IsNaN(d)&&!double.IsInfinity(d))return d;}
            }catch{}return null;
        }
    }
}