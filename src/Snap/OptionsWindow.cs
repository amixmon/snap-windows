using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Snap.Capture;

namespace Snap;

// Opened on demand. Capture stays one click away on the main overlay.
internal sealed class OptionsWindow : Window
{
    private readonly Preferences prefs;
    private readonly StackPanel rows = new();
    private readonly TextBlock heading = Label("", 17);
    private readonly TextBlock note = Label("", 12);
    private int editing = -1;
    private bool shortcuts;
    internal int Delay { get; private set; }
    internal AudioSource Audio { get; private set; }
    internal bool Markup { get; private set; }

    internal OptionsWindow(Preferences prefs, bool video, int delay, AudioSource audio, bool canCapture)
    {
        this.prefs = prefs;
        Delay = delay;
        Audio = audio;
        Title = "Snap options";
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        SizeToContent = SizeToContent.WidthAndHeight;
        var panel = new StackPanel { Width = 332 };
        var header = new Grid { Margin = new Thickness(8, 0, 0, 10) };
        heading.FontWeight = FontWeights.SemiBold;
        header.Children.Add(heading);
        var close = Icons.Button(Icons.Make("close", 17), "Close options (Esc)", 32, 32);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Click += (_, _) => Close();
        header.Children.Add(close);
        panel.Children.Add(header);
        panel.Children.Add(rows);
        note.Foreground = Icons.Muted;
        note.TextWrapping = TextWrapping.Wrap;
        note.Margin = new Thickness(8, 8, 8, 4);
        panel.Children.Add(note);
        Content = new Border { Background = Icons.Panel, Child = new ScrollViewer {
            Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 530 },
            CornerRadius = new CornerRadius(17), Padding = new Thickness(12) };
        BuildOptions();
        PreviewKeyDown += OnKey;
        Loaded += (_, _) => Icons.FadeIn(this);

        void BuildOptions()
        {
            heading.Text = video ? "Recording" : "Screenshot";
            if (!video)
            {
                var mark = Row("Annotate or redact", () => "Ctrl+E", () => { Markup = true; Close(); });
                mark.IsEnabled = canCapture;
                if (!canCapture) mark.Opacity = .4;
                Row("Clipboard only", () => prefs.ClipboardOnly ? "On" : "Off", () => prefs.ClipboardOnly = !prefs.ClipboardOnly);
            }
            else
            {
                Row("Video quality", () => prefs.Quality.ToString(),
                    () => prefs.Quality = (VideoQuality)(((int)prefs.Quality + 1) % 3));
                Row("Audio", () => Audio switch { AudioSource.SystemAudio => "System", AudioSource.Both => "Mic + system", _ => Audio.ToString() },
                    () => Audio = (AudioSource)(((int)Audio + 1) % 4));
            }
            Row("Delay this capture", () => Delay == 0 ? "Off" : $"{Delay} seconds",
                () => Delay = Delay switch { 0 => 3, 3 => 5, 5 => 10, _ => 0 });
            Separator();
            Folder(false);
            Folder(true);
            Separator();
            Row("Start in tray at login", () => Preferences.Startup ? "On" : "Off", () => Preferences.Startup = !Preferences.Startup);
            Row("Keyboard shortcuts", () => "›", () => { shortcuts = true; ShowShortcuts(); });
            note.Text = video ? "Audio and delay apply once. Click a value to change it." :
                "Click a value to change it. Press Esc to return to capture.";
        }

        void ShowShortcuts()
        {
            rows.Children.Clear();
            heading.Text = "Tray shortcuts";
            note.Text = "Choose a shortcut, then press a new combination. Shortcuts work while Snap is in the tray.";
            for (int i = 0; i < prefs.Keys.Length; i++)
            {
                int id = i;
                Row(Shortcut.Names[id], () => editing == id ? "Press keys…" : prefs.Keys[id].ToString(), () => {
                    editing = id;
                    ShowShortcuts();
                    note.Text = "Use Ctrl or Alt with a letter or number, or a function key. Esc cancels.";
                });
            }
            Separator();
            Row("Restore defaults", () => "", () => { editing = -1; prefs.Keys = Shortcut.Defaults(); ShowShortcuts(); });
            Row("Back to options", () => "‹", Back);
        }

        void Back()
        {
            editing = -1;
            shortcuts = false;
            rows.Children.Clear();
            BuildOptions();
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (editing >= 0) { editing = -1; ShowShortcuts(); }
                else if (shortcuts) Back();
                else Close();
                e.Handled = true;
            }
            else if (editing >= 0)
            {
                e.Handled = true;
                var key = new Shortcut(Keyboard.Modifiers, e.Key == Key.System ? e.SystemKey : e.Key);
                if (!key.Valid) return;
                if (prefs.Keys.Where((_, index) => index != editing).Contains(key))
                {
                    note.Text = "That shortcut is already used by Snap.";
                    return;
                }
                prefs.Keys[editing] = key;
                editing = -1;
                ShowShortcuts();
            }
        }
    }

    private void Folder(bool recording)
    {
        string? Current() => recording ? prefs.Videos : prefs.Pictures;
        void Set(string? path) { if (recording) prefs.Videos = path; else prefs.Pictures = path; }
        string label = recording ? "Save videos to" : "Save screenshots to";
        var reset = Icons.Button(Icons.Make("reset", 16), "Restore default folder", 34, 36);
        Row(label, () => Path.GetFileName(Current()) is { Length: > 0 } name ? name :
            Current() ?? (recording ? "Screencasts" : "Screenshots"), () => {
            var dialog = new OpenFolderDialog { Title = label, InitialDirectory = Output.Folder(recording, prefs) };
            if (dialog.ShowDialog(this) == true) Set(dialog.FolderName);
        }, 282, reset, () => Set(null));
    }

    private Button Row(string title, Func<string> value, Action change, int width = 324,
        Button? reset = null, Action? restore = null)
    {
        var grid = new Grid { Width = width - 16 };
        var text = Label(title);
        grid.Children.Add(text);
        var current = Label(value());
        current.Foreground = Icons.Accent;
        current.HorizontalAlignment = HorizontalAlignment.Right;
        current.MaxWidth = width - 162;
        current.TextTrimming = TextTrimming.CharacterEllipsis;
        grid.Children.Add(current);
        var button = Icons.Button(grid, title, width, 39);
        void Apply(Action action)
        {
            try { action(); current.Text = value(); }
            catch (Exception ex) { note.Text = ex.Message; }
        }
        button.Click += (_, _) => Apply(change);
        if (reset != null && restore != null)
        {
            reset.Click += (_, _) => Apply(restore);
            var group = new StackPanel { Orientation = Orientation.Horizontal };
            group.Children.Add(button);
            group.Children.Add(reset);
            rows.Children.Add(group);
        }
        else rows.Children.Add(button);
        return button;
    }

    private void Separator() => rows.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromRgb(62, 62, 65)),
        Margin = new Thickness(8, 6, 8, 6) });

    private static TextBlock Label(string value, double size = 13) =>
        new() { Text = value, FontSize = size, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
}
