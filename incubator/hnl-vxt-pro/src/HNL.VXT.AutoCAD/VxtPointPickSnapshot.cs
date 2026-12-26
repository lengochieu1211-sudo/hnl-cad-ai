using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.DatabaseServices;

namespace HNL.VXT.AutoCAD
{
    /// <summary>
    /// TraceBoundary returns detached loops, not entity IDs. While that selection
    /// is in use, conservatively invalidate it when persistent drawing geometry,
    /// block definitions or layers change. No CAD reads/writes inside callbacks.
    /// No global listener when using explicit Polyline/Hatch selection.
    /// </summary>
    internal sealed class VxtPointPickSeed
    {
        internal Point3d UcsPoint {get;}
        internal Point3d WorldPoint {get;}
        private readonly double[] ucs;
        private readonly Vector3d viewDirection;
        private readonly double viewTwist;
        private readonly bool perspective;
        internal VxtPointPickSeed(Editor editor,Point3d picked)
        {
            var matrix=editor.CurrentUserCoordinateSystem;
            UcsPoint=picked;WorldPoint=picked.TransformBy(matrix);ucs=matrix.ToArray();
            using(var view=editor.GetCurrentView())
            {viewDirection=view.ViewDirection;viewTwist=view.ViewTwist;perspective=view.PerspectiveEnabled;}
        }
        internal bool SameContext(Editor editor)
        {
            var current=editor.CurrentUserCoordinateSystem.ToArray();
            if(current.Length!=ucs.Length)return false;
            for(int i=0;i<ucs.Length;i++)if(Math.Abs(current[i]-ucs[i])>1e-8)return false;
            // Pan/zoom is permissible only if TraceBoundary still returns exact topology.
            // Changing the UCS, viewing direction, twist or perspective requires reselection.
            using(var view=editor.GetCurrentView())
                return view.ViewDirection.GetAngleTo(viewDirection)<=1e-8&&Math.Abs(view.ViewTwist-viewTwist)<=1e-8&&view.PerspectiveEnabled==perspective;
        }
    }

    internal sealed class VxtPointPickSnapshot : IDisposable
    {
        private Database _database;
        internal bool IsStale { get; private set; }
        internal bool Created {get;private set;}
        internal string FirstDirtyReason {get;private set;}
        internal Database Database=>_database;
        internal IReadOnlyList<VxtPointPickSeed> Seeds {get;}
        internal void MarkCreated(){Created=true;}
        internal VxtPointPickSnapshot(Database db,IReadOnlyList<VxtPointPickSeed> seeds=null)
        {
            _database=db ?? throw new ArgumentNullException(nameof(db));
            Seeds=seeds==null?(IReadOnlyList<VxtPointPickSeed>)Array.Empty<VxtPointPickSeed>():new List<VxtPointPickSeed>(seeds).AsReadOnly();
            try
            {
                db.ObjectModified += Changed;
                db.ObjectAppended += Appended;
                db.ObjectUnappended += Unappended;
                db.ObjectReappended += Reappended;
                db.ObjectErased += Erased;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void Changed(object sender,ObjectEventArgs args) => Mark(args.DBObject,"Modified");
        private void Appended(object sender,ObjectEventArgs args) => Mark(args.DBObject,"Appended");
        private void Unappended(object sender,ObjectEventArgs args) => Mark(args.DBObject,"Unappended");
        private void Reappended(object sender,ObjectEventArgs args) => Mark(args.DBObject,"Reappended");
        private void Erased(object sender,ObjectErasedEventArgs args) => Mark(args.DBObject,"Erased");

        private void Mark(DBObject obj,string operation)
        {
            if (obj is Entity || obj is LayerTableRecord || obj is BlockTableRecord || obj is DimStyleTableRecord || obj is TextStyleTableRecord)
            {
                if(!IsStale)FirstDirtyReason=operation+":"+obj.GetType().Name;
                IsStale=true;
            }
        }

        public void Dispose()
        {
            var db=_database;
            _database=null;
            if(db==null) return;
            // Attempt all detach operations independently; native teardown may
            // already be in progress. The callbacks never access the database.
            try { db.ObjectModified -= Changed; } catch { }
            try { db.ObjectAppended -= Appended; } catch { }
            try { db.ObjectUnappended -= Unappended; } catch { }
            try { db.ObjectReappended -= Reappended; } catch { }
            try { db.ObjectErased -= Erased; } catch { }
        }
    }
}
