using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
namespace HNL.HGP {
    internal static class NativeExcelCad {
        [DllImport("ole32.dll",CharSet=CharSet.Unicode)]static extern int CLSIDFromProgID(string progId,out Guid clsid);
        [DllImport("oleaut32.dll")]static extern int GetActiveObject(ref Guid clsid,IntPtr reserved,[MarshalAs(UnmanagedType.IUnknown)]out object instance);
        static object GetRunningExcel(){Guid id;object active;if(CLSIDFromProgID("Excel.Application",out id)!=0)return null;int hr=GetActiveObject(ref id,IntPtr.Zero,out active);return hr==0?active:null;}
        static object Call(object o,string name,BindingFlags flags,params object[] args){return o.GetType().InvokeMember(name,flags,null,o,args,CultureInfo.InvariantCulture);}
        static void Release(object o){if(o!=null&&Marshal.IsComObject(o))try{Marshal.ReleaseComObject(o);}catch{}}
        internal static void Run(Document doc){
            var ed=doc.Editor;var db=doc.Database;var opt=new PromptSelectionOptions{MessageForAdding=HgpText.T("\nChọn các bảng CAD xuất Excel: ","\nSelect CAD tables to export to Excel: ")};var sel=ed.GetSelection(opt,new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,"ACAD_TABLE")}));if(sel.Status!=PromptStatus.OK||sel.Value==null)return;
            var tables=new List<string[,]>();var shape=new NativeExcelCore.ShapeBudget();using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                var selected=new List<Table>();foreach(var id in sel.Value.GetObjectIds()){var tb=tr.GetObject(id,OpenMode.ForRead,false) as Table;if(tb==null)continue;shape.Add(tb.Rows.Count,tb.Columns.Count);selected.Add(tb);}
                foreach(var tb in selected){int nr=tb.Rows.Count,nc=tb.Columns.Count;
                    var cells=new string[nr,nc];object com=null;try{com=tb.AcadObject;for(int r=0;r<nr;r++)for(int c=0;c<nc;c++){object value=Call(com,"GetText",BindingFlags.InvokeMethod,r,c);cells[r,c]=Convert.ToString(value,CultureInfo.InvariantCulture)??"";}}finally{Release(com);}tables.Add(cells);
                }tr.Commit();}
            var matrix=NativeExcelCore.Build(tables);object excel=null,books=null,book=null,sheet=null,range=null,cellsObj=null,first=null,last=null;bool delivered=false,ownedExcel=false;
            try{
                var type=Type.GetTypeFromProgID("Excel.Application");if(type==null)throw new InvalidOperationException(HgpText.T("Chưa cài Excel.","Excel is not installed."));excel=GetRunningExcel();if(excel==null){excel=Activator.CreateInstance(type);ownedExcel=true;}
                books=Call(excel,"Workbooks",BindingFlags.GetProperty);book=Call(books,"Add",BindingFlags.InvokeMethod,Type.Missing);sheet=Call(book,"ActiveSheet",BindingFlags.GetProperty);
                cellsObj=Call(sheet,"Cells",BindingFlags.GetProperty);first=Call(cellsObj,"Item",BindingFlags.GetProperty,1,1);last=Call(cellsObj,"Item",BindingFlags.GetProperty,matrix.GetLength(0),matrix.GetLength(1));
                range=Call(sheet,"Range",BindingFlags.GetProperty,first,last);Call(range,"Value2",BindingFlags.SetProperty,matrix);
                Call(excel,"Visible",BindingFlags.SetProperty,true);delivered=true;ed.WriteMessage(HgpText.T("\nHGP C# TEST: đã đưa ","\nHGP C# TEST: exported ")+tables.Count+HgpText.T(" bảng sang workbook Excel mới; chưa tự lưu."," tables to a new Excel workbook; not saved automatically."));
            }finally{
                if(!delivered){if(book!=null)try{Call(book,"Close",BindingFlags.InvokeMethod,false);}catch{}if(excel!=null&&ownedExcel)try{Call(excel,"Quit",BindingFlags.InvokeMethod);}catch{}}
                foreach(var o in new[]{range,last,first,cellsObj,sheet,book,books,excel})Release(o);
            }
        }
    }
}
