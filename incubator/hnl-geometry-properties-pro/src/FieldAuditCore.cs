using System;
using System.Collections.Generic;
using System.Linq;
namespace HNL.HGP {
    public enum AuditFieldState { None,Healthy,Error,Suspect }
    [Flags] public enum CfeFinding { None=0,MissingReference=1,MissingChild=2,Evaluation=4,DisplayMarker=8,KnownRootUnreadable=16,TableUnreadable=32 }
    public sealed class CfePhysicalEvidence {
        public readonly CfeFinding Finding;public readonly bool KnownRoot,HasNodes,Unverified;public readonly string[] References;
        public CfePhysicalEvidence(CfeFinding finding,bool knownRoot,bool hasNodes,IEnumerable<string> refs,bool unverified){Finding=finding;KnownRoot=knownRoot;HasNodes=hasNodes;References=refs.ToArray();Unverified=unverified;}
    }
    public sealed class FieldOwnerRow {
        public readonly string Id,Owner,Kind,Name,Tag,Text,Layout;
        public readonly AuditFieldState State;
        public readonly string[] References,CfeReferences;public readonly int Missing,Failures;public readonly CfeFinding Cfe;public readonly bool CfeUnknown;
        public FieldOwnerRow(string id,string owner,string kind,string name,string tag,string text,string layout,AuditFieldState state,IEnumerable<string> refs,int missing=0,int failures=0,CfeFinding? cfe=null,bool cfeUnknown=false,IEnumerable<string> cfeRefs=null){Missing=missing;Failures=failures;Id=id;Owner=owner;Kind=kind;Name=name??"";Tag=tag??"";Text=text??"";Layout=layout??"";State=state;References=refs.ToArray();Cfe=cfe??(state==AuditFieldState.Error?CfeFinding.Evaluation:missing>0?CfeFinding.MissingReference:CfeFinding.None);CfeUnknown=cfeUnknown||state==AuditFieldState.Suspect&&Cfe==CfeFinding.None;CfeReferences=(cfeRefs??References).ToArray();}
    }
    public sealed class FieldAuditSettings {
        public readonly Dictionary<string,bool> Flags=new Dictionary<string,bool>(StringComparer.Ordinal);public readonly Dictionary<string,int> Choices=new Dictionary<string,int>(StringComparer.Ordinal);public readonly Dictionary<string,string> Text=new Dictionary<string,string>(StringComparer.Ordinal);
        public FieldAuditSettings Clone(){var c=new FieldAuditSettings();foreach(var v in Flags)c.Flags.Add(v.Key,v.Value);foreach(var v in Choices)c.Choices.Add(v.Key,v.Value);foreach(var v in Text)c.Text.Add(v.Key,v.Value);return c;}
    }
    public sealed class FieldAuditOptions {
        public bool Error=true,Duplicate=true,MissingGeometry,MissingBlock,Filter;
        public bool IncludeErrorOwners,DuplicateTargets=true,InternalDuplicate,LinkChain,BlockChain=true,SkipInternalLink=true,SkipInternalBlock=true,AllMatchingAttributes;
        public string BlockName="",Tag="",Content="";
        public bool CaseSensitive,AnyCondition;
        public int FieldCondition,DupCondition,ContentMode;
        public readonly HashSet<string> Types=new HashSet<string>(new[]{"TEXT","MTEXT","MULTILEADER","INSERT"},StringComparer.OrdinalIgnoreCase);
    }
    public sealed class FieldAuditResult {
        public readonly string[] Errors,Duplicates,MissingGeometry,MissingBlocks,Filtered,Combined;public readonly bool SkippedGeometryScope,SkippedBlockScope;
        public FieldAuditResult(string[] e,string[] d,string[] g,string[] b,string[] f,bool skippedGeometry=false,bool skippedBlock=false){SkippedGeometryScope=skippedGeometry;SkippedBlockScope=skippedBlock;Errors=e;Duplicates=d;MissingGeometry=g;MissingBlocks=b;Filtered=f;Combined=e.Concat(d).Concat(g).Concat(b).Concat(f).Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal).ToArray();}
    }
    public static class FieldAudit {
        static string[] Stable(HashSet<string> set){return set.OrderBy(x=>x,StringComparer.Ordinal).ToArray();}
        static bool Content(string text,string needle,int mode,bool sensitive){if(mode==0||string.IsNullOrEmpty(needle))return true;var cmp=sensitive?StringComparison.Ordinal:StringComparison.OrdinalIgnoreCase;switch(mode){case 1:return text.IndexOf(needle,cmp)>=0;case 2:return string.Equals(text,needle,cmp);case 3:return text.StartsWith(needle,cmp);case 4:return text.EndsWith(needle,cmp);default:throw new ArgumentException("Invalid content mode.");}}
        static bool State(AuditFieldState state,int condition){switch(condition){case 1:return state!=AuditFieldState.None;case 2:return state==AuditFieldState.None;case 3:return state==AuditFieldState.Error||state==AuditFieldState.Suspect;case 4:return state==AuditFieldState.Healthy;default:return true;}}
        public static bool EvaluationError(int status){return (status&124)!=0;}
        public static bool ErrorMarker(string text){string s=(text??"").Trim();return s.IndexOf("####",StringComparison.Ordinal)>=0||s.IndexOf("----",StringComparison.Ordinal)>=0||string.Equals(s,"#ERR",StringComparison.OrdinalIgnoreCase)||s.Length>0&&s.All(ch=>ch=='#');}
        static int Severity(AuditFieldState x){return x==AuditFieldState.Error?2:x==AuditFieldState.Suspect?1:0;}
        public static Dictionary<string,AuditFieldState> Propagate(IEnumerable<FieldOwnerRow> all){
            var rows=all.GroupBy(r=>r.Id,StringComparer.Ordinal).Select(g=>g.First()).ToArray();var states=rows.ToDictionary(r=>r.Id,r=>r.State,StringComparer.Ordinal);var reverse=new Dictionary<string,List<string>>(StringComparer.Ordinal);
            foreach(var r in rows)foreach(var target in r.References.Distinct(StringComparer.Ordinal)){List<string> list;if(!reverse.TryGetValue(target,out list)){list=new List<string>();reverse.Add(target,list);}list.Add(r.Id);}
            var q=new Queue<string>(rows.Where(r=>Severity(r.State)>0).Select(r=>r.Id));while(q.Count>0){string id=q.Dequeue();List<string> parents;if(!reverse.TryGetValue(id,out parents))continue;foreach(string p in parents)if(Severity(states[p])<Severity(states[id])){states[p]=states[id];q.Enqueue(p);}}
            return states;
        }
        public static HashSet<string> PropagateCfe(IEnumerable<FieldOwnerRow> all){
            var rows=all.GroupBy(r=>r.Id,StringComparer.Ordinal).Select(g=>g.First()).ToArray();var reverse=new Dictionary<string,List<string>>(StringComparer.Ordinal);
            foreach(var r in rows)foreach(var target in r.CfeReferences.Distinct(StringComparer.Ordinal)){List<string> list;if(!reverse.TryGetValue(target,out list)){list=new List<string>();reverse.Add(target,list);}list.Add(r.Id);}
            var bad=new HashSet<string>(rows.Where(r=>(r.Cfe&~CfeFinding.TableUnreadable)!=CfeFinding.None).Select(r=>r.Id),StringComparer.Ordinal);var queue=new Queue<string>(bad);
            while(queue.Count>0){List<string> parents;if(!reverse.TryGetValue(queue.Dequeue(),out parents))continue;foreach(var parent in parents)if(bad.Add(parent))queue.Enqueue(parent);}return bad;
        }
        public static FieldAuditResult Run(IEnumerable<FieldOwnerRow> all,ISet<string> sourceOwners,ISet<string> geometryCandidates,ISet<string> blockCandidates,FieldAuditOptions o,ISet<string> linkSourceOwners=null,ISet<string> blockSourceOwners=null,bool requireGeometryLink=false,bool requireBlockLink=false,bool indexIncomplete=false){
            var rows=all.ToArray();var idMap=rows.GroupBy(r=>r.Id,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.Ordinal);
            var source=rows.Where(r=>sourceOwners.Contains(r.Owner)).ToArray();
            var e=new HashSet<string>(StringComparer.Ordinal);var d=new HashSet<string>(StringComparer.Ordinal);var dupOwners=new HashSet<string>(StringComparer.Ordinal);var gset=new HashSet<string>(StringComparer.Ordinal);var bset=new HashSet<string>(StringComparer.Ordinal);var f=new HashSet<string>(StringComparer.Ordinal);
            var effective=Propagate(rows);bool skippedGeom=false,skippedBlock=false;
            if(o.Error){
                // Original SourceIssues follows linked field owners; a table whose
                // adapter cannot read cells is selected for inspection only, not propagated.
                var bad=PropagateCfe(rows);var selected=source.Where(r=>bad.Contains(r.Id)||r.Cfe.HasFlag(CfeFinding.TableUnreadable)).ToArray();
                foreach(var r in selected)e.Add(r.Owner);
                if(o.IncludeErrorOwners){var q=new Queue<FieldOwnerRow>(selected);var visited=new HashSet<string>(StringComparer.Ordinal);while(q.Count>0){var r=q.Dequeue();if(!visited.Add(r.Id))continue;if((r.Cfe&~CfeFinding.TableUnreadable)!=CfeFinding.None)e.Add(r.Owner);foreach(var reference in r.CfeReferences){FieldOwnerRow next;if(idMap.TryGetValue(reference,out next)&&bad.Contains(next.Id))q.Enqueue(next);}}}
            }
            var refs=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
            foreach(var r in source){foreach(var t in r.References){HashSet<string> owners;if(!refs.TryGetValue(t,out owners)){owners=new HashSet<string>(StringComparer.Ordinal);refs.Add(t,owners);}owners.Add(r.Owner);}
                if(o.InternalDuplicate&&r.Failures==0&&r.Missing==0)foreach(var repeat in r.References.GroupBy(x=>x,StringComparer.Ordinal).Where(x=>x.Count()>1)){dupOwners.Add(r.Owner);FieldOwnerRow target;if(o.Duplicate&&o.DuplicateTargets&&idMap.TryGetValue(repeat.Key,out target))d.Add(target.Owner);}}
            foreach(var pair in refs.Where(x=>x.Value.Count>1)){dupOwners.UnionWith(pair.Value);if(o.Duplicate&&o.DuplicateTargets){FieldOwnerRow target;if(idMap.TryGetValue(pair.Key,out target))d.Add(target.Owner);}}
            if(o.Duplicate)d.UnionWith(dupOwners);
            if(o.MissingGeometry){bool incomplete;var linked=Linked(linkSourceOwners==null?source:rows.Where(r=>linkSourceOwners.Contains(r.Owner)),idMap,o.LinkChain,o.SkipInternalLink,out incomplete);if(indexIncomplete||incomplete||requireGeometryLink&&linked.Count==0)skippedGeom=true;else foreach(var id in geometryCandidates)if(!linked.Contains(id))gset.Add(id);}
            if(o.MissingBlock){bool incomplete;var linked=Linked(blockSourceOwners==null?source:rows.Where(r=>blockSourceOwners.Contains(r.Owner)),idMap,o.BlockChain,o.SkipInternalBlock,out incomplete);
                if(indexIncomplete||incomplete||requireBlockLink&&linked.Count==0)skippedBlock=true;else foreach(var block in rows.Where(r=>blockCandidates.Contains(r.Owner)&&r.Kind=="INSERT").GroupBy(r=>r.Owner,StringComparer.Ordinal)){
                    if(!string.IsNullOrEmpty(o.BlockName)&&!block.Any(r=>string.Equals(r.Name,o.BlockName,StringComparison.OrdinalIgnoreCase)))continue;
                    var matching=block.Where(r=>r.Id!=r.Owner&&(string.IsNullOrEmpty(o.Tag)||string.Equals(r.Tag,o.Tag,StringComparison.OrdinalIgnoreCase))).ToArray();
                    if(!string.IsNullOrEmpty(o.Tag)&&matching.Length==0)continue;
                    bool good=!string.IsNullOrEmpty(o.Tag)?(o.AllMatchingAttributes?matching.All(r=>linked.Contains(r.Id)):matching.Any(r=>linked.Contains(r.Id))):o.AllMatchingAttributes&&matching.Length>0?matching.All(r=>linked.Contains(r.Id)):linked.Contains(block.Key)||matching.Any(r=>linked.Contains(r.Id));if(!good)bset.Add(block.Key);
                }
            }
            if(o.Filter)foreach(var group in source.GroupBy(r=>r.Owner,StringComparer.Ordinal)){var rs=group.ToArray();if(!rs.Any(r=>o.Types.Contains(r.Kind)))continue;
                AuditFieldState state=rs.Any(r=>effective[r.Id]==AuditFieldState.Error)?AuditFieldState.Error:rs.Any(r=>effective[r.Id]==AuditFieldState.Suspect)?AuditFieldState.Suspect:rs.Any(r=>effective[r.Id]==AuditFieldState.Healthy)?AuditFieldState.Healthy:AuditFieldState.None;
                var tests=new List<bool>();if(o.FieldCondition>0)tests.Add(State(state,o.FieldCondition));if(o.DupCondition>0)tests.Add(o.DupCondition==1?dupOwners.Contains(group.Key):!indexIncomplete&&rs.All(r=>r.Failures==0&&r.Missing==0)&&!dupOwners.Contains(group.Key));if(o.ContentMode>0&&!string.IsNullOrEmpty(o.Content))tests.Add(rs.Any(r=>Content(r.Text,o.Content,o.ContentMode,o.CaseSensitive)));if(tests.Count==0||(o.AnyCondition?tests.Any(x=>x):tests.All(x=>x)))f.Add(group.Key);
            }
            return new FieldAuditResult(Stable(e),Stable(d),Stable(gset),Stable(bset),Stable(f),skippedGeom,skippedBlock);
        }
        static HashSet<string> Linked(IEnumerable<FieldOwnerRow> rows,IDictionary<string,FieldOwnerRow> all,bool chain,bool skipInternal,out bool incomplete){
            var found=new HashSet<string>(StringComparer.Ordinal);incomplete=false;
            foreach(var r in rows){if(r.Failures>0||r.Missing>0)incomplete=true;var todo=new Queue<string>(r.References);var seen=new HashSet<string>(StringComparer.Ordinal);while(todo.Count>0){string id=todo.Dequeue();if(!seen.Add(id))continue;FieldOwnerRow next;if(!all.TryGetValue(id,out next)){found.Add(id);continue;}if(!skipInternal||next.Owner!=r.Owner){found.Add(next.Id);}if(chain){if(next.Failures>0||next.Missing>0)incomplete=true;foreach(var child in next.References)todo.Enqueue(child);}}}
            return found;
        }
    }
}
