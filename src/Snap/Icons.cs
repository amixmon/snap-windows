using System;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Snap;

internal static class Icons
{
    internal static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(255, 128, 74));
    internal static readonly Brush Selected = new SolidColorBrush(Color.FromRgb(81, 52, 41));
    internal static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(36, 36, 38));
    internal static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(195, 195, 200));

    internal static void Select(Button button, bool active)
    {
        button.Tag = active ? "selected" : null;
        button.Background = active ? Selected : Brushes.Transparent;
        button.Foreground = active ? Accent : Brushes.White;
    }

    internal static void FadeIn(UIElement element)
    {
        if (SystemParameters.ClientAreaAnimation)
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.6, 1, TimeSpan.FromMilliseconds(95)) { FillBehavior = FillBehavior.Stop });
    }

    internal static FrameworkElement Make(string name, double size = 24)
    {
        string data = name switch
        {
            "selection" => "M3,8 V3 H8 M16,3 H21 V8 M21,16 V21 H16 M8,21 H3 V16 M8,3 H11 M14,3 H16 M21,10 V13 M21,14 V16 M14,21 H11 M10,21 H8 M3,14 V11",
            "screen" => "M3,4 H21 V17 H3 Z M8,21 H16 M12,17 V21",
            "window" => "M3,3 H21 V21 H3 Z M3,8 H21 M6,5.5 H6.2 M9,5.5 H9.2",
            "camera" => "M3,7 H7 L9,4 H15 L17,7 H21 V20 H3 Z M16,13 A4,4 0 1 1 8,13 A4,4 0 1 1 16,13",
            "video" => "M3,6 H16 V19 H3 Z M16,10 L22,6 V19 L16,15",
            "pointer" => "M5,3 L5,20 L10,15 L14,22 L17,20 L13,13 L20,13 Z",
            "close" => "M6,6 L18,18 M18,6 L6,18",
            "folder" => "M3,6 H10 L12,9 H21 V20 H3 Z",
            "more" => "M4,12 h0.1 M12,12 h0.1 M20,12 h0.1",
            "pause" => "M8,6 V18 M16,6 V18",
            "play" => "M7,5 L18,12 L7,19 Z",
            "undo" => "M9,5 L3,11 L9,17 M4,11 H15 Q21,11 21,18",
            "reset" => "M4,9 A9,9 0 1 1 4,16 M4,3 V9 H10",
            "check" => "M5,12 L10,17 L20,6",
            _ => "M12,3 V15 M12,20 V21"
        };
        return Glyph(data, size, name is "more" or "pause" ? 3.5 : 1.8);
    }

    internal static FrameworkElement Glyph(string data, double size = 20, double thickness = 1.8)
    {
        var path = new Path
        {
            Data = Geometry.Parse(data), StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round, Width = 24, Height = 24, Stretch = Stretch.None
        };
        path.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
        return new Viewbox { Width = size, Height = size, Child = path };
    }

    internal static Button Button(object content, string accessibleName, double width, double height)
    {
        var b = new Button { Content = content, Width = width, Height = height,
            Foreground = Brushes.White, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Padding = new Thickness(0), Cursor = System.Windows.Input.Cursors.Arrow,
            ToolTip = accessibleName };
        System.Windows.Automation.AutomationProperties.SetName(b, accessibleName);
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        b.Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var hover = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255));
        b.MouseEnter += (_, _) => { if (b.Background == Brushes.Transparent) b.Background = hover; };
        b.MouseLeave += (_, _) => { if (b.Background == hover) b.Background = Brushes.Transparent; };
        b.GotKeyboardFocus += (_, _) => b.Opacity = .85;
        b.LostKeyboardFocus += (_, _) => b.Opacity = 1;
        return b;
    }
}
