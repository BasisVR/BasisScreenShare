using Basis.BasisUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class BasisScreenShareControls : MonoBehaviour
{
    private const float FrontPixelsWide = 900f;
    private const float FrontPixelsHigh = 110f;
    private const float BackPixelsWide = 900f;
    private const float RefreshSeconds = 0.25f;
    private const float Margin = 22f;
    private const string EyeOff = "Packages/com.basis.sdk/Textures/Runtime/eye-off-outline.png";

    private BasisScreenShare share;
    private Bounds screen;
    private GameObject front;
    private GameObject back;
    private RectTransform frontRect;
    private RectTransform backRect;
    private Image liveBadge;
    private TextMeshProUGUI liveLabel;
    private TextMeshProUGUI frontTitle;
    private BasisWorldPanelKit.WorldButton muteButton;
    private Slider volumeSlider;
    private TextMeshProUGUI frontAbout;
    private BasisWorldPanelKit.WorldButton settingsButton;
    private BasisWorldPanelKit.WorldButton removeButton;
    private BasisWorldPanelKit.WorldButton mainButton;
    private TextMeshProUGUI backHeader;
    private TextMeshProUGUI backTitle;
    private TextMeshProUGUI backDetails;
    private BasisWorldPanelKit.WorldButton backButton;
    private float nextRefresh, titleRight;
    private string shownTitle, shownHeader;
    private string shownStatus, shownAbout;
    private string shownDetails;
    private bool shownLive, shownSharing;
    private bool shownMuted;
    private bool languageHooked;

    internal enum Press { None, OpenPage, Stop, Remove, Hide }

    /// <summary>What a button of the bar or of the back does. Stop leaves the screen standing, only Remove takes it away.</summary>
    internal static Press MainPress(bool remote, bool sharing) => remote ? Press.None : sharing ? Press.Stop : Press.OpenPage;
    internal static Press BackPress(bool remote, bool sharing) => remote ? Press.Hide : sharing ? Press.Stop : Press.Remove;

    private bool Sharing => share != null && !share.IsRemote && share.IsSharing;

    public float Volume { get; private set; } = -1f;
    public bool Muted { get; private set; }

    public void Bind(BasisScreenShare owner, Bounds screenBounds)
    {
        share = owner;
        screen = screenBounds;
    }

    public bool Visible => front != null && front.activeSelf;

    public void SetVisible(bool visible)
    {
        if (!visible)
        {
            if (front != null) front.SetActive(false);
            if (back != null) back.SetActive(false);
            return;
        }
        if (front == null) BuildFront();
        if (back == null) BuildBack();
        if (!languageHooked)
        {
            languageHooked = true;
            BasisLocalization.OnLanguageChanged += ForceRefresh;
        }
        front.SetActive(true);
        back.SetActive(true);
        ForceRefresh();
    }

    private void OnDestroy()
    {
        if (!languageHooked) return;
        languageHooked = false;
        BasisLocalization.OnLanguageChanged -= ForceRefresh;
    }

    private void Update()
    {
        if (front == null || !front.activeSelf || Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + RefreshSeconds;
        Refresh(false);
    }

    private void ForceRefresh()
    {
        shownTitle = shownStatus = shownDetails = null;
        Refresh(true);
    }

    private void BuildFront()
    {
        frontRect = BasisWorldPanelKit.CreateCanvas("Controls", transform, new Vector2(FrontPixelsWide, FrontPixelsHigh), out front);
        BasisWorldPanelKit.CreateWindow(frontRect);
        const float margin = Margin, button = 64f;
        float half = FrontPixelsWide * 0.5f;

        liveBadge = BasisWorldPanelKit.CreateStyledImage("Live", frontRect, new Vector2(-half + margin + 50f, 0f), new Vector2(100f, 44f), BasisWorldPanelKit.StyleButtonDanger, new Color(0.85f, 0.25f, 0.3f, 1f));
        liveLabel = BasisWorldPanelKit.CreateLabel(liveBadge.rectTransform, Vector2.zero, new Vector2(92f, 40f), BasisWorldPanelKit.StyleButtonLabel, TextAlignmentOptions.Center);

        float right = half - margin;
        if (share != null && share.IsRemote)
        {
            const float volumeWidth = 200f, mute = 56f;
            float volumeX = right - volumeWidth * 0.5f;
            volumeSlider = BasisWorldPanelKit.CreateSlider(frontRect, new Vector2(volumeX, 0f), new Vector2(volumeWidth, 40f), 8f, 24f, BasisWorldPanelKit.StyleFill);
            volumeSlider.SetValueWithoutNotify(CurrentVolume());
            volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
            float muteX = volumeX - volumeWidth * 0.5f - 10f - mute * 0.5f;
            muteButton = BasisWorldPanelKit.CreateButton(frontRect, new Vector2(muteX, 0f), new Vector2(mute, mute), BasisWorldPanelKit.SpeakerIcon, null, BasisWorldPanelKit.StyleButton, OnMutePressed);
            float hideX = muteX - mute - 10f;
            BasisWorldPanelKit.CreateButton(frontRect, new Vector2(hideX, 0f), new Vector2(mute, mute), BasisWorldPanelKit.AddressableIcon(EyeOff), null, BasisWorldPanelKit.StyleButton, () => Do(Press.Hide));
            right = hideX - mute * 0.5f;
        }
        else
        {
            const float mainWidth = 260f;
            float mainX = right - mainWidth * 0.5f;
            mainButton = BasisWorldPanelKit.CreateButton(frontRect, new Vector2(mainX, 0f), new Vector2(mainWidth, button), null, string.Empty, BasisWorldPanelKit.StyleButtonAccent, () => Do(MainPress(false, Sharing)));
            // The settings while the screen is live, and the way to take it away while it is not.
            Vector2 besideMain = new Vector2(mainX - mainWidth * 0.5f - 10f - button * 0.5f, 0f), square = new Vector2(button, button);
            settingsButton = BasisWorldPanelKit.CreateButton(frontRect, besideMain, square, BasisWorldPanelKit.AddressableIcon(AddressableAssets.Sprites.CameraSettings), null, BasisWorldPanelKit.StyleButton, () => Do(Press.OpenPage));
            removeButton = BasisWorldPanelKit.CreateButton(frontRect, besideMain, square, BasisWorldPanelKit.AddressableIcon(AddressableAssets.Sprites.Trash), null, BasisWorldPanelKit.StyleButtonDanger, () => Do(Press.Remove));
            right = besideMain.x - button * 0.5f;
        }
        titleRight = right - 16f;
        frontTitle = BasisWorldPanelKit.CreateLabel(frontRect, Vector2.zero, new Vector2(100f, 44f), BasisWorldPanelKit.StyleButtonLabel, TextAlignmentOptions.Left);
        frontAbout = BasisWorldPanelKit.CreateLabel(frontRect, Vector2.zero, new Vector2(100f, 30f), BasisWorldPanelKit.StyleSubtitle, TextAlignmentOptions.Left);

        float scale = screen.size.x / FrontPixelsWide;
        frontRect.localScale = Vector3.one * scale;
        frontRect.localPosition = new Vector3(screen.center.x, screen.center.y - screen.extents.y - FrontPixelsHigh * scale * 0.5f - screen.size.y * 0.03f, screen.center.z - screen.size.x * 0.002f);
        frontRect.localRotation = Quaternion.identity;
    }

    private void BuildBack()
    {
        float pixelsHigh = BackPixelsWide * screen.size.y / Mathf.Max(0.0001f, screen.size.x);
        backRect = BasisWorldPanelKit.CreateCanvas("BackPanel", transform, new Vector2(BackPixelsWide, pixelsHigh), out back);
        BasisWorldPanelKit.CreateWindow(backRect);

        Image card = BasisWorldPanelKit.CreateStyledImage("Info", backRect, Vector2.zero, new Vector2(BackPixelsWide - 48f, 150f), BasisWorldPanelKit.StyleCard, new Color(0.2f, 0.19f, 0.27f, 1f));
        BasisWorldPanelKit.AnchorTop(card.rectTransform, 24f + 75f);
        backHeader = BasisWorldPanelKit.CreateLabel(card.rectTransform, new Vector2(0f, 38f), new Vector2(BackPixelsWide - 96f, 40f), BasisWorldPanelKit.StyleHeader, TextAlignmentOptions.Center);
        backTitle = BasisWorldPanelKit.CreateLabel(card.rectTransform, new Vector2(0f, -6f), new Vector2(BackPixelsWide - 96f, 32f), BasisWorldPanelKit.StyleButtonLabel, TextAlignmentOptions.Center);
        backDetails = BasisWorldPanelKit.CreateLabel(card.rectTransform, new Vector2(0f, -44f), new Vector2(BackPixelsWide - 96f, 28f), BasisWorldPanelKit.StyleSubtitle, TextAlignmentOptions.Center);

        bool remote = share != null && share.IsRemote;
        Sprite icon = remote ? BasisWorldPanelKit.AddressableIcon(EyeOff) : null;
        backButton = BasisWorldPanelKit.CreateButton(backRect, Vector2.zero, new Vector2(320f, 64f), icon, string.Empty, remote ? BasisWorldPanelKit.StyleButton : BasisWorldPanelKit.StyleButtonDanger, () => Do(BackPress(share.IsRemote, Sharing)));
        BasisWorldPanelKit.AnchorBottom(backButton.Background.rectTransform, 24f + 32f);

        float scale = screen.size.x / BackPixelsWide;
        backRect.localScale = Vector3.one * scale;
        backRect.localPosition = new Vector3(screen.center.x, screen.center.y, screen.center.z + screen.size.x * 0.004f);
        backRect.localRotation = Quaternion.Euler(0f, 180f, 0f);
    }

    private float CurrentVolume() => Volume >= 0f ? Volume : Mathf.Clamp01(BasisScreenShareSettings.Volume.RawValue);

    private void OnVolumeChanged(float value)
    {
        Volume = Mathf.Clamp01(value);
        if (Volume > 0f) Muted = false;
        Refresh(false);
    }

    private void OnMutePressed()
    {
        if (CurrentVolume() <= 0f)
        {
            Volume = 1f;
            Muted = false;
            if (volumeSlider != null) volumeSlider.SetValueWithoutNotify(Volume);
        }
        else Muted = !Muted;
        Refresh(false);
    }

    private void Do(Press press)
    {
        if (share == null)
        {
            return;
        }
        switch (press)
        {
            case Press.OpenPage:
                BasisScreenSharePanelProvider.OpenPanel();
                break;
            case Press.Stop:
                share.StopSharing();
                break;
            case Press.Remove:
                share.RemoveScreen();
                break;
            case Press.Hide:
                share.HideScreen();
                break;
        }
        ForceRefresh();
    }

    /// <summary>The words take the place of the LIVE badge while there is none, and share theirs with a second line.</summary>
    private void PlaceWords(bool live, bool two)
    {
        float left = -FrontPixelsWide * 0.5f + Margin + (live ? 116f : 8f), width = Mathf.Max(40f, titleRight - left), x = left + width * 0.5f;
        frontTitle.rectTransform.anchoredPosition = new Vector2(x, two ? 16f : 0f);
        frontTitle.rectTransform.sizeDelta = new Vector2(width, two ? 38f : 44f);
        frontAbout.rectTransform.anchoredPosition = new Vector2(x, -20f);
        frontAbout.rectTransform.sizeDelta = new Vector2(width, 28f);
        frontAbout.gameObject.SetActive(two);
    }

    private void Refresh(bool force)
    {
        if (share == null) return;
        bool remote = share.IsRemote;
        bool live = remote ? share.Remote != null && !share.Remote.Ended : share.State == BasisScreenShare.ShareState.Live;
        string title = remote
            ? (share.Remote != null && !string.IsNullOrEmpty(share.Remote.Info.Title) ? share.Remote.Info.Title : BasisLocalization.Get("screenShare.back.sharedBy", BasisScreenShareClient.SharerName(share.Remote != null ? share.Remote.Sharer : (ushort)0)))
            : (!string.IsNullOrEmpty(share.SourceName) ? share.SourceName : BasisLocalization.Get("screenShare.back.yours"));
        string status, about = string.Empty;
        if (remote)
        {
            status = BasisScreenShareClient.SharerName(share.Remote != null ? share.Remote.Sharer : (ushort)0);
            about = !BasisScreenShareNative.CanView ? BasisLocalization.Get("screenShare.error.viewUnsupportedWeb") : share.Remote != null ? share.Remote.Info.Title ?? string.Empty : string.Empty;
        }
        else if (share.State == BasisScreenShare.ShareState.Error) status = share.StatusError ?? title;
        else if (share.State == BasisScreenShare.ShareState.Live) status = BasisLocalization.Get("screenShare.panel.watching", share.TotalViewers);
        else if (share.State == BasisScreenShare.ShareState.Idle) status = BasisLocalization.Get("screenShare.notSharing");
        else status = BasisLocalization.Get("screenShare.status.starting");

        bool sharing = Sharing;
        if (force || live != shownLive || about != shownAbout)
        {
            shownAbout = about;
            frontAbout.text = about;
            PlaceWords(live, about.Length > 0);
        }
        if (force || live != shownLive)
        {
            shownLive = live;
            if (liveBadge != null) liveBadge.gameObject.SetActive(live);
            if (liveLabel != null) liveLabel.text = BasisLocalization.Get("screenShare.panel.live");
        }
        if (force || status != shownStatus)
        {
            shownStatus = status;
            if (frontTitle != null) frontTitle.text = status;
        }
        bool muted = Muted || CurrentVolume() <= 0f;
        if (muteButton != null && (force || muted != shownMuted))
        {
            shownMuted = muted;
            muteButton.SetIcon(muted ? BasisWorldPanelKit.SpeakerMutedIcon : BasisWorldPanelKit.SpeakerIcon);
        }
        bool switched = force || sharing != shownSharing;
        shownSharing = sharing;
        if (switched && mainButton != null)
        {
            mainButton.SetText(BasisLocalization.Get(sharing ? "screenShare.stop" : "screenShare.start"));
            mainButton.SetStyle(sharing ? BasisWorldPanelKit.StyleButtonDanger : BasisWorldPanelKit.StyleButtonAccent);
            settingsButton.Button.gameObject.SetActive(sharing);
            removeButton.Button.gameObject.SetActive(!sharing);
        }

        if (back == null || !back.activeSelf) return;
        string header = remote
            ? BasisLocalization.Get("screenShare.back.sharedBy", BasisScreenShareClient.SharerName(share.Remote != null ? share.Remote.Sharer : (ushort)0))
            : BasisLocalization.Get("screenShare.back.yours");
        if (force || title != shownTitle || header != shownHeader)
        {
            shownTitle = title;
            shownHeader = header;
            if (backHeader != null) backHeader.text = header;
            if (backTitle != null) backTitle.text = title;
        }
        string details = Details(remote);
        if (force || details != shownDetails)
        {
            shownDetails = details;
            if (backDetails != null) backDetails.text = details;
        }
        if (switched && backButton != null)
        {
            backButton.SetText(BasisLocalization.Get(remote ? "screenShare.back.hide" : sharing ? "screenShare.stop" : "screenShare.remove"));
        }
    }

    private string Details(bool remote)
    {
        if (remote)
        {
            if (share.Remote == null) return string.Empty;
            var info = share.Remote.Info;
            return info.Width > 0 ? BasisLocalization.Get("screenShare.panel.details", info.Width, info.Height, info.Fps) : string.Empty;
        }
        BasisScreenShareNative.Status status = share.CaptureStatus;
        return status != null && status.width > 0 ? BasisLocalization.Get("screenShare.panel.details", status.width, status.height, BasisScreenShareSettings.Fps(BasisScreenShareSettings.FrameRate.RawValue)) : string.Empty;
    }
}
