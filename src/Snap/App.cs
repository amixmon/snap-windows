using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Snap.Capture;
using Forms = System.Windows.Forms;

namespace Snap;

internal sealed class App : Application
{
    private const string Identity = "Snap.Native.Windows.v1";
    private Mutex? mutex;
    private CancellationTokenSource lifetime = new();
    private OverlayWindow? overlay;
    private ScreenRecorder? recorder;
    private RecordingIndicator? indicator;
    private Forms.NotifyIcon? tray;
    private HwndSource? messages;
    private bool resident, busy, stopping;
    private string? recordingPath;
    private CaptureRect recordingArea;
    private Preferences prefs = null!;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--self-test")) return SelfTest.Run();
        if (args.Contains("--quit")) return RequestShutdown();
        try
        {
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (_, e) => { e.Handled = true; app.Report(e.Exception); };
            return app.Run();
        }
        catch (Exception ex)
        {
            Log(ex.ToString());
            MessageBox.Show(ex.Message, "Snap could not start");
            return 1;
        }
    }

    // Setup and uninstall use this quiet command. Wait until the running instance
    // has finished saving a recording and released its mutex before returning.
    private static int RequestShutdown()
    {
        try
        {
            if (!Mutex.TryOpenExisting("Local\\" + Identity, out var running)) return 0;
            using (running)
            {
                using (var pipe = new NamedPipeClientStream(".", Identity, PipeDirection.Out))
                {
                    pipe.Connect(1500);
                    using var writer = new StreamWriter(pipe);
                    writer.WriteLine("quit");
                }
                bool released;
                try { released = running.WaitOne(TimeSpan.FromSeconds(15)); }
                catch (AbandonedMutexException) { released = true; }
                if (!released) return 2;
                running.ReleaseMutex();
                return 0;
            }
        }
        catch (Exception ex) { Log(ex.ToString()); return 1; }
    }

    private static void Log(string text)
    {
        try { File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "Snap.log"), $"{DateTime.UtcNow:O} {text}\n"); }
        catch { /* Error reporting must never prevent application shutdown. */ }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        mutex = new Mutex(true, "Local\\" + Identity, out bool first);
        string command = e.Args.Contains("--quit") ? "quit" : e.Args.Contains("--background") ? "background" : "capture";
        if (!first)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", Identity, PipeDirection.Out);
                pipe.Connect(1500); using var writer = new StreamWriter(pipe); writer.WriteLine(command);
            }
            catch (Exception ex) { MessageBox.Show("Snap is already running but could not be reached.\n" + ex.Message, "Snap"); }
            Shutdown(); return;
        }
        if (command == "quit") { Shutdown(); return; }
        prefs = Preferences.Load();
        _ = ListenAsync();
        if (command == "background") EnableBackground(); else OpenCapture(fromLauncher: true);
    }

    private async Task ListenAsync()
    {
        while (!lifetime.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(Identity, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(lifetime.Token);
                using var reader = new StreamReader(pipe);
                string? command = await reader.ReadLineAsync(lifetime.Token);
                if (command == "quit") { await FinishRecordingAsync(); Shutdown(); return; }
                if (command == "background") EnableBackground();
                else OpenCapture(fromLauncher: true);
            }
            catch (OperationCanceledException) { return; }
            catch (IOException) { if (!lifetime.IsCancellationRequested) await Task.Delay(100); }
        }
    }

    private void EnableBackground()
    {
        if (resident) return;
        resident = true;
        messages = new HwndSource(new HwndSourceParameters("Snap hotkeys") { Width = 0, Height = 0, WindowStyle = 0 });
        messages.AddHook(MessageHook);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Take screenshot", null, (_, _) => Dispatcher.Invoke(OpenCaptureDefault));
        menu.Items.Add("Record screen", null, (_, _) => Dispatcher.Invoke(() => OpenCapture(true, fromLauncher: true)));
        menu.Items.Add("Stop recording", null, async (_, _) => await Dispatcher.InvokeAsync(() => FinishRecordingAsync()).Task.Unwrap());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Open screenshots folder", null, (_, _) => {
            string dir = Output.Folder(false, prefs);
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
        });
        menu.Items.Add("Quit Snap", null, async (_, _) => { await FinishRecordingAsync(); Shutdown(); });
        tray = new Forms.NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application, Text = "Snap — Capture", Visible = true, ContextMenuStrip = menu };
        tray.DoubleClick += (_, _) => OpenCapture(fromLauncher: true);
        RegisterShortcuts();
    }

    private void RegisterShortcuts()
    {
        if (messages == null) return;
        UnregisterShortcuts();
        bool print = RegisterHotKey(messages.Handle, 0, 0x4000, 0x2C);
        var unavailable = new System.Collections.Generic.List<string>();
        for (int i = 0; i < prefs.Keys.Length; i++)
        {
            var shortcut = prefs.Keys[i];
            if (!RegisterHotKey(messages.Handle, i + 1, 0x4000 | (uint)shortcut.Mods, (uint)KeyInterop.VirtualKeyFromKey(shortcut.Key)))
                unavailable.Add(shortcut.ToString());
        }
        if (unavailable.Count > 0 || !print)
        {
            if (!print) unavailable.Add("Print Screen");
            tray?.ShowBalloonTip(4000, "Snap shortcuts", $"In use: {string.Join(", ", unavailable)}. Open Snap from the tray to change shortcuts.", Forms.ToolTipIcon.Info);
        }
    }

    private void UnregisterShortcuts()
    {
        if (messages == null) return;
        for (int i = 0; i <= prefs.Keys.Length; i++) UnregisterHotKey(messages.Handle, i);
    }

    private void OpenCaptureDefault() => OpenCapture(false, fromLauncher: true);
    private async void OpenCapture(bool? video = null, bool fromLauncher = false, bool selectArea = false)
    {
        if (recorder != null || busy) return;
        if (overlay != null) { overlay.Activate(); return; }
        busy = true;
        var cancellationToken = lifetime.Token;
        try
        {
            await DismissToastsAsync();
            // The overlay constructor freezes the desktop. Start/search and tray
            // menus need time to finish closing before those pixels are read.
            // Keep hotkeys immediate so they can intentionally capture open menus.
            if (fromLauncher) await Task.Delay(400, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            overlay = new OverlayWindow(prefs, video, selectArea);
            overlay.OptionsChanged += (_, _) => RegisterShortcuts();
            overlay.Captured += async (_, request) => await HandleCaptureAsync(request);
            overlay.Closed += (_, _) => {
                overlay = null;
                try { prefs.Save(); }
                catch (Exception ex) { Log(ex.ToString()); }
                ExitIfIdle();
            };
            overlay.Show();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex) { overlay = null; Report(ex); }
        finally { busy = false; ExitIfIdle(); }
    }

    private async Task HandleCaptureAsync(CaptureRequest request)
    {
        busy = true;
        try
        {
            await System.Windows.Threading.Dispatcher.Yield();
            if (request.Delay > 0 && !await CountdownAsync(request)) return;
            if (request.Recording)
            {
                // Let DWM remove the capture overlay before recording live frames.
                await Task.Delay(180, lifetime.Token);
                recordingArea = request.Bounds;
                recordingPath = Output.NewPath(true, prefs);
                recorder = request.Window == null ? new ScreenRecorder() : DesktopCapture.WindowRecorder(request.Window);
                var activeRecorder = recorder;
                recorder.Failed += (_, _) => Dispatcher.BeginInvoke(async () => {
                    if (!busy && ReferenceEquals(recorder, activeRecorder)) await FinishRecordingAsync(false);
                });
                await activeRecorder.StartAsync(request.Bounds, request.IncludePointer, recordingPath, prefs.Quality, request.Audio);
                if (stopping || recorder != activeRecorder) return;
                int bitrate = ScreenRecorder.Bitrate(request.Bounds.Width, request.Bounds.Height, prefs.Quality)
                    + (request.Audio == AudioSource.Off ? 0 : Interop.MediaFoundationWriter.AudioBitrate);
                indicator = new RecordingIndicator(activeRecorder, recordingPath, bitrate);
                indicator.StopRequested += async (_, _) => await FinishRecordingAsync();
                Output.Place(indicator, recordingArea);
                indicator.Show();
            }
            else
            {
                var image = request.Image;
                if (image == null)
                {
                    await Task.Delay(100, lifetime.Token);
                    image = request.Window == null ? DesktopCapture.Capture(request.Bounds, request.IncludePointer)
                        : await CaptureWindowAsync(request.Window, request.IncludePointer);
                }
                if (request.Markup)
                {
                    var markup = new MarkupWindow(image);
                    if (markup.ShowDialog() != true || markup.Result == null) return;
                    image = markup.Result;
                }
                await SaveScreenshotAsync(image, request.Bounds);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (recorder != null) { recorder.Dispose(); recorder = null; }
            Report(ex);
        }
        finally { busy = false; ExitIfIdle(); }
    }

    private async Task<bool> CountdownAsync(CaptureRequest request)
    {
        var cancel = Icons.Button("", "Cancel countdown", 144, 42);
        var window = new Window {
            Title = "Snap — Countdown", WindowStyle = WindowStyle.None, ShowInTaskbar = false,
            ResizeMode = ResizeMode.NoResize, Topmost = true, Background = System.Windows.Media.Brushes.Transparent,
            AllowsTransparency = true, SizeToContent = SizeToContent.WidthAndHeight,
            Content = new System.Windows.Controls.Border { Child = cancel, Background = Icons.Panel, CornerRadius = new CornerRadius(21) }
        };
        using var token = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        cancel.Click += (_, _) => window.Close();
        window.KeyDown += (_, e) => { if (e.Key == Key.Escape) window.Close(); };
        window.Closed += (_, _) => token.Cancel();
        Output.Place(window, request.Bounds);
        window.Show();
        try
        {
            for (int i = request.Delay; i > 0; i--)
            {
                cancel.Content = $"{i} s    ·    Cancel   ×";
                await Task.Delay(1000, token.Token);
            }
            return true;
        }
        catch (OperationCanceledException) { return false; }
        finally { if (window.IsVisible) window.Close(); }
    }

    private async Task SaveScreenshotAsync(BitmapSource image, CaptureRect area)
    {
        var path = prefs.ClipboardOnly ? null : Output.NewPath(false, prefs);
        bool copied = await Output.SaveAndCopyAsync(image, path);
        if (!copied && path == null) throw new InvalidOperationException("The clipboard is busy. No file was saved. Try capturing again.");
        ShowToast(path, image, copied, area);
    }

    private static async Task<BitmapSource> CaptureWindowAsync(WindowInfo window, bool pointer)
    {
        var target = DesktopCapture.GetWindows().FirstOrDefault(w => w.Handle == window.Handle)
            ?? throw new InvalidOperationException("The selected window is no longer available.");
        var task = Task.Run(() => DesktopCapture.TryCaptureWindow(target, out var result, pointer) ? result : null);
        return await task.WaitAsync(TimeSpan.FromSeconds(2))
            ?? throw new InvalidOperationException("This window could not be captured. Use Selection instead.");
    }

    private async Task FinishRecordingAsync(bool showToast = true)
    {
        if (recorder == null || stopping) return;
        stopping = true; busy = true;
        var current = recorder;
        try
        {
            await current.StopAsync();
            if (showToast && recordingPath != null) ShowToast(recordingPath, null, false, recordingArea);
        }
        catch (Exception ex) { Report(ex); }
        finally
        {
            current.Dispose(); recorder = null; indicator?.Close(); indicator = null;
            stopping = false; busy = false; ExitIfIdle();
        }
    }

    private void ShowToast(string? path, BitmapSource? image, bool copied, CaptureRect area)
    {
        var toast = new CaptureToast(path, image, copied);
        Output.Place(toast, area);
        toast.Closed += (_, _) => ExitIfIdle(); toast.Show();
    }

    private async void DirectCapture(bool window, bool repeat = false)
    {
        if (busy || overlay != null || recorder != null) return;
        busy = true;
        try
        {
            nint active = DesktopCapture.GetForegroundWindow();
            await DismissToastsAsync();
            var target = window ? DesktopCapture.GetWindows().FirstOrDefault(w => w.Handle == active) : null;
            var desktop = DesktopCapture.GetVirtualBounds();
            if ((window && target == null) || (repeat && prefs.RestoreArea(DesktopCapture.GetDisplays(), desktop) == null))
            {
                busy = false;
                OpenCapture(false, selectArea: repeat);
                return;
            }
            var area = target?.Bounds ?? (repeat ? prefs.Area!.Value : desktop);
            var image = target == null ? DesktopCapture.Capture(area, prefs.Pointer)
                : await CaptureWindowAsync(target, prefs.Pointer);
            await SaveScreenshotAsync(image, area);
        }
        catch (Exception ex) { Report(ex); }
        finally { busy = false; ExitIfIdle(); }
    }

    private async Task DismissToastsAsync()
    {
        var toasts = Windows.OfType<CaptureToast>().ToArray();
        foreach (var toast in toasts) toast.Close();
        if (toasts.Length > 0) await Task.Delay(100);
    }

    private nint MessageHook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg != 0x0312) return 0;
        handled = true;
        switch ((int)wParam)
        {
            case 0: case 1: OpenCapture(); break;
            case 5: DirectCapture(false, repeat: true); break;
            case 2: DirectCapture(true); break;
            case 3: DirectCapture(false); break;
            case 4: if (recorder != null) _ = FinishRecordingAsync(); else OpenCapture(true); break;
        }
        return 0;
    }

    private void ExitIfIdle()
    {
        if (!resident && !busy && recorder == null && overlay == null && !Windows.OfType<CaptureToast>().Any()) Shutdown();
    }

    private void Report(Exception ex)
    {
        Log(ex.ToString());
        MessageBox.Show(ex.Message, "Snap — Could not complete capture", MessageBoxButton.OK, MessageBoxImage.Warning);
        ExitIfIdle();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        lifetime.Cancel(); lifetime.Dispose();
        if (messages != null) { UnregisterShortcuts(); messages.Dispose(); }
        tray?.Dispose(); recorder?.Dispose(); mutex?.Dispose(); base.OnExit(e);
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hwnd, int id);
}
