using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace ShowMeHow;

/// <summary>
/// A live guide is a zip with an exact copy of this program and a separate steps file.
/// The program is never changed, because that would break its digital signature.
/// </summary>
static class Package
{
    public const string StepsFile = "steps.guide", ExeFile = "ShowMeHow.exe";

    public static string ThisExe => System.Reflection.Assembly.GetExecutingAssembly().Location;

    /// <summary>The steps file next to the running program, if this copy came from a live guide.</summary>
    public static string? StepsBesideExe =>
        Path.Combine(Path.GetDirectoryName(ThisExe)!, StepsFile) is var path && File.Exists(path) ? path : null;

    /// <summary>Opening the program inside a zip makes Windows copy it, alone, to a temporary "...zip..." folder.</summary>
    public static bool OpenedInsideZip(string exe) =>
        exe.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(exe)!.IndexOf(".zip", StringComparison.OrdinalIgnoreCase) >= 0;

    public static void Create(string zipPath, Guide guide)
    {
        var temp = zipPath + ".tmp"; // so a failure never leaves a half-written guide behind
        try
        {
            using (var zip = new ZipArchive(File.Create(temp), ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(ThisExe, ExeFile);
                using var writer = new StreamWriter(zip.CreateEntry(StepsFile).Open());
                writer.Write(guide.ToJson());
            }
            File.Copy(temp, zipPath, true);
        }
        finally { File.Delete(temp); }
    }

    public static string SafeName(string title)
    {
        var name = new string(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c).ToArray()).Trim(' ', '.');
        if (name.Length > 80) name = name.Substring(0, 80).Trim();
        return name == "" ? "My guide" : name;
    }
}
