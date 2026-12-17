using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Snap.Capture;

namespace Snap;

internal sealed class Preferences
{
    private static readonly string FileName = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Snap", "settings.json");

    public CaptureRect? Area { get; set; }
    public string? Display { get; set; }
    public CaptureMode Mode { get; set; }
    public bool Recording { get; set; }
    public bool Pointer { get; set; }
    public bool ClipboardOnly { get; set; }
    public VideoQuality Quality { get; set; }
    public string? Pictures { get; set; }
    public string? Videos { get; set; }
    public Shortcut[] Keys { get; set; } = Shortcut.Defaults();

    internal static Preferences Load(string? path = null)
    {
        try
        {
            var p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path ?? FileName)) ?? new();
            if (!Enum.IsDefined(p.Mode)) p.Mode = CaptureMode.Selection;
            if (!Enum.IsDefined(p.Quality)) p.Quality = VideoQuality.Balanced;
            if (p.Keys == null || p.Keys.Length != Shortcut.Names.Length || p.Keys.Any(k => !k.Valid) ||
                p.Keys.Distinct().Count() != p.Keys.Length) p.Keys = Shortcut.Defaults();
            return p;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    internal void Save(string? path = null)
    {
        path ??= FileName;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this));
        File.Move(path + ".tmp", path, true);
    }

    internal Rect? RestoreArea(IReadOnlyList<DisplayInfo> displays, CaptureRect desktop)
    {
        if (Area is not { Width: > 0, Height: > 0 } a) return null;
        var r = new Rect(a.X, a.Y, a.Width, a.Height);
        var clipped = Rect.Intersect(r, new Rect(desktop.X, desktop.Y, desktop.Width, desktop.Height));
        if (clipped != r || !displays.Any(d => Rect.Intersect(r, new Rect(d.Bounds.X, d.Bounds.Y,
                d.Bounds.Width, d.Bounds.Height)) is { Width: > 0, Height: > 0 })) return null;
        return r;
    }

    // Only remove an entry pointing at this copy of Snap.
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static string StartupCommand => $"\"{Environment.ProcessPath}\" --background";
    internal static bool Startup
    {
        get => string.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\" + RunKey, "SnapCapture", null) as string,
            StartupCommand, StringComparison.OrdinalIgnoreCase);
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("SnapCapture", StartupCommand);
            else if (Startup) key.DeleteValue("SnapCapture", false);
        }
    }
}

internal readonly record struct Shortcut(ModifierKeys Mods, Key Key)
{
    internal static readonly string[] Names = { "Open Snap", "Active window", "Whole desktop", "Record / stop", "Repeat area" };
    internal static Shortcut[] Defaults() => new[] {
        new Shortcut(ModifierKeys.Control | ModifierKeys.Alt, Key.S),
        new Shortcut(ModifierKeys.Alt, Key.PrintScreen),
        new Shortcut(ModifierKeys.Shift, Key.PrintScreen),
        new Shortcut(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, Key.R),
        new Shortcut(ModifierKeys.Control | ModifierKeys.Alt, Key.D)
    };
    internal bool Valid => (Mods & ~(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift)) == 0 &&
        (Key == Key.PrintScreen && Mods != 0 || Key is >= Key.F1 and <= Key.F24 ||
         (Mods & (ModifierKeys.Control | ModifierKeys.Alt)) != 0 &&
            Key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9);
    public override string ToString() =>
        (Mods.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") +
        (Mods.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") +
        (Mods.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") +
        (Key == Key.PrintScreen ? "PrtSc" : Key is >= Key.D0 and <= Key.D9 ? Key.ToString()[1..] : Key.ToString());
}
