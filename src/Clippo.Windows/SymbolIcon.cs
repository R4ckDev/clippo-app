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
        "Trash" => "M2.5,4 L13.5,4 M6,2 L10,2 M4.5,6 L5.2,14 L10.8,14 L11.5,6 M7,7 L7,12 M9,7 L9,12",
        "Save" => "M2,1 L12,1 L14,3 L14,15 L2,15 Z M4,1 L4,6 L11,6 L11,1 M5,15 L5,9 L11,9 L11,15 M7,11 L9,11 M7,13 L9,13",
        "Eye" => "M1,8 C3.5,3.5 6,2.5 8,2.5 C10,2.5 12.5,3.5 15,8 C12.5,12.5 10,13.5 8,13.5 C6,13.5 3.5,12.5 1,8 Z M10.5,8 A2.5,2.5 0 1 1 5.5,8 A2.5,2.5 0 1 1 10.5,8",
        "Text" => "M2,3 L14,3 M8,3 L8,14 M4,14 L12,14",
        "Link" => "M6,5 L9,5 M6,11 L9,11 M5,6 C2,6 2,10 5,10 M10,6 C13,6 13,10 10,10 M5,3 L7,3 M9,13 L11,13",
        "Image" => "M2,2 L14,2 L14,14 L2,14 Z M5,5 A1,1 0 1 1 3,5 A1,1 0 1 1 5,5 M3,12 L6,8 L8,10 L10,7 L13,12",
        "Emoji" => "M8,1 A7,7 0 1 1 8,15 A7,7 0 1 1 8,1 M5,6 L5.1,6 M11,6 L11.1,6 M4.5,9 C6,12 10,12 11.5,9",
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
