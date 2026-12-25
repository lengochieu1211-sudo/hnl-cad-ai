// Non-destructive DWG split candidate. Source is never saved, moved or erased.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using A=Autodesk.AutoCAD.ApplicationServices.Application;
using WF=System.Windows.Forms;

namespace HnlLayout {
    internal static class SplitDrawing {
        private sealed class LayoutProof {
            internal Sheet Sheet;
            internal string[] Entities;
            internal List<VpProof> Viewports=new List<VpProof>();
        }
        private sealed class VpProof {
            internal string Handle,Geometry,Clip;
            internal string[] Frozen,Overrides;
        }
        private sealed class Snapshot {
            internal string Fingerprint;
            internal DwgVersion Version;
            internal Point3d Insbase;
            internal string[] Model;
            internal List<LayoutProof> Layouts=new List<LayoutProof>();
            internal bool External,Fields,Unsupported,Associative;
            internal Dictionary<string,string> Layers=new Dictionary<string,string>(Core.Cmp);
        }
        private static string Sha(string file){
            using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();
        }
        private static string Num(double x)=>x.ToString("R",CultureInfo.InvariantCulture);
        private static string Point(Point3d p)=>Num(p.X)+","+Num(p.Y)+","+Num(p.Z);
        private static string Point(Point2d p)=>Num(p.X)+","+Num(p.Y);
        private static string Vector(Vector3d p)=>Num(p.X)+","+Num(p.Y)+","+Num(p.Z);
        private static string Obj(ObjectId id)=>id.IsNull?"null":id.Handle.ToString();
        private static string EntityStamp(ObjectId id)=>Obj(id)+":"+id.ObjectClass.DxfName;
        private static string LayerStamp(LayerTableRecord layer){
            var c=layer.Color;var t=layer.Transparency;
            return string.Join("|",new[]{layer.IsOff.ToString(),layer.IsFrozen.ToString(),layer.IsPlottable.ToString(),
                c.ColorMethod.ToString(),c.ColorIndex.ToString(CultureInfo.InvariantCulture),c.Red+","+c.Green+","+c.Blue,
                layer.LineWeight.ToString(),t.Alpha.ToString(CultureInfo.InvariantCulture)});
        }
        private static string OverrideStamp(Transaction tr,LayerTableRecord layer,ObjectId vp){
            if(!layer.HasViewportOverrides(vp))return null;
            var v=layer.GetViewportOverrides(vp);var parts=new List<string>{layer.Name};
            parts.Add("C="+v.IsColorOverridden);if(v.IsColorOverridden){var c=v.Color;parts.Add(c.ColorMethod+":"+c.ColorIndex+":"+c.Red+","+c.Green+","+c.Blue);}
            parts.Add("L="+v.IsLinetypeOverridden);if(v.IsLinetypeOverridden)parts.Add(Obj(v.LinetypeObjectId));
            parts.Add("W="+v.IsLineWeightOverridden);if(v.IsLineWeightOverridden)parts.Add(v.LineWeight.ToString());
            parts.Add("P="+v.IsPlotStyleOverridden);if(v.IsPlotStyleOverridden)parts.Add(v.PlotStyleName??"");
            parts.Add("T="+v.IsTransparencyOverridden);if(v.IsTransparencyOverridden){var t=v.Transparency;parts.Add(t.Alpha.ToString(CultureInfo.InvariantCulture));}
            return string.Join("|",parts);
        }
        private static VpProof ViewProof(Transaction tr,Viewport v,LayerTable table,bool includeOn=true){
            var clip=v.NonRectClipEntityId;
            string clipProof="none";
            if(v.NonRectClipOn){
                if(clip.IsNull)throw new InvalidOperationException("Viewport có clip nhưng mất đối tượng biên.");
                var ent=tr.GetObject(clip,OpenMode.ForRead)as Entity;
                if(ent==null||ent.OwnerId!=v.OwnerId)throw new InvalidOperationException("Clip viewport không thuộc Layout.");
                var ex=ent.GeometricExtents;clipProof=EntityStamp(clip)+":"+Point(ex.MinPoint)+":"+Point(ex.MaxPoint);
                var pl=ent as Polyline;
                if(pl!=null)for(int i=0;i<pl.NumberOfVertices;i++)clipProof+=":"+Point(pl.GetPoint3dAt(i))+":"+Num(pl.GetBulgeAt(i));
                else if(ent is Circle){var c=(Circle)ent;clipProof+=":"+Point(c.Center)+":"+Num(c.Radius)+":"+Vector(c.Normal);}
                else throw new InvalidOperationException("Clip chưa hỗ trợ xác minh đầy đủ: "+ent.GetType().Name);
            }
            var ov=new List<string>();foreach(ObjectId id in table){
                var layer=(LayerTableRecord)tr.GetObject(id,OpenMode.ForRead);var item=OverrideStamp(tr,layer,v.ObjectId);if(item!=null)ov.Add(item);
            }
            var prop=v.GetType().GetProperty("LinkedToSheetView");if(prop!=null&&(bool)prop.GetValue(v,null))throw new InvalidOperationException("Viewport liên kết Sheet Set; chưa tách an toàn.");
            return new VpProof{Handle=v.Handle.ToString(),Clip=clipProof,Geometry=string.Join("|",new[]{
                Point(v.CenterPoint),Num(v.Width),Num(v.Height),Point(v.ViewTarget),Point(v.ViewCenter),Vector(v.ViewDirection),
                Num(v.ViewHeight),Num(v.CustomScale),Num(v.TwistAngle),Num(v.LensLength),v.PerspectiveOn.ToString(),includeOn?v.On.ToString():"on-state",v.Locked.ToString(),v.NonRectClipOn.ToString()}),
                Frozen=v.GetFrozenLayers().Cast<ObjectId>().Select(id=>((LayerTableRecord)tr.GetObject(id,OpenMode.ForRead)).Name).OrderBy(n=>n,Core.Cmp).ToArray(),
                Overrides=ov.OrderBy(x=>x,StringComparer.Ordinal).ToArray()};
        }
        internal static string ViewStateToken(Transaction tr,Database db,Viewport v){
            var table=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);var proof=ViewProof(tr,v,table,false);
            var text=string.Join("\n",new[]{proof.Handle,proof.Geometry,proof.Clip,string.Join("|",proof.Frozen),string.Join("|",proof.Overrides)});
            using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();
        }
        private static Snapshot Read(Database db,string file,string[] selected,bool scanRisks){
            var snap=new Snapshot{Fingerprint=db.FingerprintGuid,Version=db.OriginalFileVersion,Insbase=db.Insbase};
            var rows=Cad.Scan(db,file,false);
            using(var tr=db.TransactionManager.StartTransaction()){
                var layerTable=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);
                foreach(ObjectId lid in layerTable){var lr=(LayerTableRecord)tr.GetObject(lid,OpenMode.ForRead);snap.Layers.Add(lr.Name,LayerStamp(lr));}
                var layouts=(DBDictionary)tr.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);
                var model=(BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db),OpenMode.ForRead);
                snap.Model=model.Cast<ObjectId>().Select(EntityStamp).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
                foreach(var row in rows.Where(x=>selected.Contains(x.Name,Core.Cmp))){
                    var layout=(Layout)tr.GetObject(layouts.GetAt(row.Name),OpenMode.ForRead);
                    var block=(BlockTableRecord)tr.GetObject(layout.BlockTableRecordId,OpenMode.ForRead);
                    var proof=new LayoutProof{Sheet=row,Entities=block.Cast<ObjectId>().Select(EntityStamp).OrderBy(x=>x,StringComparer.Ordinal).ToArray()};
                    var vpIds=layout.GetViewports();
                    if(vpIds.Count==0&&block.Cast<ObjectId>().Any(id=>id.ObjectClass.DxfName=="VIEWPORT"))
                        throw new InvalidOperationException("Không xác định được viewport chưa kích hoạt: "+layout.LayoutName);
                    foreach(var id in vpIds.Cast<ObjectId>().Skip(1)){
                        var v=(Viewport)tr.GetObject(id,OpenMode.ForRead);
                        if(v.OwnerId!=block.ObjectId)throw new InvalidOperationException("Viewport sai Layout.");
                        proof.Viewports.Add(ViewProof(tr,v,layerTable));
                    }
                    proof.Viewports=proof.Viewports.OrderBy(v=>v.Handle,Core.Cmp).ToList();snap.Layouts.Add(proof);
                }
                if(snap.Layouts.Count!=selected.Length)throw new InvalidOperationException("Danh sách Layout thay đổi.");
                if(scanRisks){
                    var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);
                    foreach(ObjectId id in bt){
                        var b=(BlockTableRecord)tr.GetObject(id,OpenMode.ForRead);
                        if(b.IsFromExternalReference||b.IsFromOverlayReference)snap.External=true;
                        foreach(ObjectId eid in b){
                            string type=eid.ObjectClass.DxfName;
                            if(type.Contains("PROXY")||type=="IMAGE"||type.Contains("UNDERLAY")||type.Contains("POINTCLOUD")||type=="OLE2FRAME")snap.Unsupported=true;
                            var entity=tr.GetObject(eid,OpenMode.ForRead)as Entity;if(entity==null)continue;
                            if(entity.HasFields)snap.Fields=true;
                            var reactors=entity.GetPersistentReactorIds();if((reactors!=null&&reactors.Count>0)||entity is Dimension)snap.Associative=true;
                            var br=entity as BlockReference;
                            if(br!=null)foreach(ObjectId aid in br.AttributeCollection)if(tr.GetObject(aid,OpenMode.ForRead).HasFields)snap.Fields=true;
                        }
                    }
                }
                tr.Commit();
            }
            return snap;
        }
        private static bool EqualSheet(Sheet a,Sheet b)=>Core.Cmp.Equals(a.Handle,b.Handle)&&Core.Cmp.Equals(a.Name,b.Name)&&
            Core.Cmp.Equals(a.Device,b.Device)&&Core.Cmp.Equals(a.Media,b.Media)&&Core.Cmp.Equals(a.Style,b.Style)&&Core.Cmp.Equals(a.Rotation,b.Rotation)&&
            string.Equals(a.PlotSignature,b.PlotSignature,StringComparison.Ordinal);
        private static void Verify(Snapshot expected,Snapshot actual,bool linked,string prefix){
            if(linked)foreach(var pair in expected.Layers){
                string mapped=prefix+"|"+pair.Key;string actualLayer;
                if(!actual.Layers.TryGetValue(mapped,out actualLayer)||pair.Value!=actualLayer)
                    throw new InvalidOperationException("Không bảo toàn trạng thái layer Xref: "+pair.Key);
            }
            if(expected.Insbase.DistanceTo(actual.Insbase)>1e-8)throw new InvalidOperationException("INSBASE sau lưu thay đổi.");
            if(Core.Cmp.Equals(expected.Fingerprint,actual.Fingerprint))throw new InvalidOperationException("Bản sao chưa có danh tính DWG riêng.");
            if(expected.Version!=actual.Version)throw new InvalidOperationException("Phiên bản DWG sau lưu thay đổi.");
            if(!linked&&!expected.Model.SequenceEqual(actual.Model))throw new InvalidOperationException("Model sao chép không khớp số/ID đối tượng.");
            if(expected.Layouts.Count!=actual.Layouts.Count)throw new InvalidOperationException("Số Layout đầu ra không khớp.");
            for(int i=0;i<expected.Layouts.Count;i++){
                var a=expected.Layouts[i];var b=actual.Layouts[i];
                if(!EqualSheet(a.Sheet,b.Sheet)||!a.Entities.SequenceEqual(b.Entities)||a.Viewports.Count!=b.Viewports.Count)throw new InvalidOperationException("Layout hoặc thiết lập in không khớp: "+a.Sheet.Name);
                for(int k=0;k<a.Viewports.Count;k++){
                    var x=a.Viewports[k];var y=b.Viewports[k];
                    var frozen=linked?x.Frozen.Concat(x.Frozen.Select(n=>prefix+"|"+n)).Distinct(Core.Cmp).OrderBy(n=>n,Core.Cmp).ToArray():x.Frozen;
                    if(x.Handle!=y.Handle||x.Geometry!=y.Geometry||x.Clip!=y.Clip||!x.Overrides.SequenceEqual(y.Overrides)||!frozen.SequenceEqual(y.Frozen,Core.Cmp))
                        throw new InvalidOperationException("Viewport không khớp sau sao chép: "+a.Sheet.Name+" / "+x.Handle);
                }
            }
        }
        private static ObjectId CheckStageLayout(Database stage,Document live,string name){
            var working=HostApplicationServices.WorkingDatabase;
            if(working==null||!Core.Cmp.Equals(working.FingerprintGuid,stage.FingerprintGuid)||Core.Cmp.Equals(stage.FingerprintGuid,live.Database.FingerprintGuid)||!ReferenceEquals(Cad.Active,live))
                throw new InvalidOperationException("Không xác minh đúng database bản sao; hủy.");
            ObjectId expectedId;
            using(var tr=stage.TransactionManager.StartOpenCloseTransaction()){
                var dict=(DBDictionary)tr.GetObject(stage.LayoutDictionaryId,OpenMode.ForRead);
                if(!dict.Contains(name))throw new InvalidOperationException("Layout không thuộc bản sao.");
                expectedId=dict.GetAt(name);tr.Commit();
            }
            var id=LayoutManager.Current.GetLayoutId(name);
            if(id.IsNull||id!=expectedId||!Core.Cmp.Equals(id.Database.FingerprintGuid,stage.FingerprintGuid)||Core.Cmp.Equals(id.Database.FingerprintGuid,live.Database.FingerprintGuid))
                throw new InvalidOperationException("LayoutManager không trỏ đúng bản sao; không xóa.");
            return id;
        }
        private static string[] Names(Database db,string path)=>Cad.Scan(db,path,false).Select(s=>s.Name).ToArray();
        private static void KeepLayouts(Database stage,Document live,string file,string[] keep){
            var previous=HostApplicationServices.WorkingDatabase;
            try{
                HostApplicationServices.WorkingDatabase=stage;
                foreach(var n in Names(stage,file))CheckStageLayout(stage,live,n);
                // Native API operates the verified staged database only; Model avoids deleting active Paper Space.
                CheckStageLayout(stage,live,"Model");
                // Never switch the active document's LayoutManager.CurrentLayout. Stage DB only.
                stage.TileMode=true;
                if(!stage.TileMode||!Core.Cmp.Equals(LayoutManager.Current.CurrentLayout,"Model"))
                    throw new InvalidOperationException("Không xác minh được Model hiện hành của bản sao; hủy tách.");
                CheckStageLayout(stage,live,"Model");
                foreach(var n in Names(stage,file).Where(n=>!keep.Contains(n,Core.Cmp))){
                    CheckStageLayout(stage,live,n);
                    LayoutManager.Current.DeleteLayout(n);
                    if(Names(stage,file).Contains(n,Core.Cmp))throw new InvalidOperationException("Không gỡ được Layout trong bản sao: "+n);
                }
            }finally{HostApplicationServices.WorkingDatabase=previous;}
            if(!Names(stage,file).SequenceEqual(keep,Core.Cmp))throw new InvalidOperationException("Thứ tự/tên Layout bản sao sai.");
        }
        private static string Relative(string finalDir,string source){
            if(!Core.Cmp.Equals(Path.GetPathRoot(finalDir),Path.GetPathRoot(source)))throw new InvalidOperationException("Xref khác ổ đĩa; chọn cùng ổ để dùng đường dẫn tương đối.");
            var from=new Uri(Path.GetFullPath(finalDir).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar);
            var to=new Uri(Path.GetFullPath(source));
            var relative=Uri.UnescapeDataString(from.MakeRelativeUri(to).ToString()).Replace('/',Path.DirectorySeparatorChar);
            if(Path.IsPathRooted(relative)||!Core.Cmp.Equals(Path.GetFullPath(Path.Combine(finalDir,relative)),Path.GetFullPath(source)))throw new InvalidOperationException("Không xác minh được đường dẫn tương đối.");
            return relative;
        }
        private static bool IdentityTransform(BlockReference br){
            var m=br.BlockTransform;
            return new[]{Point3d.Origin,new Point3d(1,0,0),new Point3d(0,1,0),new Point3d(0,0,1)}.All(p=>p.DistanceTo(p.TransformBy(m))<=1e-8);
        }
        private static void AddXref(Database stage,Document live,string stageFile,string sourcePath,string finalDir,string prefix,Snapshot expected){
            var prior=HostApplicationServices.WorkingDatabase;
            try{
                HostApplicationServices.WorkingDatabase=stage;CheckStageLayout(stage,live,"Model");
                var rel=Relative(finalDir,sourcePath);
                if(expected.Layouts.SelectMany(l=>l.Viewports).Any(v=>v.Overrides.Length>0||v.Frozen.Contains("0",Core.Cmp)))
                    throw new InvalidOperationException("Viewport có override hoặc freeze layer 0; dùng DWG độc lập.");
                var xref=stage.AttachXref(sourcePath,prefix);if(xref.IsNull)throw new InvalidOperationException("Không attach được Xref.");
                using(var tr=stage.TransactionManager.StartTransaction()){
                    var layerTable=(LayerTable)tr.GetObject(stage.LayerTableId,OpenMode.ForRead);
                    var model=(BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(stage),OpenMode.ForWrite);
                    var old=model.Cast<ObjectId>().ToArray();
                    if(!old.Select(EntityStamp).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(expected.Model))throw new InvalidOperationException("Model bản sao không khớp trước khi chuyển thành Xref.");
                    // Only this isolated stage replaces Model contents. Keep all original block definitions; no purge.
                    foreach(var id in old){
                        if(!Core.Cmp.Equals(id.Database.FingerprintGuid,stage.FingerprintGuid)||Core.Cmp.Equals(id.Database.FingerprintGuid,live.Database.FingerprintGuid))
                            throw new InvalidOperationException("Đối tượng Model không thuộc bản sao.");
                        tr.GetObject(id,OpenMode.ForWrite).Erase();
                    }
                    var reference=new BlockReference(expected.Insbase,xref);model.AppendEntity(reference);tr.AddNewlyCreatedDBObject(reference,true);
                    if(!IdentityTransform(reference))throw new InvalidOperationException("Xref không bảo toàn tọa độ WCS/INSBASE.");
                    var b=(BlockTableRecord)tr.GetObject(xref,OpenMode.ForWrite);b.PathName=rel;
                    foreach(var layout in expected.Layouts){
                        var id=CheckStageLayout(stage,live,layout.Sheet.Name);var l=(Layout)tr.GetObject(id,OpenMode.ForRead);
                        foreach(var vid in l.GetViewports().Cast<ObjectId>().Skip(1)){
                            var v=(Viewport)tr.GetObject(vid,OpenMode.ForWrite);
                            var source=layout.Viewports.Single(x=>Core.Cmp.Equals(x.Handle,v.Handle.ToString()));
                            var mapped=new List<ObjectId>();foreach(var layer in source.Frozen){
                                var name=prefix+"|"+layer;if(!layerTable.Has(name))throw new InvalidOperationException("Không ánh xạ được VP Freeze: "+name);mapped.Add(layerTable[name]);
                            }
                            if(mapped.Count>0)v.FreezeLayersInViewport(mapped.GetEnumerator());
                        }
                    }tr.Commit();
                }
                stage.Visretain=true;
            }finally{HostApplicationServices.WorkingDatabase=prior;}
        }
        private static void VerifyRef(Database db,string outputFile,string source,string prefix,string sourceFingerprint){
            var prior=HostApplicationServices.WorkingDatabase;
            try{
                HostApplicationServices.WorkingDatabase=db;db.ResolveXrefs(false,false);
                using(var tr=db.TransactionManager.StartTransaction()){
                    var b=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);if(!b.Has(prefix))throw new InvalidOperationException("Mất Xref.");
                    var record=(BlockTableRecord)tr.GetObject(b[prefix],OpenMode.ForRead);
                    if(!record.IsFromExternalReference||record.XrefStatus!=XrefStatus.Resolved||Path.IsPathRooted(record.PathName)||
                       !Core.Cmp.Equals(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(outputFile),record.PathName)),source))
                        throw new InvalidOperationException("Xref không resolve đúng DWG nguồn.");
                    var actualSource=record.GetXrefDatabase(false);if(actualSource==null||!Core.Cmp.Equals(actualSource.FingerprintGuid,sourceFingerprint))throw new InvalidOperationException("Danh tính DWG Xref không khớp nguồn.");
                    var model=(BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db),OpenMode.ForRead);
                    var ids=model.Cast<ObjectId>().ToArray();
                    if(ids.Length!=1)throw new InvalidOperationException("Model Xref chứa đối tượng ngoài dự kiến.");
                    var reference=tr.GetObject(ids[0],OpenMode.ForRead)as BlockReference;
                    if(reference==null||reference.BlockTableRecord!=record.ObjectId||!IdentityTransform(reference))throw new InvalidOperationException("Ma trận Xref sau mở lại không khớp.");
                    tr.Commit();
                }
            }finally{HostApplicationServices.WorkingDatabase=prior;}
        }
        internal static string Create(Document live,string[] selected,string destination,bool separate,bool linked){
            Cad.EnsurePaperSafe();var raw=Cad.DocPath(live);if(!Cad.IsSavedPath(raw))throw new InvalidOperationException("Lưu DWG nguồn trước.");var source=Path.GetFullPath(raw);
            if(!Cad.IsSavedPath(source)||Convert.ToInt32(A.GetSystemVariable("DBMOD"))!=0)throw new InvalidOperationException("Lưu DWG nguồn trước. Không tự lưu thay người dùng.");
            if(!Directory.Exists(destination)||selected==null||selected.Length==0||selected.Length>100)throw new InvalidOperationException("Chọn thư mục và 1-100 Layout.");
            var sourceSha=Sha(source);var root=Path.GetFullPath(destination);
            string token=Guid.NewGuid().ToString("N"),folderName="HNL-Split-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+token.Substring(0,8);
            string final=Path.Combine(root,folderName),tmp=Path.Combine(root,".hnl-split-"+token);
            if(Directory.Exists(final)||Directory.Exists(tmp))throw new IOException("Thư mục đích đã tồn tại.");
            Directory.CreateDirectory(tmp);var owned=new List<string>();bool published=false;
            try{
                var backup=Path.Combine(tmp,"SOURCE-BACKUP.dwg");File.Copy(source,backup,false);owned.Add(backup);
                if(!Core.Cmp.Equals(Sha(backup),sourceSha)||!Core.Cmp.Equals(Sha(source),sourceSha))throw new IOException("SHA bản sao không khớp nguồn.");
                Snapshot total;
                using(var disk=new Database(false,true)){
                    disk.ReadDwgFile(backup,FileOpenMode.OpenForReadAndAllShare,false,null);disk.CloseInput(true);
                    if(!Core.Cmp.Equals(disk.FingerprintGuid,live.Database.FingerprintGuid))throw new InvalidOperationException("Bản lưu và DWG đang mở khác danh tính.");
                    total=Read(disk,backup,selected,true);
                }
                if(total.External||total.Fields||total.Unsupported)throw new InvalidOperationException("Có Xref/Field/ảnh-underlay/proxy chưa xác minh. Hãy chuẩn bị bản sao đơn giản trước; không tách một phần.");
                if(!ReferenceEquals(Cad.Active,live)||!Core.Cmp.Equals(Path.GetFullPath(Cad.DocPath(live)),source))throw new InvalidOperationException("DWG đang làm việc đã đổi.");
                if(total.Layouts.Count!=selected.Length)throw new InvalidOperationException("Thiếu Layout nguồn.");
                if(linked){
                    string layer0;if(!total.Layers.TryGetValue("0",out layer0)||layer0.StartsWith("True|",StringComparison.Ordinal)||layer0.Split('|')[1]=="True")throw new InvalidOperationException("Layer 0 đang tắt/đóng băng; dùng DWG độc lập.");
                    Relative(final,source);if(total.Associative)throw new InvalidOperationException("Có liên kết/Dimension chưa ánh xạ được qua Xref; chọn DWG độc lập.");if(total.Layouts.SelectMany(l=>l.Viewports).Any(v=>v.Overrides.Length>0||v.Frozen.Contains("0",Core.Cmp)))throw new InvalidOperationException("Xref chưa hỗ trợ VP override/freeze layer 0; chọn DWG độc lập.");}
                var groups=separate?total.Layouts.Select(l=>new[]{l.Sheet.Name}).ToList():new List<string[]>{total.Layouts.Select(l=>l.Sheet.Name).ToArray()};
                var outputNames=groups.Select((g,index)=>(index+1).ToString("D3")+"-"+(separate?Core.FilePart(g[0]):"Layouts")+"-verified.dwg").ToArray();
                var preview="Nguồn: "+Path.GetFileName(source)+" · SHA "+sourceSha.Substring(0,16)+"…\n"+total.Layouts.Count+" Layout, "+groups.Count+" DWG mới + SOURCE-BACKUP.dwg.\n"+
                    (linked?"Liên kết Model bằng Xref tương đối; Layout là bản sao.":"DWG độc lập giữ toàn bộ Model; không hứa giảm dung lượng.")+
                    "\n"+string.Join("\n",outputNames.Take(12))+(outputNames.Length>12?"\n… còn "+(outputNames.Length-12)+" DWG":"")+
                    "\nKhông ghi đè, không xóa nguồn. Tạo bản sao?";
                if(WF.MessageBox.Show(preview,"Kiểm tra trước khi tách Layout",WF.MessageBoxButtons.YesNo,WF.MessageBoxIcon.Question,WF.MessageBoxDefaultButton.Button2)!=WF.DialogResult.Yes){
                    File.Delete(backup);owned.Remove(backup);Directory.Delete(tmp,false);return null;
                }

                var manifest=new List<string>{"Nguồn="+source,"SHA256="+sourceSha,"Chế độ="+(linked?"Xref":"DWG độc lập"),"Bản gốc không xóa, không sửa."};
                var verifyJobs=new List<Tuple<string,Snapshot,string,string>>();
                int i=0;
                foreach(var keep in groups){
                    i++;var tag=separate?Core.FilePart(keep[0]):"Layouts";
                    string file=Path.Combine(tmp,i.ToString("D3")+"-"+tag+".dwg"),prefix="HNL_SOURCE_"+token.Substring(0,8);
                    File.Copy(backup,file,false);owned.Add(file);
                    Snapshot expected;
                    using(var stage=new Database(false,true)){
                        stage.ReadDwgFile(file,FileOpenMode.OpenForReadAndAllShare,false,null);stage.CloseInput(true);
                        expected=Read(stage,file,keep,false);
                        stage.FingerprintGuid=Guid.NewGuid().ToString("D");
                        if(Core.Cmp.Equals(stage.FingerprintGuid,live.Database.FingerprintGuid))throw new InvalidOperationException("Không tách được danh tính bản sao.");
                        KeepLayouts(stage,live,file,keep);
                        if(linked)AddXref(stage,live,file,source,final,prefix,expected);
                        // Save to NEW path, not snapshot and never the source.
                        string saved=Path.Combine(tmp,i.ToString("D3")+"-"+tag+"-verified.dwg");
                        if(File.Exists(saved))throw new IOException("Tên bản kiểm tra trùng.");
                        owned.Add(saved);stage.SaveAs(saved,expected.Version);
                        using(var check=new Database(false,true)){
                            check.ReadDwgFile(saved,FileOpenMode.OpenForReadAndAllShare,false,null);check.CloseInput(true);
                            if(linked)VerifyRef(check,saved,source,prefix,expected.Fingerprint);
                            Verify(expected,Read(check,saved,keep,false),linked,prefix);
                        }
                        var savedSha=Sha(saved);verifyJobs.Add(Tuple.Create(Path.GetFileName(saved),expected,prefix,savedSha));
                        manifest.Add(Path.GetFileName(saved)+" | "+string.Join(", ",keep)+" | "+savedSha);
                    }
                    File.Delete(file);owned.Remove(file); // owned intermediate copy only
                }
                if(Convert.ToInt32(A.GetSystemVariable("DBMOD"))!=0||!Core.Cmp.Equals(Sha(source),sourceSha))throw new InvalidOperationException("Nguồn đã đổi; không công bố thư mục đầu ra.");
                if(!ReferenceEquals(Cad.Active,live)||!Core.Cmp.Equals(Path.GetFullPath(Cad.DocPath(live)),source))throw new InvalidOperationException("DWG đang làm việc đã đổi.");
                string memo=Path.Combine(tmp,"MANIFEST.txt");using(var f=new FileStream(memo,FileMode.CreateNew)){owned.Add(memo);using(var w=new StreamWriter(f,new UTF8Encoding(true)))foreach(var line in manifest)w.WriteLine(line);}
                if(Directory.GetFiles(tmp).Any(f=>!owned.Contains(f,Core.Cmp))||Directory.GetDirectories(tmp).Length!=0)throw new IOException("Thư mục tạm có dữ liệu lạ; không công bố hoặc xóa dữ liệu đó.");
                Directory.Move(tmp,final);published=true; // no existing target replacement
                foreach(var job in verifyJobs)using(var check=new Database(false,true)){
                    string file=Path.Combine(final,job.Item1);if(!Core.Cmp.Equals(Sha(file),job.Item4))throw new IOException("SHA DWG đầu ra thay đổi.");check.ReadDwgFile(file,FileOpenMode.OpenForReadAndAllShare,false,null);check.CloseInput(true);
                    if(linked)VerifyRef(check,file,source,job.Item3,job.Item2.Fingerprint);
                    Verify(job.Item2,Read(check,file,job.Item2.Layouts.Select(l=>l.Sheet.Name).ToArray(),false),linked,job.Item3);
                }
                if(!Core.Cmp.Equals(Sha(Path.Combine(final,"SOURCE-BACKUP.dwg")),sourceSha))throw new IOException("SHA bản sao lưu cuối không khớp.");
                if(!ReferenceEquals(Cad.Active,live)||!Core.Cmp.Equals(Path.GetFullPath(Cad.DocPath(live)),source)||!Core.Cmp.Equals(Sha(source),sourceSha)||Convert.ToInt32(A.GetSystemVariable("DBMOD"))!=0)throw new InvalidOperationException("Nguồn thay đổi sau kiểm tra cuối.");
                return final;
            }catch{
                if(!published){foreach(var path in owned)try{if(File.Exists(path))File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}try{Directory.Delete(tmp,false);}catch(IOException){}catch(UnauthorizedAccessException){}}
                else {
                    string quarantine=final+"-KHONG-DAT-KIEM-TRA";
                    try{Directory.Move(final,quarantine);final=quarantine;}catch(IOException){}catch(UnauthorizedAccessException){}
                    throw new InvalidOperationException("Đã tạo thư mục nhưng kiểm tra mở lại cuối cùng thất bại; không dùng bản sao: "+final);
                }
                throw;
            }
        }
    }
}
