using System.Collections.ObjectModel;
using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Topology;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// One item in the tree view. <see cref="UpdateHost"/> changes the tree in place and keeps child items whose id is unchanged,
/// so selection survives updates and only changed items notify the view.
/// The top item is the host, this computer; the controllers are its children.
/// Ports with nothing on them are left out. Every item but the host has an elbow line from its parent; the view
/// draws one column per <see cref="Guides"/> entry before it.
/// Every trunk segment, from the host down, is drawn in the worst status of everything it leads to (#89); the elbow to a
/// hub or device keeps that item's own status.
/// The line from a port to its hub or device can be marked by the user as an active cable or extender the operating
/// system does not show (#76): "+N hubs" adds N hubs on its bus and N tiers behind it, "+N tiers" only N tiers (#307).
/// Only a controller can be collapsed, which hides its tree; the host and every item below a controller are always open
/// (#142). A collapsed controller's name is bold (#100).
/// A DisplayLink device is shown as a display, and every hub above it says it has one (#92).
/// A port the operating system calls USB-C says so; an unknown one says nothing (#114).
/// After the controllers, a "Displays" group lists each active monitor with its name and output type (#133). A monitor
/// that Windows puts in the same container as a USB hub or device is shown under that node instead (#143); no other
/// placement is guessed (#93).
/// The window shows <see cref="Rows"/>, where a port with something on it is no row of its own: its hub or device
/// carries the port number and the USB-C badge (#264). <see cref="Children"/> keeps the port items, for the tree as
/// text, the log, the export and the report.
/// </summary>
public sealed class NodeViewModel : ObservableObject
{
    private string text = "";
    private ConnectionStatus? status;
    private IReadOnlyList<string?> guides = [];
    private bool isLast;
    private ConnectionStatus? pathStatus;
    private string trunkAboveColor = StatusColors.Trunk;
    private string? trunkBelowColor;
    private string? displayTrunkColor;
    private string trunkColor = StatusColors.Trunk;
    private CountsText? counts;
    private string? portType;
    private bool isExpanded;
    private bool isController;
    private bool isDisplay;
    private bool displayBelow;
    private bool isHub;
    private CableMark? cableMark;
    private string? depthText;
    private bool isLastRow;
    private bool isFolded;
    private string? portNumber;
    private string? portName;
    private string? portBadge;
    private string? pairedPortId;
    private bool isHalf;
    private bool hasContent;
    private string? note;
    private string? systemName;
    private string? listName;
    private IReadOnlyList<string> groupPortIds = [];
    private IReadOnlyList<string> groupControllerIds = [];
    private readonly Action<string, CableMark?> mark;
    private readonly Action resetAll;

    private NodeViewModel(string id, string? portId, bool isDisconnected, bool hasLine, Action<string, CableMark?> mark, Action resetAll)
    {
        this.resetAll = resetAll;
        Id = id;
        PortId = portId;
        IsDisconnected = isDisconnected;
        this.mark = mark;
        HasLine = hasLine;
        isExpanded = true;
        Children.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasChildren));
            OnPropertyChanged(nameof(CanExpand));
            OnPropertyChanged(nameof(ShowsChildren));
            OnPropertyChanged(nameof(IsCollapsed));
        };
    }

    /// <summary>The id of the host item. Never a USB id: those are the operating system's device paths.</summary>
    public const string HostId = "host";

    /// <summary>The id of the Displays group under the host; its monitors' ids start with "display|".</summary>
    public const string DisplaysId = "displays";

    public string Id { get; }

    /// <summary>
    /// The choices for a mark, in the menu's order (#307): none, then <see cref="CableMark.Choices"/>, +1 to +3 hubs and
    /// +1 to +3 tiers. "+2 hubs" says it is an active extension.
    /// </summary>
    public static IReadOnlyList<string> MarkChoices { get; } =
        [Strings.MarkNone, .. CableMark.Choices.Select(choice => choice.IsActiveExtension
            ? string.Format(CultureInfo.CurrentCulture, Strings.MarkActiveExtension, MarkText(choice))
            : MarkText(choice))];

    /// <summary>What a mark adds, as its badge says: "+1 hub", "+2 hubs", "+3 tiers" (#307).</summary>
    public static string MarkText(CableMark mark)
    {
        if (mark.Metres is { } metres)
        {
            // #372: the cable's type; a mark from before it is an active cable.
            return string.Format(CultureInfo.CurrentCulture, Strings.MarkCable, metres, mark.Bus == UsbBus.Usb3 ? Strings.GuideLineUsb3 : Strings.GuideLineUsb2,
                mark.Kind == null ? Strings.CableKindActive : CableNotes.Kind(mark.Kind));
        }
        string Hubs(int number) => number == 1 ? Strings.MarkHubOne : string.Format(CultureInfo.CurrentCulture, Strings.MarkHubs, number);
        string Tiers(int number) => number == 1 ? Strings.MarkTierOne : string.Format(CultureInfo.CurrentCulture, Strings.MarkTiers, number);
        // Hubs and more tiers than hubs: only from a hand-edited setup.json.
        return mark.Hubs == 0 ? Tiers(mark.Tiers)
            : mark.Hubs == mark.Tiers ? Hubs(mark.Hubs)
            : string.Format(CultureInfo.CurrentCulture, Strings.MarkHubsAndTiers, Hubs(mark.Hubs), Tiers(mark.Tiers));
    }

    /// <summary>Sets the mark from the menu: the parameter is the place in <see cref="MarkChoices"/>, 0 for none.</summary>
    public System.Windows.Input.ICommand SetMark => field ??= new IndexCommand(index => MarkIndex = index);

    /// <summary>Reset in the menu: removes this line's mark and what was typed for a cable.</summary>
    public System.Windows.Input.ICommand ResetMark => field ??= new IndexCommand(_ =>
    {
        ClearTyped();
        Mark = null;
    });

    /// <summary>Forgets what was typed for a cable on this line and, with <paramref name="below"/>, every line below it.</summary>
    internal void ClearTyped(bool below = false)
    {
        foreach (var child in below ? Children : [])
        {
            child.ClearTyped(below);
        }
        CableMetres = null;
        noLength = false;
        cableBusIndex = null;
        cableKindIndex = null;
        cableModelIndex = null;
        cableHost = null;
        OnPropertyChanged(nameof(CableMetresText));
        OnPropertyChanged(nameof(CableBusIndex));
        OnPropertyChanged(nameof(CableKindIndex));
        OnPropertyChanged(nameof(CableModelIndex));
        OnPropertyChanged(nameof(CableHost));
    }

    /// <summary>Reset all in the menu: removes every manually added cable and extender mark.</summary>
    public System.Windows.Input.ICommand ResetAllMarks => field ??= new IndexCommand(_ => resetAll());

    private sealed class IndexCommand(Action<int> run) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => run(Convert.ToInt32(parameter, CultureInfo.InvariantCulture));
    }

    /// <summary>For a connected hub or device: the port its line comes from, where a mark is kept. Null otherwise.</summary>
    public string? PortId { get; }

    /// <summary>True when the line to this item can be marked as an active cable or extender.</summary>
    public bool CanMark => PortId != null;

    /// <summary>
    /// The user's mark on the line to this item for an active cable or extender, null for none (#307). Setting it
    /// re-evaluates everything; it is ignored when the line cannot be marked.
    /// </summary>
    public CableMark? Mark
    {
        get => cableMark;
        set
        {
            if (PortId != null && value != cableMark)
            {
                mark(PortId, value);
                // #370: a hub shown with its other half is on two ports, one per bus; its line carries both.
                if (pairedPortId != null)
                {
                    mark(pairedPortId, value);
                }
            }
        }
    }

    /// <summary>
    /// The mark as its place in <see cref="MarkChoices"/>, for the menu: 0 for none; -1 for a mark that is not one of
    /// the choices (from a hand-edited setup.json), which setting -1 keeps.
    /// </summary>
    public int MarkIndex
    {
        get => cableMark == null ? 0 : CableMark.Choices.ToList().IndexOf(cableMark) is var at and >= 0 ? at + 1 : -1;
        set
        {
            if (value >= 0 && value < MarkChoices.Count)
            {
                Mark = value == 0 ? null : CableMark.Choices[value - 1];
            }
        }
    }

    /// <summary>The length typed for an active cable (#331), in metres; the mark is set with <see cref="SetCable"/>.</summary>
    public decimal? CableMetres
    {
        get => noLength ? null : field ?? (cableMark?.Metres is { } metres ? (decimal)metres : 5);
        set
        {
            field = value;
            noLength = value == null;
        }
    }

    private bool noLength;

    /// <summary>
    /// <see cref="CableMetres"/> as typed: "3.5" and "3,5" are the same length. Text that is not a number leaves no length,
    /// so <see cref="SetCable"/> does nothing.
    /// </summary>
    public string CableMetresText
    {
        get => CableMetres?.ToString("0.##", CultureInfo.CurrentCulture) ?? "";
        set => CableMetres = decimal.TryParse(value.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
            out var metres) && metres > 0 ? metres : null;
    }

    /// <summary>The active cable's bus for <see cref="SetCable"/>: 0 for USB 2, 1 for USB 3; the marked cable's at first.</summary>
    public int CableBusIndex
    {
        get => cableBusIndex ?? (cableMark?.Bus == UsbBus.Usb3 ? 1 : 0);
        set => cableBusIndex = value;
    }

    private int? cableBusIndex;

    /// <summary>The choices for <see cref="CableBusIndex"/>.</summary>
    public static IReadOnlyList<string> CableBuses { get; } = [Strings.GuideLineUsb2, Strings.GuideLineUsb3];

    /// <summary>
    /// Marks the line as a cable of <see cref="CableMetres"/> on the chosen bus (#331), of the chosen type, as a host cable
    /// or not, and as one of the selected philosophy's approved models or another cable (#372). A model brings its rated
    /// length and type, and the hubs and tiers its maker says it adds.
    /// </summary>
    public System.Windows.Input.ICommand SetCable => field ??= new IndexCommand(_ =>
    {
        var model = CableModelIndex > 0 && CableModelIndex <= models.Count ? models[CableModelIndex - 1] : null;
        if ((model == null ? (double?)CableMetres : model.Length) is { } metres && metres > 0)
        {
            Mark = CableMark.ActiveCable(metres, model?.Bus ?? (CableBusIndex == 1 ? UsbBus.Usb3 : UsbBus.Usb2)) with
            {
                Kind = model?.Type ?? CableMark.Kinds[Math.Clamp(CableKindIndex, 0, CableMark.Kinds.Count - 1)],
                Model = model?.Name,
                Host = CableHost,
                Hubs = model?.Hubs ?? 0,
                Tiers = model?.Tiers ?? 0,
            };
        }
    });

    /// <summary>The cable types for the menu (#372): passive, active copper, active optical, USB4/Thunderbolt.</summary>
    public static IReadOnlyList<string> CableKinds { get; } = [.. CableMark.Kinds.Select(CableNotes.Kind)];

    /// <summary>The cable's type for <see cref="SetCable"/>, in <see cref="CableKinds"/>; the marked cable's at first, else active copper.</summary>
    public int CableKindIndex
    {
        get => cableKindIndex ?? Math.Max(0, CableMark.Kinds.ToList().IndexOf(cableMark?.Kind ?? "active_copper"));
        set => cableKindIndex = value;
    }

    private int? cableKindIndex;

    /// <summary>"Other cable", then the selected philosophy's approved models (#372).</summary>
    public IReadOnlyList<string> CableModels { get; private set; } = [Strings.CableModelOther];

    private IReadOnlyList<CableModel> models = [];

    /// <summary>The model for <see cref="SetCable"/>: 0 for another cable; the marked model at first.</summary>
    public int CableModelIndex
    {
        get => cableModelIndex ?? models.ToList().FindIndex(model => model.Name == cableMark?.Model) + 1;
        set => cableModelIndex = value;
    }

    private int? cableModelIndex;

    /// <summary>
    /// The cable is a host cable (#372): only the first cable, the line from a computer port, can be. At first, a marked
    /// cable's choice, else true on that line.
    /// </summary>
    public bool CableHost
    {
        get => onComputerPort && (cableHost ?? cableMark?.Host ?? true);
        set => cableHost = value;
    }

    /// <summary>The line is the first cable, from a computer port, so it can be the host cable.</summary>
    public bool CanBeHostCable => onComputerPort;

    private bool? cableHost;
    private bool onComputerPort;

    /// <summary>The selected philosophy's notes on the marked cable (#372), for the hover and the report; empty for none.</summary>
    public IReadOnlyList<string> CableNoteLines { get; private set; } = [];

    /// <summary>The user marked this line; the view draws it dashed with <see cref="MarkBadge"/>.</summary>
    public bool IsUserMarked => cableMark != null;

    /// <summary>What the mark adds, "+2 hubs" or "+1 tier", on a marked line; null otherwise.</summary>
    public string? MarkBadge => cableMark is { } value ? MarkText(value) : null;

    /// <summary>The badge in the window: a cable's length only, "3 m"; <see cref="MarkBadge"/> otherwise, which is its hover.</summary>
    public string? MarkShort => cableMark is { Metres: { } metres } ? string.Format(CultureInfo.CurrentCulture, Strings.MarkCableShort, metres) : MarkBadge;

    /// <summary>A device seen earlier, shown at its last port.</summary>
    public bool IsDisconnected { get; }

    public ObservableCollection<NodeViewModel> Children { get; } = [];

    /// <summary>
    /// The children as the window shows them (#264): in place of a port with something on it, the hubs and devices on
    /// that port. A port with a problem keeps its own row, so the problem stays visible.
    /// </summary>
    public ObservableCollection<NodeViewModel> Rows { get; } = [];

    public bool HasChildren => Children.Count > 0;

    /// <summary>
    /// The children as the tree as text and the report write them (#370): the halves of a port row are not written, as
    /// the window does not show them; what is on them is. Each with whether it is the last one written.
    /// </summary>
    internal IReadOnlyList<(NodeViewModel Item, bool IsLast)> WrittenChildren
    {
        get
        {
            var written = Children.SelectMany(child => child.isHalf ? child.Children : [child]).ToList();
            return [.. written.Select((item, i) => (item, i == written.Count - 1))];
        }
    }

    /// <summary>
    /// Whether the children are shown. The user expands and collapses a controller with its chevron, a double-click or
    /// the arrow keys. Every other item stays open: collapsing it is refused here, and the window keeps its row open (#142).
    /// </summary>
    public bool IsExpanded
    {
        get => isExpanded;
        set
        {
            if (!value && !isController)
            {
                return;
            }
            if (SetField(ref isExpanded, value))
            {
                OnPropertyChanged(nameof(ShowsChildren));
                OnPropertyChanged(nameof(IsCollapsed));
            }
        }
    }

    /// <summary>A controller with children: the view shows its expand/collapse control. No other item has one.</summary>
    public bool CanExpand => isController && HasChildren;

    /// <summary>A controller with children that is not expanded: the view shows its name in bold.</summary>
    public bool IsCollapsed => HasChildren && !IsExpanded;

    /// <summary>The children are visible, so the item's own trunk is drawn below it.</summary>
    public bool ShowsChildren => HasChildren && IsExpanded;

    /// <summary>True for a connected device: its kind can be selected by hand (#276).</summary>
    public bool IsDevice
    {
        get => isDevice;
        private set => SetField(ref isDevice, value);
    }

    private bool isDevice;

    /// <summary>The device's kind, reported by the system or selected by hand (#276); null for everything else.</summary>
    public UsbDeviceKind? DeviceKind
    {
        get => deviceKind;
        private set
        {
            if (SetField(ref deviceKind, value))
            {
                OnPropertyChanged(nameof(KindSymbol));
                OnPropertyChanged(nameof(KindTip));
                OnKindShown();
            }
        }
    }

    private UsbDeviceKind? deviceKind;

    /// <summary>True when <see cref="DeviceKind"/> was selected by hand, not reported by the system (#276).</summary>
    public bool KindByUser
    {
        get => kindByUser;
        private set
        {
            if (SetField(ref kindByUser, value))
            {
                OnPropertyChanged(nameof(KindSymbol));
                OnPropertyChanged(nameof(KindTip));
                OnKindShown();
            }
        }
    }

    private bool kindByUser;

    /// <summary>
    /// The letter in front of a camera's or audio device's name (#276): "A" audio, "C" camera, "M" multimedia (both); a
    /// hand-selected kind is marked with "✎", also "Neither" on its own. Null for every other row.
    /// </summary>
    public string? KindSymbol => DeviceKind switch
    {
        UsbDeviceKind.Camera => "C",
        UsbDeviceKind.Audio => "A",
        UsbDeviceKind.CameraAndAudio => "M",
        _ => null,
    } is { } symbol ? KindByUser ? symbol + "✎" : symbol : KindByUser ? "✎" : null;

    /// <summary>The limits that apply to this kind and their source, from the guide in use (#276); set by the main view model.</summary>
    public string? KindLimits
    {
        get => kindLimits;
        internal set
        {
            if (SetField(ref kindLimits, value))
            {
                OnPropertyChanged(nameof(KindTip));
            }
        }
    }

    private string? kindLimits;

    /// <summary>
    /// Hovering the symbol (#276): what the device is, how the app knows, why it is judged more strictly, then the limits
    /// that apply and their source.
    /// </summary>
    public string? KindTip => KindSymbol == null ? null : DeviceKind == UsbDeviceKind.Neither
        ? Strings.KindNeither + Environment.NewLine + Strings.KindSelectedByHand
        : string.Join(Environment.NewLine, new[]
        {
            KindGlyphs.Words(KindGlyphs.For(DeviceKind, audio)),
            DeviceKind switch { UsbDeviceKind.Camera => Strings.KindCamera, UsbDeviceKind.Audio => Strings.KindAudio, _ => Strings.KindCameraAndAudio },
            KindByUser ? Strings.KindSelectedByHand : Strings.KindReported,
            Strings.KindWhyStricter,
            KindLimits,
        }.Where(line => line != null));

    /// <summary>"Audio", "Camera" or "Audio and camera" for a camera or audio device; null otherwise.</summary>
    internal static string? KindWord(UsbDeviceKind? kind) => kind switch
    {
        UsbDeviceKind.Camera => Strings.KindWordCamera,
        UsbDeviceKind.Audio => Strings.KindWordAudio,
        UsbDeviceKind.CameraAndAudio => Strings.KindWordCameraAndAudio,
        _ => null,
    };

    /// <summary>A connected DisplayLink device: the view shows it as a display.</summary>
    public bool IsDisplay
    {
        get => isDisplay;
        private set
        {
            if (SetField(ref isDisplay, value))
            {
                OnPropertyChanged(nameof(DisplayNote));
            }
        }
    }

    /// <summary>
    /// Before the name on a DisplayLink device: "Extended display: DisplayLink driver required"; after the name on a hub
    /// with one below it: "has a display". Null otherwise.
    /// </summary>
    public string? DisplayNote => IsDisplay ? Strings.DisplayLinkDevice : HasDisplayBelow ? Strings.HubHasDisplay : null;

    /// <summary>A hub with a connected DisplayLink device somewhere below it.</summary>
    public bool HasDisplayBelow => isHub && displayBelow;

    public string Text
    {
        get => text;
        private set
        {
            if (SetField(ref text, value))
            {
                OnPropertyChanged(nameof(RowText));
            }
        }
    }

    /// <summary>The name on the window's row: "HOST" for the computer at the top, so a long model name takes no room; <see cref="Text"/> otherwise.</summary>
    /// <summary>The computer at the top: its "HOST" label sits on a line of its own above the two dots (owner 2026-12-16).</summary>
    public bool IsHost => Id == HostId;

    public string RowText => Id == HostId ? (string.IsNullOrEmpty(hostMode) ? Strings.HostRow : hostMode) : Text;

    /// <summary>
    /// The name in the PDF and the copied tree: <see cref="Text"/>, but the host line's words for the compared systems
    /// while this computer is not one of them, so they do not name it as if it had been judged.
    /// </summary>
    public string WrittenText => IsHost ? unnamedHost ?? Text : Text;

    private string? unnamedHost;

    /// <summary>
    /// The host line's hover: what the colour means while a simulated computer is part of the result, else what each ticked
    /// system adds on the raw tree; null when neither.
    /// </summary>
    public string? HostTip => IsSimulated ? Strings.SimulatedBadgeTip : hostAdds;

    private string? hostAdds;

    private string hostMode = "";
    private bool isSimulated;

    /// <summary>True while a simulated computer is part of the result: the host line then carries a badge, so a simulation is never mistaken for a measurement.</summary>
    public bool IsSimulated
    {
        get => isSimulated;
        private set
        {
            if (SetField(ref isSimulated, value))
            {
                OnPropertyChanged(nameof(HostTip));
            }
        }
    }

    /// <summary>What the host line stands for: the raw tree, this computer, simulated computers, or this and simulated computers.</summary>
    public void SetHostMode(string text, bool simulated, string? adds, string? unnamed)
    {
        unnamedHost = unnamed;
        SetField(ref hostAdds, adds, nameof(HostTip));
        if (SetField(ref hostMode, text, nameof(RowText)))
        {
            OnPropertyChanged(nameof(RowText));
        }
        IsSimulated = simulated;
    }

    /// <summary>Status of the line to this hub or device; null for controllers, root hubs and ports.</summary>
    public ConnectionStatus? Status
    {
        get => status;
        private set
        {
            if (SetField(ref status, value))
            {
                OnPropertyChanged(nameof(LineColor));
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(RowTip));
                OnPropertyChanged(nameof(StatusWord));
                OnPropertyChanged(nameof(RowTint));
                OnPropertyChanged(nameof(HasStatus));
                OnPropertyChanged(nameof(ElbowColor));
            }
        }
    }

    /// <summary>The word for <see cref="Status"/> (#543): an observed fault or reconnect told apart from a predicted limit.</summary>
    public StatusLabel? Label
    {
        get;
        private set
        {
            if (SetField(ref field, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(RowTip));
                OnPropertyChanged(nameof(StatusWord));
            }
        }
    }

    /// <summary>The worst status of this item and everything below it; null when none of them has a status.</summary>
    public ConnectionStatus? PathStatus
    {
        get => pathStatus;
        private set
        {
            if (SetField(ref pathStatus, value))
            {
                OnPropertyChanged(nameof(ElbowColor));
            }
        }
    }

    public bool HasStatus => Status != null;

    /// <summary>What the tests measured wrong on this device (#916); shown as the warning badge until Clear. Null for none.</summary>
    public string? TestWarning
    {
        get;
        private set => SetField(ref field, value);
    }

    /// <summary>
    /// Sets or removes <see cref="TestWarning"/>. The tag holds one warning and how many more, so it fits the row and the
    /// PDF; the hover and the text tree say them all.
    /// </summary>
    public void ShowTestWarning(IReadOnlyList<string> texts)
    {
        TestWarning = texts.Count == 0 ? null : string.Join(", ", texts);
        WarningBadge = texts.Count < 2 ? TestWarning : $"{texts[0]} +{texts.Count - 1}";
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(RowTip));
    }

    /// <summary>
    /// The words of a warning that is not a status (#296), shown after "⚠": "MST" on a display that is duplicated, or what
    /// a test measured wrong on a device, such as "4 dropped frames"; null for none.
    /// </summary>
    public string? WarningBadge
    {
        get;
        private set
        {
            if (SetField(ref field, value))
            {
                OnPropertyChanged(nameof(LineColor));
                OnPropertyChanged(nameof(ElbowColor));
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(RowTip));
            }
        }
    }

    /// <summary>The result word on the right, in <see cref="LineColor"/>; null for controllers, root hubs and ports.</summary>
    public string? StatusWord => Label is { } value ? StatusColors.Word(value) : null;

    /// <summary>The light background of the window's row of an item that is not stable, in its status colour; none otherwise.</summary>
    public string RowTint => IsOnHoveredPath ? StatusColors.HoveredPath : Status is { } value && value != ConnectionStatus.Green ? StatusColors.Tint(value) : StatusColors.None;

    /// <summary>
    /// The elbow from the parent: the item's own status colour for a hub or device; for a controller, root hub or port
    /// the worst status below it.
    /// </summary>
    public string ElbowColor => WarningBadge != null ? StatusColors.Hex(ConnectionStatus.Orange) : Color(Status ?? PathStatus);

    /// <summary>The parent's trunk down to this item's elbow: the worst status of this item and its later siblings.</summary>
    public string TrunkAboveColor
    {
        get => trunkAboveColor;
        private set => SetField(ref trunkAboveColor, value);
    }

    /// <summary>The parent's trunk on past this item's elbow, to its later siblings; null for the last child.</summary>
    public string? TrunkBelowColor
    {
        get => trunkBelowColor;
        private set => SetField(ref trunkBelowColor, value);
    }

    /// <summary>This item's own trunk, from its dot down to its children: the worst status of all of them.</summary>
    public string TrunkColor
    {
        get => trunkColor;
        private set => SetField(ref trunkColor, value);
    }

    /// <summary>On the host with nothing in the USB tree: its USB dot and trunk are not drawn (owner 2026-12-25).</summary>
    public bool NoUsbLine
    {
        get => noUsbLine;
        private set => SetField(ref noUsbLine, value);
    }

    private bool noUsbLine;

    /// <summary>
    /// On the host, the colour of the Displays line's trunk, which leaves the host beside the USB trunk (#828); null
    /// when there is no Displays group and on every other item.
    /// </summary>
    public string? DisplayTrunkColor
    {
        get => displayTrunkColor;
        private set => SetField(ref displayTrunkColor, value);
    }

    /// <summary>The first guide column of this row is the host's Displays trunk (drawn closer to the USB trunk).</summary>
    public bool HasDisplayGuide
    {
        get => hasDisplayGuide;
        private set => SetField(ref hasDisplayGuide, value);
    }

    private bool hasDisplayGuide;

    /// <summary>False for the host, the top of the tree.</summary>
    public bool HasLine { get; }

    /// <summary>
    /// One entry per ancestor column left of the elbow: the colour of that ancestor's trunk where it continues past this
    /// row, null where it does not.
    /// </summary>
    public IReadOnlyList<string?> Guides
    {
        get => guides;
        private set
        {
            if (!guides.SequenceEqual(value))
            {
                guides = value;
                OnPropertyChanged(nameof(Guides));
            }
        }
    }

    /// <summary>The last child of its parent: its elbow ends the parent's trunk.</summary>
    public bool IsLast
    {
        get => isLast;
        private set => SetField(ref isLast, value);
    }

    /// <summary>The last of its parent's <see cref="Rows"/>: in the window its elbow ends the parent's trunk.</summary>
    public bool IsLastRow
    {
        get => isLastRow;
        private set => SetField(ref isLastRow, value);
    }

    /// <summary>"USB-C" on a port the operating system calls USB-C; null for every other item.</summary>
    public string? PortType
    {
        get => portType;
        private set => SetField(ref portType, value);
    }

    /// <summary>
    /// For a hub or device whose port is folded into its row: the port's number, shown in a small box before the name;
    /// the port's name when it has no number. Null otherwise.
    /// </summary>
    public string? PortNumber
    {
        get => portNumber;
        private set => SetField(ref portNumber, value);
    }

    /// <summary>The name of the folded port, such as "Port 2": the tool tip of <see cref="PortNumber"/>. Null otherwise.</summary>
    public string? PortName
    {
        get => portName;
        private set => SetField(ref portName, value);
    }

    /// <summary>
    /// The port this row's port box stands for (#266): the folded port of a hub or device on one; null otherwise. Hovering it shows <see cref="PortHover"/> and highlights the path.
    /// </summary>
    public string? HoverPortId
    {
        get => hoverPortId;
        private set => SetField(ref hoverPortId, value);
    }

    private string? hoverPortId;

    /// <summary>The hover of <see cref="HoverPortId"/>, made when the pointer enters it (#266).</summary>
    public PortHover? PortHover
    {
        get => portHover;
        internal set => SetField(ref portHover, value);
    }

    private PortHover? portHover;

    /// <summary>True while a hovered port box is on or below this row: the line from the computer to that port (#266).</summary>
    public bool IsOnHoveredPath
    {
        get => isOnHoveredPath;
        internal set
        {
            if (SetField(ref isOnHoveredPath, value))
            {
                OnPropertyChanged(nameof(RowTint));
            }
        }
    }

    private bool isOnHoveredPath;

    /// <summary>
    /// "USB-C" on the window's row: on a hub or device whose folded port the operating system calls USB-C, and on such a
    /// port that keeps its own row. Null otherwise.
    /// </summary>
    public string? PortBadge
    {
        get => portBadge;
        private set => SetField(ref portBadge, value);
    }

    /// <summary>
    /// As text: for a controller, its hub count, with the hubs per bus in brackets (USB 2, USB 3), any USB4 routers, and its deepest
    /// tier (#217, #298, #359). For the host: the same over all controllers, hubs summed (#208). For a computer port: the same for
    /// what is behind that port only. Null for everything else
    /// and for a controller with nothing connected.
    /// </summary>
    public string? Counts => counts?.ToString();

    /// <summary>The counts up to the USB2 number: the hub count, plus " (" when a bus is known.</summary>
    public string? CountsHead => counts?.Head;

    /// <summary>The USB2 hub count in the brackets; null when no bus is known.</summary>
    public string? CountsUsb2 => counts?.Usb2;

    /// <summary>The USB3 hub count in the brackets; null when no bus is known.</summary>
    public string? CountsUsb3 => counts?.Usb3;


    /// <summary>The text, and which bus each number in the brackets is.</summary>
    public string? CountsTip => counts?.Tip;

    /// <summary>The counts after the USB3 number.</summary>
    public string? CountsTail => counts?.Tail;

    public bool HasCountsPerBus => counts?.Usb2 != null;

    private void SetCounts(CountsText? value)
    {
        if (counts == value)
        {
            return;
        }
        counts = value;
        foreach (var name in new[] { nameof(Counts), nameof(CountsHead), nameof(CountsUsb2), nameof(CountsUsb3), nameof(CountsTip), nameof(CountsTail), nameof(HasCountsPerBus) })
        {
            OnPropertyChanged(name);
        }
    }

    // A warning (#296) draws the line orange although the status stays stable: it can be sorted, it is not unstable.
    public string LineColor => WarningBadge != null ? StatusColors.Hex(ConnectionStatus.Orange)
        : Status is { } value ? StatusColors.Hex(value) : StatusColors.None;

    public string? StatusText => WarningBadge != null ? TestWarning ?? Strings.NoMstTip : Label is { } value ? StatusColors.Text(value) : null;

    /// <summary>
    /// For a counted hub or device: "Tier N" (#195), the user's marks counted. Null for everything else.
    /// </summary>
    public string? DepthText
    {
        get => depthText;
        private set
        {
            if (SetField(ref depthText, value))
            {
                OnPropertyChanged(nameof(RowTip));
            }
        }
    }

    /// <summary>The depth without the kind, "Tier 3, 1 hub in front", at the right of the row after <see cref="KindBadge"/>.</summary>
    public string? TierText
    {
        get => tierText;
        private set
        {
            if (SetField(ref tierText, value))
            {
                OnKindShown();
            }
        }
    }

    private string? tierText;

    /// <summary>The tier bar's values (new design): the row's tier and the philosophy's recommended and max tier for its kind.</summary>
    public int? BarTier { get => barTier; private set => SetField(ref barTier, value); }

    private int? barTier;

    /// <summary>The philosophy's limit lines for this row: the general ones, and the camera's and audio's where they differ (tagged C and A).</summary>
    public IReadOnlyList<RulerLine> BarLines { get => barLines; private set => SetField(ref barLines, value); }

    private IReadOnlyList<RulerLine> barLines = [];

    /// <summary>The row's tier with the computer's own hubs added (this computer measured, or a simulated laptop); null when they add none.</summary>
    public int? BarWithComputer { get => barWithComputer; private set => SetField(ref barWithComputer, value); }

    private int? barWithComputer;

    /// <summary>The tier of a counted hub or device, as <see cref="TierText"/> says it (#694); null when it has none.</summary>
    internal int? Tier { get; private set; }

    /// <summary>
    /// The small grey badge before the tier on a camera's or audio device's row: "Audio", "Camera" or "Audio and camera",
    /// with "✎" when selected by hand. Null for every other row and when there is no tier.
    /// </summary>
    public string? KindBadge => TierText == null ? null : KindSymbol == null ? null
        : (KindWord(DeviceKind) ?? "") + (KindByUser ? "✎" : "") is { Length: > 0 } badge ? badge.Trim() : null;

    private void OnKindShown()
    {
        OnPropertyChanged(nameof(KindBadge));
        OnPropertyChanged(nameof(KindIcons));
        OnPropertyChanged(nameof(KindIconsMark));
        OnPropertyChanged(nameof(KindIconsName));
    }

    /// <summary>The same as icons (new design): empty when there is no <see cref="KindBadge"/>.</summary>
    public IReadOnlyList<KindGlyph> KindIcons => KindBadge == null ? [] : KindGlyphs.For(DeviceKind, audio);

    /// <summary>"✎" after the icons of a kind selected by hand.</summary>
    public string? KindIconsMark => KindBadge != null && KindByUser ? "✎" : null;

    /// <summary>The icons in words, for screen readers.</summary>
    public string? KindIconsName => KindBadge == null ? null : KindGlyphs.Words(KindIcons) is { Length: > 0 } words ? words : Strings.KindNeither;

    private AudioDirections? audio;

    /// <summary>The directions of an audio device's sound, as the system says.</summary>
    public AudioDirections? Audio => audio;

    /// <summary>The row's tooltip: the status and, below it, the depth.</summary>
    public string? RowTip => string.Join("\n", new[] { StatusText, DepthText, note, SystemNameTip }.OfType<string>()
        .Concat(unknowns.Select(unknown => string.Format(CultureInfo.CurrentCulture, Strings.NodeUnknownTip, unknown)))) is { Length: > 0 } tip ? tip : null;

    // #591, #675: a hub or device named from the public USB ID list shows the full name from the list; a controller named
    // from the PCI ID list says so, with the system's own name.
    private string? SystemNameTip => systemName == null ? null
        : string.Format(CultureInfo.CurrentCulture, isController ? Strings.NodeControllerNameTip : Strings.NodeSystemNameTip, listName ?? Text, systemName);

    /// <summary>
    /// What is not known about this hub or device (#397), for example "the system does not say whether this hub's port is
    /// built in": shown in the row's hover, not as a line in the results.
    /// </summary>
    public IReadOnlyList<string> Unknowns
    {
        get => unknowns;
        set
        {
            if (!unknowns.SequenceEqual(value))
            {
                unknowns = value;
                OnPropertyChanged(nameof(Unknowns));
                OnPropertyChanged(nameof(RowTip));
            }
        }
    }

    private IReadOnlyList<string> unknowns = [];

    /// <summary>For a row of the tree by port (#370): the ids of the ports under it, so hovering one of them highlights it too.</summary>
    public IReadOnlyList<string> GroupPortIds => groupPortIds;

    /// <summary>For a row of the tree by port (#370): the controllers its ports are on, for opening the selected one's.</summary>
    public IReadOnlyList<string> GroupControllerIds => groupControllerIds;

    /// <summary>The selected philosophy's limit markings on this row (#371); empty for none.</summary>
    public IReadOnlyList<LimitBadge> LimitBadges { get; private set; } = [];

    /// <summary>The row's limit warning, the same the overview draws: "Over limit" when a limit of the selected philosophy is passed here; null otherwise.</summary>
    public string? LimitWarning => LimitBadges.Any(badge => badge.IsWarning) ? Strings.LimitWarningOver : null;

    /// <summary>For a hub shown with its other half (#370): the USB 2 half's id, so hovering below that half lights this row too.</summary>
    public string? OtherHalfId { get; private set; }

    private void SetNote(string? value)
    {
        SetField(ref note, value, nameof(RowTip));
    }

    /// <summary>
    /// The host item, the top of the tree without a line, with a row per group of <paramref name="layout"/> (the tree by
    /// port, #370) and then the Displays group, when there are <paramref name="monitors"/>, as its children.
    /// </summary>
    /// <param name="controllers">The tree itself, for the counts.</param>
    /// <param name="marks">The user's marks per port id.</param>
    /// <param name="mark">Sets the mark (null for none) on a port id; called when the user marks a line.</param>
    /// <param name="resetAll">Removes every mark; called from the menu's Reset all.</param>
    public static NodeViewModel Host(
        string name, IReadOnlyList<UsbNode> controllers, PortTree layout, DiagnosticReport report, IReadOnlyDictionary<string, CableMark> marks,
        Action<string, CableMark?> mark, Action resetAll, MonitorPlacement monitors, IReadOnlyDictionary<string, IReadOnlyList<LimitMark>>? limits = null,
        Guide? guide = null, Func<KindGlyph?, (long? Recommended, long? Max)>? tierLimits = null, Func<string, int>? computerHubs = null)
    {
        var host = new NodeViewModel(HostId, portId: null, isDisconnected: false, hasLine: false, mark, resetAll);
        host.UpdateHost(name, controllers, layout, report, marks, monitors, limits, guide, tierLimits, computerHubs);
        return host;
    }

    /// <summary>
    /// Brings the host item and its children up to date with <paramref name="controllers"/> shown by port as in
    /// <paramref name="layout"/>, <paramref name="report"/>, the marks and <paramref name="monitors"/>.
    /// </summary>
    public void UpdateHost(
        string name, IReadOnlyList<UsbNode> controllers, PortTree layout, DiagnosticReport report, IReadOnlyDictionary<string, CableMark> marks,
        MonitorPlacement monitors, IReadOnlyDictionary<string, IReadOnlyList<LimitMark>>? limits = null, Guide? guide = null,
        Func<KindGlyph?, (long? Recommended, long? Max)>? tierLimits = null, Func<string, int>? computerHubs = null)
    {
        Text = name;
        IsLast = true;
        SetCounts(TreeCounts(controllers, marks, computerHubs: computerHubs));
        // Every monitor is on the Displays line from the host, none under a hub or port (#820): a monitor connects to a
        // video output of the computer, not through the USB tree. A DisplayLink monitor stays under its USB device (#92):
        // while one is connected, indirect monitors are not listed again. Windows does not say which indirect monitor
        // hangs off which adapter.
        IReadOnlyList<DisplayMonitor> all = [.. monitors.Unlinked, .. monitors.Linked.Values.SelectMany(list => list)];
        var listed = controllers.Any(HasDisplayLink)
            ? [.. all.Where(monitor => monitor.Output != MonitorOutput.Indirect)]
            : all;
        var group = Children.FirstOrDefault(item => item.Id == DisplaysId);
        if (group != null && listed.Count == 0)
        {
            Children.Remove(group);
            group = null;
        }
        else if (group == null && listed.Count > 0)
        {
            group = new NodeViewModel(DisplaysId, portId: null, isDisconnected: false, hasLine: true, mark, resetAll);
            Children.Add(group);
        }
        var context = new Context(new Dictionary<string, IReadOnlyList<DisplayMonitor>>(), layout, limits ?? new Dictionary<string, IReadOnlyList<LimitMark>>(), guide, controllers, tierLimits, computerHubs);
        SetBar(context, null, null);
        UpdateGroups(layout, report, marks, context, group);
        if (group != null)
        {
            group.Text = Strings.DisplaysGroup;
            group.IsLast = true;
            group.UpdateMonitors(listed, 0, report);
            group.UpdateRows();
            group.PathStatus = Worst(group.Children.Select(child => child.PathStatus));
        }
        PathStatus = Worst(Children.Select(child => child.PathStatus));
        UpdateRows();
        PaintChildren([]);
    }

    // What the tree's parts need besides the report and the marks: the monitors linked to USB nodes (#143) and the tree
    // by port (#370), for the hubs shown with their other half and the bus of each port.
    private sealed record Context(IReadOnlyDictionary<string, IReadOnlyList<DisplayMonitor>> Linked, PortTree Layout,
        IReadOnlyDictionary<string, IReadOnlyList<LimitMark>> Limits, Guide? Guide, IReadOnlyList<UsbNode> Controllers,
        Func<KindGlyph?, (long? Recommended, long? Max)>? TierLimits = null, Func<string, int>? ComputerHubs = null);

    // A port is shown when something is on it, it has a problem, or a disconnected device is kept at it.
    private static bool Shown(UsbNode port, DiagnosticReport report, PortTree layout) =>
        port.Children.Count > 0 || port.Problem != null || Kept(port, report, layout).Any();

    // The disconnected devices kept at a port, with every device that was behind them and is gone too; the USB 2 half of
    // a dropped USB 3 hub is shown with its USB 3 half (#370), and named with it.
    private static IEnumerable<UsbNode> Kept(UsbNode port, DiagnosticReport report, PortTree layout) =>
        report.Missing
            .Where(missing => missing.PortId == port.Id && !layout.HiddenMissing.Contains(missing.Node.Id))
            .Select(missing => layout.MissingNodes.GetValueOrDefault(missing.Node.Id) ?? missing.Node);

    // "Keyboard: the system calls Port 1 internal, but says the device is not part of the computer." (#370)
    private static string ReasonText(PortReason reason) => reason.Kind switch
    {
        PortReasonKind.InternalPortOutsideDevice => string.Format(CultureInfo.CurrentCulture, Strings.ReasonInternalPortOutside, reason.Subject, reason.Place),
        PortReasonKind.UnreadableController => string.Format(CultureInfo.CurrentCulture, Strings.NodeProblem, reason.Subject, reason.Detail),
        _ => string.Format(CultureInfo.CurrentCulture, Strings.ReasonRouterNotPlaced,
            reason.Subject.Length > 0 ? reason.Subject : Strings.ReasonRouterUnnamed, reason.Place, reason.Count),
    };

    // The host's rows by port (#370), in the layout's order, before the Displays group: a group with nothing to show
    // has no row. Changed in place, so a row that stays keeps its place, its selection and whether it is open.
    private void UpdateGroups(PortTree layout, DiagnosticReport report, IReadOnlyDictionary<string, CableMark> marks, Context context,
        NodeViewModel? displays)
    {
        var shown = new List<NodeViewModel>();
        foreach (var group in layout.Groups)
        {
            var item = Children.FirstOrDefault(child => child.Id == group.Id)
                ?? new NodeViewModel(group.Id, portId: null, isDisconnected: false, hasLine: true, mark, resetAll);
            item.UpdateGroup(group, report, marks, context);
            if (item.hasContent || group.Reasons.Count > 0)
            {
                shown.Add(item);
            }
        }
        for (var i = 0; i < shown.Count; i++)
        {
            shown[i].IsLast = i == shown.Count - 1 && displays == null;
            var at = Children.IndexOf(shown[i]);
            if (at < 0)
            {
                Children.Insert(i, shown[i]);
            }
            else if (at != i)
            {
                Children.Move(at, i);
            }
        }
        while (Children.Count > shown.Count + (displays == null ? 0 : 1))
        {
            Children.RemoveAt(shown.Count);
        }
    }

    // A row of the tree by port (#370): a computer port, its halves' hubs and devices below it, after its USB4 routers
    // when it has any; the built-in devices; or what cannot be placed, with why in its tool tip.
    private void UpdateGroup(PortGroup group, DiagnosticReport report, IReadOnlyDictionary<string, CableMark> marks, Context context)
    {
        SetBar(context, null, null);
        Text = group.Kind switch { PortGroupKind.BuiltIn => Strings.GroupBuiltIn, PortGroupKind.Other => Strings.GroupOther, _ => group.Name };
        isController = true; // Opened and closed as a controller was before.
        groupPortIds = [.. group.Nodes.Where(node => node.Kind == UsbNodeKind.Port).Select(node => node.Id)];
        groupControllerIds = group.ControllerIds;
        var port = group.Kind == PortGroupKind.Port ? group.Nodes[0] : null;
        HoverPortId = port?.Id;
        PortNumber = port == null ? null : TrailingNumber(group.Name) ?? group.Name;
        PortName = port == null ? null : group.Name;
        PortBadge = group.UsbC == true ? Strings.UsbCPort : null;
        PortType = PortBadge;
        // A computer port's own counts, as the host's but only for what is behind this port, so one port can be checked.
        SetCounts(port == null ? null : TreeCounts(context.Controllers, marks, group.Nodes, context.ComputerHubs));
        SetNote(group.Reasons.Count == 0 ? null : string.Join("\n", group.Reasons.Select(ReasonText)));
        var wanted = group.Nodes
            .Where(node => node.Kind != UsbNodeKind.Port || Shown(node, report, context.Layout))
            .Select(node => (Node: node, Disconnected: false))
            .ToList();
        hasContent = wanted.Count > 0;
        // The rows below a router move in and out of its row as it comes and goes, so they keep their state and selection.
        var holder = this;
        var routerItem = Children.FirstOrDefault(child => child.Id.StartsWith(RouterPrefix, StringComparison.Ordinal));
        if (group.Router is { } router)
        {
            if (routerItem?.Id != router.Id || routerItem.IsDisconnected != group.RouterGone)
            {
                var below = (routerItem?.Children ?? Children).ToList();
                (routerItem?.Children ?? Children).Clear();
                Children.Clear();
                routerItem = new NodeViewModel(router.Id, portId: null, isDisconnected: group.RouterGone, hasLine: true, mark, resetAll);
                foreach (var item in below)
                {
                    routerItem.Children.Add(item);
                }
                Children.Add(routerItem);
            }
            holder = routerItem;
            holder.Text = router.Names is { } names
                ? router.Rate is { } rate
                    ? string.Format(CultureInfo.CurrentCulture, Strings.NodeUsb4DockRate, names, router.Depth, rate.Label)
                    : string.Format(CultureInfo.CurrentCulture, Strings.NodeUsb4Dock, names, router.Depth)
                : string.Format(CultureInfo.CurrentCulture, Strings.NodeUsb4Router, router.Depth);
            if (group.RouterGone)
            {
                holder.Text = string.Format(CultureInfo.CurrentCulture, Strings.NodeDisconnected, holder.Text);
                holder.Status = ConnectionStatus.Red; // Marked as the devices under it are.
                holder.Label = StatusLabel.Missing;
            }
            holder.IsLast = true;
            holder.SetBar(context, null, null); // Its row carries the limit lines like every row, so they run unbroken past it.
            holder.groupPortIds = groupPortIds; // Lit with its port (#266).
        }
        else if (routerItem != null)
        {
            var below = routerItem.Children.ToList();
            routerItem.Children.Clear();
            Children.Clear();
            foreach (var item in below)
            {
                Children.Add(item);
            }
        }
        holder.UpdateChildren(wanted, report, marks, context, portId: null, trailing: 0, followed: false);
        if (!ReferenceEquals(holder, this))
        {
            holder.UpdateRows();
            holder.PathStatus = Worst(holder.Children.Select(child => child.PathStatus));
        }
        UpdateRows();
        PathStatus = Worst(Children.Select(child => child.PathStatus));
    }

    private const string RouterPrefix = "usb4|";

    // "1" for "USB-C port 1": the port box shows the number, the row the name.
    // "Port 2" gives 2, and so does "Port 5 on USB Root Hub (USB 3.0) (1)": the badge holds only the number, never the whole name again.
    private static string? TrailingNumber(string name) =>
        name.LastIndexOf(' ') is var at && at >= 0 && int.TryParse(name.AsSpan(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out _)
            ? name[(at + 1)..]
            : System.Text.RegularExpressions.Regex.Match(name, @"^Port (\d+)\b") is { Success: true } match ? match.Groups[1].Value : null;

    // Top down, once every item knows its path status: the trunk colours and the guide columns of the window's rows.
    // On the host the Displays line is a trunk of its own (#828): the USB rows draw it as a guide column left of their
    // elbow, their trunk covers the USB rows only, and the Displays group's elbow leaves the host at the first column.
    private void PaintChildren(IReadOnlyList<string?> childLines)
    {
        var displayGuide = Id == HostId ? Rows.Any(row => row.Id == DisplaysId) : HasDisplayGuide;
        var onHost = Id == HostId;
        var usb = onHost ? Rows.Where(row => row.Id != DisplaysId).ToList() : [.. Rows];
        var displays = onHost ? Rows.FirstOrDefault(row => row.Id == DisplaysId) : null;
        NoUsbLine = onHost && usb.Count == 0;
        TrunkColor = Color(Worst(usb.Select(child => child.PathStatus)));
        DisplayTrunkColor = displays == null ? null : Color(displays.PathStatus);
        for (var i = 0; i < Rows.Count; i++)
        {
            var child = Rows[i];
            var isDisplays = child == displays;
            var at = usb.IndexOf(child);
            IReadOnlyList<string?> lines = displays != null && !isDisplays ? [DisplayTrunkColor] : childLines;
            child.Guides = lines;
            child.HasDisplayGuide = displayGuide;
            child.IsLastRow = isDisplays || at == usb.Count - 1;
            child.TrunkAboveColor = isDisplays ? Color(child.PathStatus) : Color(Worst(usb.Skip(at).Select(item => item.PathStatus)));
            child.TrunkBelowColor = !isDisplays && at < usb.Count - 1 ? Color(Worst(usb.Skip(at + 1).Select(item => item.PathStatus))) : null;
            child.PaintChildren([.. lines, child.TrunkBelowColor]);
        }
    }

    // The window's rows, once the children are up to date: each child, or what is on it when it is a folded port. Changed
    // in place, so a row that stays keeps its place and its selection.
    private void UpdateRows()
    {
        var wanted = new List<NodeViewModel>();
        foreach (var child in Children)
        {
            if (child.isFolded)
            {
                wanted.AddRange(child.Children);
            }
            else
            {
                wanted.Add(child);
            }
        }
        for (var i = 0; i < wanted.Count; i++)
        {
            var at = Rows.IndexOf(wanted[i]);
            if (at < 0)
            {
                Rows.Insert(i, wanted[i]);
            }
            else if (at != i)
            {
                Rows.Move(at, i);
            }
        }
        while (Rows.Count > wanted.Count)
        {
            Rows.RemoveAt(Rows.Count - 1);
        }
    }

    private static ConnectionStatus? Worst(IEnumerable<ConnectionStatus?> statuses) => statuses.Max();

    private static string Color(ConnectionStatus? status) => status is { } value ? StatusColors.Hex(value) : StatusColors.Trunk;

    private static bool HasDisplayLink(UsbNode node) => node.IsDisplayLink || node.Children.Any(HasDisplayLink);

    // The Displays group or a USB node's linked monitors (#143): one item per monitor from index start on, after the
    // USB children, in the operating system's order. An item is kept while its monitor is.
    // A monitor's status comes from the display rules, such as "No MST" (#144); none when no rule judges it.
    private void UpdateMonitors(IReadOnlyList<DisplayMonitor> monitors, int start, DiagnosticReport report)
    {
        for (var i = 0; i < monitors.Count; i++)
        {
            var monitor = monitors[i];
            var id = MonitorPrefix + monitor.Id;
            var item = Children.Skip(start).FirstOrDefault(child => child.Id == id);
            if (item == null)
            {
                item = new NodeViewModel(id, portId: null, isDisconnected: false, hasLine: true, mark, resetAll);
                Children.Insert(start + i, item);
            }
            else if (Children.IndexOf(item) is var at && at != start + i)
            {
                Children.Move(at, start + i);
            }
            item.Text = string.Format(CultureInfo.CurrentCulture, Strings.MonitorItem, monitor.Name ?? Strings.MonitorUnnamed, OutputText(monitor.Output));
            item.IsLast = i == monitors.Count - 1;
            item.Status = report.Connections.TryGetValue(monitor.Id, out var status) ? status : null;
            item.Label = item.Status is { } known ? StatusLabels.Of(known) : null;
            item.WarningBadge = report.NoMstMonitors.Contains(monitor.Id) ? Strings.NoMstShort : null;
            item.PathStatus = item.WarningBadge != null ? ConnectionStatus.Orange : item.Status; // The line to it is orange too.
        }
        while (Children.Count > start + monitors.Count)
        {
            Children.RemoveAt(Children.Count - 1);
        }
    }

    private const string MonitorPrefix = "display|";

    // The Displays group or a monitor item: kept after the USB children.
    private bool IsMonitorItem => Id == DisplaysId || Id.StartsWith(MonitorPrefix, StringComparison.Ordinal);

    internal static string OutputText(MonitorOutput output) => output switch
    {
        MonitorOutput.Internal => Strings.OutputInternal,
        MonitorOutput.Hdmi => Strings.OutputHdmi,
        MonitorOutput.DisplayPort => Strings.OutputDisplayPort,
        MonitorOutput.UsbTunnel => Strings.OutputUsbTunnel,
        MonitorOutput.Dvi => Strings.OutputDvi,
        MonitorOutput.Vga => Strings.OutputVga,
        MonitorOutput.Indirect => Strings.OutputIndirect,
        MonitorOutput.Wireless => Strings.OutputWireless,
        MonitorOutput.Virtual => Strings.OutputVirtual,
        _ => Strings.OutputOther,
    };

    /// <summary>The ruler's limit lines for a philosophy's limits per kind of device (null: every device).</summary>
    internal static IReadOnlyList<RulerLine> RulerLines(Func<KindGlyph?, (long? Recommended, long? Max)> limits)
    {
        var lines = new List<RulerLine>();
        // One line per kind, at the philosophy's lowest limit: where the warning starts. Tier 7 is USB's own max and gets no line.
        (long Tier, bool IsMax)? Limit(KindGlyph? of)
        {
            var (recommended, max) = limits(of);
            static bool Shown(long? tier) => tier is >= 1 and < TierBar.Tiers;
            if (Shown(recommended) && !(Shown(max) && max < recommended))
            {
                return (recommended!.Value, false);
            }
            return Shown(max) ? (max!.Value, true) : null;
        }
        var general = Limit(null);
        if (general is { } every)
        {
            lines.Add(new RulerLine(every.Tier, every.IsMax, null));
        }
        // Camera, microphone and speaker each get their own line where their limits differ; those with the same limit share
        // one. A limit at the general one's tier needs no line of its own.
        foreach (var same in new[] { KindGlyph.Camera, KindGlyph.Microphone, KindGlyph.Speaker }
            .Select(glyph => (Glyph: glyph, Limit: Limit(glyph)))
            .Where(each => each.Limit is { } own && own.Tier != general?.Tier)
            .GroupBy(each => each.Limit!.Value, each => each.Glyph))
        {
            lines.Add(new RulerLine(same.Key.Tier, same.Key.IsMax, Tag([.. same])));
        }
        return lines;
    }

    private static string Tag(IReadOnlyList<KindGlyph> glyphs) =>
        new[] { "C", "A", "M", "I", "O", "CI", "CO" }.First(tag => KindGlyphs.ForTag(tag).SequenceEqual(glyphs));

    // The tier bar: this row's tier on a 1 to 7 ruler with the philosophy's limit lines. Every row
    // gets the lines, so they run straight down the tree.
    private void SetBar(Context context, UsbDeviceKind? kind, int? tier)
    {
        BarWithComputer = null;
        BarTier = tier;
        var lines = RulerLines(of => context.TierLimits?.Invoke(of) ?? (null, null));
        // A new list each time would tell every row it changed; only a different set of lines does.
        if (!lines.SequenceEqual(BarLines))
        {
            BarLines = lines;
        }
    }

    private void Update(UsbNode node, DiagnosticReport report, IReadOnlyDictionary<string, CableMark> marks, Context context, bool last)
    {
        IsLast = last;
        // #370: a hub shown with its other half is judged by the worse half, and its line is on both halves' ports.
        var half = context.Layout.OtherHalves.GetValueOrDefault(node.Id);
        pairedPortId = half?.PortId;
        OtherHalfId = half?.Hub.Id;
        // #371: the selected philosophy's limit markings, of both halves of a hub shown as one, each once.
        IReadOnlyList<LimitBadge> badges = IsDisconnected ? [] : LimitBadge.For(new[] { node.Id, half?.Hub.Id }.OfType<string>()
            .SelectMany(id => context.Limits.GetValueOrDefault(id) ?? []));
        if (!badges.SequenceEqual(LimitBadges))
        {
            LimitBadges = badges;
            OnPropertyChanged(nameof(LimitBadges));
            OnPropertyChanged(nameof(LimitWarning));
        }
        var bus = half != null ? Strings.BusBoth
            : context.Layout.Buses.TryGetValue(node.Id, out var known) ? (known == UsbBus.Usb3 ? "USB 3" : "USB 2")
            : null;
        // #524: the speed the link runs at, a fact beside the bus; it changes no count. A hub shown as one has two links.
        var speed = half != null ? null : node.LinkSpeed switch
        {
            UsbLinkSpeed.Low => Strings.LinkSpeedLow,
            UsbLinkSpeed.Full => Strings.LinkSpeedFull,
            UsbLinkSpeed.High => Strings.LinkSpeedHigh,
            UsbLinkSpeed.Super => Strings.LinkSpeedSuper,
            UsbLinkSpeed.SuperPlus => Strings.LinkSpeedSuperPlus,
            _ => null,
        };
        Text = Describe(node, IsDisconnected, bus is null || speed is null ? bus ?? speed : $"{bus}, {speed}");
        SetField(ref systemName, node.SystemName, nameof(RowTip));
        SetField(ref listName, node.ListName, nameof(RowTip));
        IsDevice = node.Kind == UsbNodeKind.Device && !IsDisconnected;
        if (audio != node.Audio)
        {
            audio = node.Audio;
            OnKindShown();
            OnPropertyChanged(nameof(KindTip));
        }
        DeviceKind = node.DeviceKind;
        KindByUser = node.KindByUser;
        isHub = node.Kind == UsbNodeKind.Hub;
        isController = node.Kind == UsbNodeKind.Controller;
        // An unplugged device is no display now.
        IsDisplay = node.IsDisplayLink && !IsDisconnected;
        var marked = PortId == null ? null : marks.GetValueOrDefault(PortId) ?? (pairedPortId == null ? null : marks.GetValueOrDefault(pairedPortId));
        // #372: the cable menu offers the selected philosophy's models; the line's notes come from it too.
        models = context.Guide?.CableModels ?? [];
        if (!CableModels.Skip(1).SequenceEqual(models.Select(model => model.Name)))
        {
            CableModels = [Strings.CableModelOther, .. models.Select(model => model.Name)];
            cableModelIndex = null; // A choice in the old list means nothing in the new one: the marked model again.
            OnPropertyChanged(nameof(CableModels));
            OnPropertyChanged(nameof(CableModelIndex));
        }
        if (onComputerPort != (onComputerPort = PortId != null && context.Layout.PortHalves.Contains(PortId)))
        {
            OnPropertyChanged(nameof(CanBeHostCable));
            OnPropertyChanged(nameof(CableHost));
        }
        if (SetField(ref cableMark, marked, nameof(Mark)))
        {
            OnPropertyChanged(nameof(MarkIndex));
            OnPropertyChanged(nameof(IsUserMarked));
            OnPropertyChanged(nameof(MarkBadge));
            OnPropertyChanged(nameof(MarkShort));
        }
        var notes = CableNotes.For(context.Guide, cableMark);
        if (!notes.SequenceEqual(CableNoteLines))
        {
            CableNoteLines = notes;
            SetNote(notes.Count == 0 ? null : string.Join("\n", notes)); // The line's hover (#372).
        }
        Status = node.Kind is UsbNodeKind.Hub or UsbNodeKind.Device
            ? Worst([report.Connections.TryGetValue(node.Id, out var value) ? value : null,
                half != null && report.Connections.TryGetValue(half.Hub.Id, out var other) ? other : null])
            : null;
        // A USB 3 hub's two halves are one row: a fault or reconnect on either says so.
        bool On(IReadOnlySet<string> ids) => ids.Contains(node.Id) || (half != null && ids.Contains(half.Hub.Id));
        Label = Status is { } judged ? StatusLabels.Of(judged, On(report.Faults), On(report.Reconnects)) : null;
        SetCounts(node.Kind == UsbNodeKind.Controller ? TreeCounts([node], marks, computerHubs: context.ComputerHubs) : null);
        var depth = report.Depths.GetValueOrDefault(node.Id);
        if (half != null && report.Depths.GetValueOrDefault(half.Hub.Id) is { } halfDepth && (depth == null || halfDepth.Tier > depth.Tier))
        {
            depth = halfDepth;
        }
        // "Audio Tier 3, 1 hub in front": a camera's or audio device's kind before its tier; the row shows the kind as a badge.
        // The computer's own hubs (this computer measured, or a simulated laptop) never move the real tree: they are added
        // to the text as "Tier 3+1" and drawn as the dotted bar.
        var showsTier = !IsDisconnected && node.Kind is UsbNodeKind.Hub or UsbNodeKind.Device && depth != null;
        var extra = showsTier ? context.ComputerHubs?.Invoke(node.Id) ?? 0 : 0;
        TierText = showsTier ? DepthLine(depth!, extra) : null;
        Tier = TierText != null ? depth!.Tier : null;
        SetBar(context, DeviceKind, Tier);
        BarWithComputer = extra > 0 ? Tier + extra : null;
        DepthText = TierText != null && KindWord(DeviceKind) is { } word ? word + " " + TierText : TierText;
        PortType = node.Kind == UsbNodeKind.Port && node.UsbC == true ? Strings.UsbCPort : null;

        // Below a disconnected hub, everything that was behind it is disconnected too.
        var wanted = node.Children
            .Where(child => child.Kind != UsbNodeKind.Port || Shown(child, report, context.Layout))
            .Select(child => (Node: child, Disconnected: IsDisconnected))
            .ToList();
        if (node.Kind == UsbNodeKind.Port && wanted.Count == 0 && !IsDisconnected)
        {
            // A disconnected device is shown at its last port, without what was behind it.
            wanted.AddRange(Kept(node, report, context.Layout).Select(kept => (kept, true)));
        }
        var monitors = context.Linked.GetValueOrDefault(node.Id) ?? [];
        UpdateChildren(wanted, report, marks, context, node.Kind == UsbNodeKind.Port ? node.Id : null,
            Children.Count(child => child.IsMonitorItem), monitors.Count > 0);
        UpdateMonitors(monitors, wanted.Count, report);
        if (node.Kind == UsbNodeKind.Port)
        {
            // A port with something on it folds into the rows of what is on it (#264): a connected hub or device, or the
            // disconnected devices kept at it. A port with a problem keeps its own row, with them below it.
            isFolded = node.Problem == null && Children.Count > 0;
            PortBadge = PortType;
            // #370: a half of a computer port shown as a row is no row, and what is on it needs no port box: the row is the port.
            isHalf = isFolded && context.Layout.PortHalves.Contains(node.Id);
            var boxed = isFolded && !isHalf;
            foreach (var child in Children)
            {
                child.HoverPortId = boxed ? node.Id : null;
                child.PortNumber = boxed ? node.PortNumber?.ToString(CultureInfo.CurrentCulture) ?? node.Name : null;
                child.PortName = boxed ? node.Name : null;
                child.PortBadge = boxed ? PortType : null;
            }
        }
        UpdateRows();
        PathStatus = Worst(Children.Select(child => child.PathStatus).Prepend(Status));
        if (SetField(ref displayBelow, Children.Any(child => child.IsDisplay || child.displayBelow), nameof(DisplayNote)))
        {
            OnPropertyChanged(nameof(HasDisplayBelow));
        }
    }

    /// <summary>
    /// "Tier 4, 2 hubs in front" (#307): the hubs in front are information only, and are left out when there are none.
    /// </summary>
    internal static string DepthLine(ConnectionDepth depth, int computerHubs = 0)
    {
        var tier = TierWithComputer(depth.Tier, computerHubs);
        return depth.HubsInFront switch
        {
            0 => string.Format(CultureInfo.CurrentCulture, Strings.NodeDepthTip, tier),
            1 => string.Format(CultureInfo.CurrentCulture, Strings.NodeDepthTipOneHub, tier),
            _ => string.Format(CultureInfo.CurrentCulture, Strings.NodeDepthTipHubs, tier, depth.HubsInFront),
        };
    }

    private void UpdateChildren(
        IReadOnlyList<(UsbNode Node, bool Disconnected)> wanted, DiagnosticReport report, IReadOnlyDictionary<string, CableMark> marks,
        Context context, string? portId, int trailing, bool followed)
    {
        // The trailing monitor items (the host's Displays group, a USB node's linked monitors) stay after the USB children;
        // when there are any, the last USB child is not the last item.
        for (var i = 0; i < wanted.Count; i++)
        {
            var (child, disconnected) = wanted[i];
            var childIsLast = i == wanted.Count - 1 && !followed;
            var existing = Children.FirstOrDefault(item => item.Id == child.Id && item.IsDisconnected == disconnected);
            if (existing == null)
            {
                // A disconnected device has nothing behind it now, so its line cannot be marked.
                var item = new NodeViewModel(child.Id, disconnected ? null : portId, disconnected, hasLine: true, mark, resetAll);
                item.Update(child, report, marks, context, childIsLast);
                Children.Insert(i, item);
                continue;
            }
            var at = Children.IndexOf(existing);
            if (at != i)
            {
                Children.Move(at, i);
            }
            existing.Update(child, report, marks, context, childIsLast);
        }
        while (Children.Count > wanted.Count + trailing)
        {
            Children.RemoveAt(wanted.Count);
        }
    }

    // "Hubs: 4 (3+1), devices: 7, deepest tier: 4" (#217, #298, #307): the sum of the hubs on each bus and, in brackets, per bus in a
    // fixed order, USB 2, USB 3 (#195), then any USB4 routers (#359). The deepest tier is of any bus. Without any known bus there are no brackets. "At least" when a hub, port or bus could not be read; a hub on a port whose bus is unknown
    // is in the total but on neither bus. Null when nothing is connected.
    private static CountsText? TreeCounts(IReadOnlyList<UsbNode> tree, IReadOnlyDictionary<string, CableMark> marks,
        IReadOnlyList<UsbNode>? ports = null, Func<string, int>? computerHubs = null)
    {
        if (Count(tree, marks, ports) is not { } counted)
        {
            return null;
        }
        var (all, perBus, devices, atLeast) = counted;
        var hubs = string.Format(CultureInfo.CurrentCulture, atLeast ? Strings.CountsHubsAtLeast : Strings.CountsHubs, all.Hubs);
        var depth = string.Format(CultureInfo.CurrentCulture, atLeast ? Strings.CountsDevicesAtLeast : Strings.CountsDevices, devices)
            + string.Format(CultureInfo.CurrentCulture, atLeast ? Strings.CountsDepthAtLeast : Strings.CountsDepth,
                DeepestText(tree, marks, computerHubs, ports));
        if (!perBus.AnyBusKnown)
        {
            return new CountsText(hubs, HubsText(counted), RoutersText(perBus), null, null, depth);
        }
        string Number(BusCounts bus) => bus.Hubs.ToString(CultureInfo.CurrentCulture);
        return new CountsText(hubs, HubsText(counted), RoutersText(perBus), Number(perBus.Usb2), Number(perBus.Usb3), depth);
    }

    /// <summary>
    /// The deepest tier as a row says it: "4", or "4+1" with the computer's own hubs in front. The row with the highest sum
    /// speaks, on a tie the one deepest in the real tree. "0" when nothing is counted there.
    /// </summary>
    /// <param name="ports">As in <see cref="Count"/>.</param>
    /// <param name="bus">Only what is on this bus; null for every bus.</param>
    internal static string DeepestText(IReadOnlyList<UsbNode> tree, IReadOnlyDictionary<string, CableMark> marks,
        Func<string, int>? computerHubs, IReadOnlyList<UsbNode>? ports = null, UsbBus? bus = null)
    {
        var buses = bus == null ? null : TopologyCounts.Buses(tree);
        var (tier, extra) = TopologyCounts.Depths(tree, marks, ports == null ? null : PortIds(ports).ToHashSet())
            .Where(each => buses == null || buses[each.Key] == bus)
            .Select(each => (each.Value.Tier, Extra: computerHubs?.Invoke(each.Key) ?? 0))
            .OrderByDescending(each => each.Tier + each.Extra).ThenByDescending(each => each.Tier)
            .FirstOrDefault();
        return TierWithComputer(tier, extra);
    }

    // The tier as the tree counts it, then the computer's own hubs added: "3+1".
    private static string TierWithComputer(int tier, int computerHubs) => computerHubs > 0
        ? string.Create(CultureInfo.CurrentCulture, $"{tier}+{computerHubs}")
        : tier.ToString(CultureInfo.CurrentCulture);

    /// <summary>
    /// "Hubs: 3 (2+1)" (#298, #359): the sum of the hubs on each bus, then in brackets those on USB 2 and USB 3, then any USB4 routers;
    /// "Hubs: 3" when no bus is known; "at least" as in <see cref="CountedTree.AtLeast"/>.
    /// </summary>
    internal static string HubsText(CountedTree counted) =>
        string.Format(CultureInfo.CurrentCulture, counted.AtLeast ? Strings.CountsHubsAtLeast : Strings.CountsHubs, HubsNumbers(counted))
        + RoutersText(counted.PerBus);

    /// <summary>" · USB4 routers: 1" when a controller reports a USB4 router (#359); empty otherwise.</summary>
    internal static string RoutersText(PerBusCounts perBus) => perBus.Usb4Routers is > 0 and var routers
        ? string.Format(CultureInfo.CurrentCulture, Strings.CountsRouters, routers)
        : "";

    /// <summary>The numbers of <see cref="HubsText"/> without the label and without "at least": "3 (2+1)" or "3".</summary>
    internal static string HubsNumbers(CountedTree counted) => counted.PerBus.AnyBusKnown
        ? string.Format(CultureInfo.CurrentCulture, Strings.CountsHubsPerBus, counted.All.Hubs,
            counted.PerBus.Usb2.Hubs, counted.PerBus.Usb3.Hubs)
        : counted.All.Hubs.ToString(CultureInfo.CurrentCulture);

    /// <summary>The counts of a tree, as the row counter and the side panel's table (#265) show them.</summary>
    /// <param name="All">All buses together: the sum of the hubs on each bus (#298), and the deepest tier of any bus.</param>
    /// <param name="PerBus">The same per bus; a hub or device on a port whose bus is not reported is on neither.</param>
    /// <param name="Devices">The connected devices, hubs not counted (<see cref="TopologyCounts.DeviceCount"/>, #307).</param>
    /// <param name="AtLeast">
    /// A hub, port or controller could not be read, or a counted hub or device is on a port whose bus is not reported
    /// while another bus is: the numbers are minimums.
    /// </param>
    internal sealed record CountedTree(BusCounts All, PerBusCounts PerBus, int Devices, bool AtLeast);

    /// <summary>
    /// Counts <paramref name="tree"/> for the row counter and the side panel's table (#265), so both follow one rule;
    /// the user's marks in <paramref name="marks"/> count in the tiers and hubs. Null when nothing is connected.
    /// </summary>
    /// <param name="ports">
    /// Only one computer port: its halves, with what is on them. The tiers still count from the computer, so they are the
    /// same as on the host's row. Null for the whole tree.
    /// </param>
    internal static CountedTree? Count(IReadOnlyList<UsbNode> tree, IReadOnlyDictionary<string, CableMark> marks,
        IReadOnlyList<UsbNode>? ports = null)
    {
        IReadOnlySet<string>? onPorts = ports == null ? null : PortIds(ports).ToHashSet();
        var depths = TopologyCounts.Depths(tree, marks, onPorts).Values;
        var perBus = TopologyCounts.PerBus(tree, marks, onPorts);
        var atLeast = TopologyCounts.Unreadable(ports ?? tree).Any() || (perBus.AnyBusKnown && perBus.BusUnknown);
        if (!depths.Any() && !atLeast)
        {
            return null;
        }
        return new CountedTree(
            new BusCounts(perBus.Hubs, depths.Select(depth => depth.Tier).DefaultIfEmpty(0).Max()),
            perBus, TopologyCounts.DeviceCount(tree, onPorts), atLeast);
    }

    // Every port in and below these nodes.
    private static IEnumerable<string> PortIds(IEnumerable<UsbNode> nodes) => nodes
        .SelectMany(node => PortIds(node.Children).Prepend(node.Kind == UsbNodeKind.Port ? node.Id : null)).OfType<string>();

    /// <summary>
    /// The counts in pieces, so the window can show "(3+1)" with the hubs of each bus in bold; hovering shows the text
    /// and which bus is which. The text (tree as text, report) is the same: "Hubs: 4 (3+1), ..." (#298).
    /// </summary>
    /// <param name="Hubs">The hubs label with the total only: "Hubs: 4".</param>
    /// <param name="HubsText">The same with the hubs per bus and any routers: "Hubs: 4 (3+1) · USB4 routers: 1".</param>
    /// <param name="Routers">The routers part, " · USB4 routers: 1", or empty (#359).</param>
    /// <param name="Depth">What follows the hubs: ", devices: 7, deepest tier: 4".</param>
    private sealed record CountsText(string Hubs, string HubsText, string Routers, string? Usb2, string? Usb3, string Depth)
    {
        public string Head => Usb2 == null ? Hubs : Hubs + " (";

        public string Tail => (Usb2 == null ? "" : ")") + Routers + Depth;

        public string Tip => Usb2 == null ? ToString() : ToString() + Environment.NewLine + Strings.CountsPerBusTip;

        public override string ToString() => HubsText + Depth;
    }

    // The name, with the vendor and product id and the bus of its port (#370) in brackets when known: "WPP20 (2A28:0020, USB 2)".
    // A USB4 router has its own row below its port (#359, #370), so a controller is named alone.
    private static string Describe(UsbNode node, bool isDisconnected, string? bus = null)
    {
        var name = (node.VendorId, node.ProductId, bus) switch
        {
            ({ } vendor, { } product, null) => string.Format(CultureInfo.CurrentCulture, Strings.NodeWithIds, node.Name, vendor, product),
            ({ } vendor, { } product, { } known) => string.Format(CultureInfo.CurrentCulture, Strings.NodeWithIdsAndBus, node.Name, vendor, product, known),
            (_, _, { } known) => string.Format(CultureInfo.CurrentCulture, Strings.NodeWithBus, node.Name, known),
            _ => node.Name,
        };
        if (isDisconnected)
        {
            return string.Format(CultureInfo.CurrentCulture, Strings.NodeDisconnected, name);
        }
        return node.Problem == null ? name : string.Format(CultureInfo.CurrentCulture, Strings.NodeProblem, name, node.Problem);
    }
}
