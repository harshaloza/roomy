using System.Windows.Input;
using System.Windows.Media;
using Roomy.Core;
using Roomy.Localization;

namespace Roomy.ViewModels;

/// <summary>One line of the drive check: what it is, how big, and what you can do about it.</summary>
public sealed class FindingVM
{
    public FindingVM(Finding finding, Action<SpaceNode> showInMap)
    {
        Model = finding;
        RevealCommand = new RelayCommand(() => Shell.Reveal(finding.FullPath));
        if (finding.Node is { } node) ShowInMapCommand = new RelayCommand(() => showInMap(node));

        var why = Loc.Format("Why" + finding.Kind, finding.Detail);
        if (finding.Kind == FindingKind.SteamGame)
            why = (finding.Game?.LastPlayed is { } p ? Loc.Format("LastPlayed", Format.Ago(p)) : S.NeverPlayed) + ". " + why;
        Why = why;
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
