using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ShowMeHow;

/// <summary>
/// A live guide is an exact copy of this program, named after the guide, with a separate steps file beside it.
/// The program is never changed, because that would break its digital signature.
/// </summary>
static class Package
{
    public const string StepsFile = "steps.guide";

    public static string ThisExe => System.Reflection.Assembly.GetExecutingAssembly().Location;

    /// <summary>The steps file next to the running program, if this copy came from a live guide.</summary>
    public static string? StepsBesideExe =>
        Path.Combine(Path.GetDirectoryName(ThisExe)!, StepsFile) is var path && File.Exists(path) ? path : null;

    /// <summary>Opening the program inside a zip makes Windows copy it, alone, to a temporary "...zip..." folder.</summary>
    public static bool OpenedInsideZip(string exe) =>
        exe.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(exe)!.IndexOf(".zip", StringComparison.OrdinalIgnoreCase) >= 0;

    public static string PdfName(string name) => name + ".pdf";
    public static string ProgramName(string name) => name + ".exe";

    /// <summary>The files an earlier export left in this folder. Nothing else in it is ever touched.</summary>
    public static List<string> Existing(string folder, string name) =>
        new[] { PdfName(name), ProgramName(name), StepsFile }.Select(f => Path.Combine(folder, f)).Where(File.Exists).ToList();

    /// <summary>
    /// Fills a guide's folder with its PDF and, if wanted, its live guide. Without one, an older live guide is removed,
    /// so it never sits beside a PDF it does not match.
    /// </summary>
    public static void Export(string folder, string name, Action<string> writePdf, Guide? live)
    {
        bool made = !Directory.Exists(folder);
        Directory.CreateDirectory(folder);
        string At(string file) => Path.Combine(folder, file);
        var files = new List<string> { At(PdfName(name)) };
        if (live != null) { files.Add(At(ProgramName(name))); files.Add(At(StepsFile)); }
        try
        {
            // Everything is prepared, and checked to be replaceable, before anything old is touched.
            writePdf(files[0] + ".tmp");
            if (live != null)
            {
                File.Copy(ThisExe, files[1] + ".tmp", true);
                live.Save(files[2] + ".tmp");
            }
            var old = Existing(folder, name);
            foreach (var file in old) using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            foreach (var file in old) File.Delete(file);
            foreach (var file in files) File.Move(file + ".tmp", file);
        }
        finally
        {
            foreach (var file in files) File.Delete(file + ".tmp");
            if (made && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
    }

    /// <summary>Null means the link cannot be used. Only https, so the button cannot open files or programs.</summary>
    public static Uri? ParseLink(string text) => Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;

    public static string SafeName(string title)
    {
        var name = new string(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c).ToArray()).Trim(' ', '.');
        if (name.Length > 80) name = name.Substring(0, 80).Trim();
        return name == "" ? "My guide" : name;
    }
}
