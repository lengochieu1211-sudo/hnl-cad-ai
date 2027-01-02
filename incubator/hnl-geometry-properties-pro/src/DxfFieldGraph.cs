using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
namespace HNL.HGP {
    public sealed class DxfObjectRecord {
        public string Handle,Type,Owner,Extension;public int? DeclaredReferences,DeclaredChildren,EvaluationStatus;public string DisplayText;public readonly List<string> TableFieldRoots=new List<string>();
        public readonly List<string> References=new List<string>(),Children=new List<string>(),OtherReferences=new List<string>();
        public readonly Dictionary<string,string> Entries=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        public bool IsField{get{return Type=="FIELD"||Type=="ACAD_FIELD";}}
        public bool IsDictionary{get{return Type=="DICTIONARY"||Type=="ACDBDICTIONARYWDFLT";}}
    }
    public sealed class DxfFieldEvidence {
        public readonly string[] References,Fields;public readonly int Missing;public readonly bool Native,StructureValid;
        public DxfFieldEvidence(IEnumerable<string> refs,IEnumerable<string> fields,int missing,bool native,bool structureValid=true){References=refs.ToArray();Fields=fields.ToArray();Missing=missing;Native=native;StructureValid=structureValid;}
    }
    public sealed class DxfFieldGraph {
        readonly Dictionary<string,DxfObjectRecord> records;
        DxfFieldGraph(Dictionary<string,DxfObjectRecord> rows){records=rows;}
        public int Count{get{return records.Count;}}
        public IEnumerable<DxfObjectRecord> Fields{get{return records.Values.Where(r=>r.IsField);}}
        public DxfObjectRecord Get(string handle){DxfObjectRecord r;return records.TryGetValue(handle??"",out r)?r:null;}
        static bool HandleOk(string v){ulong x;return !string.IsNullOrEmpty(v)&&ulong.TryParse(v,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out x)&&x!=0;}
        static string Key(string v){return string.IsNullOrWhiteSpace(v)?"":v.Trim().ToUpperInvariant();}
        public static DxfFieldGraph Parse(TextReader reader,int maxRecords=1000000,int maxPairs=12000000){
            var d=new Dictionary<string,DxfObjectRecord>(StringComparer.OrdinalIgnoreCase);DxfObjectRecord rec=null;var control=new Stack<string>();string dictKey=null;int pairs=0;bool eof=false,fieldHeaderEnded=false;
            Action save=()=>{if(rec==null)return;if(!HandleOk(rec.Handle)){if(rec.IsField||rec.IsDictionary)throw new FormatException("DXF Field/dictionary missing handle.");return;}if(d.ContainsKey(rec.Handle))throw new FormatException("Duplicate DXF handle "+rec.Handle);if(d.Count>=maxRecords)throw new FormatException("DXF record limit.");d.Add(rec.Handle,rec);};
            while(true){string code=reader.ReadLine();if(code==null)break;string v=reader.ReadLine();if(v==null)throw new FormatException("Truncated DXF pair.");int c;if(!int.TryParse(code.Trim(),NumberStyles.Integer,CultureInfo.InvariantCulture,out c))throw new FormatException("Invalid DXF code.");if(++pairs>maxPairs)throw new FormatException("DXF pair limit.");
                if(eof)throw new FormatException("Trailing DXF after EOF.");if(c==0){save();if(control.Count>0)throw new FormatException("Unbalanced DXF control group.");string t=Key(v);if(t=="EOF"){eof=true;rec=null;continue;}rec=t=="SECTION"||t=="ENDSEC"||t=="ENDTAB"?null:new DxfObjectRecord{Type=t};control.Clear();dictKey=null;fieldHeaderEnded=false;continue;}
                if(eof)throw new FormatException("Trailing DXF after EOF.");if(rec==null)continue;
                if(c==102){string s=v.Trim();if(s.StartsWith("{",StringComparison.Ordinal))control.Push(Key(s.Substring(1)));else if(s=="}"){if(control.Count==0)throw new FormatException("Unexpected DXF control close.");control.Pop();}continue;}
                if(control.Count>0){if(c==360&&control.Peek()=="ACAD_XDICTIONARY")rec.Extension=Key(v);continue;}
                if((c==5||c==105)&&rec.Handle==null){rec.Handle=Key(v);continue;}
                if(c==330&&rec.Owner==null&&!fieldHeaderEnded){rec.Owner=Key(v);continue;}
                if(rec.IsField){
                    // Autodesk FIELD DXF header ends before data-set/cache records (93, 6, 7).
                    // Keep non-header handle values separate: not expression links, but a possible
                    // dependency that prohibits destructive replacement of that source.
                    if(c==93||c==6||c==7)fieldHeaderEnded=true;
                    if(fieldHeaderEnded){if(c>=320&&c<=369&&HandleOk(Key(v)))rec.OtherReferences.Add(Key(v));continue;}
                    if(c==97&&!rec.DeclaredReferences.HasValue){int n;if(!int.TryParse(v.Trim(),out n)||n<0)throw new FormatException("Invalid Field reference count.");rec.DeclaredReferences=n;}
                    else if(c==95&&!rec.EvaluationStatus.HasValue){int status;if(int.TryParse(v.Trim(),NumberStyles.Integer,CultureInfo.InvariantCulture,out status))rec.EvaluationStatus=status;}
                    else if(c==90&&!rec.DeclaredChildren.HasValue){int n;if(!int.TryParse(v.Trim(),out n)||n<0)throw new FormatException("Invalid Field child count.");rec.DeclaredChildren=n;}
                    else if(c==331)rec.References.Add(Key(v));else if(c==360)rec.Children.Add(Key(v));
                }else if(rec.Type=="ACAD_TABLE"&&c==344){rec.TableFieldRoots.Add(Key(v));}else if(c==1&&rec.DisplayText==null&&!rec.IsDictionary){rec.DisplayText=v;}else if(rec.IsDictionary){if(c==3)dictKey=v.Trim();else if((c==350||c==360)&&dictKey!=null){if(rec.Entries.ContainsKey(dictKey))throw new FormatException("Duplicate dictionary key.");rec.Entries.Add(dictKey,Key(v));dictKey=null;}}
            }
            if(!eof||rec!=null||control.Count!=0)throw new FormatException("Incomplete DXF.");
            return new DxfFieldGraph(d);
        }
        // Read-only CFE evidence reproduces original FM NodeIssue: physical group 95
        // error flags, declared counts, and live child/ref records. No generic API
        // read failure is a Field error merely because a .NET adapter threw.
        public CfePhysicalEvidence CfeOwner(string owner,IEnumerable<string> tableSlots=null){
            var obj=Get(owner);if(obj==null)return new CfePhysicalEvidence(CfeFinding.None,false,false,new string[0],true);
            var roots=new List<string>();bool knownRoot=false,unverified=false,tableMissing=false;
            if(!string.IsNullOrEmpty(obj.Extension)){
                var ext=Get(obj.Extension);if(ext==null||!ext.IsDictionary)unverified=true;
                else{string field;if(ext.Entries.TryGetValue("ACAD_FIELD",out field)){if(Get(field)!=null){knownRoot=true;roots.Add(field);}else unverified=true;}}
            }
            if(obj.Type=="ACAD_TABLE"){
                foreach(var h in obj.TableFieldRoots){var field=Get(h);if(field!=null&&field.IsField){knownRoot=true;roots.Add(h);}}
                foreach(var h in tableSlots??new string[0]){if(string.IsNullOrWhiteSpace(h))continue;var field=Get(h);if(field!=null&&field.IsField){knownRoot=true;roots.Add(h);}else tableMissing=true;}
            }
            var walk=roots.Count==0?new DxfFieldEvidence(new string[0],new string[0],0,false):WalkMany(roots);var issue=CfeFinding.None;
            foreach(string handle in walk.Fields){
                var field=Get(handle);if(field.References.Any(h=>Get(h)==null)||field.DeclaredReferences.HasValue&&field.DeclaredReferences.Value>field.References.Count)issue|=CfeFinding.MissingReference;
                if(field.Children.Any(h=>{var child=Get(h);return child==null||!child.IsField;})||field.DeclaredChildren.HasValue&&field.DeclaredChildren.Value>field.Children.Count)issue|=CfeFinding.MissingChild;
                if(field.EvaluationStatus.HasValue&&FieldAudit.EvaluationError(field.EvaluationStatus.Value))issue|=CfeFinding.Evaluation;
            }
            if(knownRoot&&FieldAudit.ErrorMarker(obj.DisplayText))issue|=CfeFinding.DisplayMarker;
            if(knownRoot&&walk.Fields.Length==0)issue|=CfeFinding.KnownRootUnreadable;
            if(tableMissing)issue|=CfeFinding.TableUnreadable;
            return new CfePhysicalEvidence(issue,knownRoot,walk.Fields.Length>0,walk.References,unverified||knownRoot&&!walk.StructureValid&&issue==CfeFinding.None);
        }
        public DxfFieldEvidence FromOwner(string owner){var obj=Get(owner);if(obj==null)return new DxfFieldEvidence(new string[0],new string[0],1,false);if(string.IsNullOrEmpty(obj.Extension))return new DxfFieldEvidence(new string[0],new string[0],0,false);
            var ext=Get(obj.Extension);if(ext==null||!ext.IsDictionary)return new DxfFieldEvidence(new string[0],new string[0],1,false);string field;if(!ext.Entries.TryGetValue("ACAD_FIELD",out field))return new DxfFieldEvidence(new string[0],new string[0],0,false);return Walk(field);
        }
        public DxfFieldEvidence FromOwnerAndRoots(string owner,IEnumerable<string> additional){var extra=additional.Where(x=>!string.IsNullOrWhiteSpace(x)).ToList();var obj=Get(owner);int missing=0;if(obj==null)missing++;else if(!string.IsNullOrEmpty(obj.Extension)){var ext=Get(obj.Extension);if(ext==null||!ext.IsDictionary)missing++;else{string field;if(ext.Entries.TryGetValue("ACAD_FIELD",out field))extra.Add(field);}}if(extra.Count==0)return new DxfFieldEvidence(new string[0],new string[0],missing,false);var evidence=WalkMany(extra);return new DxfFieldEvidence(evidence.References,evidence.Fields,evidence.Missing+missing,evidence.Native,evidence.StructureValid&&missing==0);}
        public DxfFieldEvidence Walk(string root){return WalkMany(new[]{root});}
        public DxfFieldEvidence WalkMany(IEnumerable<string> roots){
            var refs=new List<string>();var fields=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var todo=new Queue<string>(roots);var edges=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);int missing=0;bool valid=true;
            while(todo.Count>0){string id=todo.Dequeue();if(!seen.Add(id))continue;var r=Get(id);if(r==null){missing++;valid=false;continue;}
                if(r.IsDictionary){var children=r.Entries.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();edges[id]=children;foreach(var child in children)todo.Enqueue(child);continue;}
                if(!r.IsField){missing++;valid=false;continue;}fields.Add(id);
                // Reference deficits represent missing expression slots; structural inconsistencies do not.
                if(r.DeclaredReferences.GetValueOrDefault()<r.References.Count)valid=false;
                if(r.DeclaredReferences.HasValue&&r.DeclaredReferences.Value>r.References.Count)missing+=r.DeclaredReferences.Value-r.References.Count;
                if(r.DeclaredChildren.GetValueOrDefault()!=r.Children.Count||r.Children.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=r.Children.Count)valid=false;
                if(r.DeclaredChildren.HasValue&&r.DeclaredChildren.Value>r.Children.Count)missing+=r.DeclaredChildren.Value-r.Children.Count;
                foreach(string link in r.References){if(Get(link)==null)missing++;}
                foreach(string link in r.References.Distinct(StringComparer.OrdinalIgnoreCase)){if(Get(link)!=null)refs.Add(link);}
                edges[id]=r.Children.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                foreach(string child in r.Children){var next=Get(child);if(next==null||!next.IsField)valid=false;todo.Enqueue(child);}
            }
            // Kahn traversal detects cycles without recursive stack growth; a repeated root in the
            // input list is valid, while a hard-owned child reached from two parents is not.
            var incoming=edges.Keys.ToDictionary(x=>x,x=>0,StringComparer.OrdinalIgnoreCase);
            foreach(var edge in edges)foreach(var child in edge.Value){if(!incoming.ContainsKey(child)){valid=false;continue;}incoming[child]++;if(incoming[child]>1&&Get(child).IsField)valid=false;}
            var ready=new Queue<string>(incoming.Where(x=>x.Value==0).Select(x=>x.Key));int processed=0;
            while(ready.Count>0){var id=ready.Dequeue();processed++;foreach(var child in edges[id])if(incoming.ContainsKey(child)&&--incoming[child]==0)ready.Enqueue(child);}
            if(processed!=edges.Count)valid=false;
            return new DxfFieldEvidence(refs,fields,missing,true,valid);
        }
        public bool HasOtherReference(string handle){return Fields.Any(r=>r.OtherReferences.Contains(handle,StringComparer.OrdinalIgnoreCase));}
        public HashSet<string> CoveredFields(IEnumerable<DxfObjectRecord> directRoots){return new HashSet<string>(directRoots.SelectMany(r=>Walk(r.Handle).Fields),StringComparer.OrdinalIgnoreCase);}
        public DxfObjectRecord[] TopRootsForReference(string handle){
            var parents=new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);foreach(var root in Fields)foreach(var child in root.Children){List<string> p;if(!parents.TryGetValue(child,out p)){p=new List<string>();parents.Add(child,p);}p.Add(root.Handle);}
            var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);foreach(var leaf in DirectReferences(handle)){string current=leaf.Handle;var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);while(true){if(!seen.Add(current))throw new InvalidOperationException(HgpText.T("Chu trình Field.","Field cycle detected."));List<string> p;if(!parents.TryGetValue(current,out p))break;if(p.Count!=1)throw new InvalidOperationException(HgpText.T("Field con có nhiều chủ sở hữu.","Child field has multiple owners."));current=p[0];}roots.Add(current);}
            return roots.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).Select(Get).ToArray();
        }
        public DxfObjectRecord[] DirectReferences(string handle){return Fields.Where(r=>r.References.Contains(handle,StringComparer.OrdinalIgnoreCase)).ToArray();}
    }
}
