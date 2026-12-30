using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace ShowMeHow;

/// <summary>What the settings page needs from the tray app.</summary>
interface IShortcutOwner
{
    /// <summary>False if another program already uses it. The old one then keeps working.</summary>
    bool UseShortcut(Shortcut shortcut);
    /// <summary>Switches the shortcut off while a new one is typed, so typing the old one does not start a recording.</summary>
    void PauseShortcut(bool pause);
    bool ShortcutWorks { get; }
    void StartRecording();
}

/// <summary>Opened from the tray icon. Every change is kept at once.</summary>
sealed partial class SettingsWindow : Window
{
    readonly IShortcutOwner _tray;

    internal SettingsWindow(IShortcutOwner tray)
    {
        _tray = tray;
        InitializeComponent();
        Theme.Follow(this);
        var s = Settings.Current;
        var v = typeof(SettingsWindow).Assembly.GetName().Version;
        Version.Text = $"Version {v.Major}.{v.Minor}.{v.Build}";
        (s.Look switch { Look.Light => LookLight, Look.Dark => LookDark, _ => LookWindows }).IsChecked = true;
        Box.Value = s.Style;
        Box.Changed += style => Keep(Settings.Current with { Style = style });
        Live.IsChecked = s.LiveGuide;
        ShowStartup();
        ShowFolder();
        ShowKeys();
        Activated += (_, _) => ShowStartup(); // it may have been changed in Windows' settings
        Closed += (_, _) => _tray.PauseShortcut(false);
    }

    void Keep(Settings settings) => Status.Text = Settings.Change(settings) is { } problem ? $"This works now, but could not be saved for next time. {problem}" : "Saved.";

    void RecordClicked(object sender, RoutedEventArgs e)
    {
        Close(); // so it is not in the pictures
        _tray.StartRecording();
    }

    // --- Starting with Windows

    void ShowStartup()
    {
        bool on = Startup.IsOn, blocked = on && Startup.BlockedByWindows;
        StartWithWindows.IsChecked = on && !blocked;
        StartWithWindows.IsEnabled = !blocked;
        StartupHint.Text = blocked ? "This was switched off in Windows' own Startup settings, so it has to be switched on there." : "Waits quietly near the clock, so the recording shortcut is always ready.";
        StartupLink.Visibility = blocked ? Visibility.Visible : Visibility.Collapsed;
    }

    void StartupClicked(object sender, RoutedEventArgs e)
    {
        try { Startup.Set(StartWithWindows.IsChecked == true); Status.Text = "Saved."; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Status.Text = $"Windows did not allow this change. {ex.Message}"; }
        ShowStartup();
    }

    void OpenStartupSettings(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true })?.Dispose();

    // --- Folder

    void ShowFolder(string? problem = null)
    {
        Folder.Text = Settings.Current.GuideFolder;
        FolderReset.IsEnabled = Settings.Current.Folder != "";
        FolderHint.Text = problem ?? (Settings.Current.Folder != "" && !Directory.Exists(Settings.Current.Folder) ? "This folder cannot be found right now. If it is on another drive, connect it."
            : "Each guide gets its own folder in here. Guides you already saved are not moved.");
    }

    void BrowseFolder(object sender, RoutedEventArgs e)
    {
        if (FolderPicker.Pick(this, Settings.Current.GuideFolder) is { } folder) UseFolder(folder);
    }

    void UseFolder(string folder)
    {
        var problem = Settings.FolderProblem(folder);
        if (problem == null) Keep(Settings.Current with { Folder = string.Equals(folder, Settings.NormalFolder, StringComparison.OrdinalIgnoreCase) ? "" : folder });
        ShowFolder(problem);
    }

    void ResetFolder(object sender, RoutedEventArgs e)
    {
        Keep(Settings.Current with { Folder = "" });
        ShowFolder();
    }

    void OpenFolder(object sender, RoutedEventArgs e)
    {
        var settings = Settings.Current;
        try
        {
            if (settings.Folder == "") Directory.CreateDirectory(settings.GuideFolder); // the normal one appears with the first guide
            if (Directory.Exists(settings.GuideFolder)) Process.Start("explorer.exe", $"\"{settings.GuideFolder}\"")?.Dispose();
            ShowFolder();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowFolder($"This folder could not be opened. {ex.Message}"); }
    }

    // --- Shortcut

    void ShowKeys(string? problem = null)
    {
        var keys = Settings.Current.Shortcut;
        Keys.Text = keys.ToString();
        KeysHint.Text = problem ?? (_tray.ShortcutWorks ? "Starts and stops recording. Click the box, then press the new keys." : $"Another program already uses {keys}. Click the box and press different keys.");
        RecordHint.Text = _tray.ShortcutWorks ? $"Or press {keys} at any time. Press it again to stop." : "To stop, click the icon near the clock.";
    }

    void KeysFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        _tray.PauseShortcut(true);
        KeysHint.Text = "Press the new keys now, for example Ctrl+Shift+F9. Press Esc to keep the old ones.";
    }

    void KeysLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        _tray.PauseShortcut(false);
        ShowKeys(KeysHint.Tag as string);
        KeysHint.Tag = null;
    }

    void KeysPressed(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Tab) return; // Tab still leaves the box
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        if (key == Key.Escape) { Record.Focus(); return; }
        var held = Keyboard.Modifiers;
        TryKeys(new Shortcut(held.HasFlag(ModifierKeys.Control), held.HasFlag(ModifierKeys.Alt), held.HasFlag(ModifierKeys.Shift), (System.Windows.Forms.Keys)KeyInterop.VirtualKeyFromKey(key)));
    }

    void TryKeys(Shortcut shortcut)
    {
        if (shortcut.Problem is { } problem) { KeysHint.Text = $"{shortcut} cannot be used. {problem}"; return; }
        if (!_tray.UseShortcut(shortcut)) { KeysHint.Text = $"Another program already uses {shortcut}. Try different keys."; return; }
        Keep(Settings.Current with { Shortcut = shortcut });
        KeysHint.Tag = $"Saved. {shortcut} now starts and stops recording.";
        Record.Focus(); // leaving the box switches the new shortcut on
    }

    // --- The rest

    void LookClicked(object sender, RoutedEventArgs e)
    {
        Keep(Settings.Current with { Look = LookLight.IsChecked == true ? Look.Light : LookDark.IsChecked == true ? Look.Dark : Look.Windows });
        Theme.Refresh();
    }

    void LiveClicked(object sender, RoutedEventArgs e) => Keep(Settings.Current with { LiveGuide = Live.IsChecked == true });
}
