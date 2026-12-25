using System;

namespace HNL.VXT.Core.Geometry
{
    /// <summary>Reject pathological grids before allocating or looping; never return a truncated plan.</summary>
    public static class VxtGridWorkloadGuard
    {
        public const int MaximumStations = 100000;
        public const int MaximumPanelCandidates = 1000000;

        public static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);

        public static void EnsureStepRange(double min, double max, double step)
        {
            if (!Finite(min) || !Finite(max) || !Finite(step) || step <= 0)
                throw new InvalidOperationException("Thông số lưới không phải số hữu hạn dương.");
            if (max < min) return;
            var ratio = (max - min) / step;
            if (!Finite(ratio) || ratio > MaximumStations ||
                min + step <= min || max - step >= max)
                throw new InvalidOperationException("Lưới quá lớn hoặc bước quá nhỏ; chia vùng trần hoặc kiểm tra đơn vị.");
        }

        public static void GetGridIndices(double min, double max, double phase, double spacing, double tolerance,
            out int first, out int last)
        {
            EnsureStepRange(min, max, spacing);
            if (!Finite(phase)) throw new InvalidOperationException("Gốc lưới không hợp lệ.");
            if (max < min) { first = 0; last = -1; return; }
            var a = Math.Ceiling((min - phase) / spacing - tolerance);
            var b = Math.Floor((max - phase) / spacing + tolerance);
            if (!Finite(a) || !Finite(b) || a < int.MinValue + 1.0 || a > int.MaxValue - 1.0 ||
                b < int.MinValue + 1.0 || b > int.MaxValue - 1.0)
                throw new InvalidOperationException("Chỉ số lưới vượt phạm vi; kiểm tra tọa độ gốc.");
            first = (int)a;
            last = (int)b;
        }
    }
}
