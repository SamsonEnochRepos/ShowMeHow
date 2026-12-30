using System;
using System.Drawing;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace ShowMeHow;

/// <summary>The box's colour, thickness, shape and arrow. The lists are in the same order as their enums.</summary>
sealed partial class StyleBar : UserControl
{
    static readonly (string Name, string Color)[] Colours =
        { ("Orange", "#FF4500"), ("Red", "#D92D20"), ("Yellow", "#F5B301"), ("Green", "#16A34A"), ("Blue", "#2563EB"), ("Purple", "#9333EA") };

    readonly RadioButton _custom;
    MarkStyle _value = MarkStyle.Default;
    bool _loading;

    /// <summary>Only when the person changes something.</summary>
    public event Action<MarkStyle>? Changed;

    public StyleBar()
    {
        _loading = true;
        InitializeComponent();
        foreach (var (name, color) in Colours) Add(name, color).Click += (_, _) => Set(_value with { Color = color });
        _custom = Add("Choose another colour", null);
        _custom.Content = new TextBlock { Text = "+", FontWeight = System.Windows.FontWeights.Bold, Margin = new System.Windows.Thickness(0, -2, 0, 0) };
        _custom.Click += (_, _) => PickColour();
        Value = _value;
    }

    RadioButton Add(string name, string? color)
    {
        var button = new RadioButton { ToolTip = name, Tag = color };
        if (color != null) button.Background = Brush(color);
        button.SetResourceReference(StyleProperty, "Swatch");
        AutomationProperties.SetName(button, name);
        Swatches.Children.Add(button);
        return button;
    }

    static SolidColorBrush Brush(string color) => (SolidColorBrush)new BrushConverter().ConvertFromInvariantString(color)!;

    public MarkStyle Value
    {
        get => _value;
        set
        {
            _value = value;
            _loading = true;
            bool known = false;
            foreach (RadioButton b in Swatches.Children)
                if (b != _custom) known |= (b.IsChecked = string.Equals((string)b.Tag, value.Color, StringComparison.OrdinalIgnoreCase)) == true;
            _custom.IsChecked = !known;
            if (known) _custom.SetResourceReference(BackgroundProperty, "Field"); else _custom.Background = Brush(value.Color);
            _custom.SetResourceReference(ForegroundProperty, "Text");
            ((TextBlock)_custom.Content).Visibility = known ? System.Windows.Visibility.Visible : System.Windows.Visibility.Hidden;
            Line.SelectedIndex = (int)value.Line;
            Shape.SelectedIndex = (int)value.Shape;
            Arrow.SelectedIndex = (int)value.Arrow;
            _loading = false;
        }
    }

    void Set(MarkStyle style)
    {
        if (style == _value) return;
        Value = style;
        Changed?.Invoke(style);
    }

    void Picked(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) Set(_value with { Line = (LineSize)Line.SelectedIndex, Shape = (MarkShape)Shape.SelectedIndex, Arrow = (ArrowSide)Arrow.SelectedIndex });
    }

    void PickColour()
    {
        using var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = _value.Paint };
        bool ok = dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK;
        var c = dialog.Color;
        if (ok) Set(_value with { Color = $"#{c.R:X2}{c.G:X2}{c.B:X2}" });
        Value = _value; // clicking ticked this button, even if nothing was chosen
    }
}
