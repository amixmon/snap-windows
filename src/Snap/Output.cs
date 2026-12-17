using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Snap.Capture;

namespace Snap;

internal static class Output
{
    internal static string Folder(bool video, Preferences prefs)
    {
        string? custom = video ? prefs.Videos : prefs.Pictures;
        if (custom != null && Path.IsPathFullyQualified(custom)) return custom;
        string root = Environment.GetFolderPath(video ? Environment.SpecialFolder.MyVideos : Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrWhiteSpace(root)) root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), video ? "Videos" : "Pictures");
        return Path.Combine(root, video ? "Screencasts" : "Screenshots");
    }

    internal static string NewPath(bool video, Preferences prefs)
    {
        string directory = Folder(video, prefs);
        Directory.CreateDirectory(directory);
        string stem = $"{(video ? "Screencast" : "Screenshot")} from {DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}";
        string extension = video ? ".mp4" : ".png";
        string path = Path.Combine(directory, stem + extension);
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(directory, $"{stem} ({i}){extension}");
        return path;
    }

    // Encode once for both destinations. Clipboard-only never opens a file.
    internal static async Task<bool> SaveAndCopyAsync(BitmapSource image, string? path)
    {
        using var png = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        encoder.Save(png);
        if (path != null)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            png.WriteTo(file);
        }
        png.Position = 0;
        var data = new DataObject();
        data.SetImage(image); data.SetData("PNG", png);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try { Clipboard.SetDataObject(data, true); return true; }
            catch (ExternalException) { await Task.Delay(80); }
        }
        return false;
    }

    internal static string Size(long bytes) => bytes < 1_000_000 ? $"{bytes / 1000d:0.#} KB" : $"{bytes / 1_000_000d:0.#} MB";

    // Use physical pixels for placement, including negative monitor origins and mixed DPI.
    internal static void Place(Window window, CaptureRect target, bool center = false)
    {
        var screen = System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(
            target.X, target.Y, target.Width, target.Height));
        var work = screen.WorkingArea;
        void Position()
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == 0 || !Interop.NativeMethods.GetWindowRect(hwnd, out var rect)) return;
            int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
            int x = center ? work.Left + (work.Width - width) / 2 : work.Right - width - 20;
            int y = center ? work.Top + (work.Height - height) / 2 : work.Top + 16;
            SetWindowPos(hwnd, 0, Math.Max(work.Left, x), Math.Max(work.Top, y), 0, 0, 0x0015);
        }
        window.Loaded += (_, _) => Position();
        window.ContentRendered += (_, _) => Position();
    }

    internal static void KeepVisible(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0 || !Interop.NativeMethods.GetWindowRect(hwnd, out var r)) return;
        var work = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
        if (r.Right > work.Right)
            SetWindowPos(hwnd, 0, Math.Max(work.Left, work.Right - (r.Right - r.Left) - 12), r.Top, 0, 0, 0x0015);
    }

    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
}

internal sealed class CaptureToast : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };
    internal CaptureToast(string? path, BitmapSource? image, bool copied)
    {
        Title = "Snap — Captured"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; ShowActivated = false; Topmost = true; SizeToContent = SizeToContent.WidthAndHeight;
        Background = Brushes.Transparent; AllowsTransparency = true;
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        if (image != null) content.Children.Add(new Image { Source = image, Width = 52, Height = 40, Stretch = Stretch.UniformToFill, Margin = new Thickness(0, 0, 12, 0) });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = image == null ? "Recording saved" : path == null ? "Screenshot copied" : "Screenshot saved", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 13 });
        string detail = path == null ? "Clipboard only" : Output.Size(new FileInfo(path).Length);
        if (image != null && path != null) detail += copied ? "  ·  Copied" : "  ·  Clipboard busy";
        text.Children.Add(new TextBlock { Text = detail, Foreground = Icons.Muted, FontSize = 12, Margin = new Thickness(0, 3, 0, 0) });
        content.Children.Add(text);
        if (path != null)
        {
            var open = Icons.Button(Icons.Make("folder", 20), "Show in folder", 36, 36);
            open.Margin = new Thickness(14, 0, 0, 0);
            open.Click += (_, _) => {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                Close();
            };
            content.Children.Add(open);
        }
        var close = Icons.Button(Icons.Make("close", 15), "Dismiss", 30, 36);
        close.Click += (_, _) => Close();
        content.Children.Add(close);
        Content = new Border { Child = content, Padding = new Thickness(12), Background = Icons.Panel, CornerRadius = new CornerRadius(14) };
        Loaded += (_, _) => { timer.Start(); Icons.FadeIn(this); };
        timer.Tick += (_, _) => Close(); Closed += (_, _) => timer.Stop();
        MouseEnter += (_, _) => timer.Stop(); MouseLeave += (_, _) => timer.Start();
    }
}

internal sealed class RecordingIndicator : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    internal event EventHandler? StopRequested;
    internal RecordingIndicator(ScreenRecorder recorder, string path, int bitrate)
    {
        Title = "Snap — Recording"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; ShowActivated = false; Topmost = true; SizeToContent = SizeToContent.WidthAndHeight;
        AllowsTransparency = true; Background = Brushes.Transparent;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var text = new TextBlock { Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.SizeAll };
        text.MouseLeftButtonDown += (_, _) => DragMove();
        var pause = Icons.Button(Icons.Make("pause", 18), "Pause recording", 32, 32);
        var stop = Icons.Button(new Border { Width = 13, Height = 13, Background = new SolidColorBrush(Color.FromRgb(255, 78, 72)), CornerRadius = new CornerRadius(3) }, "Stop recording", 32, 32);
        row.Children.Add(text); row.Children.Add(pause); row.Children.Add(stop);
        Content = new Border { Child = row, Padding = new Thickness(5), Background = Icons.Panel, CornerRadius = new CornerRadius(21) };
        string? root = Path.GetPathRoot(path);
        DriveInfo? drive = root is { Length: 3 } ? new DriveInfo(root) : null;
        void Refresh()
        {
            var time = recorder.Elapsed;
            string duration = time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"mm\:ss");
            text.Text = $"{duration}  ·  ~{Output.Size((long)(time.TotalSeconds * bitrate / 8))}";
            try { if (drive?.AvailableFreeSpace < 250_000_000) text.Text += "  ·  Low space"; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        pause.Click += (_, _) => {
            recorder.SetPaused(!recorder.IsPaused);
            pause.Content = Icons.Make(recorder.IsPaused ? "play" : "pause", 18);
            pause.ToolTip = recorder.IsPaused ? "Resume recording" : "Pause recording";
            System.Windows.Automation.AutomationProperties.SetName(pause, (string)pause.ToolTip);
            Icons.Select(pause, recorder.IsPaused);
            Refresh();
        };
        stop.Click += (_, _) => { stop.IsEnabled = pause.IsEnabled = false; timer.Stop(); text.Text = "Saving…"; StopRequested?.Invoke(this, EventArgs.Empty); };
        SourceInitialized += (_, _) => SetWindowDisplayAffinity(new WindowInteropHelper(this).Handle, 0x11);
        Loaded += (_, _) => { Refresh(); timer.Start(); };
        SizeChanged += (_, _) => Output.KeepVisible(this);
        timer.Tick += (_, _) => Refresh();
        Closed += (_, _) => { timer.Stop(); if (recorder.IsRecording) StopRequested?.Invoke(this, EventArgs.Empty); };
    }
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint hwnd, uint affinity);
}
