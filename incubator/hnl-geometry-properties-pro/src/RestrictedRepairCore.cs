using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
namespace HNL.HGP {
    public sealed class RestrictedRepairPlan {
        public readonly string Original,Replacement;public readonly int Removed;public readonly ulong[] Surviving;
        internal RestrictedRepairPlan(string original,string replacement,int removed,ulong[] surviving){Original=original;Replacement=replacement;Removed=removed;Surviving=surviving;}
    }
    public sealed class RepairBatchItem {
        public readonly string Owner,Field;public readonly int Row,Column,Content;public readonly RestrictedRepairPlan Plan;public string Key{get{return Owner+"|"+Row+"|"+Column+"|"+Content;}}public bool IsTable{get{return Row>=0;}}
        public RepairBatchItem(string owner,string field,RestrictedRepairPlan plan,int row=-1,int col=-1,int content=-1){if(string.IsNullOrWhiteSpace(owner)||string.IsNullOrWhiteSpace(field)||plan==null||!((row==-1&&col==-1&&content==-1)||(row>=0&&col>=0&&content>=0)))throw new ArgumentException("Thiếu bằng chứng.");Owner=owner;Field=field;Plan=plan;Row=row;Column=col;Content=content;}
    }
    public static class RepairBatchGuard {
        public static bool Same(IEnumerable<RepairBatchItem> planned,IEnumerable<RepairBatchItem> fresh){var a=planned.OrderBy(x=>x.Key,StringComparer.Ordinal).ToArray();var b=fresh.OrderBy(x=>x.Owner,StringComparer.Ordinal).ToArray();return a.Length>0&&a.Length==b.Length&&a.Select(x=>x.Key).Distinct().Count()==a.Length&&a.Select(x=>x.Field).Distinct().Count()==a.Length&&a.Zip(b,(x,y)=>x.Key==y.Key&&x.Field==y.Field&&x.Plan.Original==y.Plan.Original&&x.Plan.Replacement==y.Plan.Replacement&&x.Plan.Removed==y.Plan.Removed&&x.Plan.Surviving.OrderBy(v=>v).SequenceEqual(y.Plan.Surviving.OrderBy(v=>v))).All(x=>x);}
    }
    public static class RestrictedRepair {
        sealed class Term {public string Raw,Property;public ulong Id;public bool Constant,Count;}
        static readonly Regex Leaf=new Regex(@"\G%<\\AcObjProp(?:\.[0-9.]+)? Object\(%<\\?_ObjId ([0-9]+)>%\)\.([A-Za-z]+)(?:[ \t\r\n]+\\f[ \t\r\n]*""(?:[^""\\]|\\.)*"")?>%",RegexOptions.CultureInvariant);
        static readonly Regex FormatTail=new Regex(@"^\s*(?:\\f\s*""(?:[^""\\]|\\.)*"")?\s*>%$",RegexOptions.CultureInvariant);
        static readonly Regex WrappedTail=new Regex(@"^\)\s*(?:([*/])\s*([0-9.]+)\s*)?(?:\\f\s*""(?:[^""\\]|\\.)*"")?\s*>%$",RegexOptions.CultureInvariant);
        static readonly string[] Props={"Area","Length","ArcLength","Circumference","Perimeter","Volume","TextString","Value","XScaleFactor"};
        static int Space(string s,int i){while(i<s.Length&&char.IsWhiteSpace(s[i]))i++;return i;}
        static bool Starts(string s,int i,string token){return i>=0&&i+token.Length<=s.Length&&string.CompareOrdinal(s,i,token,0,token.Length)==0;}
        static List<Term> Parse(string s,out string prefix,out string suffix){
            prefix=suffix=null;if(string.IsNullOrEmpty(s)||s.Length>262144||!s.StartsWith("%<\\AcExpr",StringComparison.Ordinal))return null;
            int i=Space(s,"%<\\AcExpr".Length);bool wrapped=Starts(s,i,"(");if(wrapped)i++;prefix=s.Substring(0,i);
            var terms=new List<Term>();bool? count=null;
            while(i<s.Length){i=Space(s,i);int start=i;bool counting=Starts(s,i,"1+0*");if(counting)i+=4;Term t;Match m=Leaf.Match(s,i);
                if(m.Success){ulong id;if(!ulong.TryParse(m.Groups[1].Value,NumberStyles.None,CultureInfo.InvariantCulture,out id))return null;string prop=m.Groups[2].Value;if(!Props.Contains(prop,StringComparer.OrdinalIgnoreCase)||counting!=string.Equals(prop,"XScaleFactor",StringComparison.OrdinalIgnoreCase))return null;if(counting&&!m.Value.EndsWith(".XScaleFactor>%",StringComparison.OrdinalIgnoreCase))return null;i=m.Index+m.Length;t=new Term{Raw=s.Substring(start,i-start),Id=id,Property=prop,Count=counting};}
                else if(!counting&&Starts(s,i,"0")){i++;t=new Term{Raw="0",Constant=true};}
                else return null;
                if(count.HasValue&&count.Value!=t.Count)return null;count=t.Count;terms.Add(t);if(terms.Count>10000)return null;
                int pos=Space(s,i);if(Starts(s,pos,"+")){i=pos+1;continue;}
                suffix=s.Substring(wrapped?pos:i);var tail=wrapped?WrappedTail.Match(suffix):FormatTail.Match(suffix);if(!tail.Success)return null;
                if(wrapped&&tail.Groups[1].Success){double factor;if(!double.TryParse(tail.Groups[2].Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out factor)||factor<=0||double.IsInfinity(factor))return null;}return terms;
            }return null;
        }
        public static RestrictedRepairPlan Prove(string raw,IEnumerable<ulong> liveLeaves,int missingSlots,bool childGraphComplete){
            if(missingSlots<0||!childGraphComplete)return null;string prefix,suffix;var terms=Parse(raw,out prefix,out suffix);if(terms==null)return null;var leaves=liveLeaves.ToArray();if(leaves.Length==0||leaves.Any(x=>x==0))return null;var live=new HashSet<ulong>(leaves);
            var kept=terms.Where(t=>t.Constant||live.Contains(t.Id)).ToArray();var seen=kept.Where(t=>!t.Constant).Select(t=>t.Id).ToArray();var missing=terms.Where(t=>!t.Constant&&!live.Contains(t.Id)).ToArray();int unknown=missing.Count(t=>t.Id!=0);
            if(missing.Length==0||seen.Length==0||unknown>missingSlots||missingSlots>missing.Length||!seen.OrderBy(x=>x).SequenceEqual(leaves.OrderBy(x=>x)))return null;
            return new RestrictedRepairPlan(raw,prefix+string.Join(" + ",kept.Select(t=>t.Raw))+suffix,missing.Length,seen);
        }
    }
}
