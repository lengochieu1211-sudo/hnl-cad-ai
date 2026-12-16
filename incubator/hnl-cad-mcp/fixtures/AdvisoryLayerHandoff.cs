using System;
using System.Collections.Generic;
namespace Hnl.CadMcp {
 // R100 isolated pure handoff. The remote preview is untrusted and never
 // an approval. Native adapter must establish drawing binding, fresh local
 // revision, ownership and editability, then display the locally verified rows.
 internal static class AdvisoryLayerHandoff {
  internal static ModifyApproval.Ticket Begin(ModifyApproval approval,
    string advisoryDrawing,int advisoryUnits,ModifyRow[] advisory,
    string localDrawing,ModifySnapshot snapshot,ModifyRow[] localRows){
   if(approval==null)return null;
   approval.Cancel();
   if(snapshot==null||!snapshot.Valid||advisoryUnits!=snapshot.Units||
      String.IsNullOrWhiteSpace(advisoryDrawing)||advisoryDrawing.Length>4096||
      !String.Equals(advisoryDrawing,localDrawing,StringComparison.Ordinal)||
      advisory==null||localRows==null||advisory.Length<1||advisory.Length>100||
      advisory.Length!=localRows.Length)return null;
   var byHandle=new Dictionary<string,ModifyRow>(StringComparer.Ordinal);
   foreach(var row in advisory){
    if(row==null||String.IsNullOrEmpty(row.Handle)||byHandle.ContainsKey(row.Handle))return null;
    byHandle.Add(row.Handle,row);
   }
   foreach(var local in localRows){
    ModifyRow remote;
    if(local==null||String.IsNullOrEmpty(local.Handle)||!byHandle.TryGetValue(local.Handle,out remote)||
       !String.Equals(remote.Kind,local.Kind,StringComparison.Ordinal)||
       !String.Equals(remote.Before,local.Before,StringComparison.Ordinal)||
       !String.Equals(remote.After,local.After,StringComparison.Ordinal))return null;
    byHandle.Remove(local.Handle);
   }
   if(byHandle.Count!=0)return null;
   // Fresh locally verified rows only. ModifyApproval still requires explicit
   // local consent, same revision and transactional pre/post checks.
   return approval.Begin(snapshot,localRows);
  }
 }
}
