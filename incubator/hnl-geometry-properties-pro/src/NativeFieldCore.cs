using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text;
namespace HNL.HGP
{
    public enum FieldMeasure { AreaConverted,AreaRaw,LengthConverted,LengthRaw,BlockCount }
    public sealed class FieldTerm {
        public readonly ulong Id;public readonly string Property;
        public FieldTerm(ulong id,string property){if(id==0)throw new ArgumentException("Object ID is zero.");if(!new[]{"Area","Length","ArcLength","Circumference","XScaleFactor"}.Contains(property))throw new ArgumentException("Unsupported Field property.");Id=id;Property=property;}
    }
    public static class NativeFields {
        public static bool VisibleTable(bool visible,bool layerOff,bool layerFrozen,bool viewportFrozen){return visible&&!layerOff&&!layerFrozen&&!viewportFrozen;}
        public static bool AllowsSubtract(FieldMeasure mode){return mode==FieldMeasure.AreaRaw||mode==FieldMeasure.LengthRaw;}
        public static string Format(FieldMeasure mode){switch(mode){case FieldMeasure.AreaConverted:return "%lu6%qf1%ct8[1e-6]";case FieldMeasure.AreaRaw:return "%lu6%qf1";case FieldMeasure.LengthConverted:return "%lu6%ct8[0.001]";case FieldMeasure.LengthRaw:return "%lu6";case FieldMeasure.BlockCount:return "%lu2%pr0";default:throw new ArgumentException("Unknown Field mode");}}
        static string ObjectField(FieldTerm term){return "%<\\AcObjProp Object(%<\\_ObjId "+term.Id.ToString(CultureInfo.InvariantCulture)+">%)."+term.Property+">%";}
        public const int SourceLimit=10000;
        public static void RequireSourceLimit(int count){if(count>SourceLimit)throw new ArgumentException(HgpText.T("Quá nhiều liên kết Field; chia phạm vi.","Too many field references; divide the scope."));}
        static FieldTerm[] Unique(IEnumerable<FieldTerm> list,FieldMeasure mode){
            var map=new Dictionary<ulong,FieldTerm>();var ordered=new List<FieldTerm>();int attempted=0;foreach(var term in list){RequireSourceLimit(++attempted);FieldTerm prior;if(map.TryGetValue(term.Id,out prior)){if(prior.Property!=term.Property)throw new ArgumentException("Conflicting object property.");}else{map.Add(term.Id,term);ordered.Add(term);}}var a=ordered.ToArray();
            foreach(var t in a){bool ok=mode==FieldMeasure.BlockCount?t.Property=="XScaleFactor":mode==FieldMeasure.AreaConverted||mode==FieldMeasure.AreaRaw?t.Property=="Area":new[]{"Length","ArcLength","Circumference"}.Contains(t.Property);if(!ok)throw new ArgumentException("Incompatible object property.");}
            return a;
        }
        public static string Build(FieldMeasure mode,IEnumerable<FieldTerm> add,IEnumerable<FieldTerm> subtract){
            var a=Unique(add,mode);var b=Unique(subtract,mode);RequireSourceLimit(a.Length+b.Length);if(a.Length==0)throw new ArgumentException("Select at least one source.");if(b.Length>0&&!AllowsSubtract(mode))throw new ArgumentException("Subtraction unavailable in this mode.");
            string fmt=" \\f \""+Format(mode)+"\">%";
            if(a.Length==1&&b.Length==0&&mode!=FieldMeasure.BlockCount){string v=ObjectField(a[0]);return v.Substring(0,v.Length-2)+fmt;}
            var expr=new StringBuilder("%<\\AcExpr ");for(int i=0;i<a.Length;i++){if(i>0)expr.Append(" + ");if(mode==FieldMeasure.BlockCount)expr.Append("1+0*");expr.Append(ObjectField(a[i]));}foreach(var t in b)expr.Append(" - ").Append(ObjectField(t));return expr.Append(fmt).ToString();
        }
        // Restrict in-place replacement to one bare CAD expression, not a text wrapper or multiple fields.
        public static bool IsSingleExpression(string input){if(string.IsNullOrEmpty(input)||!Regex.IsMatch(input,@"^%<\\(?:AcObjProp|AcExpr)(?:\.[0-9.]+)?\s",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)||!input.EndsWith(">%",StringComparison.Ordinal))return false;int depth=0;for(int i=0;i<input.Length-1;i++){if(input[i]=='%'&&input[i+1]=='<'){depth++;i++;}else if(input[i]=='>'&&input[i+1]=='%'){depth--;i++;if(depth==0&&i!=input.Length-1||depth<0)return false;}}return depth==0;}
        // Only exact ObjectId field tokens, never digit substrings or formatting percentages.
        static readonly Regex IdToken=new Regex(@"%<\\_ObjId\s+([0-9]+)>%",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        // Read-only BAS diagnostics retain valid siblings when one token is zero or overflows.
        // Mutating OFT/CFE continue using the strict parser below.
        public static ulong[] ReadValidObjectTokens(string field,out int invalid){invalid=0;var ids=new List<ulong>();foreach(Match m in IdToken.Matches(field??"")){ulong n;if(!ulong.TryParse(m.Groups[1].Value,NumberStyles.None,CultureInfo.InvariantCulture,out n)||n==0){invalid++;continue;}ids.Add(n);}return ids.Distinct().ToArray();}
        public static ulong[] ObjectTokenOccurrences(string field){return IdToken.Matches(field??"").Cast<Match>().Select(m=>{ulong n;if(!ulong.TryParse(m.Groups[1].Value,NumberStyles.None,CultureInfo.InvariantCulture,out n)||n==0)throw new ArgumentException("Invalid ObjectId token.");return n;}).ToArray();}public static ulong[] ObjectTokens(string field){return ObjectTokenOccurrences(field).Distinct().ToArray();}
        // A relink must preserve every literal, token multiplicity and order, not merely the token set.
        public static bool IsExactRelink(string before,string after,ulong oldId,ulong newId){
            if(oldId==0||newId==0||oldId==newId||string.IsNullOrEmpty(before)||string.IsNullOrEmpty(after))return false;
            var old=ObjectTokenOccurrences(before);if(!old.Contains(oldId))return false;
            return after==ReplaceObjectToken(before,oldId,newId)&&ObjectTokenOccurrences(after).SequenceEqual(old.Select(id=>id==oldId?newId:id));
        }
        public static string ReplaceObjectToken(string field,ulong oldId,ulong newId){if(oldId==0||newId==0)throw new ArgumentException("Invalid ObjectId.");return IdToken.Replace(field??"",m=>{ulong n;if(ulong.TryParse(m.Groups[1].Value,NumberStyles.None,CultureInfo.InvariantCulture,out n)&&n==oldId)return "%<\\_ObjId "+newId.ToString(CultureInfo.InvariantCulture)+">%";return m.Value;});}
    }
    // Selection planning independent from CAD. Sources are already proven by the reader.
    public sealed class LinkedSelection {
        public readonly string[] Selected;public readonly int Outside,Rejected,Missing;
        public LinkedSelection(string[] selected,int outside,int rejected,int missing){Selected=selected;Outside=outside;Rejected=rejected;Missing=missing;}
    }
    public static class LinkedSelectionPlanner {
        public static bool CellSourceAllowed(string kind){return !string.Equals(kind,"ACAD_TABLE",StringComparison.OrdinalIgnoreCase);}
        public static LinkedSelection Build(IEnumerable<string> targetBlocks,IEnumerable<string> refs,IDictionary<string,string> selectableOwners,ISet<string> active,ISet<string> knownButOutside){
            var result=new HashSet<string>(targetBlocks,StringComparer.Ordinal);if(result.Any(id=>!active.Contains(id)))throw new ArgumentException("Target outside active layout.");
            var outside=new HashSet<string>(StringComparer.Ordinal);int rejected=0,missing=0;
            foreach(var id in refs){string owner;if(!selectableOwners.TryGetValue(id,out owner)){missing++;continue;}if(owner==null){rejected++;continue;}if(active.Contains(owner))result.Add(owner);else if(knownButOutside.Contains(owner))outside.Add(owner);else rejected++;}
            return new LinkedSelection(result.OrderBy(x=>x,StringComparer.Ordinal).ToArray(),outside.Count,rejected,missing);
        }
    }
    public enum PostPicksetAction { Skip, Keep, Reapply }
    public static class PostPicksetPolicy {
        public static PostPicksetAction Check<T>(IEnumerable<T> expected,IEnumerable<T> actual,bool sameDocument,bool idle,bool untouched,bool valid,bool pickfirst){
            if(!sameDocument||!idle||!untouched||!valid||!pickfirst)return PostPicksetAction.Skip;
            var target=new HashSet<T>(expected);var current=new HashSet<T>(actual);
            if(target.Count==0)return PostPicksetAction.Skip;
            if(current.SetEquals(target))return PostPicksetAction.Keep;
            return current.Count==0?PostPicksetAction.Reapply:PostPicksetAction.Skip;
        }
    }
    public static class NativeFieldReadPolicy {
        // Explicit absent evidence skips default GetField entirely. Any error reading a
        // declared existing root propagates; callers may not treat it as an empty slot.
        public static T KnownRoot<T>(bool hasFields,Func<T> read,T empty){return hasFields?read():empty;}
        public static bool FirstCellBlank(bool emptyContent,bool comRead){return emptyContent||comRead;}
    }
}
