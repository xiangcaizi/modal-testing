using System.Collections;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ModalTesting.Core.Models;
using ModalTesting.Desktop.ViewModels;
namespace ModalTesting.Desktop.Views;
public partial class CandidateDampingRange : UserControl, INotifyDataErrorInfo
{
    public CandidateDampingRange() => InitializeComponent();
    public static readonly DependencyProperty MinimumTextProperty = DependencyProperty.Register(nameof(MinimumText), typeof(string), typeof(CandidateDampingRange), new FrameworkPropertyMetadata("0", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, Edited));
    public static readonly DependencyProperty MaximumTextProperty = DependencyProperty.Register(nameof(MaximumText), typeof(string), typeof(CandidateDampingRange), new FrameworkPropertyMetadata("20", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, Edited));
    public string MinimumText { get => (string)GetValue(MinimumTextProperty); set => SetValue(MinimumTextProperty, value); }
    public string MaximumText { get => (string)GetValue(MaximumTextProperty); set => SetValue(MaximumTextProperty, value); }
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;
    public bool HasErrors => Error(nameof(MinimumText)) is not null || Error(nameof(MaximumText)) is not null;
    public IEnumerable GetErrors(string? propertyName) => Error(propertyName) is { } error ? new[] { error } : Array.Empty<string>();
    private static void Edited(DependencyObject owner, DependencyPropertyChangedEventArgs e)
    {
        var editor = (CandidateDampingRange)owner;
        // Either endpoint can invalidate or repair their ordering. Keep the user's text intact.
        editor.ErrorsChanged?.Invoke(editor, new(nameof(MinimumText)));
        editor.ErrorsChanged?.Invoke(editor, new(nameof(MaximumText)));
    }
    private string? Error(string? field)
    {
        if (field is not (nameof(MinimumText) or nameof(MaximumText))) return null;
        var lower = field == nameof(MinimumText);
        var label = lower ? "候选阻尼下限 (%)" : "候选阻尼上限 (%)";
        double Read(string text, bool minimum)
        {
            var value = ModalSearchInput.Ratio(text, minimum ? "候选阻尼下限 (%)" : "候选阻尼上限 (%)");
            if (value >= 1 || (minimum ? value < 0 : value <= 0))
                throw new ArgumentException(minimum ? "下限须大于等于 0% 且小于 100%。" : "上限须大于 0% 且小于 100%。");
            return value;
        }
        try
        {
            var value = Read(lower ? MinimumText : MaximumText, lower);
            double other;
            try { other = Read(lower ? MaximumText : MinimumText, !lower); }
            catch (ArgumentException) { return null; } // Do not mark a valid endpoint for its malformed partner.
            new ModalDampingRange(lower ? value : other, lower ? other : value).Validate();
            return null;
        }
        catch (ArgumentException e) { return $"{label}：{e.Message}"; }
    }
}
