using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace ShowMeHow;

/// <summary>Colours a window light, dark or high contrast, and keeps it that way when Windows or the setting changes.</summary>
static class Theme
{
    static readonly Dictionary<string, string> Light = new()
    {
        ["Bg"] = "#F4F4F6", ["Panel"] = "#FFFFFF", ["Field"] = "#FFFFFF", ["Hover"] = "#ECECF0", ["Selected"] = "#FFEDE0", ["Line"] = "#D9D9E0", ["Board"] = "#E4E4E9",
        ["Text"] = "#1C1D22", ["Muted"] = "#5D606B", ["Accent"] = "#C74A08", ["AccentHover"] = "#A93E06", ["OnAccent"] = "#FFFFFF", ["AccentText"] = "#B04207",
    };
    static readonly Dictionary<string, string> Dark = new()
    {
        ["Bg"] = "#1B1C21", ["Panel"] = "#25272D", ["Field"] = "#2D2F37", ["Hover"] = "#383B44", ["Selected"] = "#46301F", ["Line"] = "#3F424C", ["Board"] = "#141519",
        ["Text"] = "#F2F2F5", ["Muted"] = "#A9ACB8", ["Accent"] = "#FF8126", ["AccentHover"] = "#FF9A50", ["OnAccent"] = "#1C1006", ["AccentText"] = "#FF9A50",
    };

    static event Action? Changed;

    /// <summary>Call after the Look setting changes.</summary>
    public static void Refresh() => Changed?.Invoke();

    /// <summary>Call from a window's constructor, after its content is loaded.</summary>
    public static void Follow(Window window)
    {
        window.Icon = BitmapFrame.Create(typeof(Theme).Assembly.GetManifestResourceStream("ShowMeHow.ico")!, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "Bg");
        window.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Text");
        window.FontFamily = new FontFamily("Segoe UI");
        window.FontSize = 13.5;
        window.UseLayoutRounding = true;

        void Apply() => Colour(window);
        void WindowsChanged(object? s, UserPreferenceChangedEventArgs e) => window.Dispatcher.BeginInvoke(new Action(Apply));
        Apply();
        window.SourceInitialized += (_, _) => Apply();
        Changed += Apply;
        SystemEvents.UserPreferenceChanged += WindowsChanged;
        window.Closed += (_, _) =>
        {
            Changed -= Apply;
            SystemEvents.UserPreferenceChanged -= WindowsChanged;
        };
    }

    static bool WindowsIsDark
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return key?.GetValue("AppsUseLightTheme") is 0; }
    }

    static void Colour(Window window)
    {
        bool contrast = SystemParameters.HighContrast, dark = !contrast && (Settings.Current.Look == Look.Dark || Settings.Current.Look == Look.Windows && WindowsIsDark);
        foreach (var pair in dark ? Dark : Light)
        {
            var brush = contrast ? Contrast(pair.Key) : (SolidColorBrush)new BrushConverter().ConvertFromInvariantString(pair.Value)!;
            window.Resources[pair.Key] = brush;
        }
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero) Native.DarkTitleBar(handle, dark);
    }

    static SolidColorBrush Contrast(string key) => key switch
    {
        "Accent" or "AccentHover" => SystemColors.HighlightBrush,
        "OnAccent" => SystemColors.HighlightTextBrush,
        "Text" or "Muted" or "Line" => SystemColors.WindowTextBrush,
        "AccentText" => SystemColors.HotTrackBrush,
        _ => SystemColors.WindowBrush,
    };
}
