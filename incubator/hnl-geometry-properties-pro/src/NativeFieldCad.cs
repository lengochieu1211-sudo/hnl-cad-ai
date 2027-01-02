using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using CadApp=Autodesk.AutoCAD.ApplicationServices.Application;
namespace HNL.HGP
{
    internal static class NativeFieldCad {
        sealed class Memory { public ObjectId[] Previous=new ObjectId[0]; }
        static readonly ConditionalWeakTable<Database,Memory> memories=new ConditionalWeakTable<Database,Memory>();
        static bool Valid(ObjectId id,Database db){return !id.IsNull&&id.IsValid&&!id.IsErased&&id.Database==db;}
        static string Filter(FieldMeasure m){return m==FieldMeasure.BlockCount?"INSERT":m==FieldMeasure.AreaRaw||m==FieldMeasure.AreaConverted?"ARC,CIRCLE,ELLIPSE,HATCH,*POLYLINE,REGION,SPLINE":"ARC,CIRCLE,LINE,*POLYLINE";}
        static string Property(Entity e,FieldMeasure mode){
            if(mode==FieldMeasure.BlockCount){if(e is BlockReference)return "XScaleFactor";}
            else if(mode==FieldMeasure.AreaRaw||mode==FieldMeasure.AreaConverted){if(e is Curve||e is Hatch||e is Region)return "Area";}
            else{if(e is Arc)return "ArcLength";if(e is Circle)return "Circumference";if(e is Line||e is Polyline||e is Polyline2d||e is Polyline3d)return "Length";}
            throw new InvalidOperationException(HgpText.T("Đối tượng không hỗ trợ Field theo chế độ này.","The object does not support fields in this mode."));
        }
        static ObjectId[] Select(Document doc,FieldMeasure mode,bool optional,Memory mem){
            var ed=doc.Editor;var db=doc.Database;var choose=new PromptKeywordOptions(optional?HgpText.T("\nChọn đối tượng trừ [Select/Previous/Skip] <Skip>: ","\nSelect subtraction objects [Select/Previous/Skip] <Skip>: "):HgpText.T("\nChọn đối tượng nguồn [Select/Previous] <Select>: ","\nSelect source objects [Select/Previous] <Select>: "));
            choose.Keywords.Add("Select");choose.Keywords.Add("Previous");if(optional)choose.Keywords.Add("Skip");choose.Keywords.Default=optional?"Skip":"Select";choose.AllowNone=true;
            var choice=ed.GetKeywords(choose);if(choice.Status==PromptStatus.Cancel)return null;if(choice.Status==PromptStatus.Error)return null;
            string action=choice.Status==PromptStatus.None?(optional?"Skip":"Select"):choice.StringResult;
            if(action=="Skip")return new ObjectId[0];
            ObjectId[] ids;
            if(action=="Previous"){ids=mem.Previous;if(ids.Length==0){ed.WriteMessage(HgpText.T("\nHGP: Không có tập nguồn trước trong bản vẽ này.","\nHGP: No previous source selection in this drawing."));return null;}}
            else{
                var o=new PromptSelectionOptions{MessageForAdding=optional?HgpText.T("\nChọn đối tượng trừ: ","\nSelect subtraction objects: "):HgpText.T("\nChọn đối tượng nguồn: ","\nSelect source objects: ")};
                var sel=ed.GetSelection(o,new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,Filter(mode))}));
                if(sel.Status!=PromptStatus.OK||sel.Value==null)return null;ids=sel.Value.GetObjectIds();
            }
            NativeFields.RequireSourceLimit(ids.Length);if(ids.Any(id=>!Valid(id,db)))throw new InvalidOperationException(HgpText.T("Tập nguồn không còn hợp lệ. Chọn lại.","Source selection is no longer valid. Reselect."));
            return ids.Distinct().ToArray();
        }
        static FieldTerm[] Terms(Database db,IEnumerable<ObjectId> ids,FieldMeasure mode){
            var terms=new List<FieldTerm>();using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in ids){var e=tr.GetObject(id,OpenMode.ForRead) as Entity;if(e==null)throw new InvalidOperationException(HgpText.T("Nguồn không phải Entity.","Source is not an entity."));
                    if(e.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException(HgpText.T("Nguồn khác không gian hiện tại.","Source is outside the current space."));
                    string prop=Property(e,mode);ulong old=unchecked((ulong)id.OldIdPtr.ToInt64());terms.Add(new FieldTerm(old,prop));
                }tr.Commit();}
            return terms.ToArray();
        }
        static Field Evaluated(string code,Database db){
            var field=new Field(code);try{field.Evaluate((int)FieldEvaluationContext.Preview,db);if(field.EvaluationStatus.Status!=FieldEvaluationStatus.Success)throw new InvalidOperationException(HgpText.T("CAD không xác minh được giá trị Field: ","CAD could not verify the field value: ")+field.EvaluationStatus.Status);return field;}catch{field.Dispose();throw;}
        }
        static string Code(Field f){return f.GetFieldCode(FieldCodeFlags.FieldCode|FieldCodeFlags.AddMarkers);}
        static void Attach(Entity e,string code,Database db,Transaction tr){
            using(var field=Evaluated(code,db)){
                var old=NativeBasCad.KnownFieldRoot(e);if(!old.IsNull){ObjectId removed=e.RemoveField();if(removed!=old||!NativeBasCad.KnownFieldRoot(e).IsNull)throw new InvalidOperationException(HgpText.T("Không thể thay Field cũ trên đích đã chọn.","Unable to replace the existing field on the selected target."));}
                ObjectId fid=e.SetField(field);if(fid.IsNull)throw new InvalidOperationException(HgpText.T("Tạo Field không thành công.","Field creation failed."));
                tr.AddNewlyCreatedDBObject(field,true);
                if(NativeBasCad.KnownFieldRoot(e)!=fid)throw new InvalidOperationException(HgpText.T("Không xác minh được Field trên đối tượng đích.","Unable to verify the field on the target object."));
            }
        }
        // The picked point is in WCS. Do not treat invisible or viewport-frozen tables as targets.
        internal static HashSet<ObjectId> FrozenTableLayers(Document doc,Transaction tr){
            if(doc.Database.TileMode||Convert.ToInt32(CadApp.GetSystemVariable("CVPORT"),CultureInfo.InvariantCulture)<=1)return new HashSet<ObjectId>();
            var id=doc.Editor.CurrentViewportObjectId;
            if(id.IsNull)throw new InvalidOperationException(HgpText.T("Không xác minh được khung nhìn hiện tại.","Unable to verify the current viewport."));
            var viewport=tr.GetObject(id,OpenMode.ForRead,false) as Viewport;
            if(viewport==null)throw new InvalidOperationException(HgpText.T("Không xác minh được lớp đóng băng trong khung nhìn.","Unable to verify frozen layers in the viewport."));
            return new HashSet<ObjectId>(viewport.GetFrozenLayers().Cast<ObjectId>());
        }
        internal static bool VisibleTable(Transaction tr,Table table,HashSet<ObjectId> frozen){
            if(table==null||!table.Visible)return false;
            var layer=tr.GetObject(table.LayerId,OpenMode.ForRead,false) as LayerTableRecord;
            if(layer==null)throw new InvalidOperationException(HgpText.T("Không xác minh được lớp bảng.","Unable to verify the table layer."));
            return NativeFields.VisibleTable(table.Visible,layer.IsOff,layer.IsFrozen,frozen.Contains(table.LayerId));
        }
        static bool HitTable(Document doc,Transaction tr,Point3d point,string code,ObjectId? only=null){
            var db=doc.Database;var space=(BlockTableRecord)tr.GetObject(db.CurrentSpaceId,OpenMode.ForRead);Vector3d view;
            using(var v=doc.Editor.GetCurrentView())view=v.ViewDirection;
            var hits=new List<Tuple<ObjectId,int,int>>();var frozen=FrozenTableLayers(doc,tr);
            foreach(ObjectId id in space){if(only.HasValue&&id!=only.Value||id.ObjectClass.DxfName!="ACAD_TABLE")continue;var t=(Table)tr.GetObject(id,OpenMode.ForRead);if(!VisibleTable(tr,t,frozen))continue;var hit=t.HitTest(point,view);if(hit.Type==TableHitTestType.Cell&&hit.Row>=0&&hit.Column>=0&&hit.Row<t.Rows.Count&&hit.Column<t.Columns.Count)hits.Add(Tuple.Create(id,hit.Row,hit.Column));}
            if(hits.Count==0)return false;if(hits.Count!=1)throw new InvalidOperationException(HgpText.T("Nhiều bảng chồng nhau; chọn ô riêng.","Multiple overlapping tables; select an individual cell."));
            var h=hits[0];var table=(Table)tr.GetObject(h.Item1,OpenMode.ForRead);var layer=(LayerTableRecord)tr.GetObject(table.LayerId,OpenMode.ForRead);if(layer.IsLocked)throw new InvalidOperationException(HgpText.T("Bảng nằm trên lớp bị khóa.","The table is on a locked layer."));table.UpgradeOpen();
            if(!table.IsContentEditable(h.Item2,h.Item3))throw new InvalidOperationException(HgpText.T("Ô bảng bị khóa hoặc chỉ đọc.","The table cell is locked or read-only."));var contents=table.Cells[h.Item2,h.Item3].Contents;int at=0;
            if(contents.Count>1){for(int i=0;i<contents.Count;i++)doc.Editor.WriteMessage("\n"+(i+1)+HgpText.T(" · nội dung ô "," · cell content ")+contents[i].TextString);var opt=new PromptIntegerOptions(HgpText.T("\nChọn số nội dung ô (Enter bỏ qua): ","\nChoose cell content number (Enter to skip): ")){AllowNone=true,AllowNegative=false,AllowZero=false,LowerLimit=1,UpperLimit=contents.Count};var choice=doc.Editor.GetInteger(opt);if(choice.Status!=PromptStatus.OK)throw new OperationCanceledException(HgpText.T("Bỏ qua ô nhiều nội dung.","Multiple-content cell skipped."));at=choice.Value-1;}
            ObjectId existing=contents.Count==0?ObjectId.Null:contents[at].FieldId;
            using(var field=Evaluated(code,db)){db.AddDBObject(field);tr.AddNewlyCreatedDBObject(field,true);if(contents.Count==0)table.SetFieldId(h.Item2,h.Item3,field.ObjectId);else contents[at].FieldId=field.ObjectId;var actual=table.Cells[h.Item2,h.Item3].Contents;if(at>=actual.Count||actual[at].FieldId!=field.ObjectId||actual[at].FieldId==existing)throw new InvalidOperationException(HgpText.T("Không xác minh được Field đúng nội dung ô bảng.","Unable to verify field in the specified table-cell content."));table.GenerateLayout();}
            return true;
        }
        static void PointOutput(Document doc,Point3d point,string code){
            var db=doc.Database;using(var tr=db.TransactionManager.StartTransaction()){
                if(!HitTable(doc,tr,point,code)){var space=(BlockTableRecord)tr.GetObject(db.CurrentSpaceId,OpenMode.ForWrite);
                    using(var text=new MText()){text.SetDatabaseDefaults(db);text.Location=point;text.Width=0;text.TextHeight=db.Textsize;text.TextStyleId=db.Textstyle;space.AppendEntity(text);tr.AddNewlyCreatedDBObject(text,true);Attach(text,code,db,tr);}
                }tr.Commit();
            }
        }
        static ObjectId ChooseInstanceAttribute(Document doc,Transaction tr,BlockReference br){
            var db=doc.Database;var ed=doc.Editor;if(br.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException(HgpText.T("Block phải nằm trong không gian hiện tại.","Block must be in the current space."));
            var attrs=new List<Tuple<ObjectId,string>>();foreach(ObjectId id in br.AttributeCollection){var a=tr.GetObject(id,OpenMode.ForRead,false) as AttributeReference;if(a!=null&&!a.IsConstant&&a.OwnerId==br.ObjectId)attrs.Add(Tuple.Create(id,a.Tag??""));}
            if(attrs.Count==0)throw new InvalidOperationException(HgpText.T("Block không có thuộc tính chỉnh sửa được.","Block has no editable attributes."));
            if(attrs.Count==1)return attrs[0].Item1;
            for(int i=0;i<attrs.Count;i++)ed.WriteMessage("\n  "+(i+1).ToString(CultureInfo.InvariantCulture)+". "+attrs[i].Item2);
            var p=new PromptIntegerOptions(HgpText.T("\nChọn số thuộc tính TAG cần ghi (Enter để hủy): ","\nChoose attribute TAG number to write (Enter to cancel): ")){AllowNone=true,AllowNegative=false,AllowZero=false,LowerLimit=1,UpperLimit=attrs.Count};var r=ed.GetInteger(p);return r.Status==PromptStatus.OK?attrs[r.Value-1].Item1:ObjectId.Null;
        }
        static bool OwnedBy(Transaction tr,ObjectId fieldId,ObjectId expected){var seen=new HashSet<ObjectId>();ObjectId id=fieldId;while(!id.IsNull&&id.IsValid&&!id.IsErased&&seen.Add(id)){if(id==expected)return true;var obj=tr.GetObject(id,OpenMode.ForRead,false);id=obj.OwnerId;}return false;}
        static void VerifyLeaderCopy(MLeader leader,DBObject copy,DBObject temporary,string code,Database db,Transaction tr){
            var old=NativeBasCad.KnownFieldRoot(temporary);var root=NativeBasCad.KnownFieldRoot(copy);if(root.IsNull)root=NativeBasCad.KnownFieldRoot(leader);if(root.IsNull||root==old||!OwnedBy(tr,root,leader.ObjectId))throw new InvalidOperationException(HgpText.T("CAD chưa xác minh Field được sao chép và thuộc riêng MLeader; giao dịch hủy.","CAD could not verify that the copied field belongs to the MLeader. Transaction rolled back."));
            var field=tr.GetObject(root,OpenMode.ForWrite,false) as Field;if(field!=null)field.Evaluate((int)FieldEvaluationContext.Preview,db);if(field==null||Code(field)!=code||!NativeFields.ObjectTokens(Code(field)).SequenceEqual(NativeFields.ObjectTokens(code))||field.EvaluationStatus.Status!=FieldEvaluationStatus.Success)throw new InvalidOperationException(HgpText.T("MLeader Field chưa xác minh được mã/giá trị.","Unable to verify MLeader field code/value."));
        }
        static bool LeaderOutput(Document doc,Transaction tr,MLeader leader,string code){
            var db=doc.Database;var ed=doc.Editor;if(leader.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException(HgpText.T("MLeader khác không gian hiện tại.","MLeader is outside the current space."));
            var space=(BlockTableRecord)tr.GetObject(db.CurrentSpaceId,OpenMode.ForWrite);
            if(leader.ContentType==ContentType.MTextContent){
                // Autodesk setMText copies contents and Fields. Use a temporary database-resident MText,
                // then prove distinct MLeader-owned Field before erasing the temporary source.
                using(var temp=leader.MText){if(temp==null)throw new InvalidOperationException(HgpText.T("MLeader không có MText.","MLeader has no MText."));temp.Contents="";if(!NativeBasCad.KnownFieldRoot(temp).IsNull)throw new InvalidOperationException(HgpText.T("Không thể xóa Field trên bản sao MText tạm an toàn.","Unable to safely remove the field from the temporary MText copy."));space.AppendEntity(temp);tr.AddNewlyCreatedDBObject(temp,true);Attach(temp,code,db,tr);leader.MText=temp;using(var copy=leader.MText){if(copy==null)throw new InvalidOperationException(HgpText.T("Không đọc được MLeader sau ghi.","Unable to read MLeader after writing."));VerifyLeaderCopy(leader,copy,temp,code,db,tr);}temp.Erase();}return true;
            }
            if(leader.ContentType==ContentType.BlockContent){var def=tr.GetObject(leader.BlockContentId,OpenMode.ForRead,false) as BlockTableRecord;if(def==null||def.IsFromExternalReference)throw new InvalidOperationException(HgpText.T("Block MLeader không hợp lệ.","Invalid MLeader block."));
                var attrs=new List<Tuple<ObjectId,string>>();foreach(ObjectId id in def){var ad=tr.GetObject(id,OpenMode.ForRead,false) as AttributeDefinition;if(ad!=null&&!ad.Constant)attrs.Add(Tuple.Create(id,ad.Tag));}if(attrs.Count==0)throw new InvalidOperationException(HgpText.T("MLeader không có TAG chỉnh sửa.","MLeader has no editable TAG."));
                int at=0;if(attrs.Count>1){for(int i=0;i<attrs.Count;i++)ed.WriteMessage("\n"+(i+1)+". "+attrs[i].Item2);var p=new PromptIntegerOptions(HgpText.T("\nChọn TAG MLeader (Enter bỏ qua): ","\nChoose MLeader TAG (Enter to skip): ")){AllowNone=true,AllowNegative=false,AllowZero=false,LowerLimit=1,UpperLimit=attrs.Count};var r=ed.GetInteger(p);if(r.Status!=PromptStatus.OK)return false;at=r.Value-1;}
                var aid=attrs[at].Item1;using(var attr=leader.GetBlockAttribute(aid)){if(attr==null)throw new InvalidOperationException(HgpText.T("Không đọc được TAG MLeader.","Unable to read MLeader TAG."));attr.TextString="";if(!NativeBasCad.KnownFieldRoot(attr).IsNull)throw new InvalidOperationException(HgpText.T("Không thể xóa Field trên bản sao ATT tạm an toàn.","Unable to safely remove the field from the temporary attribute copy."));
                    using(var temp=new BlockReference(Point3d.Origin,def.ObjectId)){temp.SetDatabaseDefaults(db);space.AppendEntity(temp);tr.AddNewlyCreatedDBObject(temp,true);temp.AttributeCollection.AppendAttribute(attr);tr.AddNewlyCreatedDBObject(attr,true);Attach(attr,code,db,tr);leader.SetBlockAttribute(aid,attr);using(var copy=leader.GetBlockAttribute(aid)){if(copy==null)throw new InvalidOperationException(HgpText.T("Không đọc được TAG MLeader sau ghi.","Unable to read MLeader TAG after writing."));VerifyLeaderCopy(leader,copy,attr,code,db,tr);}temp.Erase();}}
                return true;
            }throw new InvalidOperationException(HgpText.T("MLeader không có Text/Block Attribute.","MLeader has no text or block attribute."));
        }
        static bool ExistingOutput(Document doc,PromptNestedEntityResult pick,string code){
            var db=doc.Database;using(var tr=db.TransactionManager.StartTransaction()){
                var tableIds=new[]{pick.ObjectId}.Concat(pick.GetContainers()).Distinct().Where(id=>{var t=tr.GetObject(id,OpenMode.ForRead,false) as Table;return t!=null&&t.OwnerId==db.CurrentSpaceId;}).ToArray();if(tableIds.Length>1)throw new InvalidOperationException(HgpText.T("Nhiều bảng tại đích.","Multiple tables at target."));if(tableIds.Length==1){Point3d cellPoint=pick.PickedPoint;if(doc.Editor.CurrentUserCoordinateSystem!=Matrix3d.Identity){var cell=doc.Editor.GetPoint(new PromptPointOptions(HgpText.T("\nUCS xoay: kích chính xác ô trong bảng vừa chọn <Enter bỏ qua>: ","\nRotated UCS: pick the exact cell in the selected table <Enter to skip>: ")){AllowNone=true});if(cell.Status!=PromptStatus.OK)return false;cellPoint=cell.Value.TransformBy(doc.Editor.CurrentUserCoordinateSystem);}if(!HitTable(doc,tr,cellPoint,code,tableIds[0]))throw new InvalidOperationException(HgpText.T("Chưa chọn chính xác ô bảng.","No exact table cell selected."));tr.Commit();return true;}
                var selected=tr.GetObject(pick.ObjectId,OpenMode.ForRead) as Entity;
                if(selected==null)throw new InvalidOperationException(HgpText.T("Đích không hợp lệ.","Invalid target."));
                var leaders=new[]{pick.ObjectId}.Concat(pick.GetContainers()).Distinct().Where(id=>{var ml=tr.GetObject(id,OpenMode.ForRead,false) as MLeader;return ml!=null&&ml.OwnerId==db.CurrentSpaceId;}).ToArray();if(leaders.Length>1)throw new InvalidOperationException(HgpText.T("Nhiều MLeader tại đích.","Multiple MLeaders at target."));if(leaders.Length==1){var ml=(MLeader)tr.GetObject(leaders[0],OpenMode.ForWrite);if(!LeaderOutput(doc,tr,ml,code))return false;tr.Commit();return true;}
                ObjectId target=selected.ObjectId;
                // A nested entity may be part of a shared block definition. Resolve only a unique top-level instance.
                bool sharedAtt=false;if(selected is AttributeReference){var parent=tr.GetObject(selected.OwnerId,OpenMode.ForRead,false) as BlockReference;sharedAtt=parent==null||parent.OwnerId!=db.CurrentSpaceId;}
                if(sharedAtt&&System.Windows.MessageBox.Show(HgpText.T("ATT chọn nằm trong định nghĩa Block dùng chung. Chỉ chọn TAG trên instance Block ngoài cùng, không sửa tất cả bản sao. Tiếp tục?","Selected attribute belongs to a shared block definition. Select a TAG on the outer block instance only, without editing all copies. Continue?"),"HGP",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Warning,System.Windows.MessageBoxResult.No)!=System.Windows.MessageBoxResult.Yes)return false;
                if(sharedAtt||selected is BlockReference||(!(selected is AttributeReference)&&pick.GetContainers().Length>0)){
                    var candidates=new[]{pick.ObjectId}.Concat(pick.GetContainers()).Distinct().Select(id=>tr.GetObject(id,OpenMode.ForRead,false) as BlockReference).Where(b=>b!=null&&b.OwnerId==db.CurrentSpaceId).ToArray();
                    if(candidates.Length!=1)throw new InvalidOperationException(HgpText.T("Không xác định được duy nhất block ngoài cùng; không ghi block dùng chung.","Unable to identify a unique outer block. Shared block was not changed."));
                    target=ChooseInstanceAttribute(doc,tr,candidates[0]);if(target.IsNull)return false;
                }
                var e=tr.GetObject(target,OpenMode.ForWrite) as Entity;
                if(e==null)throw new InvalidOperationException(HgpText.T("Đích không hợp lệ.","Invalid target."));
                if(e is AttributeReference){var parent=tr.GetObject(e.OwnerId,OpenMode.ForRead) as BlockReference;if(((AttributeReference)e).IsConstant||parent==null||parent.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException(HgpText.T("Không sửa ATT của block dùng chung hoặc layout khác.","Attributes in shared blocks or other layouts are not modified."));}
                else if(!(e is DBText||e is MText)||e.OwnerId!=db.CurrentSpaceId||pick.GetContainers().Length!=0)throw new InvalidOperationException(HgpText.T("Đích không hỗ trợ Text/MText/ATT, Block, MLeader hoặc ô bảng.","Target does not support text/MText/ATT, block, MLeader or table cell."));
                Attach(e,code,db,tr);tr.Commit();return true;
            }
        }
        static void Highlight(Database db,IEnumerable<ObjectId> ids,HashSet<ObjectId> marked,bool on){using(var tr=db.TransactionManager.StartOpenCloseTransaction()){foreach(var id in ids.Distinct()){if(!Valid(id,db)||on&&marked.Contains(id))continue;try{var e=tr.GetObject(id,OpenMode.ForRead,false) as Entity;if(e==null)continue;if(on){e.Highlight();marked.Add(id);}else e.Unhighlight();}catch(Autodesk.AutoCAD.Runtime.Exception){}}tr.Commit();}}
        internal static void Run(Document doc,FieldMeasure mode){
            var db=doc.Database;var ed=doc.Editor;
            int ctl=Convert.ToInt32(CadApp.GetSystemVariable("UNDOCTL"),CultureInfo.InvariantCulture);if((ctl&1)==0||(ctl&2)!=0||(ctl&8)!=0)throw new InvalidOperationException(HgpText.T("Cần UNDO đầy đủ, không đang có nhóm UNDO.","Full UNDO required with no active UNDO group."));
            Memory mem=memories.GetValue(db,_=>new Memory());
            var marked=new HashSet<ObjectId>();try{var add=Select(doc,mode,false,mem);if(add==null||add.Length==0)return;var plus=Terms(db,add,mode);Highlight(db,add,marked,true);
            var sub=new ObjectId[0];if(NativeFields.AllowsSubtract(mode)){sub=Select(doc,mode,true,mem);if(sub==null)return;NativeFields.RequireSourceLimit(add.Length+sub.Length);Highlight(db,sub,marked,true);}
            string code=NativeFields.Build(mode,plus,Terms(db,sub,mode));
            using(var test=Evaluated(code,db)){}mem.Previous=add;
            ed.WriteMessage("\nHGP C# TEST: "+add.Length+HgpText.T(" nguồn cộng, "," addition sources, ")+sub.Length+HgpText.T(" nguồn trừ. Chỉ ghi sau khi đặt đích."," subtraction sources. Writes occur only after choosing a target."));
            bool objectMode=false;
            while(true){
                if(!objectMode){var p=new PromptPointOptions(HgpText.T("\nChọn điểm hoặc ô bảng [Object/Exit] <Exit>: ","\nChoose point or table cell [Object/Exit] <Exit>: ")){AllowNone=true};p.Keywords.Add("Object");p.Keywords.Add("Exit");var r=ed.GetPoint(p);
                    if(r.Status==PromptStatus.Keyword&&r.StringResult=="Object"){objectMode=true;continue;}if(r.Status!=PromptStatus.OK)return;try{PointOutput(doc,r.Value.TransformBy(ed.CurrentUserCoordinateSystem),code);ed.Regen();return;}catch(System.Exception ex){ed.WriteMessage("\nHGP: "+ex.Message);continue;}
                }else{var o=new PromptNestedEntityOptions(HgpText.T("\nChọn Text/MText/Block/ATT/MLeader/ô bảng [Point/Exit] <Exit>: ","\nSelect text/MText/block/ATT/MLeader/table cell [Point/Exit] <Exit>: ")){AllowNone=true};o.Keywords.Add("Point");o.Keywords.Add("Exit");var r=ed.GetNestedEntity(o);
                    if(r.Status==PromptStatus.Keyword&&r.StringResult=="Point"){objectMode=false;continue;}if(r.Status!=PromptStatus.OK)return;try{if(ExistingOutput(doc,r,code)){ed.Regen();return;}}catch(System.Exception ex){ed.WriteMessage("\nHGP: "+ex.Message);}
                }
            }
            }finally{try{Highlight(db,marked.ToArray(),marked,false);}catch(System.Exception ex){ed.WriteMessage(HgpText.T("\nHGP: không bỏ được highlight: ","\nHGP: unable to remove highlighting: ")+ex.Message);}}
        }
    }
}
