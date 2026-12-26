using System;
using Autodesk.AutoCAD.DatabaseServices;
using HNL.VXT.Core.Models;

namespace HNL.VXT.AutoCAD
{
    internal static class HcfDimStyles
    {
        internal sealed class PreviewStamp : IDisposable
        {
            private readonly Database db;
            private readonly string choice;
            private readonly ObjectId baseId;
            private readonly VxtPointPickSnapshot watch;
            internal PreviewStamp(Database database,string selected,ObjectId id)
            { db=database;choice=selected;baseId=id;watch=new VxtPointPickSnapshot(database); }
            internal bool Matches(Database database,Transaction tr,string selected)
                => db==database&&!watch.IsStale&&string.Equals(choice,selected,StringComparison.Ordinal)&&baseId==Resolve(database,tr,selected,false);
            public void Dispose()=>watch.Dispose();
        }
        internal static void RequirePreview(PreviewStamp stamp,Database db,Transaction tr,string choice)
        {
            if(HcfDimStyleChoice.IsCreate(choice)&&(stamp==null||!stamp.Matches(db,tr,choice)))
                throw new InvalidOperationException("Kiểu DIM gốc thay đổi hoặc chưa xem trước. Hãy xem trước lại trước khi tạo HNL_DIM.");
        }

        // Read-only during Preview. A new named style inherits every field from its actual
        // base record. Never set database current style or modify its original records.
        internal static ObjectId Resolve(Database db, Transaction tr, string choice, bool create)
        {
            var table=(DimStyleTable)tr.GetObject(db.DimStyleTableId,OpenMode.ForRead);
            var name=HcfDimStyleChoice.BaseName(choice);
            if(!string.IsNullOrWhiteSpace(name)&&!table.Has(name))
                throw new InvalidOperationException("Không tìm thấy kiểu DIM: "+name);
            var id=string.IsNullOrWhiteSpace(name)?db.Dimstyle:table[name];
            var source=tr.GetObject(id,OpenMode.ForRead,false) as DimStyleTableRecord;
            if(source==null||source.IsDependent)
                throw new InvalidOperationException("Kiểu DIM thuộc xref hoặc không đọc được.");
            if(!HcfDimStyleChoice.IsCreate(choice))return id;
            if(table.Has(HcfDimStyleChoice.DimName))
                throw new InvalidOperationException("HNL_DIM đã tồn tại. Chọn kiểu HNL_DIM có sẵn hoặc kiểu khác; không ghi đè.");
            var sourceText=tr.GetObject(source.Dimtxsty,OpenMode.ForRead,false) as TextStyleTableRecord;
            if(sourceText==null||sourceText.IsDependent)
                throw new InvalidOperationException("Không xác minh được kiểu chữ gốc của DIM.");
            // Annotative cloning is deliberately fail-closed until native CAD verification:
            // copied context dictionaries may otherwise point to old scale definitions.
            if(source.Annotative==AnnotativeStates.True||sourceText.Annotative==AnnotativeStates.True)
                throw new InvalidOperationException("Kiểu DIM/chữ Annotative: chọn kiểu có sẵn, chưa hỗ trợ tạo bản sao Annotative.");
            var texts=(TextStyleTable)tr.GetObject(db.TextStyleTableId,OpenMode.ForRead);
            if(texts.Has(HcfDimStyleChoice.TextName)&&texts[HcfDimStyleChoice.TextName]!=source.Dimtxsty)
                throw new InvalidOperationException("HNL_TEXT đã tồn tại và khác kiểu chữ gốc. Chọn kiểu DIM dùng HNL_TEXT hoặc kiểu có sẵn; không ghi đè.");
            if(!create)return id;
            var textId=source.Dimtxsty;
            if(!texts.Has(HcfDimStyleChoice.TextName))
            {
                var cloned=(TextStyleTableRecord)sourceText.Clone();
                try
                {
                    cloned.Name=HcfDimStyleChoice.TextName;
                    texts.UpgradeOpen();
                    textId=texts.Add(cloned);tr.AddNewlyCreatedDBObject(cloned,true);
                }
                catch{if(cloned.ObjectId.IsNull)cloned.Dispose();throw;}
            }
            var dim=(DimStyleTableRecord)source.Clone();
            try
            {
                dim.Name=HcfDimStyleChoice.DimName;
                dim.Dimtxsty=textId;
                table.UpgradeOpen();
                var result=table.Add(dim);tr.AddNewlyCreatedDBObject(dim,true);
                return result;
            }
            catch{if(dim.ObjectId.IsNull)dim.Dispose();throw;}
        }
    }
}
