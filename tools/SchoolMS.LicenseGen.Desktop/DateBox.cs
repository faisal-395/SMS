using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace SchoolMS.LicenseGen.Desktop;

/// <summary>
/// A date field: an ordinary text box showing "23-Dec-2026" and a calendar button. Used instead of WPF's DatePicker,
/// whose inner text area clips the date at larger font sizes. Typing works too (23-12-2026, 2026-12-23, 23 Dec 2026…).
/// </summary>
public sealed class DateBox : UserControl
{
    public const string Format = "dd-MMM-yyyy";
    private static readonly string[] InputFormats =
        ["dd-MMM-yyyy", "d-MMM-yyyy", "d MMM yyyy", "dd MMM yyyy", "d-M-yyyy", "dd-MM-yyyy", "d/M/yyyy", "dd/MM/yyyy", "yyyy-MM-dd", "d.M.yyyy"];

    public static readonly DependencyProperty SelectedDateProperty = DependencyProperty.Register(
        nameof(SelectedDate), typeof(DateTime?), typeof(DateBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((DateBox)d).ShowDate()));

    public DateTime? SelectedDate
    {
        get => (DateTime?)GetValue(SelectedDateProperty);
        set => SetValue(SelectedDateProperty, value);
    }

    private readonly TextBox _text = new()
    {
        Margin = new Thickness(0), BorderThickness = new Thickness(0), MinHeight = 0, Padding = new Thickness(6, 0, 0, 0),
        VerticalContentAlignment = VerticalAlignment.Center, Background = System.Windows.Media.Brushes.Transparent,
    };
    private readonly System.Windows.Controls.Calendar _calendar = new() { FirstDayOfWeek = DayOfWeek.Monday };
    private readonly Popup _popup = new() { StaysOpen = false, Placement = PlacementMode.Bottom, AllowsTransparency = true };

    public DateBox()
    {
        var button = new Button
        {
            Content = "📅", MinWidth = 0, MinHeight = 0, Width = 34, Margin = new Thickness(0), Padding = new Thickness(0),
            BorderThickness = new Thickness(1, 0, 0, 0), Focusable = false, ToolTip = "Choose a date", FontSize = 15,
        };
        button.Click += (_, _) => OpenCalendar();
        _text.LostKeyboardFocus += (_, _) => ReadTypedDate();
        _text.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) ReadTypedDate();
            else if (e.Key == Key.Down && Keyboard.Modifiers == ModifierKeys.Alt) OpenCalendar();
        };
        _calendar.SelectedDatesChanged += (_, _) =>
        {
            if (!_popup.IsOpen || _calendar.SelectedDate is not { } d) return;
            SelectedDate = d;
            _popup.IsOpen = false;
            _text.Focus();
        };
        _popup.Child = new Border { Background = System.Windows.Media.Brushes.White, Child = _calendar };
        _popup.PlacementTarget = this;

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(_text);
        Grid.SetColumn(button, 1);
        grid.Children.Add(button);
        grid.Children.Add(_popup);

        Content = new Border
        {
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xAB, 0xAD, 0xB3)),
            BorderThickness = new Thickness(1), Background = System.Windows.Media.Brushes.White, Child = grid,
        };
        Width = 180;
        Height = 34;
        Margin = new Thickness(0, 2, 0, 6);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
    }

    private void OpenCalendar()
    {
        ReadTypedDate();
        _calendar.SelectedDate = SelectedDate;
        _calendar.DisplayDate = SelectedDate ?? DateTime.Today;
        _popup.IsOpen = true;
        _calendar.Focus();
    }

    private void ShowDate() => _text.Text = SelectedDate?.ToString(Format, CultureInfo.InvariantCulture) ?? "";

    private void ReadTypedDate()
    {
        var typed = _text.Text.Trim();
        if (typed.Length == 0) { SelectedDate = null; return; }
        if (DateTime.TryParseExact(typed, InputFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d)) SelectedDate = d.Date;
        ShowDate(); // tidy what was typed, or put back the last good date
        BindingOperations.GetBindingExpression(this, SelectedDateProperty)?.UpdateSource();
    }
}
