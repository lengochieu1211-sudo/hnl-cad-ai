using Autodesk.AutoCAD.ApplicationServices.Core;
using Autodesk.AutoCAD.Runtime;
using HNL.VXT.UI.Infrastructure;
using DocumentCollectionEventArgs = Autodesk.AutoCAD.ApplicationServices.DocumentCollectionEventArgs;
using DraftHookDocument = Autodesk.AutoCAD.ApplicationServices.Document;
using DraftCommandEventArgs = Autodesk.AutoCAD.ApplicationServices.CommandEventArgs;

[assembly: ExtensionApplication(typeof(HNL.VXT.AutoCAD.PluginEntry))]
[assembly: CommandClass(typeof(HNL.VXT.AutoCAD.HnlVxtCommands))]

namespace HNL.VXT.AutoCAD
{
    public sealed class PluginEntry : IExtensionApplication
    {
        private static bool _runtimeHooksEnabled;
        private static DraftHookDocument _draftHookDocument;

        public void Initialize()
        {
            // Startup must be inert. The bundle is command-lazy-loaded, but keep Initialize()
            // safe even if AutoCAD or an older manifest loads this assembly during startup.
            // Do not touch VxtSession, TransientManager, WPF, Document events, Database or Editor.
        }

        public void Terminate()
        {
            if (!_runtimeHooksEnabled) return;
            DisableRuntimeHooks();

            // Do not call TransientManager during shutdown. Abandon only releases HNL ownership
            // of managed wrapper collections and leaves native graphics teardown to AutoCAD.
            try { VxtTransientPreview.Instance.AbandonForDocumentTransition(); } catch { }
            try { LayInCadRuntime.AbandonForDocumentTransition(); } catch { }
            try { VxtSession.ReleaseDocument(null); } catch { }
        }

        internal static void DisableRuntimeHooks()
        {
            if (!_runtimeHooksEnabled) return;
            DetachDraftCommandHooks();
            try
            {
                var documents = Application.DocumentManager;
                documents.DocumentActivated -= OnDocumentActivated;
                documents.DocumentToBeDestroyed -= OnDocumentToBeDestroyed;
            }
            catch
            {
                // AutoCAD may already be tearing down managed wrappers.
            }
            _runtimeHooksEnabled = false;
        }

        internal static void EnableRuntimeHooks()
        {
            if (_runtimeHooksEnabled) return;

            var documents = Application.DocumentManager;
            documents.DocumentActivated += OnDocumentActivated;
            documents.DocumentToBeDestroyed += OnDocumentToBeDestroyed;
            _runtimeHooksEnabled = true;

            var doc = documents.MdiActiveDocument;
            if (doc != null)
            {
                VxtSession.SynchronizeDocument(doc);
                AttachDraftCommandHooks(doc);
            }

            doc?.Editor.WriteMessage(
                "\nHNL Tool - Ceiling Framing Pro | " + VxtBuildInfo.VersionLabel + " | Lệnh mở: HCF");
        }

        private static void OnDocumentActivated(object sender, DocumentCollectionEventArgs e)
        {
            var doc = e?.Document;
            if (doc == null) return;

            AttachDraftCommandHooks(doc);
            if (VxtSession.SynchronizeDocument(doc))
            {
                VxtTransientPreview.Instance.AbandonForDocumentTransition();
                LayInCadRuntime.AbandonForDocumentTransition();
            }
        }

        private static void AttachDraftCommandHooks(DraftHookDocument doc)
        {
            if(ReferenceEquals(_draftHookDocument,doc))return;
            DetachDraftCommandHooks();
            _draftHookDocument=doc;
            try
            {
                doc.CommandCancelled+=OnDraftCommandTerminated;
                doc.CommandFailed+=OnDraftCommandTerminated;
            }
            catch{DetachDraftCommandHooks();}
        }

        private static void DetachDraftCommandHooks()
        {
            var doc=_draftHookDocument;_draftHookDocument=null;
            if(doc==null)return;
            try{doc.CommandCancelled-=OnDraftCommandTerminated;}catch{}
            try{doc.CommandFailed-=OnDraftCommandTerminated;}catch{}
        }

        private static void OnDraftCommandTerminated(object sender,DraftCommandEventArgs e)
        {
            // Active-document callbacks never write entities or erase native transients.
            // A queued operation is abandoned even if the command ahead of it was cancelled.
            if(!_runtimeHooksEnabled||!ReferenceEquals(sender,_draftHookDocument)||
               !ReferenceEquals(_draftHookDocument,Application.DocumentManager.MdiActiveDocument))return;
            var gate=VxtSession.Current.DraftGate;
            var name=e?.GlobalCommandName??"";
            if(gate.HasPending||gate.HasActiveRequest&&(string.Equals(name,"HNLCFDRAFTPREVIEW",System.StringComparison.OrdinalIgnoreCase)||
                string.Equals(name,"HNLCFDRAFTCREATE",System.StringComparison.OrdinalIgnoreCase)))
            {
                try{DraftCadRuntime.AbortPending("Lệnh AutoCAD đã hủy/lỗi. Chọn và xem trước lại.",false);}catch{}
            }
        }

        private static void OnDocumentToBeDestroyed(object sender, DocumentCollectionEventArgs e)
        {
            var doc = e?.Document;
            if (doc == null) return;
            if(ReferenceEquals(_draftHookDocument,doc))DetachDraftCommandHooks();
            if (VxtSession.ReleaseDocument(doc))
            {
                VxtTransientPreview.Instance.AbandonForDocumentTransition();
                LayInCadRuntime.AbandonForDocumentTransition();
            }
        }
    }
}
