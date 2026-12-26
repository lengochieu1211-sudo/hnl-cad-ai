using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using HNL.VXT.Core.Preview;
using HNL.VXT.UI.Infrastructure;

namespace HNL.VXT.UI.ViewModels
{
    public sealed partial class VxtPaletteViewModel
    {
        private ICommand _focusConstraintDiagnosticCommand;
        private string _constraintSummary = "✓ Không phát hiện lỗi";

        public ObservableCollection<VxtConstraintDiagnostic> ConstraintDiagnostics { get; }
            = new ObservableCollection<VxtConstraintDiagnostic>();

        public string ConstraintSummary
        {
            get => VxtLanguage.Status(_constraintSummary);
            private set => Set(ref _constraintSummary, value);
        }

        public bool HasOverrideableHardConstraints
            => ConstraintDiagnostics.Any(VxtConstraintOverridePolicy.IsManualOverrideAllowed);

        public int OverrideableHardConstraintCount
            => ConstraintDiagnostics.Count(VxtConstraintOverridePolicy.IsManualOverrideAllowed);

        private bool _hasNativeFootprintWarning;
        private bool _hasExplicitWarningRetry;
        public bool HasCreateWarning => HasOverrideableHardConstraints || _hasNativeFootprintWarning || _hasExplicitWarningRetry;

        public void RetainExplicitWarningRetry()
        {
            _hasExplicitWarningRetry = true;
            NotifyCreateWarning();
        }

        public void ClearCreateWarning()
        {
            if (!_hasNativeFootprintWarning && !_hasExplicitWarningRetry) return;
            _hasNativeFootprintWarning = false;
            _hasExplicitWarningRetry = false;
            NotifyCreateWarning();
        }

        public bool CanCreateWithWarning => CanCreate && HasCreateWarning;

        public void SetNativeFootprintWarning()
        {
            _hasNativeFootprintWarning = true;
            NotifyCreateWarning();
            PreviewStatus = "⚠ Hình bao Block cần kiểm tra. Chọn Tạo có cảnh báo để giữ đúng tim và chiều dài.";
        }

        private void NotifyCreateWarning()
        {
            OnPropertyChanged(nameof(HasCreateWarning));
            OnPropertyChanged(nameof(CanCreateWithWarning));
            (CreateWithWarningCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }

        public ICommand FocusConstraintDiagnosticCommand
        {
            get
            {
                if (_focusConstraintDiagnosticCommand == null)
                {
                    _focusConstraintDiagnosticCommand = new RelayCommand(parameter =>
                    {
                        var item = parameter as VxtConstraintDiagnostic;
                        if (item != null) _host.HighlightBoundary(item.BoundaryIndex);
                    });
                }
                return _focusConstraintDiagnosticCommand;
            }
        }

        public void SetConstraintDiagnostics(IEnumerable<VxtConstraintDiagnostic> diagnostics)
        {
            // Plan diagnostics are not an evaluation of the native block.
            // Keep native-only or already explicit warning retry state until
            // the drawing/settings change or a Create succeeds.
            ConstraintDiagnostics.Clear();
            foreach (var item in (diagnostics ?? Enumerable.Empty<VxtConstraintDiagnostic>())
                .Where(x => x != null)
                .OrderBy(x => x.BoundaryIndex)
                .ThenByDescending(x => x.Severity)
                .ThenBy(x => x.Target)
                .ThenBy(x => x.Kind))
            {
                ConstraintDiagnostics.Add(item);
            }

            OnPropertyChanged(nameof(HasOverrideableHardConstraints));
            OnPropertyChanged(nameof(OverrideableHardConstraintCount));
            NotifyCreateWarning();

            if (ConstraintDiagnostics.Count == 0)
            {
                ConstraintSummary = "✓ Không phát hiện lỗi";
                if (_hasNativeFootprintWarning || _hasExplicitWarningRetry)
                    PreviewStatus = "⚠ Kiểm tra hình xem trước; bấm Tạo có cảnh báo để tiếp tục.";
                return;
            }

            var hard = ConstraintDiagnostics.Count(x => x.IsHard);
            var warnings = ConstraintDiagnostics.Count - hard;
            ConstraintSummary = (hard > 0 ? "⛔ " + hard + " lỗi" : string.Empty) +
                                (hard > 0 && warnings > 0 ? " • " : string.Empty) +
                                (warnings > 0 ? "⚠ " + warnings + " cảnh báo" : string.Empty);

            PreviewStatus = (_hasNativeFootprintWarning || _hasExplicitWarningRetry)
                ? "⚠ Kiểm tra hình xem trước; bấm Tạo có cảnh báo để tiếp tục."
                : hard > 0
                ? "⛔ Có " + hard + " lỗi bố trí. Tạo chuẩn sẽ bị chặn; có thể dùng Tạo có cảnh báo để tạo đúng hình xem trước và chỉnh thủ công."
                : "⚠ Có " + warnings + " cảnh báo bố trí. Mở Kiểm tra bố trí và bấm Mxx để xem chi tiết.";
        }
    }
}
