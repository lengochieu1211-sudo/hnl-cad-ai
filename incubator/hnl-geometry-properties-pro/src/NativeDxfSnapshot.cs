using System;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
namespace HNL.HGP {
    internal static class NativeDxfSnapshot {
        internal static DxfFieldGraph Read(Document doc){
            string folder=Path.Combine(Path.GetTempPath(),"HNL-HGP-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);string path=Path.Combine(folder,"snapshot.dxf");
            try{
                doc.Database.DxfOut(path,16,DwgVersion.Current);
                var info=new FileInfo(path);if(!info.Exists||info.Length<=0||info.Length>400L*1024*1024)throw new InvalidOperationException(HgpText.T("DXF kiểm tra tạm quá lớn hoặc không đọc được.","Temporary audit DXF is too large or unreadable."));
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))using(var reader=new StreamReader(file,Encoding.UTF8,true,65536))return DxfFieldGraph.Parse(reader);
            }finally{
                try{if(File.Exists(path))File.Delete(path);if(Directory.Exists(folder))Directory.Delete(folder,false);}catch(Exception ex){doc.Editor.WriteMessage(HgpText.T("\nKhông xóa được DXF tạm cục bộ: ","\nUnable to delete temporary local DXF: ")+path+" | "+ex.Message);}
            }
        }
    }
}
