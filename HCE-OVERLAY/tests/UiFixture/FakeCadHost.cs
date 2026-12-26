// TEST FIXTURE ONLY. Not included by native AutoCAD bridge or installer.
using System;
using System.Collections;
using System.Collections.Generic;
namespace Autodesk.AutoCAD.Runtime {
    public enum CommandFlags { Modal }
    [AttributeUsage(AttributeTargets.Method)] public sealed class CommandMethodAttribute:Attribute {public CommandMethodAttribute(string n, CommandFlags f){}}
}
namespace Autodesk.AutoCAD.DatabaseServices {
    public enum OpenMode { ForRead }
    public struct ObjectId { public int Value; public ObjectId(int n){Value=n;} }
    public sealed class DBDictionaryEntry { public string Key=""; }
    public sealed class DBDictionary : List<DBDictionaryEntry> { public DBDictionary(){Add(new DBDictionaryEntry{Key="Standard"});Add(new DBDictionaryEntry{Key="User_Table"});} }
    public sealed class TextStyleTable : List<ObjectId> { public TextStyleTable(){Add(new ObjectId(3));Add(new ObjectId(4));} }
    public sealed class TextStyleTableRecord { public string Name="Standard"; }
    public sealed class LayerTable : List<ObjectId> { public LayerTable(){Add(new ObjectId(6));Add(new ObjectId(7));Add(new ObjectId(8));} }
    public sealed class LayerTableRecord { public string Name="0"; public bool IsDependent=false; }
    public sealed class Transaction:IDisposable {
        public object GetObject(ObjectId id,OpenMode mode) { if(id.Value==1)return new DBDictionary();if(id.Value==2)return new TextStyleTable();if(id.Value==5)return new LayerTable();if(id.Value>=6)return new LayerTableRecord{Name=id.Value==6?"USER_LAYER":id.Value==7?"HNL_HCE_LABEL":"HNL_HCE_TABLE"};return new TextStyleTableRecord{Name=id.Value==3?"Standard":"User_Text"}; }
        public void Dispose(){}
    }
    public sealed class TransactionManager {public Transaction StartTransaction()=>new Transaction();}
    public sealed class Database {
        public IntPtr UnmanagedObject {get;} = new IntPtr(41);
        public ObjectId TableStyleDictionaryId {get;} =new ObjectId(1);
        public ObjectId TextStyleTableId {get;} =new ObjectId(2);
        public ObjectId LayerTableId {get;} =new ObjectId(5);
        public TransactionManager TransactionManager {get;} =new TransactionManager();
    }
}
namespace Autodesk.AutoCAD.ApplicationServices {
    using Autodesk.AutoCAD.DatabaseServices;
    public sealed class FixtureEditor { public List<string> Log {get;}=new List<string>(); public void WriteMessage(string s)=>Log.Add(s); }
    public sealed class Document {
        public Database Database {get;}=new Database();
        public FixtureEditor Editor {get;}=new FixtureEditor();
        public List<string> Commands {get;}=new List<string>();
        public void SendStringToExecute(string s,bool a,bool b,bool c)=>Commands.Add(s);
    }
    public sealed class DocArgs:EventArgs {public Document Document {get;}=new Document();}
    public sealed class FixtureManager {
        public Document MdiActiveDocument {get;}=new Document();
        public event EventHandler<DocArgs>? DocumentActivated;
        public event EventHandler<DocArgs>? DocumentToBeDestroyed;
    }
    public static class Application {
        public static FixtureManager DocumentManager {get;}=new FixtureManager();
        public static object GetSystemVariable(string s)=>0;
    }
}
namespace Autodesk.AutoCAD.Windows {
    [Flags] public enum PaletteSetStyles {ShowAutoHideButton=1,ShowCloseButton=2,ShowPropertiesMenu=4}
    [Flags] public enum DockSides {Left=1,Right=2}
    public sealed class PaletteSet {
        public PaletteSet(string s,Guid id){}
        public string Name="";
        public PaletteSetStyles Style;
        public DockSides DockEnabled;
        public System.Drawing.Size MinimumSize,Size;
        public bool KeepFocus,Visible;
        public void AddVisual(string name,System.Windows.Media.Visual view){}
    }
}
