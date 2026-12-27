using System;
using HNL.VXT.UI.Infrastructure;
using HNL.VXT.UI.Views;
using HNL.VXT.Core.Preview;

namespace HNL.VXT.UI.Smoke
{
    internal static class PreviewLanguageSmoke
    {
        internal static void Run(VxtPaletteView view)
        {
            var before=VxtLanguage.Instance.IsEnglish;
            var vm=view.ViewModel;
            var originalWall=vm.WallDraft.Status;
            var originalBoard=vm.CeilingDraft.Status;
            try
            {
                VxtLanguage.Instance.Select(true);
                vm.NotifyLanguageChanged();
                vm.SetPreviewActualStats(VxtFinalPlanMetrics.FromPlan(new VxtPreviewPlan()));
                Check(vm.Summary.Contains("Main 0 segments")&&vm.Summary.Contains("Furring 0 segments")&&vm.Summary.Contains("Hangers 0"),"actual concealed stats");
                Check(vm.PreviewStatus.Contains("final geometry"),"actual concealed status");
                vm.LayIn.SetPreviewStats(2,3,4,5,6);
                Check(vm.LayIn.Summary.Contains("Main T 2")&&vm.LayIn.Summary.Contains("Waste 6"),"actual lay-in stats");
                vm.LayIn.SetPreviewError("Preview quá nặng: 3501 thanh T. Chọn ít vùng; Tạo vẫn đầy đủ.");
                Check(vm.LayIn.PreviewStatus.Contains("3501 T members"),"lay-in error");
                const string wall="Xem trước sẵn sàng • bấm Tạo.\nMặt bằng • C: 4 • Nét U: 2 • Mép tấm: 3 • Lỗ mở: 1. Không bóc số tấm từ mặt bằng.";
                const string board="Xem trước sẵn sàng • bấm Tạo và xác nhận cấu tạo.\nMảnh tấm 5 • Tấm nguyên 3 • Dư 1.25 m² • Hao 0.5 m²\nTrần · Lớp 1 (9 mm) • Song song XP: 3 tấm nguyên, 5 mảnh, dư 1.25 m² ✓";
                vm.WallDraft.SetStatus(wall,false); vm.CeilingDraft.SetStatus(board,false);
                Check(vm.WallDraft.StatusHeadline=="Preview ready • click Create."&&vm.WallDraft.StatusDetails.Contains("Openings: 1"),"wall details");
                Check(vm.CeilingDraft.StatusDetails.Contains("Whole boards 3")&&vm.CeilingDraft.StatusDetails.Contains("3 whole boards, 5 pieces, reusable 1.25 m² ✓"),"board details");
                Check(VxtLanguage.Status("HNL Pro Tổng Q90 | 3 mảng | A80 | VT 1.0 | VC 0 | Hướng chung 90°")=="HNL Pro Total Q90 | 3 regions | A80 | Material 1.0 | Collisions 0 | Shared direction 90°","actual CAD guide");
                Check(VxtLanguage.Status("C:\\Bản vẽ\\Hướng.dwg")=="C:\\Bản vẽ\\Hướng.dwg","unknown filename unchanged");
                Check(VxtLanguage.Status("Hai hàng khung C/U độc lập; không có tấm giữa. Tấm hồi theo cấu tạo duyệt.").Contains("no board in the cavity"),"two-row plan language");
                Check(VxtLanguage.Status("Hai mặt đứng đặt cạnh nhau; mỗi hàng có tấm mặt ngoài tương ứng, không có tấm giữa.").Contains("no board in the cavity"),"two-row elevation language");
                Check(VxtLanguage.Status("Đã tạo • Mặt bằng • C: 4 • Nét U: 2 • Mép tấm: 3 • Lỗ mở: 1. Không bóc số tấm từ mặt bằng. • UNDO trong AutoCAD.").StartsWith("Created • Plan • C: 4"),"post-create summary language");
                Check(VxtLanguage.Status("Khoảng cách hai mặt đứng tối thiểu 200 mm khi bật kích thước.").Contains("at least 200 mm"),"preflight language");
                VxtLanguage.Instance.Select(false); vm.NotifyLanguageChanged();
                Check(vm.WallDraft.Status==wall&&vm.CeilingDraft.Status==board,"reverse language without re-preview");
                Console.WriteLine("PASS preview language: actual view models, four preview types, generated guide, counts, safety warning, file path and reverse language.");
            }
            finally
            {
                VxtLanguage.Instance.Select(before);vm.NotifyLanguageChanged();
                vm.WallDraft.SetStatus(originalWall,false);vm.CeilingDraft.SetStatus(originalBoard,false);
            }
        }
        private static void Check(bool pass,string item){if(!pass)throw new InvalidOperationException("Preview language: "+item);}
    }
}
