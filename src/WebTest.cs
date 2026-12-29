using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace ShowMeHow;

/// <summary>
/// Records a search and some clicks on a small website served by this program, in Edge with an empty temporary profile.
/// Nothing is sent to the internet by the steps, and the person's own browser is not touched. Needs a US keyboard layout.
/// </summary>
static class WebTest
{
    const string Address = "localhost:8137";
    static IntPtr _window;

    static string Page(string path) => path switch
    {
        "/" or "/start" => Html("Practice home", """
            <form action="/results"><input type="search" name="q" aria-label="Search" style="width:400px;font-size:20px"><button aria-label="Go">&#128269;</button></form>
            <p><input aria-label="Message" id="message" style="width:400px;font-size:20px"></p>
            """),
        "/results" => Html("Practice results", """
            <ul><li style="padding:30px"><a href="/cats"><img alt="" width="300" height="120" style="background:teal"><br>All about cats</a></li></ul>
            """),
        "/cats" => Html("Practice cats", """<button style="padding:20px" onclick="document.title='Practice followed'">Follow</button>"""),
        "/done" => Html("Practice done", "<p>Done</p>"),
        _ => "",
    };

    static string Html(string title, string body) => $"<!doctype html><html lang=en><meta charset=utf-8><link rel=icon href='data:,'><title>{title}</title><body style='font:20px sans-serif;margin:60px'>{body}</body></html>";

    public static int Run(string folder)
    {
        Directory.CreateDirectory(folder);
        for (int i = 0; Native.IdleSeconds() < 4; i++)
        {
            if (i > 20) { Console.WriteLine("Test skipped: the PC is in use"); return 4; }
            Thread.Sleep(250);
        }
        var profile = Path.Combine(Path.GetTempPath(), "showmehow-web-" + Guid.NewGuid().ToString("N"));
        using var server = new HttpListener();
        server.Prefixes.Add($"http://{Address}/");
        server.Start();
        Task.Run(() => Serve(server));
        Native.GetCursorPos(out var mouse);
        Exception? failed = null;
        Rectangle picture = default, follow = default;
        using var recording = new Recording(pictures: true);
        var driver = Task.Run(() =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("msedge.exe", $"--user-data-dir=\"{profile}\" --no-first-run --no-default-browser-check --disable-sync --new-window http://{Address}/") { UseShellExecute = true })?.Dispose();
                WaitForPage("Practice home");
                Native.SetForegroundWindow(_window);
                Thread.Sleep(1200);

                Click(Find("Message"));
                Type("private\r"); // ordinary typing: must not be recorded
                Click(Find("Search"));
                Type("cats\r");
                WaitForPage("Practice results");
                picture = Find("All about cats", ControlType.Hyperlink);
                Click(picture);
                WaitForPage("Practice cats");
                follow = Find("Follow");
                Click(follow);
                WaitForPage("Practice followed");
                Press(0x11, (byte)'L');
                Thread.Sleep(400);
                Type(Address + "/done\r");
                WaitForPage("Practice done");
                Press(0x11, (byte)'L');
                Thread.Sleep(400);
                Type(Address + "/start\r"); // a full address, because Edge completes shorter ones by itself
                WaitForPage("Practice home");
                Click(Find("Search"));
                Type("dogs");
                Thread.Sleep(500);
                Click(Find("Go"));
                WaitForPage("Practice results");
                Thread.Sleep(500);
            }
            catch (Exception e) { failed = e; }
            finally { System.Windows.Forms.Application.Exit(); }
        });
        System.Windows.Forms.Application.Run();
        driver.Wait();
        var shots = recording.Stop().GetAwaiter().GetResult();
        try
        {
            for (int i = 0; i < shots.Count; i++)
            {
                Console.WriteLine($"  {i + 1}. {shots[i].Step.Instruction}   box {shots[i].Mark}");
                if (shots[i].Png is { } png) File.WriteAllBytes(Path.Combine(folder, $"step-{i + 1}.png"), png);
            }
            if (shots.Count > 0) PdfWriter.Write(Path.Combine(folder, "web.pdf"), "Searching the web", shots, null);
            if (failed != null) throw failed;
            var expected = new[]
            {
                "On localhost, click \"Message\"",
                "Click \"Search\"",
                "On localhost, search for \"cats\", then press Enter",
                "Click \"All about cats\"",
                "Click \"Follow\"",
                $"Type \"{Address}/done\" in the address bar, then press Enter",
                $"Type \"{Address}/start\" in the address bar, then press Enter",
                "Click \"Search\"",
                "On localhost, search for \"dogs\", then click \"Go\"",
            };
            bool words = shots.Select(s => s.Step.Instruction).SequenceEqual(expected);
            Console.WriteLine($"  {(words ? "ok    " : "FAILED")} every step has the right words, and other typing is left out");
            bool box = words && shots[4].Mark.Size == follow.Size && shots[3].Mark.Height > 60;
            Console.WriteLine($"  {(box ? "ok    " : "FAILED")} the boxes are around what was clicked");

            // The arrow part: the search box has to be found again, and Enter in it has to finish the step.
            Press(0x11, (byte)'L');
            Thread.Sleep(400);
            Type(Address + "/start\r"); // a full address, because Edge completes shorter ones by itself
            WaitForPage("Practice home");
            using var stop = new CancellationTokenSource(15000);
            bool pressed = false;
            bool finished = Player.Play(new Guide(2, new() { shots[2].Step }), stop.Token, (_, rect, _) =>
            {
                if (pressed) return;
                pressed = true;
                Click(rect);
                Type("cats\r");
            });
            Console.WriteLine($"  {(finished ? "ok    " : "FAILED")} a live guide points at the search box and moves on after Enter");
            return words && box && finished ? 0 : 1;
        }
        catch (Exception e) { Console.WriteLine($"Test stopped: {e.Message}"); return 3; }
        finally
        {
            if (_window != IntPtr.Zero) Native.PostMessage(_window, 0x10 /* close */, IntPtr.Zero, IntPtr.Zero);
            Native.SetCursorPos(mouse.X, mouse.Y);
            server.Stop();
            for (int i = 0; i < 20 && Directory.Exists(profile); i++)
            {
                Thread.Sleep(500);
                try { Directory.Delete(profile, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            if (Directory.Exists(profile)) Console.WriteLine($"  Could not delete the temporary browser profile {profile}");
        }
    }

    static void Serve(HttpListener server)
    {
        try
        {
            while (true)
            {
                var context = server.GetContext();
                var body = Encoding.UTF8.GetBytes(Page(context.Request.Url.AbsolutePath));
                context.Response.ContentType = "text/html";
                if (body.Length == 0) context.Response.StatusCode = 404;
                context.Response.Close(body, false);
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { } // stopped
    }

    static void WaitForPage(string title)
    {
        for (int i = 0; i < 60; i++)
        {
            for (var w = IntPtr.Zero; (w = Native.FindWindowEx(IntPtr.Zero, w, "Chrome_WidgetWin_1", null)) != IntPtr.Zero;)
            {
                var text = new StringBuilder(200);
                Native.GetWindowText(w, text, text.Capacity);
                if (!text.ToString().StartsWith(title) || _window != IntPtr.Zero && w != _window) continue;
                _window = w;
                Thread.Sleep(500);
                return;
            }
            Thread.Sleep(150);
        }
        throw new Exception($"\"{title}\" did not open");
    }

    static Rectangle Find(string name, ControlType? type = null)
    {
        var last = Rectangle.Empty;
        for (int i = 0; i < 20; i++)
        {
            foreach (AutomationElement e in AutomationElement.FromHandle(_window).FindAll(TreeScope.Descendants, new OrCondition(Finder.Clickable.Select(t => new PropertyCondition(AutomationElement.ControlTypeProperty, t)).ToArray<Condition>())))
                try
                {
                    var c = e.Current;
                    if (c.Name.Trim() != name || type != null && c.ControlType != type) continue;
                    var r = c.BoundingRectangle;
                    if (r.IsEmpty) continue;
                    var now = new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
                    if (now == last) return now; // a new window and its page move about at first
                    last = now;
                    break;
                }
                catch (Exception e2) when (Finder.WindowChanged(e2)) { }
            Thread.Sleep(200);
        }
        var seen = AutomationElement.FromHandle(_window).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.IsOffscreenProperty, false)).Cast<AutomationElement>().Select(e => $"{e.Current.ControlType.ProgrammaticName.Split('.').Last()} \"{e.Current.Name}\"");
        var front = Native.GetForegroundWindow() == _window ? "" : " (another window came to the front)";
        throw new Exception($"Test could not find {name}{front}. It saw: {string.Join(", ", seen)}");
    }

    static void Click(Rectangle r)
    {
        var p = new POINT { X = r.X + r.Width / 2, Y = r.Y + r.Height / 2 };
        if (Native.GetAncestor(Native.WindowFromPoint(p), 2) != _window) throw new Exception("another window is in the way");
        Native.SetCursorPos(p.X, p.Y);
        Thread.Sleep(350);
        Native.mouse_event(2, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(60);
        Native.mouse_event(4, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(400);
    }

    static void Press(params byte[] keys)
    {
        if (Native.GetForegroundWindow() != _window) throw new Exception("another window came to the front");
        foreach (var k in keys) Native.keybd_event(k, 0, 0, UIntPtr.Zero);
        Thread.Sleep(30);
        foreach (var k in keys.Reverse()) Native.keybd_event(k, 0, 2, UIntPtr.Zero);
    }

    static void Type(string text)
    {
        foreach (var c in text.ToUpperInvariant())
        {
            if (c == '\r') Thread.Sleep(150);
            if (c == ':') Press(0x10, 0xBA); else Press(c == '/' ? (byte)0xBF : (byte)c);
            Thread.Sleep(30);
        }
    }
}
