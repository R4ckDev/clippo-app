using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Clippo;

public sealed class SymbolIcon : Shape
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(SymbolIcon), new FrameworkPropertyMetadata("Copy", FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));
    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public SymbolIcon()
    {
        Width = Height = 13;
        Stretch = Stretch.Uniform;
        StrokeThickness = 1.25;
        StrokeStartLineCap = StrokeEndLineCap = PenLineCap.Round;
        StrokeLineJoin = PenLineJoin.Round;
        SetResourceReference(StrokeProperty, "Ink");
        IsHitTestVisible = false;
    }
    protected override Geometry DefiningGeometry => Geometry.Parse(Kind switch
    {
        "Close" => "M3,3 L13,13 M13,3 L3,13",
        "Pause" => "M5,3 L5,13 M11,3 L11,13",
        "Play" => "M4,2 L13,8 L4,14 Z",
        "Back" => "M7,2 L1,8 L7,14 M1,8 L15,8",
        "Search" => "M11,6 A5,5 0 1 1 1,6 A5,5 0 1 1 11,6 M10,10 L15,15",
        "Trash" => "M2,4 L14,4 M6,4 L6,2 L10,2 L10,4 M4,4 L5,14 L11,14 L12,4 M7,6 L7,12 M9,6 L9,12",
        "More" => "M2,8 L2.1,8 M8,8 L8.1,8 M14,8 L14.1,8",
        "Pin" => "M5,2 L11,2 L10.5,7 L13,10 L9,10 L8,15 L7,10 L3,10 L5.5,7 Z",
        "Pinned" => "M5,2 L11,2 L10.5,7 L13,10 L9,10 L8,15 L7,10 L3,10 L5.5,7 Z M6,5 L10,5 M6,7 L10,7",
        "Settings" => "M6,1 L10,1 L10.5,3 L12,4 L14,4 L15,7 L13.5,8.5 L13.5,10 L14,12 L11,14 L9,13 L7,13 L5,14 L2,12 L2.5,10 L2.5,8 L1,6 L3,3 L5,3 Z M10.5,8 A2.5,2.5 0 1 1 5.5,8 A2.5,2.5 0 1 1 10.5,8",
        "Clipboard" => "M5,3 L3,3 L3,15 L13,15 L13,3 L11,3 M5,1 L11,1 L11,5 L5,5 Z M6,8 L10,8 M6,11 L10,11",
        _ => "M6,5 L14,5 L14,15 L6,15 Z M3,12 L2,12 L2,1 L10,1 L10,3",
    });
}

[MarkupExtensionReturnType(typeof(SymbolIcon))]
public sealed class IconExtension : MarkupExtension
{
    public IconExtension(string kind) => Kind = kind;
    [ConstructorArgument("kind")] public string Kind { get; set; }
    public override object ProvideValue(IServiceProvider serviceProvider) => new SymbolIcon { Kind = Kind };
}

public sealed class PinIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => new SymbolIcon { Kind = value is true ? "Pinned" : "Pin" };
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
