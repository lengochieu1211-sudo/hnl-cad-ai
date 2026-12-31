using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HNL.VXT.Core.Utilities;

namespace HNL.VXT.UI.Controls
{
    public partial class HnlNumericBox : UserControl
    {
        private bool _syncing;
        private bool _liveUpdating;
        private double _lastCommittedValue;
        private string _lastRenderedText;

        public HnlNumericBox()
        {
            InitializeComponent();
            _lastCommittedValue = Value;
            SyncText();
        }

        public static readonly DependencyProperty DecimalSeparatorProperty=DependencyProperty.RegisterAttached(
            "DecimalSeparator",typeof(string),typeof(HnlNumericBox),new FrameworkPropertyMetadata(".",FrameworkPropertyMetadataOptions.Inherits,OnDecimalChanged));
        public static string GetDecimalSeparator(DependencyObject d)=>(string)d.GetValue(DecimalSeparatorProperty);
        public static void SetDecimalSeparator(DependencyObject d,string separator)=>d.SetValue(DecimalSeparatorProperty,separator);
        private static void OnDecimalChanged(DependencyObject d,DependencyPropertyChangedEventArgs e)
        {if(d is HnlNumericBox box&&box.ValueTextBox!=null&&!box.ValueTextBox.IsKeyboardFocusWithin)box.SyncText();}

        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
            nameof(Value), typeof(double), typeof(HnlNumericBox),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValueChanged));

        public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
            nameof(Minimum), typeof(double), typeof(HnlNumericBox), new PropertyMetadata(0.0));

        public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
            nameof(Maximum), typeof(double), typeof(HnlNumericBox), new PropertyMetadata(1000000000.0));

        public static readonly DependencyProperty StepProperty = DependencyProperty.Register(
            nameof(Step), typeof(double), typeof(HnlNumericBox), new PropertyMetadata(50.0));

        public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
            nameof(Unit), typeof(string), typeof(HnlNumericBox), new PropertyMetadata(string.Empty));

        public double Value
        {
            get => (double)GetValue(ValueProperty);
            set => SetCurrentValue(ValueProperty, Clamp(value));
        }

        public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
        public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
        public double Step { get => (double)GetValue(StepProperty); set => SetValue(StepProperty, value); }
        public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

        private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (HnlNumericBox)d;
            if (control._liveUpdating) return;
            control._lastCommittedValue = (double)e.NewValue;
            control.SyncText();
        }

        private void ValueTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncing) return;
            ClearInputError();

            // Plain numbers keep live update. Arithmetic expressions are committed on
            // Enter/LostFocus so intermediate text is never evaluated too early.
            if (NumericExpressionEvaluator.IsPlainNumber(ValueTextBox.Text, out var value))
            {
                // Keep live preview, but do not overwrite the user's editing text,
                // caret, or previous committed value while they type.
                _liveUpdating = true;
                try { Value = Clamp(value); }
                finally { _liveUpdating = false; }
            }
        }

        private void ValueTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            CommitExpression(restoreOnError: true);
        }

        private void ValueTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                if (CommitExpression(restoreOnError: false))
                    Keyboard.ClearFocus();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                ClearInputError();
                Value = _lastCommittedValue;
                SyncText();
                Keyboard.ClearFocus();
                e.Handled = true;
            }
        }

        private bool CommitExpression(bool restoreOnError)
        {
            var text = ValueTextBox.Text;
            // The displayed 2-decimal value is presentation only. Re-entering
            // and leaving an untouched field must not round the real value,
            // e.g. 1220/3 -> 406.666... (shown as 406.67).
            if (NumericExpressionEvaluator.IsUnchangedDisplay(text, _lastRenderedText) &&
                NumericExpressionEvaluator.IsFinite(Value))
            {
                ClearInputError();
                _lastCommittedValue = Value;
                return true;
            }
            if (NumericExpressionEvaluator.TryEvaluate(text, out var value))
            {
                ClearInputError();
                Value = Clamp(value);
                _lastCommittedValue = Value;
                SyncText();
                return true;
            }

            ShowInputError("Phép tính không hợp lệ. Ví dụ: 1220/3 hoặc (1200-100)/2");
            if (restoreOnError)
            {
                Value = _lastCommittedValue;
                SyncText();
                // The invalid edit is no longer present after LostFocus restores the
                // last valid value. Do not leave a false error border on that value.
                ClearInputError();
            }
            return false;
        }

        private void ShowInputError(string message)
        {
            if (ValueTextBox == null) return;
            // Keep the normal border thickness so the error colour never reduces
            // the text viewport (especially on compact 100% editors).
            ValueTextBox.BorderBrush = Brushes.IndianRed;
            ValueTextBox.ToolTip = message;
        }

        private void ClearInputError()
        {
            if (ValueTextBox == null) return;
            ValueTextBox.ClearValue(Control.BorderBrushProperty);
            ValueTextBox.ClearValue(Control.BorderThicknessProperty);
            ValueTextBox.ToolTip = "Nhập số hoặc phép tính, ví dụ: 1220/3, 600+25, 2*450, (1200-100)/2.";
        }

        private void SyncText()
        {
            if (ValueTextBox == null) return;
            _syncing = true;
            _lastRenderedText = HcfDecimalFormat.Format(Value,GetDecimalSeparator(this));
            ValueTextBox.Text = _lastRenderedText;
            _syncing = false;
        }

        private double Clamp(double value) => NumericExpressionEvaluator.IsFinite(value)
            ? Math.Max(Minimum, Math.Min(Maximum, value)) : _lastCommittedValue;
    }
}
