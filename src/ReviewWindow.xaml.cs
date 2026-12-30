using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using D = System.Drawing;

namespace ShowMeHow;

/// <summary>One step in the list.</summary>
sealed class StepCard : INotifyPropertyChanged
{
    public readonly Shot Shot;
    public readonly D.Rectangle Recorded;
    int _number;
    public event PropertyChangedEventHandler? PropertyChanged;

    public StepCard(Shot shot)
    {
        Shot = shot;
        Recorded = shot.Mark;
        PictureChanged();
    }

    public int Number { get => _number; set { _number = value; Tell(nameof(Number)); } }
    public string Text => Shot.Step.Instruction;
    public BitmapSource? Small { get; private set; }
    public Visibility NoteMark => Shot.Png == null ? Visibility.Visible : Visibility.Collapsed;

    public void WordsChanged() => Tell(nameof(Text));
    public void PictureChanged() { Small = Load(Shot.Png, 144); Tell(nameof(Small)); }
    void Tell(string property) => PropertyChanged?.Invoke(this, new(property));
    public override string ToString() => $"{Number}. {Text}"; // what a screen reader says

    public static BitmapSource? Load(byte[]? png, int width = 0)
    {
        if (png == null) return null;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = width;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze();
        return image;
    }
}

/// <summary>Check and fix a recording, then export it as a PDF and, if wanted, a live guide.</summary>
sealed partial class ReviewWindow : Window
{
    sealed record Before(StepCard Card, byte[]? Png, D.Rectangle Mark, MarkStyle Style);

    readonly ObservableCollection<StepCard> _cards;
    readonly Stack<(Before[] Cards, bool Nudge)> _undo = new();
    readonly bool _ready;
    bool _loading, _unsaved = true;
    string _exported = ""; // the steps inside the last live guide, to notice later edits
    Point? _pressed;

    /// <summary>Tests switch this off.</summary>
    public static bool OpensFolder = true;

    public ReviewWindow(List<Shot> shots)
    {
        InitializeComponent();
        Theme.Follow(this);
        _cards = new(shots.Select(s => new StepCard(s)));
        Steps.ItemsSource = _cards;
        Live.IsChecked = Settings.Current.LiveGuide;
        Look.Changed += style => Change(Current, c => c.Shot.Style = style);
        Board.Moved += (box, nudge) => Change(Current, c => c.Shot.Mark = box, nudge);
        Board.Covered += area => Change(Current, c => { c.Shot.Png = Pictures.Cover(c.Shot.Png!, area); c.PictureChanged(); });
        _ready = true;
        Renumber(0);
        LiveChanged(this, new());
        ShowTool();
    }

    StepCard? Current => Steps.SelectedItem as StepCard;
    List<Shot> Shots => _cards.Select(c => c.Shot).ToList();

    void Renumber(int select)
    {
        for (int i = 0; i < _cards.Count; i++) _cards[i].Number = i + 1;
        Count.Text = _cards.Count == 1 ? "1 step" : $"{_cards.Count} steps";
        Steps.SelectedIndex = Math.Min(select, _cards.Count - 1);
        if (Current != null) Steps.ScrollIntoView(Current);
        ShowStep();
    }

    void ShowStep()
    {
        _loading = true;
        var shot = Current?.Shot;
        Words.IsEnabled = shot != null;
        if (Words.Text != (shot?.Step.Instruction ?? ""))
        {
            Words.IsUndoEnabled = false; // so undo never brings back another step's words
            Words.Text = shot?.Step.Instruction ?? "";
            Words.IsUndoEnabled = true;
        }
        Look.Value = shot?.Style ?? Settings.Current.Style;
        Look.IsEnabled = ApplyAll.IsEnabled = shot?.Png != null;
        ResetBox.IsEnabled = shot?.Png != null && shot.Mark != Current!.Recorded;
        UndoButton.IsEnabled = _undo.Count > 0;
        Board.Show(StepCard.Load(shot?.Png), shot?.Mark ?? D.Rectangle.Empty, shot?.Style ?? MarkStyle.Default);
        _loading = false;
    }

    // --- Changing steps

    void StepChosen(object sender, SelectionChangedEventArgs e) { if (_ready) ShowStep(); }
    void TitleChanged(object sender, TextChangedEventArgs e) => _unsaved = true;

    void WordsChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready || _loading || Current is not { } card) return;
        card.Shot.Step = card.Shot.Step with { Text = Words.Text.Trim() };
        card.WordsChanged();
        _unsaved = true;
    }

    void Up(object sender, RoutedEventArgs e) => MoveTo(Steps.SelectedIndex - 1);
    void Down(object sender, RoutedEventArgs e) => MoveTo(Steps.SelectedIndex + 1);

    void MoveTo(int to)
    {
        int from = Steps.SelectedIndex;
        if (from < 0 || to < 0 || to >= _cards.Count || to == from) return;
        _cards.Move(from, to);
        _unsaved = true;
        Renumber(to);
    }

    void AddNote(object sender, RoutedEventArgs e)
    {
        int at = Steps.SelectedIndex + 1;
        _cards.Insert(at, new StepCard(new Shot { Step = Step.Unnamed(StepKind.Note, "Type your name") }));
        _unsaved = true;
        Renumber(at);
        Words.Focus();
        Words.SelectAll();
    }

    void DeleteStep(object sender, RoutedEventArgs e)
    {
        if (Current is not { } card) return;
        int at = Steps.SelectedIndex;
        _cards.Remove(card);
        _unsaved = true;
        Renumber(at);
    }

    void StepPressed(object sender, MouseButtonEventArgs e) => _pressed = CardAt(e.OriginalSource) == null ? null : e.GetPosition(Steps);

    void StepDragged(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _pressed is not { } start || Current is not { } card) return;
        var far = e.GetPosition(Steps) - start;
        if (Math.Abs(far.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(far.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pressed = null;
        DragDrop.DoDragDrop(Steps, new DataObject(typeof(StepCard), card), DragDropEffects.Move);
    }

    /// <summary>The step moves while it is dragged, so the person sees where it will land.</summary>
    void StepOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (e.Data.GetData(typeof(StepCard)) is not StepCard card || !_cards.Contains(card)) return;
        e.Effects = DragDropEffects.Move;
        double y = e.GetPosition(Steps).Y;
        var scroll = Descendant<ScrollViewer>(Steps);
        if (scroll != null)
        {
            if (y < 24) scroll.ScrollToVerticalOffset(scroll.VerticalOffset - 8);
            else if (y > Steps.ActualHeight - 24) scroll.ScrollToVerticalOffset(scroll.VerticalOffset + 8);
        }
        // Every card has the same height. The card under the mouse cannot be used: just after a move it is still the old one, and the step would jump back.
        if (Steps.ItemContainerGenerator.ContainerFromIndex(0) is not FrameworkElement { ActualHeight: > 0 } row) return;
        int to = Math.Max(0, Math.Min(_cards.Count - 1, (int)((y + (scroll?.VerticalOffset ?? 0)) / row.ActualHeight)));
        if (to == _cards.IndexOf(card)) return;
        Steps.SelectedItem = card;
        MoveTo(to);
    }

    /// <summary>After a quick drag, Windows may report only the drop and not the last movement.</summary>
    void StepDropped(object sender, DragEventArgs e) => StepOver(sender, e);

    static StepCard? CardAt(object source) => (source as FrameworkElement)?.DataContext as StepCard;

    static T? Descendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if ((child as T ?? Descendant<T>(child)) is { } found) return found;
        }
        return null;
    }

    // --- Changing pictures

    void Change(StepCard? card, Action<StepCard> change, bool nudge = false) { if (card?.Shot.Png != null) Change(new[] { card }, change, nudge); }

    void Change(StepCard[] cards, Action<StepCard> change, bool nudge = false)
    {
        // Holding an arrow key is one change to undo, not hundreds.
        bool same = nudge && _undo.Count > 0 && _undo.Peek() is { Nudge: true } last && last.Cards[0].Card == cards[0];
        if (!same) _undo.Push((cards.Select(c => new Before(c, c.Shot.Png, c.Shot.Mark, c.Shot.Style)).ToArray(), nudge));
        foreach (var card in cards) change(card);
        _unsaved = true;
        ShowStep();
    }

    void ApplyToAll(object sender, RoutedEventArgs e)
    {
        var style = Look.Value;
        var others = _cards.Where(c => c.Shot.Png != null && c.Shot.Style != style).ToArray();
        if (others.Length > 0) Change(others, c => c.Shot.Style = style);
        Status.Text = "Every step's box now has this look.";
    }

    void Reset(object sender, RoutedEventArgs e) => Change(Current, c => c.Shot.Mark = c.Recorded);

    void CanUndo(object sender, CanExecuteRoutedEventArgs e) => e.CanExecute = _undo.Count > 0;
    void Undo(object sender, ExecutedRoutedEventArgs e) => UndoLast();
    void UndoClicked(object sender, RoutedEventArgs e) => UndoLast();

    void UndoLast()
    {
        while (_undo.Count > 0)
        {
            var cards = _undo.Pop().Cards.Where(b => _cards.Contains(b.Card)).ToArray(); // deleted steps have nothing to undo
            foreach (var b in cards)
            {
                (b.Card.Shot.Png, b.Card.Shot.Mark, b.Card.Shot.Style) = (b.Png, b.Mark, b.Style);
                b.Card.PictureChanged();
            }
            if (cards.Length == 0) continue;
            _unsaved = true;
            if (!cards.Any(b => b.Card == Current)) Steps.SelectedItem = cards[0].Card;
            break;
        }
        ShowStep();
    }

    void ToolChanged(object sender, RoutedEventArgs e) { if (_ready) ShowTool(); }

    void ShowTool()
    {
        Board.Covering = CoverTool.IsChecked == true;
        Hint.Text = Board.Covering ? "Drag over anything private to black it out for good."
            : "Drag the box to move it, its handles to resize it, or an empty area to draw a new one. Live guides still point at the real button.";
    }

    // --- Exporting

    void LiveChanged(object sender, RoutedEventArgs e)
    {
        bool live = Live.IsChecked == true;
        LinkToggle.Visibility = live ? Visibility.Visible : Visibility.Collapsed;
        if (!live) ShowLink(false);
    }

    void ToggleLink(object sender, RoutedEventArgs e)
    {
        ShowLink(LinkRow.Visibility != Visibility.Visible);
        if (LinkRow.Visibility == Visibility.Visible) LinkBox.Focus();
    }

    /// <summary>Hiding the field also empties it, so a link that cannot be seen never reaches the PDF.</summary>
    void ShowLink(bool show)
    {
        LinkRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        LinkToggle.Content = show ? "Remove the download link" : "Add a download link";
        if (!show) LinkBox.Text = "";
    }

    string Heading => GuideTitle.Text.Trim() is { Length: > 0 } t ? t : "My guide";

    void ExportClicked(object sender, RoutedEventArgs e)
    {
        if (_cards.Count == 0) { Warn("Add at least one step first."); return; }
        var guide = new Guide(2, _cards.Select(c => c.Shot.Step).ToList()) { Title = Heading };
        bool live = Live.IsChecked == true;
        Uri? link = null;
        if (LinkBox.Text.Trim() != "")
        {
            link = Package.ParseLink(LinkBox.Text);
            if (link == null) { Warn("The link must start with https://"); return; }
            if (_exported != guide.ToJson() && !Ask("The steps have changed since the last live guide you exported here, so the one at your link may not match this PDF.\n\nExport anyway? Afterwards, upload the new folder again.")) return;
        }
        if (GuideFolder() is not { } root) return;

        var name = Package.SafeName(Heading);
        var folder = Path.Combine(root, name);
        var old = Package.Existing(folder, name);
        bool oldLive = old.Any(f => !f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        if (old.Count > 0 && !Ask($"This folder already has a guide with this title:\n{folder}\n\nReplace it?{(oldLive && !live ? " Its live guide will be removed, because \"Include live guide\" is not ticked." : "")}")) return;

        Cursor = Cursors.Wait;
        try
        {
            Package.Export(folder, name, path => PdfWriter.Write(path, Heading, Shots, link, live ? Package.ProgramName(name) : null), live ? guide : null);
            if (live) _exported = guide.ToJson();
            _unsaved = false;
            Status.Text = $"Saved in {folder}";
            if (OpensFolder) Process.Start("explorer.exe", $"/select,\"{Path.Combine(folder, Package.PdfName(name))}\"")?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Warn($"The guide could not be saved. If one of its files is open in another program, close it and try again.\n\n{ex.Message}");
        }
        finally { Cursor = null; }
    }

    /// <summary>Null if the chosen folder has gone, such as on an unplugged drive, and the person picked no other.</summary>
    string? GuideFolder()
    {
        var settings = Settings.Current;
        if (settings.Folder == "" || Directory.Exists(settings.Folder)) return settings.GuideFolder;
        if (!Ask($"The folder for your guides cannot be found:\n{settings.Folder}\n\nIf it is on another drive, connect it and choose No. Choose another folder now?")) return null;
        if (FolderPicker.Pick(this, Settings.NormalFolder) is not { } picked) return null;
        if (Settings.FolderProblem(picked) is { } problem) { Warn(problem); return null; }
        Settings.Change(settings with { Folder = picked });
        return picked;
    }

    void Warn(string text) => MessageBox.Show(this, text, "ShowMeHow", MessageBoxButton.OK, MessageBoxImage.Warning);
    bool Ask(string text) => MessageBox.Show(this, text, "ShowMeHow", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_unsaved && MessageBox.Show(this, "Close without exporting the latest changes?\n\nThis recording cannot be opened again.", "ShowMeHow", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) e.Cancel = true;
        base.OnClosing(e);
    }

    /// <summary>For tests: closes without asking.</summary>
    public void Discard() { _unsaved = false; Close(); }
}
