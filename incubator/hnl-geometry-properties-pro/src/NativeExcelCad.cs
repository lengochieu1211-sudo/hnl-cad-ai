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
        static string Detail(System.Exception ex){while(ex is TargetInvocationException&&ex.InnerException!=null)ex=ex.InnerException;var c=ex as COMException;return ex.GetType().Name+(c==null?"":" 0x"+unchecked((uint)c.ErrorCode).ToString("X8",CultureInfo.InvariantCulture))+": "+ex.Message;}
        static object Call(object o,string name,BindingFlags flags,params object[] args){
            if(o==null)throw new InvalidOperationException("COM "+name+HgpText.T(": đối tượng rỗng.",": null object."));
            try{return o.GetType().InvokeMember(name,flags|BindingFlags.Instance|BindingFlags.Public|BindingFlags.OptionalParamBinding,null,o,args,CultureInfo.InvariantCulture);}
            catch(System.Exception ex){throw new InvalidOperationException("COM "+name+": "+Detail(ex),ex);}
        }
        static void Release(object o){if(o!=null&&Marshal.IsComObject(o))try{Marshal.ReleaseComObject(o);}catch{}}
        static bool RawFieldCode(Table table,int row,int col,string text){if(!NativeExcelCore.IsFieldCode(text))return false;try{foreach(CellContent item in table.Cells[row,col].Contents)if(!item.FieldId.IsNull)return true;return false;}catch{return true;}}
        static string ReadCell(Table table,object com,int row,int col,ref int fallback){
            System.Exception first=null;
            if(com!=null)try{string text=Convert.ToString(Call(com,"GetText",BindingFlags.InvokeMethod,row,col),CultureInfo.InvariantCulture)??"";if(!RawFieldCode(table,row,col,text))return text;first=new InvalidOperationException(HgpText.T("GetText trả mã Field thay vì giá trị.","GetText returned field code instead of a value."));}catch(System.Exception ex){first=ex;}
            try{
                var cell=table.Cells[row,col];string text=cell.GetTextString(FormatOption.FormatOptionNone)??"";
                if(RawFieldCode(table,row,col,text))throw new InvalidOperationException(HgpText.T("Chưa đọc được giá trị hiển thị Field.","Unable to read displayed field value."));
                fallback++;return text;
            }catch(System.Exception ex){
                // Only a proven non-anchor merged cell may be represented as blank.
                try{var cell=table.Cells[row,col];var range=cell.GetMergeRange();if(range!=null&&(range.TopRow!=row||range.LeftColumn!=col)){fallback++;return "";}}catch{}
                throw new InvalidOperationException(HgpText.T("Bảng #","Table #")+table.Handle+" · "+HgpText.T("ô ","cell ")+(row+1)+":"+(col+1)+" · "+(first==null?"GetText unavailable":first.Message)+" | "+Detail(ex),ex);
            }
        }
        static object Range(object sheet,string address){
            try{return Call(sheet,"Range",BindingFlags.GetProperty,address,Type.Missing);}
            catch(System.Exception first){try{return Call(sheet,"Range",BindingFlags.GetProperty,address);}catch(System.Exception second){throw new InvalidOperationException("Range "+address+": "+first.Message+" | "+second.Message,second);}}
        }
        static void WriteRange(object sheet,object[,] matrix,int offset,int count){
            object range=null;try{range=Range(sheet,NativeExcelCore.Address(offset+1,1)+":"+NativeExcelCore.Address(offset+count,matrix.GetLength(1)));
                // Explicit single argument preserves the rectangular SAFEARRAY.
                Call(range,"Value2",BindingFlags.SetProperty,new object[]{count==matrix.GetLength(0)?matrix:NativeExcelCore.SliceRows(matrix,offset,count)});
            }finally{Release(range);}
        }
        static string WriteWorkbook(object[,] matrix){
            object excel=null,books=null,book=null,sheet=null;bool delivered=false,ownedExcel=false,visibleRequested=false;var warnings=new List<string>();System.Exception failure=null;string phase=HgpText.T("kết nối Excel","connect Excel"),mode="Value2";
            try{
                var type=Type.GetTypeFromProgID("Excel.Application");if(type==null)throw new InvalidOperationException(HgpText.T("Chưa cài Excel.","Excel is not installed."));
                excel=GetRunningExcel();if(excel==null){excel=Activator.CreateInstance(type);ownedExcel=true;}
                phase=HgpText.T("tạo workbook mới","create new workbook");books=Call(excel,"Workbooks",BindingFlags.GetProperty);
                // Original V101 invokes Add without a template argument. Never open
                // or replace an existing file, or change global Excel preferences.
                book=Call(books,"Add",BindingFlags.InvokeMethod);sheet=Call(book,"ActiveSheet",BindingFlags.GetProperty);
                phase=HgpText.T("ghi vùng Excel","write Excel range");
                try{WriteRange(sheet,matrix,0,matrix.GetLength(0));}
                catch(System.Exception bulk){
                    int nr=matrix.GetLength(0),nc=matrix.GetLength(1),chunk=Math.Max(1,Math.Min(512,10000/nc));mode="Value2 chunks";
                    try{for(int offset=0;offset<nr;offset+=chunk)WriteRange(sheet,matrix,offset,Math.Min(chunk,nr-offset));}
                    catch(System.Exception chunkError){
                        if((long)nr*nc>20000)throw new InvalidOperationException(bulk.Message+" | "+chunkError.Message,chunkError);
                        mode=HgpText.T("từng ô (tương thích)","single cells (compatibility)");
                        // Both attempts targeted only the new workbook. Rewrite ALL
                        // cells including blank separators; no partial success.
                        for(int r=0;r<nr;r++)for(int c=0;c<nc;c++){object individual=null;string adr=NativeExcelCore.Address(r+1,c+1);try{individual=Range(sheet,adr);Call(individual,"Value2",BindingFlags.SetProperty,matrix[r,c]??"");}
                        catch(System.Exception cellError){throw new InvalidOperationException(adr+": "+cellError.Message+" | "+chunkError.Message,cellError);}finally{Release(individual);}}
                    }
                }
                phase=HgpText.T("hiện workbook Excel","show Excel workbook");visibleRequested=true;Call(excel,"Visible",BindingFlags.SetProperty,true);delivered=true;
            }catch(System.Exception ex){failure=ex;}
            finally{
                if(!delivered){
                    // Never close an existing Excel instance or its visible, newly opened
                    // workbook on failure: the user might have started editing it.
                    if(ownedExcel&&!visibleRequested){if(book!=null)try{Call(book,"Close",BindingFlags.InvokeMethod,false);}catch(System.Exception ex){warnings.Add(ex.Message);}if(excel!=null)try{Call(excel,"Quit",BindingFlags.InvokeMethod);}catch(System.Exception ex){warnings.Add(ex.Message);}}
                    else if(book!=null)warnings.Add(HgpText.T("Workbook mới chưa lưu có thể còn dữ liệu dở; giữ mở để kiểm tra.","The new unsaved workbook may contain partial data; left open for inspection."));
                }
                foreach(var o in new[]{sheet,book,books,excel})Release(o);
            }
            if(failure!=null)throw new InvalidOperationException(phase+": "+Detail(failure)+(warnings.Count==0?"":" | "+string.Join(" | ",warnings)),failure);return mode;
        }
        static string ExportOnSta(object[,] matrix){if(System.Threading.Thread.CurrentThread.GetApartmentState()==System.Threading.ApartmentState.STA)return WriteWorkbook(matrix);
            string result=null;System.Exception error=null;var worker=new System.Threading.Thread(()=>{try{result=WriteWorkbook(matrix);}catch(System.Exception ex){error=ex;}});worker.SetApartmentState(System.Threading.ApartmentState.STA);worker.Start();worker.Join();if(error!=null)throw error;return result;
        }
        internal static void Run(Document doc){
            var ed=doc.Editor;var db=doc.Database;var opt=new PromptSelectionOptions{MessageForAdding=HgpText.T("\nChọn các bảng CAD xuất Excel: ","\nSelect CAD tables to export to Excel: ")};var sel=ed.GetSelection(opt,new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,"ACAD_TABLE")}));if(sel.Status!=PromptStatus.OK||sel.Value==null)return;
            var clock=System.Diagnostics.Stopwatch.StartNew();var tables=new List<string[,]>();int fallback=0;var shape=new NativeExcelCore.ShapeBudget();
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                var selected=new List<Table>();foreach(var id in sel.Value.GetObjectIds()){var tb=tr.GetObject(id,OpenMode.ForRead,false) as Table;if(tb==null)continue;shape.Add(tb.Rows.Count,tb.Columns.Count);selected.Add(tb);}
                foreach(var tb in selected){int nr=tb.Rows.Count,nc=tb.Columns.Count;var cells=new string[nr,nc];object com=null;try{try{com=tb.AcadObject;}catch{}for(int r=0;r<nr;r++)for(int c=0;c<nc;c++)cells[r,c]=ReadCell(tb,com,r,c,ref fallback);}finally{Release(com);}tables.Add(cells);}
                tr.Commit();
            }
            var matrix=NativeExcelCore.Build(tables);long read=clock.ElapsedMilliseconds;ed.WriteMessage(HgpText.T("\nTKT Excel: đã đọc ","\nTKT Excel: read ")+tables.Count+HgpText.T(" bảng, "," tables, ")+matrix.GetLength(0)+"×"+matrix.GetLength(1)+HgpText.T(" ô; đọc thay thế "," cells; fallback reads ")+fallback+" · "+read+" ms.");
            string mode=ExportOnSta(matrix);ed.WriteMessage(HgpText.T("\nHGP C# TEST: đã đưa ","\nHGP C# TEST: exported ")+tables.Count+HgpText.T(" bảng sang workbook Excel mới; chưa tự lưu."," tables to a new Excel workbook; not saved automatically.")+" · "+mode+" · "+(clock.ElapsedMilliseconds-read)+" ms");
        }
    }
}
