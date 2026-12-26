using System;
using Autodesk.AutoCAD.DatabaseServices;

namespace HNL.VXT.AutoCAD
{
    /// <summary>
    /// TraceBoundary returns detached loops, not entity IDs. While that selection
    /// is in use, conservatively invalidate it when persistent drawing geometry,
    /// block definitions or layers change. No CAD reads/writes inside callbacks.
    /// No global listener when using explicit Polyline/Hatch selection.
    /// </summary>
    internal sealed class VxtPointPickSnapshot : IDisposable
    {
        private Database _database;
        internal bool IsStale { get; private set; }
        internal VxtPointPickSnapshot(Database db)
        {
            _database=db ?? throw new ArgumentNullException(nameof(db));
            try
            {
                db.ObjectModified += Changed;
                db.ObjectAppended += Changed;
                db.ObjectUnappended += Changed;
                db.ObjectReappended += Changed;
                db.ObjectErased += Erased;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void Changed(object sender,ObjectEventArgs args) => Mark(args.DBObject);
        private void Erased(object sender,ObjectErasedEventArgs args) => Mark(args.DBObject);

        private void Mark(DBObject obj)
        {
            if (obj is Entity || obj is LayerTableRecord || obj is BlockTableRecord || obj is DimStyleTableRecord || obj is TextStyleTableRecord)
                IsStale=true;
        }

        public void Dispose()
        {
            var db=_database;
            _database=null;
            if(db==null) return;
            // Attempt all detach operations independently; native teardown may
            // already be in progress. The callbacks never access the database.
            try { db.ObjectModified -= Changed; } catch { }
            try { db.ObjectAppended -= Changed; } catch { }
            try { db.ObjectUnappended -= Changed; } catch { }
            try { db.ObjectReappended -= Changed; } catch { }
            try { db.ObjectErased -= Erased; } catch { }
        }
    }
}
