using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Snap;

// Opened only for an explicit markup request, before either save or copy.
internal sealed class MarkupWindow : Window
{
    private enum Tool { Arrow, Rectangle, Text, Highlight, Pen, Redact }
    private readonly Canvas canvas;
    private readonly Brush ink = new SolidColorBrush(Color.FromRgb(233, 84, 32));
    private readonly Button undo = Icons.Button(Icons.Make("undo", 20), "Undo (Ctrl+Z)", 38, 38);
    private readonly double weight;
    private Tool tool;
    private Button? active;
    private Shape? drawing;
    private TextBox? editor;
    private Point start;
    internal BitmapSource? Result { get; private set; }

    internal MarkupWindow(BitmapSource image)
    {
        Title = "Snap — Mark up screenshot";
        WindowStyle = WindowStyle.None; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowState = WindowState.Maximized; ResizeMode = ResizeMode.NoResize;
        Background = new SolidColorBrush(Color.FromRgb(23, 23, 25));
        weight = Math.Clamp(Math.Max(image.PixelWidth, image.PixelHeight) / 480d, 3, 9);
        // Only the preview scales. All gestures, strokes and masks use source pixels.
        canvas = new Canvas { Width = image.PixelWidth, Height = image.PixelHeight,
            ClipToBounds = true, Background = new ImageBrush(image), Focusable = true };
        var layout = new DockPanel { Margin = new Thickness(20) };
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        AddTool(Tool.Arrow, "Arrow", "M4,20 L20,4 M7,4 H20 V17");
        AddTool(Tool.Rectangle, "Rectangle", "M3,5 H21 V19 H3 Z");
        AddTool(Tool.Text, "Text", "M4,7 V4 H20 V7 M12,4 V20 M8,20 H16");
        AddTool(Tool.Highlight, "Highlight", "M5,14 L15,4 L20,9 L10,19 Z M6,15 L3,18 L6,19 L8,17 M12,21 H21");
        AddTool(Tool.Pen, "Pen", "M4,15 L16,3 L21,8 L9,20 L3,21 Z M13,6 L18,11");
        AddTool(Tool.Redact, "Redact with solid black", "M4,4 H14 M4,9 H20 V15 H4 Z M4,12 H20 M4,20 H17");
        tools.Children.Add(new Border { Width = 1, Background = Brushes.DimGray, Margin = new Thickness(8, 6, 8, 6) });
        undo.Click += (_, _) => Undo(); tools.Children.Add(undo); RefreshUndo();
        var cancel = Icons.Button(Icons.Make("close", 20), "Cancel (Esc)", 38, 38);
        cancel.IsCancel = true; tools.Children.Add(cancel);
        var done = Icons.Button("Done", "Finish markup (Enter)", 70, 38);
        done.Background = ink; done.FontWeight = FontWeights.SemiBold; done.IsDefault = true;
        done.Margin = new Thickness(6, 0, 0, 0);
        done.Click += (_, _) => { CommitText(); Result = Flatten(canvas); DialogResult = true; };
        tools.Children.Add(done);
        var bar = new Viewbox { StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, 18, 0, 0),
            Child = new Border { Background = Icons.Panel, CornerRadius = new CornerRadius(16), Padding = new Thickness(7), Child = tools } };
        DockPanel.SetDock(bar, Dock.Bottom); layout.Children.Add(bar);
        layout.Children.Add(new Viewbox { Child = canvas, MaxWidth = canvas.Width * 2, MaxHeight = canvas.Height * 2 });
        Content = layout;
        canvas.MouseLeftButtonDown += (_, e) => Begin(e.GetPosition(canvas));
        canvas.MouseMove += (_, e) => { if (drawing != null) Draw(e.GetPosition(canvas)); };
        canvas.MouseLeftButtonUp += (_, e) =>
        {
            if (drawing == null) return;
            Draw(e.GetPosition(canvas));
            canvas.ReleaseMouseCapture();
        };
        canvas.LostMouseCapture += (_, _) => drawing = null;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && (editor != null || drawing != null)) Undo();
            else if (e.Key == Key.Enter && (editor != null || drawing != null)) CommitText();
            else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && editor == null) Undo();
            else return;
            e.Handled = true;
        };

        void AddTool(Tool value, string name, string path)
        {
            var button = Icons.Button(Icons.Glyph(path), name, 38, 38);
            tools.Children.Add(button);
            button.Click += (_, _) => Select();
            if (value == tool) Select();
            void Select()
            {
                CommitText();
                if (active != null) Icons.Select(active, false);
                tool = value; active = button; Icons.Select(button, true);
                canvas.Cursor = value == Tool.Text ? Cursors.IBeam : Cursors.Cross;
            }
        }
    }

    private void Begin(Point point)
    {
        CommitText();
        canvas.Focus();
        start = point;
        if (tool == Tool.Text)
        {
            double x = Math.Clamp(point.X, 0, Math.Max(0, canvas.Width - 100));
            double y = Math.Clamp(point.Y, 0, Math.Max(0, canvas.Height - weight * 10));
            editor = new TextBox { Background = Icons.Panel, Foreground = Brushes.White, CaretBrush = Brushes.White,
                FontSize = weight * 6, FontWeight = FontWeights.SemiBold, BorderThickness = new Thickness(0),
                Padding = new Thickness(6, 3, 6, 3), MinWidth = Math.Min(80, canvas.Width), MaxWidth = canvas.Width - x,
                TextWrapping = TextWrapping.Wrap };
            Canvas.SetLeft(editor, x); Canvas.SetTop(editor, y);
            canvas.Children.Add(editor); editor.Focus();
        }
        else
        {
            drawing = tool switch
            {
                Tool.Arrow or Tool.Pen => new Polyline { Stroke = ink, StrokeThickness = weight, StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Points = { start } },
                Tool.Rectangle => new Rectangle { Stroke = ink, StrokeThickness = weight },
                Tool.Highlight => new Rectangle { Fill = Brushes.Gold, Opacity = .46 },
                _ => new Rectangle()
            };
            canvas.Children.Add(drawing);
            canvas.CaptureMouse();
        }
        RefreshUndo();
    }

    private void Draw(Point end)
    {
        if (drawing is Rectangle box) Position(box, new Rect(start, end), tool == Tool.Redact);
        else if (drawing is Polyline line)
        {
            if (tool == Tool.Pen) { line.Points.Add(end); return; }
            var back = start - end;
            back *= Math.Min(.45, weight * 5 / Math.Max(1, back.Length));
            var side = new Vector(-back.Y, back.X) * .65;
            line.Points = new PointCollection { start, end, end + back + side, end, end + back - side };
        }
    }

    internal static void Position(Rectangle box, Rect bounds, bool redact)
    {
        if (redact)
        {
            // Round outwards so even the first and last touched pixels are fully covered.
            bounds = new Rect(new Point(Math.Floor(bounds.Left), Math.Floor(bounds.Top)),
                new Point(Math.Ceiling(bounds.Right), Math.Ceiling(bounds.Bottom)));
            box.Fill = Brushes.Black;
        }
        Canvas.SetLeft(box, bounds.Left); Canvas.SetTop(box, bounds.Top);
        box.Width = bounds.Width; box.Height = bounds.Height;
    }

    private void CommitText()
    {
        if (editor == null) return;
        var input = editor; editor = null;
        if (input.IsKeyboardFocusWithin) canvas.Focus();
        canvas.Children.Remove(input);
        if (!string.IsNullOrWhiteSpace(input.Text))
        {
            var label = new TextBlock { Text = input.Text, FontSize = input.FontSize, FontWeight = input.FontWeight,
                Background = input.Background, Foreground = input.Foreground, Padding = input.Padding,
                MaxWidth = input.MaxWidth, TextWrapping = TextWrapping.Wrap };
            Canvas.SetLeft(label, Canvas.GetLeft(input)); Canvas.SetTop(label, Canvas.GetTop(input));
            canvas.Children.Add(label);
        }
        RefreshUndo();
    }

    private void Undo()
    {
        canvas.ReleaseMouseCapture(); editor = null;
        if (canvas.Children.Count > 0) canvas.Children.RemoveAt(canvas.Children.Count - 1);
        RefreshUndo();
    }

    private void RefreshUndo()
    {
        undo.IsEnabled = canvas.Children.Count > 0;
        undo.Opacity = undo.IsEnabled ? 1 : .35;
    }

    internal static BitmapSource Flatten(Canvas canvas)
    {
        var size = new Size(canvas.Width, canvas.Height);
        canvas.Measure(size); canvas.Arrange(new Rect(size)); canvas.UpdateLayout();
        var result = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
        result.Render(canvas); result.Freeze();
        return result;
    }
}
