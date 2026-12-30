using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ShowMeHow;

enum Look { Windows, Light, Dark }

/// <summary>
/// What the person chose on the settings page. A missing or damaged file, or a value that makes no sense, means the default.
/// Live guides opened by someone else never use this.
/// </summary>
record Settings
{
    /// <summary>Empty means the normal folder.</summary>
    public string Folder { get; init; } = "";
    public Shortcut Shortcut { get; init; } = Shortcut.Default;
    public Look Look { get; init; }
    public MarkStyle Style { get; init; } = MarkStyle.Default;
    public bool LiveGuide { get; init; }

    public static string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ShowMeHow", "settings.json"); // tests use another
    static Settings? _current;
    public static Settings Current => _current ??= Load();

    public static string NormalFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ShowMeHow");
    public string GuideFolder => Folder == "" ? NormalFolder : Folder;

    /// <summary>Uses the new settings at once. Returns what went wrong if they could not be kept for next time.</summary>
    public static string? Change(Settings settings)
    {
        _current = settings;
        var temp = FilePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(new
            {
                settings.Folder, Shortcut = settings.Shortcut.ToString(), Look = settings.Look.ToString(), settings.LiveGuide,
                BoxColor = settings.Style.Color, BoxLine = settings.Style.Line.ToString(), BoxShape = settings.Style.Shape.ToString(), BoxArrow = settings.Style.Arrow.ToString(),
            }));
            File.Copy(temp, FilePath, true);
            File.Delete(temp);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
    }

    public static Settings Load()
    {
        Dictionary<string, object> d;
        try { d = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(FilePath)) as Dictionary<string, object> ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { d = new(); }

        string Text(string key) => d.TryGetValue(key, out var v) && v is string s ? s : "";
        T Choice<T>(string key, T normal) where T : struct => Enum.TryParse(Text(key), out T v) && Enum.IsDefined(typeof(T), v) ? v : normal;
        return new Settings
        {
            Folder = Text("Folder"),
            Shortcut = Shortcut.Parse(Text("Shortcut")) ?? Shortcut.Default,
            Look = Choice("Look", Look.Windows),
            LiveGuide = d.TryGetValue("LiveGuide", out var live) && live is true,
            Style = new MarkStyle
            {
                Color = MarkStyle.IsColor(Text("BoxColor")) ? Text("BoxColor") : MarkStyle.Default.Color,
                Line = Choice("BoxLine", MarkStyle.Default.Line), Shape = Choice("BoxShape", MarkStyle.Default.Shape), Arrow = Choice("BoxArrow", MarkStyle.Default.Arrow),
            },
        };
    }

    /// <summary>Null if guides can be saved there, otherwise why not.</summary>
    public static string? FolderProblem(string folder)
    {
        try
        {
            if (!Path.IsPathRooted(folder)) return "Choose a full path, such as D:\\Guides.";
            if (!Directory.Exists(folder)) return "That folder does not exist.";
            var probe = Path.Combine(folder, "showmehow-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return $"Guides cannot be saved there. {e.Message}"; }
    }
}

/// <summary>A key combination such as Ctrl+Alt+R.</summary>
record Shortcut(bool Ctrl, bool Alt, bool Shift, Keys Key)
{
    public static readonly Shortcut Default = new(true, true, false, Keys.R);

    /// <summary>Null if it can be used. Combinations like Ctrl+C are refused, because they would stop working everywhere else.</summary>
    public string? Problem
    {
        get
        {
            bool function = Key is >= Keys.F1 and <= Keys.F24, plain = Key is >= Keys.A and <= Keys.Z or >= Keys.D0 and <= Keys.D9;
            if (!function && !plain) return "Use a letter, a number or a function key.";
            if (!Ctrl && !Alt) return "Include Ctrl or Alt.";
            if (Key == Keys.F4) return "Windows uses F4 to close windows.";
            if (plain && (Ctrl ? 1 : 0) + (Alt ? 1 : 0) + (Shift ? 1 : 0) < 2) return "Use two of Ctrl, Alt and Shift, so shortcuts like Ctrl+C keep working.";
            return null;
        }
    }

    /// <summary>In the form Windows wants, without repeating while held.</summary>
    public uint Modifiers => (Alt ? 1u : 0) | (Ctrl ? 2u : 0) | (Shift ? 4u : 0) | 0x4000;

    public override string ToString() => (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + (Key is >= Keys.D0 and <= Keys.D9 ? ((char)Key).ToString() : Key.ToString());

    public static Shortcut? Parse(string text)
    {
        var parts = text.Split('+');
        var last = parts[parts.Length - 1];
        if (last.Length == 1 && char.IsDigit(last[0])) last = "D" + last;
        if (!Enum.TryParse(last, out Keys key)) return null;
        var found = new Shortcut(parts.Contains("Ctrl"), parts.Contains("Alt"), parts.Contains("Shift"), key);
        return found.Problem == null ? found : null;
    }
}

/// <summary>Starting with Windows. Uses the same registry entry as the installer, so uninstalling removes it.</summary>
static class Startup
{
    public static string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; // tests use others
    const string Name = "ShowMeHow";

    public static bool IsOn
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue(Name) != null; }
    }

    /// <summary>True when the person switched it off in Windows' own Startup settings, which wins over ours.</summary>
    public static bool BlockedByWindows
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey); return key?.GetValue(Name) is byte[] { Length: > 0 } state && (state[0] & 1) == 1; }
    }

    public static void Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue(Name, $"\"{Package.ThisExe}\" --quiet");
        else key.DeleteValue(Name, false);
    }
}
