namespace HNL.VXT.Core.Models
{
    public sealed class VxtSettings
    {
        // Solver: keep Legacy as the certified default until Pro profiles pass Runtime Golden.
        public VxtOptimizationMode OptimizationMode { get; set; } = VxtOptimizationMode.Legacy;

        // Xương chính - parity HNL VXT V6.7.6.15 StrictMultiple/PostProcess
        public bool DrawMain = true;
        public bool UseDynamicMainBlock = true;
        public string MainBlockName { get; set; } = "AP_THANH CHINH 06.2026";
        public double MainMinSpacing { get; set; } = 700.0;
        public double MainMaxSpacing { get; set; } = 1000.0;
        public double MainMinEdgeOffset { get; set; } = 300.0;
        public double MainMaxEdgeOffset { get; set; } = 400.0;
        public double MainBalanceStep { get; set; } = 50.0;
        // SOFT Min-edge tolerance only. It must never extend MainMaxEdgeOffset.
        public double MainEdgeTolerance { get; set; } = 25.0;
        public bool UseLocalMainAdd { get; set; } = false;
        public double MinLocalMainLength { get; set; } = 500.0;
        public double MainSkipLimit { get; set; } = 500.0;
        public MainDirectionMode MainDirection { get; set; } = MainDirectionMode.Horizontal;
        public MainLayoutMode MainLayout { get; set; } = MainLayoutMode.BalancedTwoEnds;
        // Lisp hỏi "Trần có đi Shadowline không?" khi chọn Auto và mặc định <Yes>.
        public bool AutoShadowline { get; set; } = true;
        // False until the user confirms Shadowline through the Auto "Thiết lập" action
        // (or answers the fallback question at Create time). This prevents a silent default
        // from being mistaken for an intentional Auto-direction choice.
        public bool AutoShadowlineConfigured { get; set; } = false;

        // Xương phụ - V6.7.6.15 giữ bước cố định; 1220/3 phải giữ giá trị thực, không làm tròn.
        public bool DrawFurring = true;
        public bool UseDynamicFurringBlock = true;
        public string FurringBlockName { get; set; } = "AP_THANH PHU 06.2026";
        public double FurringSpacing { get; set; } = 1220.0 / 3.0;
        public bool AskDirectionEachRegion = false;

        // Ty treo - parity HNL VXT V6.7.6.15 StrictMultiple/PostProcess
        public bool DrawHangers = true;
        public string HangerBlockName { get; set; } = "AP_DIEM TY 06.2026";
        public double HangerMinSpacing { get; set; } = 700.0;
        public double HangerMaxSpacing { get; set; } = 1000.0;
        public double HangerMinEdgeOffset { get; set; } = 300.0;
        public double HangerMaxEdgeOffset { get; set; } = 400.0;
        public double HangerBalanceStep { get; set; } = 50.0;
        // SOFT Min-edge tolerance only. It must never extend HangerMaxEdgeOffset.
        public double HangerEdgeTolerance { get; set; } = 25.0;
        public HangerLayoutMode HangerLayout { get; set; } = HangerLayoutMode.BalancedTwoEnds;

        // Né thiết bị
        public bool UseAvoidance = false;
        public bool ShiftAllForAvoidance = true;
        public double ClearanceDistance { get; set; } = 20.0;

        // Dim
        public bool AutoDimension = false;
        public bool DimMain = false;
        public bool DimFurring = false;
        public bool DimHanger = false;
        public DimensionPosition MainDimPosition { get; set; } = DimensionPosition.Auto;
        public DimensionPosition FurringDimPosition { get; set; } = DimensionPosition.Auto;
        public DimensionPosition HangerDimPosition { get; set; } = DimensionPosition.Auto;
        public double DimensionDistance { get; set; } = 500.0;
        public double DimensionSpacing { get; set; } = 350.0;

        // Hướng preview theo góc thực tế. Horizontal=0, Vertical=90, TwoPoints cập nhật runtime.
        public double DirectionDegrees { get; set; } = 0.0;

        public string MainLayer { get; set; } = HcfLayerNames.TcMain;
        public short MainColorIndex { get; set; } = 6;
        public string MainLinetype { get; set; } = "Continuous";
        public string MainLineweight { get; set; } = "-3";

        public string FurringLayer { get; set; } = HcfLayerNames.TcFurring;
        public short FurringColorIndex { get; set; } = 4;
        public string FurringLinetype { get; set; } = "Continuous";
        public string FurringLineweight { get; set; } = "-3";

        public string HangerLayer { get; set; } = HcfLayerNames.TcHanger;
        public short HangerColorIndex { get; set; } = 1;
        public string HangerLinetype { get; set; } = "Continuous";
        public string HangerLineweight { get; set; } = "-3";

        public string DimensionLayer { get; set; } = HcfLayerNames.TcDim;
        public short DimensionColorIndex { get; set; } = 8;
        public string DimensionLinetype { get; set; } = "Continuous";
        public string DimensionLineweight { get; set; } = "-3";
        public string DimensionStyle { get; set; } = string.Empty;

        public VxtSettings Clone() => (VxtSettings)MemberwiseClone();

        public bool IsValid(out string error)
        {
            // Ordinary relational comparisons never reject NaN. A non-finite
            // input may otherwise enter a grid/offset loop or CAD coordinates.
            if (!Finite(DirectionDegrees) ||
                (DrawMain && !Finite(MainMinSpacing, MainMaxSpacing, MainMinEdgeOffset,
                    MainMaxEdgeOffset, MainBalanceStep, MainEdgeTolerance,
                    MinLocalMainLength, MainSkipLimit)) ||
                (DrawFurring && !Finite(FurringSpacing)) ||
                (DrawHangers && !Finite(HangerMinSpacing, HangerMaxSpacing, HangerMinEdgeOffset,
                    HangerMaxEdgeOffset, HangerBalanceStep, HangerEdgeTolerance)) ||
                (UseAvoidance && !Finite(ClearanceDistance)) ||
                (AutoDimension && !Finite(DimensionDistance, DimensionSpacing)))
            {
                error = "Thông số hình học phải là số hữu hạn.";
                return false;
            }
            if (DrawMain)
            {
                if (MainMinSpacing <= 0 || MainMaxSpacing <= 0 || MainMinSpacing > MainMaxSpacing)
                {
                    error = "Khoảng cách tâm Xương chính không hợp lệ.";
                    return false;
                }
                if (MainMinEdgeOffset < 0 || MainMaxEdgeOffset < 0 || MainMinEdgeOffset > MainMaxEdgeOffset)
                {
                    error = "Khoảng cách biên Xương chính không hợp lệ.";
                    return false;
                }
                if (MainBalanceStep <= 0)
                {
                    error = "Bội số khoảng cách Xương chính phải lớn hơn 0.";
                    return false;
                }
                if (MainEdgeTolerance < 0)
                {
                    error = "Dung sai biên Xương chính không được âm.";
                    return false;
                }
                if (MinLocalMainLength < 0)
                {
                    error = "Chiều dài tối thiểu Xương chính cục bộ không được âm.";
                    return false;
                }
                if (MainSkipLimit < 0)
                {
                    error = "Giới hạn bỏ Xương chính không được âm.";
                    return false;
                }
            }

            if (DrawFurring && FurringSpacing <= 0)
            {
                error = "Khoảng cách Xương phụ phải lớn hơn 0.";
                return false;
            }

            if (DrawHangers)
            {
                if (HangerMinSpacing <= 0 || HangerMaxSpacing <= 0 || HangerMinSpacing > HangerMaxSpacing)
                {
                    error = "Khoảng cách tâm Ty treo không hợp lệ.";
                    return false;
                }
                if (HangerMinEdgeOffset < 0 || HangerMaxEdgeOffset < 0 || HangerMinEdgeOffset > HangerMaxEdgeOffset)
                {
                    error = "Khoảng cách biên Ty treo không hợp lệ.";
                    return false;
                }
                if (HangerBalanceStep <= 0)
                {
                    error = "Bội số khoảng cách Ty treo phải lớn hơn 0.";
                    return false;
                }
                if (HangerEdgeTolerance < 0)
                {
                    error = "Dung sai biên Ty treo không được âm.";
                    return false;
                }
            }

            if (UseAvoidance && ClearanceDistance < 0)
            {
                error = "Khoảng hở né thiết bị không được âm.";
                return false;
            }

            if (AutoDimension)
            {
                if (DimensionDistance <= 0)
                {
                    error = "Khoảng cách Dim phải lớn hơn 0 để DIM luôn có chân kéo chỉnh.";
                    return false;
                }
                if (DimensionSpacing <= 0)
                {
                    error = "Khoảng cách giữa các hàng Dim phải lớn hơn 0.";
                    return false;
                }
            }

            error = null;
            return true;
        }

        private static bool Finite(params double[] values)
        {
            foreach (var value in values)
                if (double.IsNaN(value) || double.IsInfinity(value)) return false;
            return true;
        }
    }
}
