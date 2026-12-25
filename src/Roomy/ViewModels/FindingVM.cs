using System.Windows.Input;
using System.Windows.Media;
using Roomy.Core;
using Roomy.Localization;

namespace Roomy.ViewModels;

/// <summary>One line of the drive check: what it is, how big, and what you can do about it.</summary>
public sealed class FindingVM : ObservableObject
{
    readonly Func<Finding, Facts> _look;

    public FindingVM(Finding finding, Action<SpaceNode> showInMap, Func<Finding, Facts> look)
    {
        Model = finding;
        _look = look;
        ToggleCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        RevealCommand = new RelayCommand(() => Shell.Reveal(finding.FullPath));
        if (finding.Node is { } node) ShowInMapCommand = new RelayCommand(() => showInMap(node));

        var why = Loc.Format("Why" + finding.Kind, finding.Detail);
        if (finding.Kind == FindingKind.SteamGame)
            why = (finding.Game?.LastPlayed is { } p ? Loc.Format("LastPlayed", Format.Ago(p)) : S.NeverPlayed) + ". " + why;
        Why = why;
        How = Loc.Format("How" + finding.Kind, finding.Detail);
        Undo = Loc.Format("Undo" + finding.Kind, finding.Detail);
    }

    /// <summary>How to clear it without breaking anything, or what to do instead when it has to stay.</summary>
    public string How { get; }
    /// <summary>What to do when it's already gone and shouldn't be.</summary>
    public string Undo { get; }
    public ICommand ToggleCommand { get; }

    bool _expanded;
    public bool IsExpanded
    {
        get => _expanded;
        set
        {
            if (!Set(ref _expanded, value)) return;
            Raise(nameof(ChevronGlyph));
            // Look again every time: what's running, and what changed, may be different now.
            if (value && ShowFacts) _ = LookAsync();
        }
    }
    public string ChevronGlyph => IsExpanded ? G.ChevronUp : G.ChevronDown;

    /// <summary>Things that must stay need no checks before deleting them.</summary>
    public bool ShowFacts => Model.Verdict != Verdict.Keep && Model.Node != null;

    IReadOnlyList<FactVM> _facts = [];
    public IReadOnlyList<FactVM> Facts { get => _facts; private set => Set(ref _facts, value); }

    async Task LookAsync()
    {
        Facts = [new(S.FactChecking)];
        try { Facts = Describe(await Task.Run(() => _look(Model))); }
        catch { Facts = [new(S.FactPartly, true)]; }
    }

    static List<FactVM> Describe(Facts f)
    {
        static string Names(IReadOnlyList<string> all) => string.Join(", ", all.Take(3)) + (all.Count > 3 ? ", …" : "");
        var list = new List<FactVM>();
        if (f.Keys.Count > 0) list.Add(new(Loc.Format("FactKeys", Names(f.Keys)), true));
        if (f.Finished.Count > 0) list.Add(new(Loc.Format("FactFinished", Names(f.Finished)), true));
        list.Add(f.Running.Count > 0 ? new(Loc.Format("FactRunning", Names(f.Running)), true) : new(S.FactNotRunning));
        if (f.LastChanged is { } when) list.Add(when > DateTime.Now.AddDays(-1) ? new(S.FactChangedToday, true) : new(Loc.Format("FactChanged", Format.Ago(when))));
        if (f.Uninstaller is { } u) list.Add(new(Loc.Format("FactUninstaller", u)));
        if (!f.Complete) list.Add(new(S.FactPartly, true));
        return list;
    }

    public Finding Model { get; }
    public string Title => Model.Title;
    public string Path => Model.FullPath;
    public string Why { get; }
    public string SizeText => Format.Bytes(Model.Bytes);
    public string AccessibleName => $"{Title}, {SizeText}, {BadgeText}";
    public ICommand RevealCommand { get; }
    public ICommand? ShowInMapCommand { get; }
    public bool CanShowInMap => ShowInMapCommand != null;

    public string BadgeText => Model.Verdict switch
    {
        Verdict.ComesBack => S.BadgeComesBack,
        Verdict.Keep => S.BadgeKeep,
        _ => S.BadgeYourCall,
    };
    string Tone => Model.Verdict switch { Verdict.ComesBack => "Accent", Verdict.Keep => "Muted", _ => "Warn" };
    public Brush BadgeBg => Res.Brush(Tone + "SoftBrush");
    public Brush BadgeFg => Res.Brush(Tone + "Brush");
}

/// <summary>One thing the closer look found. A warning is something to deal with before deleting.</summary>
public sealed record FactVM(string Text, bool Warn = false)
{
    public string Glyph => Warn ? "\uE7BA" : G.Check;
    public Brush GlyphBrush => Res.Brush(Warn ? "WarnBrush" : "AccentBrush");
}
