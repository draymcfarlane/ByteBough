using System.Globalization;
using ByteBough.Core.Explorer;
using ByteBough.Core.Formatting;
using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;

namespace ByteBough.App.ViewModels;

/// <summary>One row of Explorer's tree: expander, checkbox, name, label chip, size and share bar.</summary>
public sealed partial class TreeRowViewModel : ObservableObject
{
    /// <summary>Width of a full share bar, in pixels (the design's 60).</summary>
    public const double ShareMaxWidth = 60;
    private const double IndentPerLevel = 18;

    /// <summary>A folder that wasn't scanned has no known size.</summary>
    public const string NotScannedSize = "—";

    public const string HoldsNotScannedTip =
        "Holds a folder you chose never to scan, so it can't be selected as a whole. Open it to pick items inside.";

    public const string HoldsUnreadableTip =
        "Holds a folder ByteBough couldn't read, so it can't be selected as a whole. Open it to pick items inside.";

    private readonly ExplorerViewModel _owner;
    private bool _isUpdatingCheck;

    public TreeRowViewModel(TreeRow row, bool isRoot, ExplorerViewModel owner)
    {
        Row = row;
        IsRoot = isRoot;
        _owner = owner;
        Refresh();
    }

    public TreeRow Row { get; private set; }

    public ScanNode? Node => Row.Node;

    public bool IsRoot { get; }

    /// <summary>The scan root shows its full path ("C:\"); the summary row says how many it stands for.</summary>
    public string Name => Node switch
    {
        null => string.Create(CultureInfo.InvariantCulture, $"+ {CountFormat.Full(Row.HiddenCount)} smaller items"),
        _ when IsRoot => Node.FullPath,
        _ => Node.Name,
    };

    public Thickness Indent => new(Row.Depth * IndentPerLevel, 0, 0, 0);

    public string ExpanderGlyph => Row.IsExpanded ? "\uE70D" : "\uE76C"; // chevron down / right

    /// <summary>System rows, folders that weren't scanned and the space ByteBough couldn't read are dimmed.</summary>
    public double TextOpacity =>
        Node is { Label.Kind: LabelKind.System } or { Kind: NodeKind.UnreadableSpace } or { NotScanned: true } ? 0.6 : 1;

    public LabelKind ChipKind => Node?.Label.Kind ?? LabelKind.Unknown;

    public string ChipText => Node?.Label.Chip ?? "";

    /// <summary>The scan root and the summary row have no checkbox (ticking a whole scan isn't offered).</summary>
    public bool ShowCheckBox => !IsRoot && Node is not null;

    [ObservableProperty]
    public partial bool HasChildren { get; set; }

    [ObservableProperty]
    public partial bool HasNoChildren { get; set; }

    [ObservableProperty]
    public partial string SizeText { get; set; } = "";

    /// <summary>For a folder that wasn't scanned, why its size shows "—".</summary>
    [ObservableProperty]
    public partial string? SizeToolTip { get; set; }

    [ObservableProperty]
    public partial double ShareWidth { get; set; }

    [ObservableProperty]
    public partial bool? IsChecked { get; set; } = false;

    [ObservableProperty]
    public partial bool CanCheck { get; set; }

    /// <summary>Why the checkbox is disabled, or null when it isn't.</summary>
    [ObservableProperty]
    public partial string? CheckToolTip { get; set; }

    [RelayCommand]
    private void Toggle() => _owner.Toggle(this);

    /// <summary>Takes the row's new state after a toggle (expanded or not).</summary>
    public void Update(TreeRow row)
    {
        Row = row;
        OnPropertyChanged(nameof(ExpanderGlyph));
    }

    /// <summary>Re-reads the label, which Suggestions can change after the scan ("Likely version").</summary>
    public void RefreshLabel()
    {
        OnPropertyChanged(nameof(ChipKind));
        OnPropertyChanged(nameof(ChipText));
    }

    /// <summary>Re-reads sizes, which grow while a scan runs.</summary>
    public void Refresh()
    {
        var node = Node;
        long size = node?.SizeOnDisk ?? Row.HiddenSize;
        SizeText = node is { NotScanned: true } ? NotScannedSize : ByteSize.Format(size);
        SizeToolTip = node is { NotScanned: true } ? node.Label.Reason : null;

        long parentSize = IsRoot ? size : node?.Parent?.SizeOnDisk ?? 0;
        ShareWidth = node is not null && parentSize > 0 ? Math.Round(ShareMaxWidth * size / parentSize) : 0;

        HasChildren = node is { IsFolder: true } && node.Children.Count > 0;
        HasNoChildren = !HasChildren;
    }

    /// <summary>Shows whether this row is ticked (itself or through its folder) and whether it can be.</summary>
    public void RefreshSelection(Selection selection)
    {
        if (Node is not { } node || IsRoot)
        {
            return;
        }

        bool coveredByFolder = node.Parent is { } parent && selection.IsSelected(parent);
        _isUpdatingCheck = true;
        IsChecked = selection.IsSelected(node);
        _isUpdatingCheck = false;

        CanCheck = Selection.CanSelect(node) && !coveredByFolder;
        CheckToolTip = WhyNotSelectable(node, coveredByFolder);
    }

    partial void OnIsCheckedChanged(bool? value)
    {
        if (!_isUpdatingCheck)
        {
            _owner.SetChecked(this, value == true);
        }
    }

    private static string? WhyNotSelectable(ScanNode node, bool coveredByFolder) => node switch
    {
        { Kind: NodeKind.UnreadableSpace } or { Label.Kind: LabelKind.System } => "System items can't be selected.",
        { ContainsSystem: true } => "Holds files or folders Windows needs, so it can't be selected as a whole. Open it to pick items inside.",
        { CouldNotRead: true } => "ByteBough couldn't read this folder, so it can't be selected.",
        { NotScanned: true } => node.Label.Reason,
        { HoldsNotScanned: true } => HoldsNotScannedTip,
        { HoldsUnreadable: true } => HoldsUnreadableTip,
        _ when !node.Label.Selectable => "This item can't be selected.",
        _ when coveredByFolder => "Included because the folder it's in is selected.",
        _ => null,
    };
}
