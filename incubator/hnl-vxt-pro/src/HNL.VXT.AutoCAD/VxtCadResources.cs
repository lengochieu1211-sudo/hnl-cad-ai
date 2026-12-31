using System;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using HNL.VXT.Core.Models;

namespace HNL.VXT.AutoCAD
{
    internal static class VxtCadResources
    {
        public static void EnsureAll(Database db, Transaction tr, VxtSettings s,
            bool useMainBlockLayer=false,bool useFurringBlockLayer=false,bool useHangerBlockLayer=false)
        {
            if (s.DrawMain && !useMainBlockLayer)
            {
                EnsureLinetype(db, s.MainLinetype);
                EnsureLayer(db, tr, s.MainLayer, s.MainColorIndex, s.MainLinetype, s.MainLineweight);
            }

            if (s.DrawFurring && !useFurringBlockLayer)
            {
                EnsureLinetype(db, s.FurringLinetype);
                EnsureLayer(db, tr, s.FurringLayer, s.FurringColorIndex, s.FurringLinetype, s.FurringLineweight);
            }

            if (s.DrawHangers && !useHangerBlockLayer)
            {
                EnsureLinetype(db, s.HangerLinetype);
                EnsureLayer(db, tr, s.HangerLayer, s.HangerColorIndex, s.HangerLinetype, s.HangerLineweight);
            }

            if (NeedsDimensionResources(s))
            {
                EnsureLinetype(db, s.DimensionLinetype);
                EnsureLayer(db, tr, s.DimensionLayer, s.DimensionColorIndex, s.DimensionLinetype, s.DimensionLineweight);
            }
        }

        public static bool NeedsDimensionResources(VxtSettings s)
            => s != null && s.AutoDimension && (s.DimMain || s.DimFurring || s.DimHanger);

        private static void EnsureLinetype(Database db, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || string.Equals(name, "Continuous", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "ByLayer", StringComparison.OrdinalIgnoreCase)) return;
            try { db.LoadLineTypeFile(name, "acadiso.lin"); }
            catch
            {
                try { db.LoadLineTypeFile(name, "acad.lin"); }
                catch { }
            }
        }

        public static ObjectId EnsureLayer(Database db, Transaction tr, string name, short colorIndex, string linetype, string lineweightText)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Tên Layer không được để trống.");
            var layers = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            LayerTableRecord record;
            ObjectId id;

            if (layers.Has(name))
            {
                id = layers[name];
                // Preserve the existing DWG layer, including user-authored properties.
                return id;
            }
            else
            {
                layers.UpgradeOpen();
                record = new LayerTableRecord { Name = name };
                id = layers.Add(record);
                tr.AddNewlyCreatedDBObject(record, true);
            }

            if (colorIndex >= 1 && colorIndex <= 255)
                record.Color = Color.FromColorIndex(ColorMethod.ByAci, colorIndex);

            var ltypes = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            if (!string.IsNullOrWhiteSpace(linetype) && ltypes.Has(linetype))
                record.LinetypeObjectId = ltypes[linetype];

            short lw;
            if (short.TryParse(lineweightText, out lw))
            {
                try { record.LineWeight = (LineWeight)lw; } catch { }
            }
            return id;
        }

        // Lay-in must never restyle a layer already used by unrelated DWG entities.
        // Both drawing modes now preserve existing layer properties.
        public static ObjectId EnsureLayInLayer(
            Database db, Transaction tr, string name, short colorIndex,
            string linetype, string lineweightText)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new InvalidOperationException("Lay-in layer name cannot be empty.");
            var layers = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (layers.Has(name))
                return layers[name];
            return EnsureLayer(db, tr, name, colorIndex, linetype, lineweightText);
        }

        // A block definition has no insertion layer. Prefer a picked BlockReference,
        // otherwise use a unique layer among matching insertions in this DWG.
        // No insertion => no source layer exists; caller may use the configured layer.
        internal static ObjectId ResolveBlockSourceLayer(Transaction tr,BlockTableRecord model,
            ObjectId definition,ObjectId sample)
        {
            if(definition.IsNull)return ObjectId.Null;
            bool Matches(BlockReference br) => br!=null&&br.OwnerId==model.ObjectId&&
                (br.BlockTableRecord==definition||(br.IsDynamicBlock&&br.DynamicBlockTableRecord==definition));
            if(!sample.IsNull)
            {
                if(!sample.IsValid||sample.IsErased||
                    !Matches(tr.GetObject(sample,OpenMode.ForRead,false) as BlockReference))
                    throw new InvalidOperationException("Block mẫu đã mất/đổi. Chọn lại Block. / Sample block changed; select it again.");
                var picked=(BlockReference)tr.GetObject(sample,OpenMode.ForRead,false);
                return RequireSourceLayer(tr,picked.LayerId);
            }
            var found=ObjectId.Null;
            foreach(ObjectId id in model)
            {
                if(id.IsErased||!string.Equals(id.ObjectClass?.DxfName,"INSERT",StringComparison.OrdinalIgnoreCase))continue;
                var br=tr.GetObject(id,OpenMode.ForRead,false) as BlockReference;
                if(!Matches(br))continue;
                if(!found.IsNull&&found!=br.LayerId)
                    throw new InvalidOperationException("Block có nhiều layer khác nhau. Chọn Block mẫu để xác định layer. / Block occurs on multiple layers; pick a sample.");
                found=br.LayerId;
            }
            return found.IsNull?found:RequireSourceLayer(tr,found);
        }

        internal static ObjectId RequireSourceLayer(Transaction tr,ObjectId id)
        {
            var layer=id.IsNull?null:tr.GetObject(id,OpenMode.ForRead,false) as LayerTableRecord;
            if(layer==null||layer.IsLocked||layer.IsFrozen||layer.IsOff||layer.IsDependent)
                throw new InvalidOperationException("Layer Block mẫu khóa/tắt/đóng băng/xref. Kiểm tra layer gốc. / Sample block layer is unavailable or locked.");
            return id;
        }

        internal static ObjectId ResolveNamedBlockSourceLayer(Database db,Transaction tr,
            VxtSession session,string role,string blockName)
        {
            var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);
            if(string.IsNullOrWhiteSpace(blockName)||!bt.Has(blockName))return ObjectId.Null;
            var definition=bt[blockName];
            var model=(BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace],OpenMode.ForRead);
            return ResolveBlockSourceLayer(tr,model,definition,session.GetBlockLayerSample(role,definition));
        }

        // Native QA only: caller owns an aborted transaction. No user layer or block edited.
        internal static void VerifyBlockLayerFixture(Database db,Transaction tr)
        {
            var token=Guid.NewGuid().ToString("N");
            var a=EnsureLayer(db,tr,"HNL_QA_A_"+token,2,"Continuous","-1");
            var b=EnsureLayer(db,tr,"HNL_QA_B_"+token,5,"Continuous","-1");
            var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);
            var model=(BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace],OpenMode.ForWrite);
            bt.UpgradeOpen();
            var def=new BlockTableRecord{Name="HNL_QA_BLOCK_"+token};
            var defId=bt.Add(def);tr.AddNewlyCreatedDBObject(def,true);
            var line=new Line(Autodesk.AutoCAD.Geometry.Point3d.Origin,new Autodesk.AutoCAD.Geometry.Point3d(100,0,0));
            def.AppendEntity(line);tr.AddNewlyCreatedDBObject(line,true);
            if(!ResolveBlockSourceLayer(tr,model,defId,ObjectId.Null).IsNull)
                throw new InvalidOperationException("Definition without insert has no source layer.");
            BlockReference Insert(ObjectId layer,double x)
            {
                var br=new BlockReference(new Autodesk.AutoCAD.Geometry.Point3d(x,0,0),defId);
                br.SetDatabaseDefaults(db);ApplyBlockLayer(db,tr,br,layer);
                model.AppendEntity(br);tr.AddNewlyCreatedDBObject(br,true);return br;
            }
            var first=Insert(a,0);
            if(ResolveBlockSourceLayer(tr,model,defId,ObjectId.Null)!=a)
                throw new InvalidOperationException("Unique sample layer mismatch.");
            var second=Insert(b,1000);
            bool ambiguous=false;
            try{ResolveBlockSourceLayer(tr,model,defId,ObjectId.Null);}
            catch(InvalidOperationException){ambiguous=true;}
            if(!ambiguous||ResolveBlockSourceLayer(tr,model,defId,first.ObjectId)!=a||
                ResolveBlockSourceLayer(tr,model,defId,second.ObjectId)!=b)
                throw new InvalidOperationException("Explicit/ambiguous sample layer mismatch.");
            var created=Insert(ResolveBlockSourceLayer(tr,model,defId,second.ObjectId),2000);
            if(created.LayerId!=b||first.LayerId!=a||second.LayerId!=b)
                throw new InvalidOperationException("Inserted block/source layer mismatch.");
        }

        internal static void ApplyBlockLayer(Database db,Transaction tr,BlockReference entity,ObjectId id)
        {
            ApplyByLayer(entity,id);
            var ltypes=(LinetypeTable)tr.GetObject(db.LinetypeTableId,OpenMode.ForRead);
            if(ltypes.Has("ByLayer"))entity.LinetypeId=ltypes["ByLayer"];
        }

        public static void ApplyByLayer(Entity entity, ObjectId layerId)
        {
            entity.LayerId = layerId;
            entity.Color = Color.FromColorIndex(ColorMethod.ByAci, 256);
            entity.LineWeight = LineWeight.ByLayer;
        }
    }
}
