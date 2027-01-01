using System;
using System.Collections.Generic;
using System.Linq;
namespace HNL.HGP {
    public enum AuditFieldState { None,Healthy,Error,Suspect }
    public sealed class FieldOwnerRow {
        public readonly string Id,Owner,Kind,Name,Tag,Text,Layout;
        public readonly AuditFieldState State;
        public readonly string[] References;
        public FieldOwnerRow(string id,string owner,string kind,string name,string tag,string text,string layout,AuditFieldState state,IEnumerable<string> refs){Id=id;Owner=owner;Kind=kind;Name=name??"";Tag=tag??"";Text=text??"";Layout=layout??"";State=state;References=refs.ToArray();}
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
        public readonly string[] Errors,Duplicates,MissingGeometry,MissingBlocks,Filtered,Combined;
        public FieldAuditResult(string[] e,string[] d,string[] g,string[] b,string[] f){Errors=e;Duplicates=d;MissingGeometry=g;MissingBlocks=b;Filtered=f;Combined=e.Concat(d).Concat(g).Concat(b).Concat(f).Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal).ToArray();}
    }
    public static class FieldAudit {
        static string[] Stable(HashSet<string> set){return set.OrderBy(x=>x,StringComparer.Ordinal).ToArray();}
        static bool Content(string text,string needle,int mode,bool sensitive){if(mode==0||string.IsNullOrEmpty(needle))return true;var cmp=sensitive?StringComparison.Ordinal:StringComparison.OrdinalIgnoreCase;switch(mode){case 1:return text.IndexOf(needle,cmp)>=0;case 2:return string.Equals(text,needle,cmp);case 3:return text.StartsWith(needle,cmp);case 4:return text.EndsWith(needle,cmp);default:throw new ArgumentException("Invalid content mode.");}}
        static bool State(AuditFieldState state,int condition){switch(condition){case 1:return state!=AuditFieldState.None;case 2:return state==AuditFieldState.None;case 3:return state==AuditFieldState.Error||state==AuditFieldState.Suspect;case 4:return state==AuditFieldState.Healthy;default:return true;}}
        public static FieldAuditResult Run(IEnumerable<FieldOwnerRow> all,ISet<string> sourceOwners,ISet<string> geometryCandidates,ISet<string> blockCandidates,FieldAuditOptions o,ISet<string> linkSourceOwners=null,ISet<string> blockSourceOwners=null){
            var rows=all.ToArray();var idMap=rows.GroupBy(r=>r.Id,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.Ordinal);
            var source=rows.Where(r=>sourceOwners.Contains(r.Owner)).ToArray();
            var e=new HashSet<string>(StringComparer.Ordinal);var d=new HashSet<string>(StringComparer.Ordinal);var dupOwners=new HashSet<string>(StringComparer.Ordinal);var gset=new HashSet<string>(StringComparer.Ordinal);var bset=new HashSet<string>(StringComparer.Ordinal);var f=new HashSet<string>(StringComparer.Ordinal);
            if(o.Error)foreach(var r in source.Where(r=>r.State==AuditFieldState.Error||r.State==AuditFieldState.Suspect)){e.Add(r.Owner);if(o.IncludeErrorOwners)e.Add(r.Id);}
            var refs=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
            foreach(var r in source){foreach(var t in r.References){HashSet<string> owners;if(!refs.TryGetValue(t,out owners)){owners=new HashSet<string>(StringComparer.Ordinal);refs.Add(t,owners);}owners.Add(r.Owner);}
                if(o.InternalDuplicate)foreach(var repeat in r.References.GroupBy(x=>x,StringComparer.Ordinal).Where(x=>x.Count()>1)){dupOwners.Add(r.Owner);FieldOwnerRow target;if(o.Duplicate&&o.DuplicateTargets&&idMap.TryGetValue(repeat.Key,out target))d.Add(target.Owner);}}
            foreach(var pair in refs.Where(x=>x.Value.Count>1)){dupOwners.UnionWith(pair.Value);if(o.Duplicate&&o.DuplicateTargets){FieldOwnerRow target;if(idMap.TryGetValue(pair.Key,out target))d.Add(target.Owner);}}
            if(o.Duplicate)d.UnionWith(dupOwners);
            if(o.MissingGeometry){var linked=Linked(linkSourceOwners==null?source:rows.Where(r=>linkSourceOwners.Contains(r.Owner)),idMap,o.LinkChain,o.SkipInternalLink);foreach(var id in geometryCandidates)if(!linked.Contains(id))gset.Add(id);}
            if(o.MissingBlock){var linked=Linked(blockSourceOwners==null?source:rows.Where(r=>blockSourceOwners.Contains(r.Owner)),idMap,o.BlockChain,o.SkipInternalBlock);
                foreach(var block in rows.Where(r=>blockCandidates.Contains(r.Owner)&&r.Kind=="INSERT").GroupBy(r=>r.Owner,StringComparer.Ordinal)){
                    if(!string.IsNullOrEmpty(o.BlockName)&&!block.Any(r=>string.Equals(r.Name,o.BlockName,StringComparison.OrdinalIgnoreCase)))continue;
                    var matching=block.Where(r=>r.Id!=r.Owner&&(string.IsNullOrEmpty(o.Tag)||string.Equals(r.Tag,o.Tag,StringComparison.OrdinalIgnoreCase))).ToArray();
                    if(!string.IsNullOrEmpty(o.Tag)&&matching.Length==0)continue;
                    bool good=!string.IsNullOrEmpty(o.Tag)?(o.AllMatchingAttributes?matching.All(r=>linked.Contains(r.Id)):matching.Any(r=>linked.Contains(r.Id))):o.AllMatchingAttributes&&matching.Length>0?matching.All(r=>linked.Contains(r.Id)):linked.Contains(block.Key)||matching.Any(r=>linked.Contains(r.Id));if(!good)bset.Add(block.Key);
                }
            }
            if(o.Filter)foreach(var group in source.GroupBy(r=>r.Owner,StringComparer.Ordinal)){var rs=group.ToArray();if(!rs.Any(r=>o.Types.Contains(r.Kind)))continue;
                AuditFieldState state=rs.Any(r=>r.State==AuditFieldState.Error)?AuditFieldState.Error:rs.Any(r=>r.State==AuditFieldState.Suspect)?AuditFieldState.Suspect:rs.Any(r=>r.State==AuditFieldState.Healthy)?AuditFieldState.Healthy:AuditFieldState.None;
                var tests=new List<bool>();if(o.FieldCondition>0)tests.Add(State(state,o.FieldCondition));if(o.DupCondition>0)tests.Add(o.DupCondition==1?dupOwners.Contains(group.Key):!dupOwners.Contains(group.Key));if(o.ContentMode>0&&!string.IsNullOrEmpty(o.Content))tests.Add(rs.Any(r=>Content(r.Text,o.Content,o.ContentMode,o.CaseSensitive)));if(tests.Count==0||(o.AnyCondition?tests.Any(x=>x):tests.All(x=>x)))f.Add(group.Key);
            }
            return new FieldAuditResult(Stable(e),Stable(d),Stable(gset),Stable(bset),Stable(f));
        }
        static HashSet<string> Linked(IEnumerable<FieldOwnerRow> rows,IDictionary<string,FieldOwnerRow> all,bool chain,bool skipInternal){
            var found=new HashSet<string>(StringComparer.Ordinal);
            foreach(var r in rows){var todo=new Queue<string>(r.References);var seen=new HashSet<string>(StringComparer.Ordinal);while(todo.Count>0){string id=todo.Dequeue();if(!seen.Add(id))continue;FieldOwnerRow next;if(!all.TryGetValue(id,out next)){found.Add(id);continue;}if(!skipInternal||next.Owner!=r.Owner){found.Add(next.Id);}if(chain)foreach(var child in next.References)todo.Enqueue(child);}}
            return found;
        }
    }
}
