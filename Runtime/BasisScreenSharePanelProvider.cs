using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using UnityEngine;

[AutoStaticsCleanup]
public partial class BasisScreenSharePanelProvider : BasisMenuActionProvider<BasisMainMenu>
{
    public const string StaticTitleKey = "menu.provider.screenShare";
    public static string StaticTitle => BasisLocalization.Get(StaticTitleKey);
    static BasisScreenSharePanelProvider instance;
    static bool quitting;
    public override string Title => StaticTitle;
    public override string IconAddress => AddressableAssets.Sprites.Computer;
    public override int Order => 9;
    public override BasisMenuGroup MenuGroup => BasisMenuGroup.World;
    public override bool Hidden => BasisScreenShareClient.Count == 0;
    BasisMenuPanel panel;
    BasisScreenSharePage page;

    [RuntimeInitializeOnLoadMethod]
    static void AddToMenu()
    {
        quitting = false;
        instance = new BasisScreenSharePanelProvider();
        BasisMenuBase<BasisMainMenu>.AddProvider(instance);
        BasisScreenShareClient.Changed -= RefreshMainMenu;
        BasisScreenShareClient.Changed += RefreshMainMenu;
        Application.quitting -= OnQuitting;
        Application.quitting += OnQuitting;
        SettingsProviderAdminTab.LockSectionBuilders.Remove(BuildAdminLock);
        SettingsProviderAdminTab.LockSectionBuilders.Add(BuildAdminLock);
    }

    static void BuildAdminLock(RectTransform container)
    {
        PanelToggle toggle = PanelToggle.CreateNewEntry(container);
        toggle.Descriptor.SetTitle(BasisLocalization.Get("settings.admin.title.lockScreenShare"));
        toggle.Descriptor.SetTooltip(BasisLocalization.Get("settings.admin.title.lockScreenShare.tooltip"));
        toggle.SetValueWithoutNotify(BasisScreenShareClient.Locked);
        toggle.OnValueChanged += value =>
        {
            if (!BasisScreenShareClient.SendLock(value)) toggle.SetValueWithoutNotify(BasisScreenShareClient.Locked);
        };
        System.Action sync = null;
        sync = () =>
        {
            if (toggle == null)
            {
                BasisScreenShareClient.Changed -= sync;
                return;
            }
            toggle.SetValueWithoutNotify(BasisScreenShareClient.Locked);
        };
        BasisScreenShareClient.Changed += sync;
    }

    static void OnQuitting()
    {
        quitting = true;
        BasisScreenShareClient.Changed -= RefreshMainMenu;
    }

    static void RefreshMainMenu()
    {
        if (quitting) return;
        if (BasisMenuBase<BasisMainMenu>.Instance) BasisMenuBase<BasisMainMenu>.Instance.BindProvidersToButtons();
        if (BasisMainMenu.ActiveMenuTitle != StaticTitle || instance == null) return;
        if (BasisScreenShareClient.Count == 0)
        {
            BasisMainMenu.CloseActivePanel();
            return;
        }
        if (instance.page != null)
        {
            instance.page.Refresh();
        }
    }

    public static void OpenPanel()
    {
        if (instance == null || BasisMainMenu.ActiveMenuTitle == StaticTitle) return;
        if (!BasisMenuBase<BasisMainMenu>.Instance)
        {
            BasisMainMenu.OpenWithProvider(instance);
            return;
        }
        instance.RunAction();
    }

    public override void RunAction()
    {
        if (BasisMainMenu.ActiveMenuTitle == Title)
        {
            BasisMainMenu.CloseActivePanel();
            return;
        }
        panel = BasisMainMenu.CreateActiveMenu(BasisMenuPanel.PanelData.Standard(Title), BasisMenuPanel.PanelStyles.Page);
        BoundButton?.BindActiveStateToAddressablesInstance(panel);
        panel.OnInstanceReleased += OnPanelClosed;
        RectTransform container = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.ScrollViewVertical, panel.Descriptor.ContentParent).ContentParent;
        page = container.gameObject.AddComponent<BasisScreenSharePage>();
        page.Build(container);
    }

    internal static string SourceLabel(BasisScreenShareNative.Source source) => source.IsCamera ? BasisLocalization.Get("screenShare.source.camera", string.IsNullOrEmpty(source.name) ? BasisLocalization.Get("screenShare.source.cameraDefault") : source.name) : source.IsPortal ? BasisLocalization.Get(BasisScreenShareNative.IsWeb ? "screenShare.source.browser" : "screenShare.source.portal") : source.IsMonitor ? BasisLocalization.Get("screenShare.source.display", source.name, source.width, source.height) : source.name;

    internal static void ConfirmShare(BasisScreenShareNative.Source source, System.Action onConfirm, System.Action onCancel)
    {
        BasisMenuBase<BasisMainMenu> menu = BasisMenuBase<BasisMainMenu>.Instance;
        if (source == null)
        {
            onConfirm?.Invoke();
            return;
        }
        if (menu == null || (menu.Dialogue && !menu.Dialogue.IsReleased))
        {
            onCancel?.Invoke();
            return;
        }
        string name = SourceLabel(source);
        if (string.IsNullOrEmpty(name))
        {
            name = BasisLocalization.Get("screenShare.confirm.unnamed");
        }
        menu.OpenDialogue(BasisLocalization.Get("screenShare.confirm.title"), BasisLocalization.Get("screenShare.confirm.body", name), BasisLocalization.Get("screenShare.confirm.accept"), BasisLocalization.Get("ui.cancel"), accepted =>
        {
            if (accepted)
            {
                onConfirm?.Invoke();
            }
            else
            {
                onCancel?.Invoke();
            }
        });
    }

    void OnPanelClosed()
    {
        panel = null;
        page = null;
    }
}

public class BasisScreenShareRunner : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Create()
    {
        GameObject go = new GameObject("Basis Screen Share") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<BasisScreenShareRunner>();
    }

    void Update()
    {
        BasisScreenShareClient.Pump();
        BasisScreenShareWorldScreens.Tick();
    }
}
