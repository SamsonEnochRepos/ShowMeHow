using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace ShowMeHow;

/// <summary>What we remember about one UI element. Labels only: never field values.</summary>
record ElementInfo(string Id, string Name, string Type, string Class)
{
    public static readonly ElementInfo None = new("", "", "", "");
}

/// <summary>Type means typing into Windows Search, the Run box, or a browser's address bar or search box, and pressing Enter.</summary>
enum StepKind { Click, DoubleClick, RightClick, Note, Type }

record Step(string Process, ElementInfo Window, string WindowProcess, ElementInfo Target, List<ElementInfo> Parents)
{
    public StepKind Kind { get; init; }

    /// <summary>What the person is told to do. Empty means use the standard wording.</summary>
    public string Text { get; init; } = "";

    /// <summary>The website the step is on, such as "youtube.com". Empty outside web pages.</summary>
    public string Site { get; init; } = "";

    /// <summary>False for notes and for clicks on something Windows could not name.</summary>
    public bool CanPoint => Kind != StepKind.Note && Target.Type != "";

    public string Instruction
    {
        get
        {
            if (Text != "") return Text;
            if (Kind == StepKind.Type) return "Type in the highlighted box, then press Enter";
            var verb = Kind switch { StepKind.DoubleClick => "Double-click", StepKind.RightClick => "Right-click", _ => "Click" };
            return Target.Name == "" ? $"{verb} the highlighted spot" : $"{verb} \"{Target.Name}\"";
        }
    }

    public static Step Unnamed(StepKind kind, string text = "") => new("", ElementInfo.None, "", ElementInfo.None, new()) { Kind = kind, Text = text };
}

record Guide(int Version, List<Step> Steps)
{
    public string Title { get; init; } = "";

    static JavaScriptSerializer Json => new() { MaxJsonLength = 20_000_000 };

    public void Save(string path) => File.WriteAllText(path, ToJson());

    /// <summary>One step per line, so a person can read it in Notepad.</summary>
    public string ToJson()
    {
        static object El(ElementInfo e) => new { e.Id, e.Name, e.Type, e.Class };
        var steps = Steps.Select(s => Json.Serialize(new
        {
            Kind = s.Kind.ToString(), s.Text, s.Site, s.Process, Window = El(s.Window), s.WindowProcess, Target = El(s.Target), Parents = s.Parents.Select(El),
        }));
        return $"{{\"Version\":{Version},\"Title\":{Json.Serialize(Title)},\"Steps\":[\n{string.Join(",\n", steps)}\n]}}\n";
    }

    /// <summary>Throws InvalidDataException for anything that is not a usable guide.</summary>
    public static Guide Load(string path)
    {
        try
        {
            var guide = Parse(Json.DeserializeObject(File.ReadAllText(path)));
            if (guide.Steps.Count > 0) return guide;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or InvalidCastException or KeyNotFoundException or NullReferenceException) { }
        throw new InvalidDataException("This guide file is empty or damaged.");
    }

    static Guide Parse(object json)
    {
        static string Text(Dictionary<string, object> d, string key) => d.TryGetValue(key, out var v) ? (string)v ?? "" : "";
        static ElementInfo El(object o)
        {
            var d = (Dictionary<string, object>)o;
            return new(Text(d, "Id"), Text(d, "Name"), Text(d, "Type"), Text(d, "Class"));
        }
        var root = (Dictionary<string, object>)json;
        if ((int)root["Version"] is not (1 or 2)) throw new InvalidDataException("This guide needs a newer version of ShowMeHow.");
        var steps = ((IEnumerable)root["Steps"]).Cast<Dictionary<string, object>>().Select(s =>
            new Step(Text(s, "Process"), El(s["Window"]), Text(s, "WindowProcess"), El(s["Target"]), ((IEnumerable)s["Parents"]).Cast<object>().Select(El).ToList())
            {
                Text = Text(s, "Text"),
                Site = Text(s, "Site"),
                Kind = Text(s, "Kind") is { Length: > 0 } kind ? (StepKind)Enum.Parse(typeof(StepKind), kind) : StepKind.Click, // version 1 only had clicks
            });
        return new Guide((int)root["Version"], steps.ToList()) { Title = Text(root, "Title") };
    }
}
