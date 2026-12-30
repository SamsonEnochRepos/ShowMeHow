using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace ShowMeHow;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args is [] or ["--quiet"]) return RunWindowed(quiet: args.Length > 0);

        if (!Console.IsOutputRedirected) Native.AttachConsole(-1); // windowed programs have no console of their own
        try { Console.OutputEncoding = new System.Text.UTF8Encoding(false); } catch (IOException) { }
        Finder.Prepare();
        switch (args[0])
        {
            case "record" when args.Length is 2 or 3:
                int clicks = args.Length == 3 && int.TryParse(args[2], out var n) && n > 0 ? n : 5;
                Console.WriteLine($"Recording your next {clicks} clicks. Typing is not recorded, except searches and addresses in a browser, and a command in the Run box.");
                Recorder.Record(clicks).Save(args[1]);
                Console.WriteLine($"Saved {args[1]}. Button and window names are in it, so read it before sharing.");
                return 0;
            case "play" when args.Length == 2:
                try { Console.WriteLine(Player.Play(Guide.Load(args[1])) ? "Finished." : "Stopped."); return 0; }
                catch (Exception e) when (e is IOException or InvalidDataException) { Console.WriteLine(e.Message); return 1; }
            case "apptest" when args.Length >= 6:
                var rest = new string[args.Length - 6];
                Array.Copy(args, 6, rest, 0, rest.Length);
                return AppTest.Run(args[1], args[2], args[3], args[4] == "names", args[5], rest);
            case "selftest":
                return args.Length == 1 ? SelfTest.Run(null)
                    : args[1] == "--files" ? FileTest.Run(args.Length > 2 ? args[2] : null)
                    : args[1] == "--no-mouse" ? SelfTest.RunWithoutMouse()
                    : args[1] == "--start" && args.Length > 2 ? SelfTest.RunStart(args[2])
                    : args[1] == "--web" && args.Length > 2 ? WebTest.Run(args[2])
                    : args[1] == "--window" && args.Length > 2 ? WindowTest.Run(args[2])
                    : args[1] == "--edit" && args.Length > 2 ? WindowTest.RunEdit(args[2])
                    : args[1] == "--arrow" && args.Length > 2 ? SelfTest.RunArrow(args[2])
                    : SelfTest.Run(args[1]);
            default:
                Console.WriteLine("ShowMeHow                                start the app\nShowMeHow record <file.guide.json> [clicks]\nShowMeHow play <file.guide.json>\nShowMeHow selftest [--files [folder] | --no-mouse | --arrow <screenshot folder> | --start <folder> | --web <folder> | --window <folder> | --edit <folder>]\nShowMeHow apptest <process> <window title text> <button that opens a menu, or -> <names|counts> <exe> [args]");
                return 1;
        }
    }

    static int RunWindowed(bool quiet)
    {
        if (Package.StepsBesideExe is { } steps)
        {
            try { Player.PlayForReceiver(Guide.Load(steps)); return 0; }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return Tell($"This guide could not be opened.\n\n{e.Message}\n\nAsk the person who sent it for a new copy, or follow the pictures in the PDF."); }
        }
        if (Package.OpenedInsideZip(Package.ThisExe))
            return Tell("Please extract the zip first.\n\nClose this message, right-click the downloaded zip, choose \"Extract All\", then open the same program in the new folder.");

        using var single = new Mutex(true, "ShowMeHow.Tray", out bool first);
        if (!first) return Tell($"ShowMeHow is already running. Look for its icon near the clock, or press {Settings.Current.Shortcut} to record.");
        using var app = new TrayApp(quiet);
        Application.Run(app);
        return 0;
    }

    static int Tell(string text)
    {
        MessageBox.Show(text, "ShowMeHow", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return 1;
    }
}
