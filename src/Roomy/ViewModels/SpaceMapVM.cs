using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Roomy.Core;
using Roomy.Localization;

namespace Roomy.ViewModels;

public sealed class SpaceMapVM : ObservableObject
{
    readonly MainVM _main;
    SpaceNode? _root, _current;
    DriveVM? _drive, _mapped; // _mapped: the drive the map on screen belongs to
    long _unseen;

    public SpaceMapVM(MainVM main)
    {
        _main = main;
        ScanCommand = new RelayCommand(() => _ = ScanAsync());
        SelectDriveCommand = new RelayCommand<DriveVM>(d =>
        {
            if (d is null || IsScanning) return;
            Select(d);
            _ = ScanAsync();
        });
        UpCommand = new RelayCommand(() => { if (_current?.Parent is { } p) Navigate(p); });
        OpenCurrentCommand = new RelayCommand(() => { if (CurrentPath is { } p) Shell.Open(p); });
        CopyCurrentCommand = new RelayCommand(() => { if (CurrentPath is { } p) CopyPath(p); });
        ExportCommand = new RelayCommand(Export);
        ToggleGuideCommand = new RelayCommand(() => IsGuideOpen = !IsGuideOpen);
    }

    /// <summary>The real folder behind the current view (the drive root when at the top).</summary>
    string? CurrentPath => _current is null ? null : _current.Parent is null ? _drive?.Root : _current.FullPath;

    void CopyPath(string path)
    {
        try { Clipboard.SetText(path); _main.ShowToast(S.PathCopied); }
        catch { }
    }

    void Export()
    {
        if (_root is null || _drive is null) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"roomy-space-report-{_drive.Letter.TrimEnd(':')}-{DateTime.Now:yyyy-MM-dd}.txt",
            DefaultExt = ".txt",
            Filter = "Text file (*.txt)|*.txt",
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var text = SpaceReport.Build(_root, _drive.Root, BigFiles.Select(b => b.Model), _drive.Total, _drive.Free,
                DateTime.Now, S.ReportTitle, S.ReportFolders, S.ReportFiles);
            File.WriteAllText(dialog.FileName, text);
            _main.ShowToast(S.ReportSaved);
            Shell.Reveal(dialog.FileName);
        }
        catch (Exception ex)
        {
            _main.ShowToast(S.CantSaveReport + ex.Message);
        }
    }

    public ObservableCollection<DriveVM> Drives => _main.Drives;
    public ObservableCollection<SpaceRowVM> Rows { get; } = [];
    public ObservableCollection<CrumbVM> Crumbs { get; } = [];
    public ObservableCollection<BigFileVM> BigFiles { get; } = [];
    public ObservableCollection<GrowthVM> Grew { get; } = [];

    /// <summary>The drive check: what the big things on this drive are, and what to do about them.</summary>
    public ObservableCollection<FindingVM> Findings { get; } = [];

    bool _guideOpen;
    /// <summary>The step-by-step guide above the list.</summary>
    public bool IsGuideOpen
    {
        get => _guideOpen;
        set { if (Set(ref _guideOpen, value)) Raise(nameof(GuideGlyph)); }
    }
    public string GuideGlyph => IsGuideOpen ? G.ChevronUp : G.ChevronDown;
    public ICommand ToggleGuideCommand { get; }

    string _checkSummary = "";
    public string CheckSummary { get => _checkSummary; private set => Set(ref _checkSummary, value); }

    string _grewText = "";
    /// <summary>One line above the list: the total change since the earlier scan, or why there's nothing to compare yet.</summary>
    public string GrewText { get => _grewText; private set => Set(ref _grewText, value); }

    bool _scanning;
    public bool IsScanning
    {
        get => _scanning;
        private set { if (Set(ref _scanning, value)) Raise(nameof(ShowEmpty)); }
    }

    bool _hasData;
    public bool HasData
    {
        get => _hasData;
        private set
        {
            if (!Set(ref _hasData, value)) return;
            Raise(nameof(ShowEmpty));
            Raise(nameof(ScanButtonText));
        }
    }

    public bool ShowEmpty => !IsScanning && !HasData;
    public string ScanButtonText => HasData ? S.Rescan : S.Scan;

    string _progress = "";
    public string ProgressText { get => _progress; private set => Set(ref _progress, value); }

    string _currentSize = "";
    public string CurrentSizeText { get => _currentSize; private set => Set(ref _currentSize, value); }

    public bool CanGoUp => _current?.Parent != null;

    public ICommand ScanCommand { get; }
    public ICommand SelectDriveCommand { get; }
    public ICommand UpCommand { get; }
    public ICommand OpenCurrentCommand { get; }
    public ICommand CopyCurrentCommand { get; }
    public ICommand ExportCommand { get; }

    void Select(DriveVM d)
    {
        foreach (var x in Drives) x.IsSpaceSelected = x == d;
        _drive = d;
    }

    public void EnsureScanned()
    {
        if (!HasData && !IsScanning) _ = ScanAsync();
    }

    async Task ScanAsync()
    {
        if (IsScanning) return;
        var drive = _drive ?? _main.SystemDrive;
        if (drive is null) return;
        Select(drive);
        IsScanning = true;
        HasData = false;
        ProgressText = S.Starting;
        try
        {
            IReadOnlyList<BigFile> big;
            SpaceNode root;
            GrowthReport? growth;
            IReadOnlyList<Finding> findings;
            if (_main.IsDemo)
            {
                for (int i = 1; i <= 12; i++)
                {
                    ProgressText = $"{i * 41_337:N0} {Loc.Files(i * 41_337)} · {Format.Bytes((long)(i * 18.9 * (1L << 30)))}";
                    await Task.Delay(110);
                }
                root = DemoData.SpaceTree();
                big = DemoData.BigFiles();
                growth = SpaceGrowth.Compare(root, DemoData.RootFiles, DemoData.EarlierScan());
                findings = DemoData.Check().Inspect(root, DemoData.RootFiles, big);
            }
            else
            {
                var scanner = new SpaceScanner();
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                timer.Tick += (_, _) => ProgressText = $"{scanner.Files:N0} {Loc.Files(scanner.Files)} · {Format.Bytes(scanner.Bytes)}";
                timer.Start();
                try { root = await Task.Run(() => scanner.Scan(drive.Root)); }
                finally { timer.Stop(); }
                big = scanner.BigFiles;
                growth = await Task.Run(() => CompareAndRemember(root, scanner.RootFiles, drive));
                findings = await Task.Run(() => DriveCheck.Default.Inspect(root, scanner.RootFiles, big));
            }

            root.Name = drive.Title;
            _root = root;
            _mapped = drive;
            _unseen = Math.Max(0, drive.Used - root.Size);
            BigFiles.Clear();
            foreach (var b in big) BigFiles.Add(new BigFileVM(b));
            ShowGrowth(growth);
            ShowFindings(findings);
            Navigate(root);
            HasData = true;
        }
        catch (Exception ex)
        {
            // A failed rescan keeps the previous map on screen: HasData is already false, so the
            // empty-state panel would otherwise sit on top of the stale rows and crumbs.
            if (_root is not null)
            {
                HasData = true;
                if (_mapped is not null) Select(_mapped); // the map on screen is still the previous drive's
            }
            _main.ShowToast(S.CantMapDrive + ex.Message);
        }
        finally
        {
            IsScanning = false;
        }
    }

    static GrowthReport? CompareAndRemember(SpaceNode root, IReadOnlyDictionary<string, long> rootFiles, DriveVM drive)
    {
        var history = new SpaceHistory(SpaceHistory.DefaultPath(drive.Root, Admin.IsElevated));
        var now = DateTimeOffset.Now;
        var before = history.Baseline(drive.Total, now);
        history.Add(SpaceGrowth.Capture(root, rootFiles, drive.Total, now));
        return before is null ? null : SpaceGrowth.Compare(root, rootFiles, before);
    }

    void ShowGrowth(GrowthReport? growth)
    {
        Grew.Clear();
        if (growth is null)
        {
            GrewText = S.GrewFirstScan;
            return;
        }
        foreach (var g in growth.Items) Grew.Add(new GrowthVM(g, Navigate));
        var total = (growth.Total < 0 ? "−" : growth.Total > 0 ? "+" : "") + Format.Bytes(Math.Abs(growth.Total));
        GrewText = Loc.Format("GrewSince", total, Format.Ago(growth.Since.LocalDateTime));
        if (growth.Items.Count == 0) GrewText += " " + Loc.Format("GrewNothing", Format.Bytes(SpaceGrowth.MinGrowth));
    }

    void ShowFindings(IReadOnlyList<Finding> findings)
    {
        Findings.Clear();
        foreach (var f in findings) Findings.Add(new FindingVM(f, node => { Navigate(node); _main.IsSpaceTab = true; },
            _main.IsDemo ? DemoData.Look : FindingProbe.Look));
        var back = findings.Where(f => f.Verdict == Verdict.ComesBack).Sum(f => f.Bytes);
        CheckSummary = findings.Count == 0 ? S.CheckNothing
            : back > 0 ? Loc.Format("CheckSummary", Format.Bytes(back)) : S.CheckSummaryNone;
    }

    void Navigate(SpaceNode node)
    {
        _current = node;
        bool atRoot = node.Parent is null;
        long denominator = atRoot ? node.Size + _unseen : node.Size;

        var rows = new List<SpaceRowVM>();
        foreach (var child in node.Children.Where(c => c.Size > 0).Take(80))
        {
            var target = child;
            rows.Add(SpaceRowVM.Folder(target, denominator, () => Navigate(target), CopyPath));
        }
        if (node.FileBytes > 0)
        {
            var label = atRoot ? S.SystemFiles : Loc.Format("FilesInFolder", node.FileCount.ToString("N0"));
            rows.Add(SpaceRowVM.Files(label, node.FileBytes, denominator, atRoot ? _drive?.Root ?? node.FullPath : node.FullPath, CopyPath));
        }
        if (atRoot && _unseen > 1L << 30)
            rows.Add(SpaceRowVM.Locked(S.LockedSystemFiles, _unseen, denominator));

        rows.Sort((a, b) => b.Size.CompareTo(a.Size));
        long max = rows.Count > 0 ? rows[0].Size : 1;
        Rows.Clear();
        foreach (var r in rows)
        {
            r.SetScale(max);
            Rows.Add(r);
        }

        var chain = new List<SpaceNode>();
        for (var n = node; n != null; n = n.Parent) chain.Insert(0, n);
        Crumbs.Clear();
        for (int i = 0; i < chain.Count; i++)
        {
            var target = chain[i];
            Crumbs.Add(new CrumbVM(target.Name, i == 0, new RelayCommand(() => Navigate(target))));
        }

        CurrentSizeText = Format.Bytes(node.Size);
        Raise(nameof(CanGoUp));
    }
}

public sealed class SpaceRowVM : ObservableObject
{
    public string Name { get; init; } = "";
    public long Size { get; init; }
    public long ParentSize { get; init; }
    public string Glyph { get; init; } = G.Folder;
    public Brush GlyphBrush { get; init; } = Res.Brush("MutedBrush");
    public Brush BarBrush { get; init; } = Res.Brush("AccentGradient");
    public ICommand? OpenCommand { get; init; }
    public ICommand? RevealCommand { get; init; }
    public ICommand? CopyPathCommand { get; init; }
    public bool CanReveal => RevealCommand != null;
    public bool CanOpen => OpenCommand != null;
    public string SizeText => Format.Bytes(Size);
    public string PercentText => ParentSize > 0 ? $"{Size * 100.0 / ParentSize:0}%" : "";

    double _fraction;
    public GridLength BarWidth => new(Math.Max(_fraction, 0.006), GridUnitType.Star);
    public GridLength RestWidth => new(Math.Max(1 - _fraction, 0.0001), GridUnitType.Star);
    public void SetScale(long max) => _fraction = max > 0 ? (double)Size / max : 0;

    public static SpaceRowVM Folder(SpaceNode n, long parentSize, Action open, Action<string> copy) => new()
    {
        Name = n.Name, Size = n.Size, ParentSize = parentSize,
        Glyph = G.Folder, GlyphBrush = Res.Brush("Accent2Brush"),
        OpenCommand = n.Children.Count > 0 ? new RelayCommand(open) : null,
        RevealCommand = new RelayCommand(() => Shell.Reveal(n.FullPath)),
        CopyPathCommand = new RelayCommand(() => copy(n.FullPath)),
    };

    public static SpaceRowVM Files(string label, long size, long parentSize, string folder, Action<string> copy) => new()
    {
        Name = label, Size = size, ParentSize = parentSize,
        Glyph = G.Document, BarBrush = Res.Brush("MutedBrush"),
        RevealCommand = new RelayCommand(() => Shell.Open(folder)),
        CopyPathCommand = new RelayCommand(() => copy(folder)),
    };

    public static SpaceRowVM Locked(string label, long size, long parentSize) => new()
    {
        Name = label, Size = size, ParentSize = parentSize,
        Glyph = G.Shield, GlyphBrush = Res.Brush("FaintBrush"), BarBrush = Res.Brush("FaintBrush"),
    };
}

public sealed record CrumbVM(string Name, bool IsFirst, ICommand Command)
{
    public bool ShowSeparator => !IsFirst;
}

public sealed class GrowthVM
{
    public GrowthVM(Growth growth, Action<SpaceNode> navigate)
    {
        var name = Path.GetFileName(growth.FullPath);
        Name = growth.OwnFiles ? Loc.Format("GrewFilesIn", name) : name;
        Folder = Path.GetDirectoryName(growth.FullPath) ?? "";
        GrownText = "+" + Format.Bytes(growth.Bytes);
        if (growth.Node is { } node)
        {
            ShowCommand = new RelayCommand(() => navigate(node));
            Hint = S.ShowInMap;
        }
        else
        {
            ShowCommand = new RelayCommand(() => Shell.Reveal(growth.FullPath));
            Hint = S.ShowInExplorer;
        }
    }

    public string Name { get; }
    public string Folder { get; }
    public string GrownText { get; }
    public string Hint { get; }
    public string AccessibleName => $"{Name}, {GrownText}";
    public ICommand ShowCommand { get; }
}

public sealed class BigFileVM
{
    public BigFileVM(BigFile file)
    {
        Model = file;
        Name = Path.GetFileName(file.FullPath);
        Folder = Path.GetDirectoryName(file.FullPath) ?? "";
        SizeText = Format.Bytes(file.Size);
        // A virtual disk's folder says nothing useful; what it belongs to does.
        Hint = DiskLabel.Describe(file.FullPath) ?? Folder;
        RevealCommand = new RelayCommand(() => Shell.Reveal(file.FullPath));
    }

    public BigFile Model { get; }
    public string Name { get; }
    public string Folder { get; }
    public string Hint { get; }
    public string SizeText { get; }
    public ICommand RevealCommand { get; }
}
