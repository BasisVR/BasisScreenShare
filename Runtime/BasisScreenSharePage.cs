using System;
using System.Collections.Generic;
using System.Globalization;
using Basis;
using Basis.BasisUI;
using Basis.Scripts.Networking;
using Basis.Scripts.UI.UI_Panels;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static BasisScreenSharePageParts;

/// <summary>
/// The screen sharing page: how the share stands and its one button, what to share, the two choices that belong to it, and
/// closed sections for the rest.
/// </summary>
public sealed class BasisScreenSharePage : MonoBehaviour
{
    private const float LiveSeconds = 0.5f, UnseenSeconds = 0.15f;
    private const float TileHeight = 178f, TileNameHeight = 44f, TileSpacing = 12f, LineHeight = 84f;
    private const string OwnScreenId = "own", StylePlain = "Button", StyleMain = "Button Standard", StyleDanger = "Button Danger";
    private const string EyeOff = "Packages/com.basis.sdk/Textures/Runtime/eye-off-outline.png";

    private RectTransform _page;

    private PanelElementDescriptor _look;
    private Image _well, _dot;
    private BasisScreenSharePicture _livePicture;
    private TextMeshProUGUI _title, _first, _second;
    private PanelButton _remove, _main;
    private Action _mainAction;
    private bool _placing;

    private RectTransform _caption;
    private PanelElementDescriptor _tileCard;
    private readonly List<BasisScreenShareNative.Source> _listed = new List<BasisScreenShareNative.Source>(), _sources = new List<BasisScreenShareNative.Source>();
    private readonly List<int> _places = new List<int>();
    private readonly List<Tile> _tiles = new List<Tile>();
    private readonly List<GameObject> _tileRows = new List<GameObject>();
    private string _picked;
    private bool _all, _sourcesRead;

    private PanelElementDescriptor _choices;
    private PanelDropdown _sound, _showOn;
    private bool? _programOffered;
    private readonly List<BasisMediaPlayer> _players = new List<BasisMediaPlayer>();
    private string _showOnKey;

    private PanelSectionToggle _quality, _others;
    private PanelElementDescriptor _qualityBox, _othersBox;
    private PanelToggle _cursor;
    private RectTransform _list;
    private readonly List<BasisScreenShareClient.Remote> _remotes = new List<BasisScreenShareClient.Remote>();
    private readonly List<Line> _lines = new List<Line>();

    private BasisScreenShare _watched;
    private Action _whenUnseen;
    private float _unseenAt, _nextLive;
    private bool _built;

    private sealed class Tile
    {
        public PanelButton Button;
        public BasisScreenShareNative.Source Source;
        public BasisScreenSharePicture Picture;
        public GameObject Live;
        public bool Picked;
    }

    private sealed class Line
    {
        public BasisScreenShareClient.Remote Remote;
        public GameObject Row;
        public BasisScreenSharePicture Picture;
        public Image Icon;
        public TextMeshProUGUI Name, About;
        public PanelButton Button;
        public bool? Hidden;
    }

    private struct Status
    {
        public string Title, First, Second, Main, MainStyle, Refused;
        public Color? Dot;
        public bool FirstWarns, SecondWarns, Live, Remove;
        public Action Action;
    }

    // ---- Life ----------------------------------------------------------------------------------------

    internal void Build(RectTransform page)
    {
        _page = page;
        PanelScrollMemory.Attach(page, "screenShare");
        BuildStatus();
        BuildSources();
        BuildChoices();
        _quality = AddSection(page, "screenShare.pictureQuality", false, BuildQuality, out _qualityBox);
        _others = AddSection(page, "screenShare.others", BasisScreenShareClient.Local == null, BuildOthers, out _othersBox);
        _others.Descriptor.AddSearchWords("screenShare.viewing");
        _built = true;
        ReloadSources();
        Refresh();
    }

    private void OnEnable()
    {
        BasisMediaPlayerRegistry.OnChanged += Refresh;
        BasisScreenShareSettings.Resolution.OnChanged += HandleSetting;
        BasisScreenShareSettings.FrameRate.OnChanged += HandleSetting;
        if (_built)
        {
            Refresh();
            RequestPictures(true);
        }
    }

    private void OnDisable()
    {
        BasisMediaPlayerRegistry.OnChanged -= Refresh;
        BasisScreenShareSettings.Resolution.OnChanged -= HandleSetting;
        BasisScreenShareSettings.FrameRate.OnChanged -= HandleSetting;
        Watch(null);
        DropPictures();
        RunWhenUnseen();
    }

    private void HandleSetting(string _) => ShowHeadings();

    private void Update()
    {
        PumpPictures();
        if (_whenUnseen != null && Time.unscaledTime >= _unseenAt)
        {
            RunWhenUnseen();
        }
        if (Time.unscaledTime >= _nextLive)
        {
            ShowStatus();
            ShowLines();
        }
    }

    private void Watch(BasisScreenShare local)
    {
        if (ReferenceEquals(_watched, local))
        {
            return;
        }
        if (!ReferenceEquals(_watched, null))
        {
            _watched.Changed -= Refresh;
        }
        _watched = local;
        if (!ReferenceEquals(_watched, null))
        {
            _watched.Changed += Refresh;
        }
    }

    internal void Refresh()
    {
        if (!_built || !isActiveAndEnabled)
        {
            return;
        }
        BasisScreenShare local = BasisScreenShareClient.Local;
        Watch(local);
        ShowStatus();
        bool own = local != null && BasisScreenShareNative.CanShare;
        bool moved = Show(_caption, own);
        moved |= Show(_tileCard, own);
        if (_quality.gameObject.activeSelf != own)
        {
            PanelSectionToggleHelpers.SetSectionVisible(_quality, _qualityBox, own);
            _quality.Descriptor.LeftOutOfSearch = !own;
            moved = true;
        }
        if (own)
        {
            if (local.IsSharing && !string.IsNullOrEmpty(local.SourceId) && _whenUnseen == null)
            {
                _picked = local.SourceId;
            }
            ShowTiles();
            RequestPictures(false);
        }
        moved |= ShowChoices(own ? local : null);
        ShowHeadings();
        moved |= FillLines();
        ShowLines();
        if (moved)
        {
            Relayout(_page, _page);
        }
    }

    // ---- How it stands -------------------------------------------------------------------------------

    private void BuildStatus()
    {
        _look = AddCard(_page);
        RectTransform line = AddLine(_look.ContentParent, "Status", 0f, 16f);
        line.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(4, 4, 4, 4);
        line.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        LayoutElement height = line.GetComponent<LayoutElement>();
        height.minHeight = 84f;
        height.preferredHeight = -1f;
        _well = AddWell(line, _look);
        Fix(_well, 214f, 120f);
        _livePicture = AddPicture(_well.rectTransform, AddressableAssets.Sprites.Computer, 48f, BasisWaveformGraphic.ResolveOverlayMaterial(), out Image _);
        _dot = AddShape(line, "Dot", 8f, _look);
        Fix(_dot, 16f, 16f);
        RectTransform words = AddWords(line);
        _title = AddLabel(words, "Title", _look.TitleLabel, _look.TitleLabel.fontSize, TextAlignmentOptions.MidlineLeft);
        _first = AddLabel(words, "First", _look.DescriptionLabel, SmallText, TextAlignmentOptions.TopLeft);
        _second = AddLabel(words, "Second", _look.DescriptionLabel, SmallText, TextAlignmentOptions.TopLeft);
        // A reason can be long, and it is what the player needs to read.
        _first.textWrappingMode = _second.textWrappingMode = TextWrappingModes.Normal;
        _first.enableAutoSizing = _second.enableAutoSizing = false;
        _remove = AddButton(line, PanelButton.ButtonStyles.Default, 260f, 64f, RowText);
        _remove.ButtonStyling.SetStyle(StyleDanger);
        _remove.Descriptor.SetTitle(BasisLocalization.Get("screenShare.remove"));
        _remove.Descriptor.SetTooltip(BasisLocalization.Get("screenShare.remove.tooltip"));
        _remove.OnClicked += Remove;
        _main = AddButton(line, PanelButton.ButtonStyles.StandardButton, 320f, 76f, 26f);
        _main.OnClicked += () => _mainAction?.Invoke();
    }

    private void ShowStatus()
    {
        _nextLive = Time.unscaledTime + LiveSeconds;
        BasisScreenShare local = BasisScreenShareClient.Local;
        Status now = Describe(local);
        string before = _first.text + _second.text;
        Color plain = _look.DescriptionLabel.color, caution = Palette.CautionColor;
        Set(_title, now.Title);
        Set(_first, now.First);
        Set(_second, now.Second);
        _first.color = now.FirstWarns ? caution : now.Live ? _look.TitleLabel.color : plain;
        _second.color = now.SecondWarns ? caution : plain;
        bool moved = before != _first.text + _second.text;
        moved |= Show(_dot, now.Dot.HasValue);
        _dot.color = now.Dot ?? Color.clear;
        moved |= Show(_well, now.Live);
        moved |= Show(_remove, now.Remove);
        moved |= Show(_main, now.Main != null);
        _mainAction = now.Action;
        if (now.Main != null)
        {
            _main.Descriptor.SetTitle(BasisLocalization.Get(now.Main));
            if (_main.ButtonStyling.ColorStyle != now.MainStyle)
            {
                _main.ButtonStyling.SetStyle(now.MainStyle);
            }
            if (_main.IsInteractable != (now.Refused == null))
            {
                _main.SetInteractable(now.Refused == null, now.Refused);
            }
        }
        BasisMediaPlayer player = !now.Live ? null : local.WorldTarget != null ? local.WorldTarget : local.Player;
        ShowVideo(_livePicture, player);
        if (moved)
        {
            Relayout(_title.rectTransform.parent, _page);
        }
    }

    private static void ShowVideo(BasisScreenSharePicture picture, BasisMediaPlayer player)
    {
        picture.Show(player != null ? player.OutputTexture : null, player != null && player.OutputFrameIsTopLeftOrigin);
    }

    private Status Describe(BasisScreenShare local)
    {
        if (!BasisScreenShareNative.CanShare)
        {
            return new Status { Title = BasisLocalization.Get(local == null ? "screenShare.noScreen" : "screenShare.notSharing"), Dot = Palette.CautionColor, First = BasisLocalization.Get(BasisScreenShareNative.UnsupportedKey), FirstWarns = true, Remove = local != null };
        }
        if (local == null)
        {
            return new Status
            {
                Title = BasisLocalization.Get("screenShare.noScreen"), First = BasisLocalization.Get("screenShare.noScreen.hint"),
                Main = "screenShare.place", MainStyle = StyleMain, Action = PlaceScreen
            };
        }
        Status ready = new Status { Title = BasisLocalization.Get("screenShare.notSharing"), Remove = true, Main = "screenShare.start", MainStyle = StyleMain, Action = StartSharing };
        if (!BasisScreenShareNative.PluginCurrent)
        {
            ready.Main = null;
            return Warn(ready, BasisLocalization.Get(Application.isEditor ? "screenShare.error.restart" : "screenShare.error.pluginMissing"));
        }
        bool connected = BasisNetworkConnection.LocalPlayerIsConnected, unsupported = connected && !BasisScreenShareClient.Available;
        switch (local.State)
        {
            case BasisScreenShare.ShareState.Error:
                ready.Title = BasisLocalization.Get("screenShare.stopped");
                ready = Warn(ready, local.StatusError);
                ready.Dot = Palette.DangerColor;
                return ready;
            case BasisScreenShare.ShareState.Idle when BasisScreenShareClient.LockedForMe:
                ready.Refused = BasisLocalization.Get("screenShare.status.locked");
                return Warn(ready, ready.Refused);
            case BasisScreenShare.ShareState.Idle when unsupported:
                return Warn(ready, BasisLocalization.Get("screenShare.hint.unsupportedServer"));
            case BasisScreenShare.ShareState.Idle when !connected:
                return Warn(ready, BasisLocalization.Get("screenShare.hint.offline"));
            case BasisScreenShare.ShareState.Idle:
                ready.First = BasisLocalization.Get("screenShare.hint.pick");
                return ready;
        }
        BasisScreenShareNative.Status capture = local.CaptureStatus;
        Status running = new Status { Main = "screenShare.stop", MainStyle = StyleDanger, Action = StopSharing };
        if (local.State == BasisScreenShare.ShareState.Starting)
        {
            running.Title = BasisLocalization.Get("screenShare.status.starting");
            running.Dot = Palette.AccentColor;
            if (unsupported)
            {
                return Warn(running, BasisLocalization.Get("screenShare.hint.unsupportedServer"));
            }
            bool systemAsks = !local.CameraSource && (BasisScreenShareNative.IsLinux || BasisScreenShareNative.IsAndroid || BasisScreenShareNative.IsWeb || local.PortalSource);
            running.First = capture != null && capture.awaiting ? BasisLocalization.Get("screenShare.status.webClick")
                : systemAsks && capture != null && !capture.Running ? BasisLocalization.Get("screenShare.status.choose")
                : local.SourceName;
            return running;
        }
        if (local.State == BasisScreenShare.ShareState.Waiting)
        {
            running.Title = BasisLocalization.Get("screenShare.status.starting");
            running.Dot = Palette.AccentColor;
            running.First = BasisLocalization.Get("screenShare.status.waiting", local.SourceName);
            return running;
        }
        running.Live = true;
        running.Title = BasisLocalization.Get("screenShare.live", local.TotalViewers);
        running.Dot = Palette.SuccessColor;
        running.First = local.SourceName;
        if (BasisScreenShareWorldScreens.LastShowFailed)
        {
            running.Second = BasisLocalization.Get("screenShare.showOn.failed");
            running.SecondWarns = true;
        }
        else if (capture != null && !capture.audio && !local.CameraSource && BasisScreenShareSettings.ShareAudio.RawValue && !string.IsNullOrEmpty(capture.audio_error))
        {
            running.Second = BasisLocalization.Get("screenShare.status.noAudio", BasisScreenShareNative.Localize(capture.audio_error));
            running.SecondWarns = true;
        }
        else if (capture != null && capture.width > 0)
        {
            running.Second = Size(capture.width, capture.height) + ", " + (local.CurrentKbps / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " Mb/s";
        }
        if (running.SecondWarns)
        {
            running.Dot = Palette.CautionColor;
        }
        return running;
    }

    private static Status Warn(Status status, string reason)
    {
        status.First = reason;
        status.FirstWarns = true;
        status.Dot = Palette.CautionColor;
        return status;
    }

    private static string Size(int width, int height) => width.ToString(CultureInfo.InvariantCulture) + "×" + height.ToString(CultureInfo.InvariantCulture);

    // ---- The buttons ---------------------------------------------------------------------------------

    private void PlaceScreen()
    {
        if (_placing || BasisScreenShareClient.Local != null)
        {
            return;
        }
        BasisDataStoreItemKeys.ItemKey[] items = EmbeddedItems.HardcodedKeys;
        for (int Index = 0; Index < items.Length; Index++)
        {
            if (items[Index].Url == BasisScreenShare.SpawnUrl)
            {
                _placing = true;
                PlaceFromLibrary(items[Index]);
                return;
            }
        }
    }

    // The same call as Spawn in the Library: it closes the menu, lets the player aim and says itself what went wrong.
    private async void PlaceFromLibrary(BasisDataStoreItemKeys.ItemKey item)
    {
        await LibraryProvider.LoadSelectedItem(item);
        _placing = false;
    }

    private static void Remove()
    {
        if (BasisScreenShareClient.Local != null)
        {
            BasisScreenShareClient.Local.RemoveScreen();
        }
    }

    private void StopSharing()
    {
        _whenUnseen = null;
        if (BasisScreenShareClient.Local != null)
        {
            BasisScreenShareClient.Local.StopSharing();
        }
        Refresh();
    }

    private void StartSharing()
    {
        BasisScreenShare local = BasisScreenShareClient.Local;
        if (local == null || local.IsSharing || _whenUnseen != null)
        {
            return;
        }
        BasisScreenShareNative.Source source = Picked();
        BasisScreenSharePanelProvider.ConfirmShare(source, () => OnceUnseen(source, () =>
        {
            if (BasisScreenShareClient.Local == local && !local.IsSharing)
            {
                local.StartSharing(source);
            }
        }), null);
    }

    private void Pick(BasisScreenShareNative.Source source)
    {
        BasisScreenShare local = BasisScreenShareClient.Local;
        if (local == null || _whenUnseen != null)
        {
            return;
        }
        if (!local.IsSharing)
        {
            _picked = source.id;
            Refresh();
            return;
        }
        if (source.id == local.SourceId)
        {
            return;
        }
        BasisScreenSharePanelProvider.ConfirmShare(source, () => OnceUnseen(source, () =>
        {
            if (BasisScreenShareClient.Local == local && local.IsSharing && source.id != local.SourceId)
            {
                local.Recast(source);
            }
        }), null);
    }

    /// <summary>
    /// A display shows the menu to everyone who watches. The pictures of the player's windows are taken off it first, and the
    /// share starts when the display no longer has them on.
    /// </summary>
    private void OnceUnseen(BasisScreenShareNative.Source source, Action share)
    {
        if (this == null || !isActiveAndEnabled || !ShowsMenu(source) || !DropPictures())
        {
            share();
            if (this != null)
            {
                Refresh();
            }
            return;
        }
        _whenUnseen = share;
        _unseenAt = Time.unscaledTime + UnseenSeconds;
    }

    private void RunWhenUnseen()
    {
        Action share = _whenUnseen;
        _whenUnseen = null;
        if (share != null)
        {
            share();
            Refresh();
        }
    }

    // ---- What to share -------------------------------------------------------------------------------

    private void BuildSources()
    {
        _caption = AddLine(_page, "What to Share", 52f, 12f);
        _caption.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(8, 0, 4, 4);
        TextMeshProUGUI caption = AddLabel(_caption, "Caption", _look.DescriptionLabel, SmallText, TextAlignmentOptions.MidlineLeft);
        caption.SetText(BasisLocalization.Get("screenShare.what"));
        LayoutElement room = caption.gameObject.AddComponent<LayoutElement>();
        room.minWidth = room.preferredWidth = 0f;
        room.flexibleWidth = 1f;

        PanelButton reload = AddButton(_caption, PanelButton.ButtonStyles.Default, 200f, 44f, SmallText);
        string title = BasisLocalization.Get("screenShare.refreshSources");
        TextMeshProUGUI label = reload.Descriptor.TitleLabel;
        label.margin = new Vector4(46f, 2f, 14f, 2f);
        reload.Descriptor.SetTitle(title);
        label.fontSize = SmallText;
        Fix(reload, Mathf.Clamp(Mathf.Ceil(label.GetPreferredValues(title, float.PositiveInfinity, float.PositiveInfinity).x) + 68f, 160f, 360f), 44f);
        Place(AddIcon(reload.transform, AddressableAssets.Sprites.Reset, Color.white).rectTransform, new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(22f, 22f));
        reload.OnClicked += () =>
        {
            ReloadSources();
            Refresh();
        };
        _tileCard = AddCard(_page);
    }

    private void ReloadSources()
    {
        _listed.Clear();
        if (BasisScreenShareClient.Local != null && BasisScreenShareNative.CanShare)
        {
            _listed.AddRange(BasisScreenShare.Sources());
            _sourcesRead = true;
        }
        BasisScreenShareTiles.Sort(_listed, _sources);
        if (IndexOf(_picked) < 0)
        {
            _picked = null;
            for (int Index = 0; Index < _sources.Count; Index++)
            {
                if (_sources[Index].primary)
                {
                    _picked = _sources[Index].id;
                    break;
                }
            }
            if (_picked == null && _sources.Count > 0)
            {
                _picked = _sources[0].id;
            }
        }
        ClearTiles();
        RequestPictures(true);
    }

    private int IndexOf(string id)
    {
        for (int Index = 0; Index < _sources.Count; Index++)
        {
            if (_sources[Index].id == id)
            {
                return Index;
            }
        }
        return -1;
    }

    private BasisScreenShareNative.Source Picked()
    {
        int index = IndexOf(_picked);
        return index >= 0 ? _sources[index] : null;
    }

    private void ClearTiles()
    {
        for (int Index = 0; Index < _tiles.Count; Index++)
        {
            _tiles[Index].Picture.Show(null, false);
        }
        _tiles.Clear();
        _guarded.Clear();
        for (int Index = 0; Index < _tileRows.Count; Index++)
        {
            BasisScreenSharePageParts.Remove(_tileRows[Index]);
        }
        _tileRows.Clear();
    }

    private void ShowTiles()
    {
        if (!_sourcesRead)
        {
            // The screen came while the page was open.
            ReloadSources();
        }
        if (_tileRows.Count == 0 || (_tiles.Count > 0 && !HasTile(_picked) && IndexOf(_picked) >= 0))
        {
            ClearTiles();
            MakeTiles();
            Relayout(_tileCard.ContentParent, _page);
        }
        BasisScreenShare local = BasisScreenShareClient.Local;
        string shared = local.IsSharing ? local.SourceId : null;
        for (int Index = 0; Index < _tiles.Count; Index++)
        {
            Tile tile = _tiles[Index];
            bool picked = tile.Source.id == _picked, live = tile.Source.id == shared && local.State == BasisScreenShare.ShareState.Live;
            if (tile.Picked != picked)
            {
                tile.Picked = picked;
                tile.Button.ButtonStyling.SetStyle(picked ? StyleMain : StylePlain);
            }
            if (tile.Live.activeSelf != live)
            {
                tile.Live.SetActive(live);
            }
        }
    }

    private bool HasTile(string id)
    {
        for (int Index = 0; Index < _tiles.Count; Index++)
        {
            if (_tiles[Index].Source.id == id)
            {
                return true;
            }
        }
        return false;
    }

    private void MakeTiles()
    {
        if (_sources.Count == 0)
        {
            RectTransform empty = AddLine(_tileCard.ContentParent, "Empty", 60f, 0f);
            _tileRows.Add(empty.gameObject);
            AddLabel(empty, "None", _look.DescriptionLabel, SmallText, TextAlignmentOptions.MidlineLeft).SetText(BasisLocalization.Get("screenShare.source.none"));
            return;
        }
        BasisScreenShareTiles.Places(_sources.Count, IndexOf(_picked), _all, _places);
        int more = _sources.Count - _places.Count, count = _places.Count + (more > 0 ? 1 : 0);
        for (int First = 0; First < count; First += BasisScreenShareTiles.PerRow)
        {
            RectTransform row = AddLine(_tileCard.ContentParent, "Tiles", TileHeight, TileSpacing);
            _tileRows.Add(row.gameObject);
            for (int Index = First; Index < First + BasisScreenShareTiles.PerRow; Index++)
            {
                RectTransform place = AddRect(row, "Place");
                LayoutElement layout = place.gameObject.AddComponent<LayoutElement>();
                layout.minWidth = layout.preferredWidth = 0f;
                layout.flexibleWidth = 1f;
                layout.minHeight = layout.preferredHeight = TileHeight;
                if (Index < _places.Count)
                {
                    _tiles.Add(MakeTile(place, _sources[_places[Index]]));
                }
                else if (Index < count)
                {
                    MakeMore(place, more);
                }
            }
        }
    }

    private static PanelButton MakePlaceButton(RectTransform place)
    {
        PanelButton button = PanelButton.CreateNew(PanelButton.ButtonStyles.Default, place);
        button.ExcludeFromShare = true;
        button.Descriptor.LeftOutOfSearch = true;
        Fill(button.rectTransform);
        return button;
    }

    private Tile MakeTile(RectTransform place, BasisScreenShareNative.Source source)
    {
        PanelButton button = MakePlaceButton(place);
        Tile tile = new Tile { Button = button, Source = source };
        button.OnClicked += () => Pick(source);
        string icon = source.IsCamera ? AddressableAssets.Sprites.Camera : source.IsMonitor || source.IsPortal ? AddressableAssets.Sprites.Computer : AddressableAssets.Sprites.Select;

        Image well = AddWell(button.transform, _look);
        Fill(well.rectTransform, 8f, TileNameHeight, 8f, 8f);
        tile.Picture = AddPicture(well.rectTransform, icon, 56f, PictureMaterial(), out Image _);
        _guarded.Add(tile.Picture);

        Place(AddIcon(button.transform, icon, Color.white).rectTransform, Vector2.zero, new Vector2(14f, 11f), new Vector2(22f, 22f));
        TextMeshProUGUI name = button.Descriptor.TitleLabel;
        button.Descriptor.DisableRichText();
        name.parseCtrlCharacters = false;
        name.margin = Vector4.zero;
        name.alignment = TextAlignmentOptions.MidlineLeft;
        RectTransform rect = name.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.offsetMin = new Vector2(44f, 0f);
        rect.offsetMax = new Vector2(-10f, TileNameHeight);
        FitOneLine(name, SmallText * 0.7f, SmallText);
        button.Descriptor.SetTitle(TileName(source));

        Image badge = AddShape(button.transform, "Live", 8f, _look);
        badge.color = Palette.DangerColor;
        Place(badge.rectTransform, new Vector2(0f, 1f), new Vector2(14f, -14f), new Vector2(76f, 30f));
        TextMeshProUGUI live = AddLabel(badge.transform, "Text", _look.TitleLabel, 16f, TextAlignmentOptions.Center);
        Fill(live.rectTransform, 6f, 0f, 6f);
        live.SetText(BasisLocalization.Get("screenShare.panel.live"));
        tile.Live = badge.gameObject;
        tile.Live.SetActive(false);
        return tile;
    }

    private static string TileName(BasisScreenShareNative.Source source)
    {
        return source.IsPortal ? BasisLocalization.Get("screenShare.tile.portal")
            : source.IsCamera && string.IsNullOrEmpty(source.name) ? BasisLocalization.Get("screenShare.source.cameraDefault")
            : source.name;
    }

    private void MakeMore(RectTransform place, int more)
    {
        PanelButton button = MakePlaceButton(place);
        TextMeshProUGUI title = button.Descriptor.TitleLabel;
        title.margin = new Vector4(12f, 0f, 12f, 34f);
        FitOneLine(title, RowText * 0.6f, RowText);
        button.Descriptor.SetTitle(BasisLocalization.Get("screenShare.showAll"));
        TextMeshProUGUI count = AddLabel(button.transform, "More", _look.DescriptionLabel, 18f, TextAlignmentOptions.Center);
        Fill(count.rectTransform, 12f, 0f, 12f, 34f);
        count.SetText(BasisLocalization.Get("screenShare.more", more));
        button.OnClicked += () =>
        {
            _all = true;
            ClearTiles();
            Refresh();
        };
    }

    // ---- Pictures of the player's own displays and windows ----------------------------------------------

    private readonly List<BasisScreenSharePicture> _guarded = new List<BasisScreenSharePicture>();
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    private readonly HashSet<string> _asked = new HashSet<string>();
    private readonly List<string> _wanted = new List<string>();
    private BasisScreenSharePictureGuard _guard;
    private BasisScreenShareThumbnails _thumbnails;
    private bool _retake;

    private Material PictureMaterial()
    {
        _guard ??= new BasisScreenSharePictureGuard(BasisWaveformGraphic.ResolveOverlayMaterial(), _guarded);
        return _guard.Material;
    }

    private static bool ShowsMenu(BasisScreenShareNative.Source source)
    {
        return source != null && BasisScreenShareTiles.ShowsMenu(source, BasisScreenShareThumbnails.IsOwnWindow(source.id));
    }

    /// <summary>One picture per tile, taken once. <paramref name="again"/> takes all of them anew.</summary>
    private void RequestPictures(bool again)
    {
        BasisScreenShare local = BasisScreenShareClient.Local;
        if (_whenUnseen != null || local == null || (local.IsSharing && ShowsMenu(local.Source)))
        {
            DropPictures();
            return;
        }
        if (again)
        {
            _asked.Clear();
            _retake = true;
        }
        bool news = false;
        _wanted.Clear();
        for (int Index = 0; Index < _tiles.Count; Index++)
        {
            BasisScreenShareNative.Source source = _tiles[Index].Source;
            if (source.IsCamera)
            {
                continue;
            }
            news |= _asked.Add(source.id);
            if (_retake || _thumbnails == null || _thumbnails.Find(source.id) == null)
            {
                _wanted.Add(source.id);
            }
        }
        if (news)
        {
            _retake = false;
            _thumbnails ??= new BasisScreenShareThumbnails();
            _guard.SetActive(true);
            _thumbnails.Request(_wanted);
        }
        ShowPictures();
    }

    private void PumpPictures()
    {
        if (_thumbnails != null && _thumbnails.Pump())
        {
            ShowPictures();
        }
    }

    private void ShowPictures()
    {
        for (int Index = 0; Index < _tiles.Count; Index++)
        {
            _tiles[Index].Picture.Show(_thumbnails?.Find(_tiles[Index].Source.id), false);
        }
    }

    /// <summary>Takes the pictures off the page and out of memory. False when there were none.</summary>
    private bool DropPictures()
    {
        _asked.Clear();
        if (_thumbnails == null)
        {
            return false;
        }
        for (int Index = 0; Index < _tiles.Count; Index++)
        {
            _tiles[Index].Picture.Show(null, false);
        }
        _thumbnails.Dispose();
        _thumbnails = null;
        _guard?.SetActive(false);
        return true;
    }

    private void OnDestroy()
    {
        DropPictures();
        _guard?.Dispose();
        _guard = null;
    }
#else
    private static Material PictureMaterial() => BasisWaveformGraphic.ResolveOverlayMaterial();

    private static bool ShowsMenu(BasisScreenShareNative.Source source) => false;

    private void RequestPictures(bool again)
    {
    }

    private void PumpPictures()
    {
    }

    private bool DropPictures() => false;
#endif

    // ---- The two choices -----------------------------------------------------------------------------

    private void BuildChoices()
    {
        _choices = AddCard(_page);
        _sound = PanelDropdown.CreateNewEntry(_choices.ContentParent);
        _sound.ShareTitleKey = "screenShare.sound";
        _sound.Descriptor.SetTitle(BasisLocalization.Get("screenShare.sound"));
        _sound.Descriptor.SetTooltip(BasisLocalization.Get(BasisScreenShareNative.IsLinux ? "screenShare.sound.tooltip.linux" : "screenShare.audio.tooltip"));
        _sound.Descriptor.AddOldTitles("screenShare.audio", "screenShare.audioSource");
        _sound.OnValueChanged = PickSound;
        _showOn = PanelDropdown.CreateNewEntry(_choices.ContentParent);
        _showOn.Descriptor.SetTitle(BasisLocalization.Get("screenShare.showOn"));
        _showOn.Descriptor.SetTooltip(BasisLocalization.Get("screenShare.showOn.tooltip"));
        _showOn.OnValueChanged = PickShowOn;
    }

    private bool ProgramOffered() => BasisScreenShareSound.CanPickProgram(Picked(), BasisScreenShareNative.IsWindows || BasisScreenShareNative.IsMac);

    private void PickSound(string choice)
    {
        BasisScreenShareSettings.AudioSource.SetValue(BasisScreenShareSound.Saved(ProgramOffered(), choice, BasisScreenShareSettings.AudioSource.RawValue));
        BasisScreenShareSettings.ShareAudio.SetValue(choice != BasisScreenShareSound.Off);
    }

    /// <summary>Whether the page got higher or lower by it.</summary>
    private bool ShowChoices(BasisScreenShare local)
    {
        BasisScreenShareNative.Source source = Picked();
        bool camera = source != null && source.IsCamera;
        bool moved = Show(_sound, local != null && source != null && !camera);
        bool program = ProgramOffered();
        if (_programOffered != program)
        {
            _programOffered = program;
            List<string> choices = BasisScreenShareSound.Choices(program), names = new List<string>(choices.Count);
            for (int Index = 0; Index < choices.Count; Index++)
            {
                names.Add(choices[Index] == BasisScreenShareSound.Off ? "ui.option.off" : choices[Index] == BasisScreenShareSound.Program ? "screenShare.sound.program" : "screenShare.audioSource.system");
            }
            _sound.AssignLocalizedEntries(choices, names);
            _sound.SetResetDefault(BasisScreenShareSound.Shown(program, true, BasisScreenShareSettings.AudioAuto));
        }
        string shown = BasisScreenShareSound.Shown(program, BasisScreenShareSettings.ShareAudio.RawValue, BasisScreenShareSettings.AudioSource.RawValue);
        _sound.SetValueWithoutNotify(shown);
        FillShowOn();
        moved |= Show(_showOn, local != null && _players.Count > 0);
        _sound.Descriptor.LeftOutOfSearch = !_sound.gameObject.activeSelf;
        _showOn.Descriptor.LeftOutOfSearch = !_showOn.gameObject.activeSelf;
        moved |= Show(_choices, _sound.gameObject.activeSelf || _showOn.gameObject.activeSelf);
        moved |= Show(_cursor, !camera);
        return moved;
    }

    private static string ShowOnId(BasisMediaPlayer player) => player.GetEntityId().ToString();

    private void PickShowOn(string id)
    {
        if (id == OwnScreenId)
        {
            BasisScreenShareWorldScreens.ShowOnOwnScreen();
            return;
        }
        for (int Index = 0; Index < _players.Count; Index++)
        {
            if (_players[Index] != null && ShowOnId(_players[Index]) == id)
            {
                BasisScreenShareWorldScreens.ShowOn(_players[Index]);
                return;
            }
        }
    }

    private void FillShowOn()
    {
        BasisScreenShareWorldScreens.Candidates(_players);
        BasisMediaPlayer shown = BasisScreenShareWorldScreens.Target;
        if (shown == null)
        {
            shown = BasisScreenShareWorldScreens.ShownOn;
        }
        if (shown != null && !_players.Contains(shown))
        {
            _players.Add(shown);
        }
        List<string> ids = new List<string>(_players.Count + 1) { OwnScreenId }, labels = new List<string>(_players.Count + 1) { BasisLocalization.Get("screenShare.showOn.own") };
        for (int Index = 0; Index < _players.Count; Index++)
        {
            ids.Add(ShowOnId(_players[Index]));
            labels.Add(BasisScreenShareWorldScreens.Label(_players[Index]));
        }
        string key = string.Join("\n", ids) + "\n" + string.Join("\n", labels);
        if (key != _showOnKey)
        {
            _showOnKey = key;
            _showOn.AssignEntries(ids, labels);
        }
        _showOn.SetValueWithoutNotify(shown != null ? ShowOnId(shown) : OwnScreenId);
    }

    // ---- Picture quality -----------------------------------------------------------------------------

    private void BuildQuality(RectTransform rows)
    {
        AddChoice(rows, "screenShare.resolution", "screenShare.resolution.tooltip", BasisScreenShareSettings.Resolution, BasisScreenShareSettings.Resolutions, "screenShare.resolution.");
        AddChoice(rows, "screenShare.frameRate", "screenShare.frameRate.tooltip", BasisScreenShareSettings.FrameRate, BasisScreenShareSettings.FrameRates, "screenShare.frameRate.");
        AddChoice(rows, "screenShare.bandwidth", "screenShare.quality.tooltip", BasisScreenShareSettings.Quality, BasisScreenShareSettings.Qualities, "screenShare.quality.").Descriptor.AddOldTitles("screenShare.quality");
        _cursor = PanelToggle.CreateNewEntry(rows);
        _cursor.Descriptor.SetTitle(BasisLocalization.Get("screenShare.cursor"));
        _cursor.AssignBinding(BasisScreenShareSettings.ShowCursor);
        BasisScreenShareNative.Source source = Picked();
        Show(_cursor, source == null || !source.IsCamera);
    }

    private static PanelDropdown AddChoice(RectTransform rows, string title, string tooltip, BasisSettingsBinding<string> binding, string[] values, string names)
    {
        PanelDropdown row = PanelDropdown.CreateNewEntry(rows);
        row.Descriptor.SetTitle(BasisLocalization.Get(title));
        row.Descriptor.SetTooltip(BasisLocalization.Get(tooltip));
        List<string> keys = new List<string>(values.Length);
        for (int Index = 0; Index < values.Length; Index++)
        {
            keys.Add(names + values[Index]);
        }
        row.AssignLocalizedEntries(new List<string>(values), keys);
        row.AssignBinding(binding);
        return row;
    }

    private void ShowHeadings()
    {
        if (!_built)
        {
            return;
        }
        _quality.SetState(BasisLocalization.Get("screenShare.resolution." + BasisScreenShareSettings.Resolution.RawValue) + ", " + BasisLocalization.Get("screenShare.frameRate." + BasisScreenShareSettings.FrameRate.RawValue));
        int count = BasisScreenShareClient.RemoteCount;
        _others.SetState(count == 0 ? BasisLocalization.Get("screenShare.others.none") : count == 1 ? BasisLocalization.Get("screenShare.others.one") : BasisLocalization.Get("screenShare.others.count", count));
    }

    // ---- Other people's screens ----------------------------------------------------------------------

    private void BuildOthers(RectTransform rows)
    {
        if (!BasisScreenShareNative.CanView)
        {
            TextMeshProUGUI reason = AddLabel(rows, "Reason", _look.DescriptionLabel, SmallText, TextAlignmentOptions.MidlineLeft);
            reason.enableAutoSizing = false;
            reason.textWrappingMode = TextWrappingModes.Normal;
            reason.color = Palette.CautionColor;
            reason.SetText(BasisLocalization.Get("screenShare.error.viewUnsupportedWeb"));
            reason.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }
        _list = AddRect(rows, "Screens");
        VerticalLayoutGroup stack = _list.gameObject.AddComponent<VerticalLayoutGroup>();
        stack.childControlWidth = stack.childControlHeight = stack.childForceExpandWidth = true;
        stack.childForceExpandHeight = false;
        _list.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        PanelToggle receive = PanelToggle.CreateNewEntry(rows);
        receive.Descriptor.SetTitle(BasisLocalization.Get("screenShare.receive"));
        receive.Descriptor.SetTooltip(BasisLocalization.Get("screenShare.receive.tooltip"));
        receive.AssignBinding(BasisScreenShareSettings.Receive);
        PanelSlider volume = PanelSlider.CreateEntryAndBind(rows, PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("screenShare.others.volume"), 0f, 1f, false, 2, ValueDisplayMode.percentageFromZero), BasisScreenShareSettings.Volume);
        volume.Descriptor.AddOldTitles("screenShare.volume");
        PanelSlider distance = PanelSlider.CreateEntryAndBind(rows, PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("screenShare.others.distance"), 5f, 200f, true, 0, ValueDisplayMode.Meters), BasisScreenShareSettings.ViewDistance);
        distance.Descriptor.SetTooltip(BasisLocalization.Get("screenShare.viewDistance.tooltip"));
        distance.Descriptor.AddOldTitles("screenShare.viewDistance");
        FillLines();
        ShowLines();
    }

    /// <summary>One line per screen. Whether there are others than before.</summary>
    private bool FillLines()
    {
        BasisScreenShareClient.CopyRemotes(_remotes);
        if (_list == null)
        {
            return false;
        }
        bool same = _remotes.Count == _lines.Count;
        for (int Index = 0; same && Index < _lines.Count; Index++)
        {
            same = _lines[Index].Remote == _remotes[Index];
        }
        if (same)
        {
            return false;
        }
        for (int Index = 0; Index < _lines.Count; Index++)
        {
            BasisScreenSharePageParts.Remove(_lines[Index].Row);
        }
        _lines.Clear();
        for (int Index = 0; Index < _remotes.Count; Index++)
        {
            _lines.Add(MakeLine(_remotes[Index]));
        }
        Relayout(_list, _page);
        return true;
    }

    private Line MakeLine(BasisScreenShareClient.Remote remote)
    {
        RectTransform row = AddLine(_list, "Screen", LineHeight, 16f);
        Line line = new Line { Remote = remote, Row = row.gameObject };
        Image well = AddWell(row, _look);
        Fix(well, 124f, 70f);
        line.Picture = AddPicture(well.rectTransform, AddressableAssets.Sprites.Computer, 32f, BasisWaveformGraphic.ResolveOverlayMaterial(), out line.Icon);
        RectTransform words = AddWords(row);
        line.Name = AddLabel(words, "Name", _look.TitleLabel, RowText, TextAlignmentOptions.MidlineLeft);
        line.About = AddLabel(words, "About", _look.DescriptionLabel, SmallText * 0.9f, TextAlignmentOptions.MidlineLeft);
        line.Button = AddButton(row, PanelButton.ButtonStyles.Default, 200f, 58f, RowText);
        line.Button.ExcludeFromShare = true;
        line.Button.Descriptor.LeftOutOfSearch = true;
        line.Button.OnClicked += () =>
        {
            if (remote.Hidden)
            {
                BasisScreenShareClient.Show(remote);
            }
            else
            {
                BasisScreenShareClient.Hide(remote);
            }
        };
        return line;
    }

    private void ShowLines()
    {
        if (_list == null || !_list.gameObject.activeInHierarchy)
        {
            return;
        }
        for (int Index = 0; Index < _lines.Count; Index++)
        {
            Line line = _lines[Index];
            BasisScreenShareClient.Remote remote = line.Remote;
            bool hidden = remote.Hidden;
            BasisMediaPlayer player = hidden ? null : remote.WorldPlayer != null ? remote.WorldPlayer : remote.Screen != null ? remote.Screen.Player : null;
            ShowVideo(line.Picture, player);
            Set(line.Name, BasisScreenShareClient.SharerName(remote.Sharer));
            Set(line.About, hidden ? BasisLocalization.Get("screenShare.others.hidden") : About(remote));
            // One that plays on a screen of the world is not the player's to take away.
            Show(line.Button, hidden || remote.WorldPlayer == null);
            if (line.Hidden != hidden)
            {
                line.Hidden = hidden;
                line.About.color = hidden ? Palette.CautionColor : _look.DescriptionLabel.color;
                line.Icon.sprite = AddressableAssets.GetSprite(hidden ? EyeOff : AddressableAssets.Sprites.Computer);
                line.Button.Descriptor.SetTitle(BasisLocalization.Get(hidden ? "screenShare.others.show" : "screenShare.back.hide"));
            }
        }
    }

    private static string About(BasisScreenShareClient.Remote remote)
    {
        string size = remote.Info.Width > 0 ? Size(remote.Info.Width, remote.Info.Height) : string.Empty;
        return string.IsNullOrEmpty(remote.Info.Title) ? size : size.Length > 0 ? remote.Info.Title + ", " + size : remote.Info.Title;
    }
}
