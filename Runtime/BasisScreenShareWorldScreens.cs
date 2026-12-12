using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Basis.BasisUI;
using Basis.Scripts.Networking;
using UnityEngine;
using static Basis.Network.Core.BasisScreenShareProtocol;

[AutoStaticsCleanup]
public static partial class BasisScreenShareWorldScreens
{
    public const string UrlScheme = "basisscreen://";
    const float KeyRequestInterval = 1f, WaitSeconds = 15f, RetryOpenSeconds = 2f;
    const int StallFrames = 12;

    sealed class Resolver : IBasisVideoResolver
    {
        public int Priority => 1000;
        public bool CanResolve(string url) => IsScreenUrl(url);
        public bool TryResolve(BasisMediaPlayer player, string url) => Bind(player, url);
    }

    sealed class Binding
    {
        public BasisMediaPlayer Player;
        public ushort Sharer;
        public string Url, Home;
        public int Generation, InfoVersion = -1, PreviewEpoch = -1, StallReceived;
        public bool Open, Shown;
        public float WaitingSince, NextOpen, NextKeyRequest;
        public ulong StallDecoded;
        public StreamInfo Info;
        public BasisScreenShareClient.Remote Remote;
        public BasisScreenShare Local;
    }

    [NoAutoStaticsCleanup] static Resolver resolver;
    static readonly List<Binding> bindings = new List<Binding>();
    static readonly HashSet<BasisMediaPlayer> reportedSkips = new HashSet<BasisMediaPlayer>();
    static BasisMediaPlayerNetworking shownOn, target;
    static string shownUrl, previousUrl;
    static int showOperation;
    static bool applied;

    public static BasisMediaPlayer ShownOn => shownOn != null ? shownOn.MediaPlayer : null;
    public static BasisMediaPlayer Target => target != null ? target.MediaPlayer : null;
    public static bool LastShowFailed { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        resolver ??= new Resolver();
        BasisMediaUrlRouter.RegisterInternalScheme(UrlScheme);
        BasisMediaUrlRouter.Register(resolver);
    }

    public static string ToUrl(ushort sharer) => UrlScheme + sharer.ToString(CultureInfo.InvariantCulture);

    public static bool IsScreenUrl(string url) => !string.IsNullOrEmpty(url) && url.StartsWith(UrlScheme, StringComparison.OrdinalIgnoreCase);

    public static bool TryParseUrl(string url, out ushort sharer)
    {
        sharer = 0;
        if (!IsScreenUrl(url))
        {
            return false;
        }
        string rest = url.Substring(UrlScheme.Length).Trim().TrimEnd('/');
        return ushort.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out sharer);
    }

    public static void Candidates(List<BasisMediaPlayer> into)
    {
        into.Clear();
        BasisMediaPlayer[] players = BasisSceneScan.Take<BasisMediaPlayer>(1f);
        for (int i = 0; i < players.Length; i++)
        {
            BasisMediaPlayer player = players[i];
            if (player == null || player.GetComponent<BasisScreenShare>() != null || !IsWorldPlayer(player))
            {
                continue;
            }
            if (!player.TryGetComponent(out BasisMediaPlayerNetworking networking))
            {
                ReportSkip(player, $"it has no {nameof(BasisMediaPlayerNetworking)}");
                continue;
            }
            if (!networking.CanLocallyControl)
            {
                ReportSkip(player, "you can't control it");
                continue;
            }
            into.Add(player);
        }
    }

    static bool IsWorldPlayer(BasisMediaPlayer player)
    {
        if (player.gameObject.scene.name == "DontDestroyOnLoad")
        {
            return false;
        }
        Transform transform = player.transform;
        foreach (KeyValuePair<string, GameObject> spawned in Basis.BasisRuntimeSpawnRegistry.SpawnedGameobjects)
        {
            if (spawned.Value != null && transform.IsChildOf(spawned.Value.transform))
            {
                return false;
            }
        }
        return true;
    }

    static void ReportSkip(BasisMediaPlayer player, string reason)
    {
        if (reportedSkips.Add(player))
        {
            BasisDebug.Log($"[ScreenShare] '{Label(player)}' is not offered for Show On: {reason}.", BasisDebug.LogTag.Video);
        }
    }

    public static string Label(BasisMediaPlayer player)
    {
        if (player == null)
        {
            return string.Empty;
        }
        return !string.IsNullOrEmpty(player.DisplayName) ? player.DisplayName : player.gameObject.name;
    }

    const ushort OfflineSharer = ushort.MaxValue;

    static bool Ready(BasisScreenShare local)
    {
        if (local == null)
        {
            return false;
        }
        if (local.State == BasisScreenShare.ShareState.Waiting || local.State == BasisScreenShare.ShareState.Live)
        {
            return true;
        }
        return !BasisNetworkConnection.LocalPlayerIsConnected && local.IsSharing && local.CaptureStatus != null && local.CaptureStatus.Running;
    }

    static ushort SelfSharer() => BasisNetworkConnection.TryGetLocalPlayerID(out ushort id) ? id : OfflineSharer;

    public static void ShowOn(BasisMediaPlayer player)
    {
        if (player == null)
        {
            return;
        }
        if (!player.TryGetComponent(out BasisMediaPlayerNetworking networking))
        {
            BasisDebug.LogWarning($"[ScreenShare] '{Label(player)}' has no {nameof(BasisMediaPlayerNetworking)}, so the share cannot be shown on it.", BasisDebug.LogTag.Video);
            return;
        }
        target = networking;
        applied = false;
        LastShowFailed = false;
        if (Ready(BasisScreenShareClient.Local))
        {
            Apply(networking);
        }
        BasisScreenShareClient.NotifyChanged();
    }

    static async void Apply(BasisMediaPlayerNetworking networking)
    {
        applied = true;
        if (networking == null)
        {
            return;
        }
        ushort self = SelfSharer();
        BasisMediaPlayer player = networking.MediaPlayer;
        if (shownOn == networking && string.Equals(networking.SyncedUrl, shownUrl, StringComparison.Ordinal))
        {
            return;
        }
        if (shownOn != null && shownOn != networking)
        {
            Restore();
        }
        int operation = ++showOperation;
        string url = ToUrl(self), previous = networking.SyncedUrl, home = player != null ? player.url : null;
        LastShowFailed = false;
        bool ok = false;
        try
        {
            ok = await networking.TrySetUrlAsync(url);
        }
        catch (Exception e)
        {
            BasisDebug.LogError($"[ScreenShare] could not show the share on '{Label(player)}': {e.Message}", BasisDebug.LogTag.Video);
        }
        if (operation != showOperation)
        {
            return;
        }
        if (!ok || networking == null)
        {
            BasisDebug.LogWarning($"[ScreenShare] '{Label(player)}' refused the share: no control of that player.", BasisDebug.LogTag.Video);
            LastShowFailed = true;
            BasisScreenShareClient.NotifyChanged();
            return;
        }
        if (shownOn != networking)
        {
            previousUrl = !string.IsNullOrEmpty(previous) && !IsScreenUrl(previous) ? previous : !string.IsNullOrEmpty(home) && !IsScreenUrl(home) ? home : null;
        }
        shownOn = networking;
        shownUrl = url;
        BasisScreenShareClient.NotifyChanged();
    }

    public static void ShowOnOwnScreen()
    {
        showOperation++;
        target = null;
        applied = false;
        LastShowFailed = false;
        if (shownOn != null)
        {
            Restore();
        }
        BasisScreenShareClient.NotifyChanged();
    }

    static void Restore()
    {
        BasisMediaPlayerNetworking networking = shownOn;
        string previous = previousUrl;
        shownOn = null;
        shownUrl = previousUrl = null;
        if (networking == null || !IsScreenUrl(networking.SyncedUrl))
        {
            return;
        }
        Run(!string.IsNullOrEmpty(previous) ? networking.TrySetUrlAsync(previous) : networking.Stop(), networking.name);
    }

    static async void Run(Task task, string name)
    {
        try
        {
            await task;
        }
        catch (Exception e)
        {
            BasisDebug.LogError($"[ScreenShare] could not hand '{name}' back: {e.Message}", BasisDebug.LogTag.Video);
        }
    }

    static bool Bind(BasisMediaPlayer player, string url)
    {
        if (player == null || !TryParseUrl(url, out ushort sharer))
        {
            return false;
        }
        if (player.GetComponent<BasisScreenShare>() != null || !IsWorldPlayer(player))
        {
            BasisDebug.LogWarning($"[ScreenShare] '{Label(player)}' is not a world screen; a screen share only shows on one.", BasisDebug.LogTag.Video);
            return false;
        }
        for (int i = bindings.Count - 1; i >= 0; i--)
        {
            Binding existing = bindings[i];
            if (existing.Player != player)
            {
                continue;
            }
            if (existing.Sharer == sharer)
            {
                if (existing.Remote != null)
                {
                    SetPushHandle(existing.Remote, 0);
                }
                existing.Generation = player.LoadGeneration;
                existing.Open = false;
                existing.NextOpen = 0f;
                existing.WaitingSince = Time.unscaledTime;
                return true;
            }
            Drop(i);
        }
        string home = !string.IsNullOrEmpty(player.url) && !IsScreenUrl(player.url) ? player.url : null;
        bindings.Add(new Binding { Player = player, Sharer = sharer, Url = url, Home = home, Generation = player.LoadGeneration, WaitingSince = Time.unscaledTime });
        return true;
    }

    public static void Tick()
    {
        if (shownOn != null)
        {
            BasisScreenShare local = BasisScreenShareClient.Local;
            if (!string.Equals(shownOn.SyncedUrl, shownUrl, StringComparison.Ordinal))
            {
                shownOn = null;
                shownUrl = previousUrl = null;
                BasisScreenShareClient.NotifyChanged();
            }
            else if (local == null || !local.IsSharing)
            {
                Restore();
                BasisScreenShareClient.NotifyChanged();
            }
        }
        else if (shownUrl != null)
        {
            shownUrl = previousUrl = null;
            BasisScreenShareClient.NotifyChanged();
        }
        BasisScreenShare current = BasisScreenShareClient.Local;
        if (target == null && !ReferenceEquals(target, null))
        {
            target = null;
            applied = false;
            BasisScreenShareClient.NotifyChanged();
        }
        if (current == null || !current.IsSharing)
        {
            if (applied || LastShowFailed)
            {
                applied = false;
                LastShowFailed = false;
                BasisScreenShareClient.NotifyChanged();
            }
        }
        else if (target != null && !applied && Ready(current))
        {
            Apply(target);
        }
        for (int i = bindings.Count - 1; i >= 0; i--)
        {
            Binding binding = bindings[i];
            if (binding.Player == null || binding.Player.LoadGeneration != binding.Generation)
            {
                Drop(i);
                continue;
            }
            bool self = SelfSharer() == binding.Sharer;
            bool keep = self ? TickLocal(binding) : TickRemote(binding);
            if (!keep)
            {
                Drop(i);
            }
        }
    }

    static bool TickLocal(Binding binding)
    {
        BasisScreenShare local = BasisScreenShareClient.Local;
        bool live = local != null && local.IsSharing;
        if (!live)
        {
            return Ended(binding);
        }
        if (binding.Local != local)
        {
            if (local.WorldTarget != null && local.WorldTarget != binding.Player)
            {
                return true;
            }
            Release(binding);
            binding.Local = local;
            binding.Shown = true;
            local.WorldTarget = binding.Player;
        }
        if ((!binding.Open || local.PreviewEpoch != binding.PreviewEpoch) && Time.unscaledTime >= binding.NextOpen)
        {
            binding.PreviewEpoch = local.PreviewEpoch;
            Open(binding, local.SourceName);
        }
        return true;
    }

    static bool TickRemote(Binding binding)
    {
        BasisScreenShareClient.Remote remote = BasisScreenShareClient.Find(binding.Sharer);
        if (remote == null || remote.Ended)
        {
            return Ended(binding);
        }
        if (binding.Remote != remote)
        {
            if (remote.WorldPlayer != null && remote.WorldPlayer != binding.Player)
            {
                return true;
            }
            Release(binding);
            binding.Remote = remote;
            binding.Shown = true;
            binding.InfoVersion = -1;
            remote.WorldPlayer = binding.Player;
            BasisScreenShareClient.Detach(remote);
        }
        bool want = BasisScreenShareSettings.Receive.RawValue && BasisScreenShareNative.CanView;
        int route = !want ? BasisScreenShareClient.RouteNone : BasisScreenShareClient.HasDirectLink(remote.Sharer) ? BasisScreenShareClient.RouteDirect : BasisScreenShareClient.RouteServer;
        if (route != remote.Route)
        {
            BasisScreenShareClient.SetRoute(remote, route);
            if (!want)
            {
                SetPushHandle(remote, 0);
            }
            binding.NextKeyRequest = 0f;
            BasisScreenShareClient.NotifyChanged();
        }
        bool reopen = false;
        if (remote.InfoVersion != binding.InfoVersion)
        {
            binding.InfoVersion = remote.InfoVersion;
            StreamInfo next = remote.Info;
            if (binding.Open && (next.Width != binding.Info.Width || next.Height != binding.Info.Height || next.HasAudio != binding.Info.HasAudio))
            {
                reopen = true;
            }
            binding.Info = next;
            remote.NeedKeyframe = true;
        }
        if (remote.ReopenRequested)
        {
            remote.ReopenRequested = false;
            reopen = true;
        }
        if (reopen)
        {
            SetPushHandle(remote, 0);
            binding.Open = false;
            binding.NextOpen = 0f;
        }
        if (!want)
        {
            if (binding.Open || binding.Player.LoadPending)
            {
                SetPushHandle(remote, 0);
                binding.Open = false;
                binding.Player.Stop();
                binding.Generation = binding.Player.LoadGeneration;
            }
            return true;
        }
        if (!binding.Open && Time.unscaledTime >= binding.NextOpen)
        {
            Open(binding, !string.IsNullOrEmpty(remote.Info.Title) ? remote.Info.Title : BasisLocalization.Get("screenShare.back.sharedBy", BasisScreenShareClient.SharerName(remote.Sharer)));
        }
        SetPushHandle(remote, binding.Open ? binding.Player.PushHandle : 0);
        if (!binding.Open)
        {
            return true;
        }
        DetectDecoderStall(binding, remote);
        if (remote.NeedKeyframe && Time.unscaledTime >= binding.NextKeyRequest)
        {
            binding.NextKeyRequest = Time.unscaledTime + KeyRequestInterval;
            BasisScreenShareClient.RequestKeyframe(remote);
        }
        return true;
    }

    static bool Ended(Binding binding)
    {
        if (binding.Shown)
        {
            Release(binding);
            binding.Shown = false;
            binding.Open = false;
            if (!string.IsNullOrEmpty(binding.Home))
            {
                binding.Player.LoadUrl(binding.Home);
                return false;
            }
            binding.Player.Stop();
            binding.Generation = binding.Player.LoadGeneration;
            binding.WaitingSince = Time.unscaledTime;
            return true;
        }
        if (Time.unscaledTime - binding.WaitingSince < WaitSeconds)
        {
            return true;
        }
        if (binding.Player.LoadPending)
        {
            binding.Player.ReportLoadError(new InvalidOperationException("that screen share has ended"));
        }
        return false;
    }

    static void Open(Binding binding, string title)
    {
        binding.NextOpen = Time.unscaledTime + RetryOpenSeconds;
        if (!BasisMediaNative.PushSupported)
        {
            binding.Player.ReportLoadError(new NotSupportedException("this media engine build cannot play pushed streams"));
            binding.Generation = binding.Player.LoadGeneration;
            return;
        }
        binding.Player.OpenResolved(new BasisResolvedMedia { Url = BasisMediaNative.PushScheme + "share/" + binding.Sharer.ToString(CultureInfo.InvariantCulture), SourceUrl = binding.Url, Liveness = binding.Player.liveness, Title = title, Provider = "screenshare" });
        binding.Generation = binding.Player.LoadGeneration;
        binding.Open = binding.Player.PushHandle != 0;
        binding.StallReceived = 0;
        binding.StallDecoded = 0;
        if (binding.Open)
        {
            binding.Player.Play();
            if (binding.Remote != null)
            {
                binding.Remote.NeedKeyframe = true;
            }
        }
    }

    static void DetectDecoderStall(Binding binding, BasisScreenShareClient.Remote remote)
    {
        int received = remote.FramesReceived;
        ulong decoded = binding.Player.FramesDecoded;
        if (decoded != binding.StallDecoded || received < binding.StallReceived)
        {
            binding.StallDecoded = decoded;
            binding.StallReceived = received;
            return;
        }
        if (received - binding.StallReceived < StallFrames)
        {
            return;
        }
        binding.StallReceived = received;
        if (!remote.NeedKeyframe)
        {
            binding.NextKeyRequest = 0f;
        }
        remote.NeedKeyframe = true;
    }

    static void SetPushHandle(BasisScreenShareClient.Remote remote, ulong handle)
    {
        long value = (long)handle;
        if (Interlocked.Read(ref remote.PushHandle) == value)
        {
            return;
        }
        Interlocked.Exchange(ref remote.PushHandle, value);
        if (value != 0)
        {
            remote.NeedKeyframe = true;
        }
    }

    static void Release(Binding binding)
    {
        BasisScreenShareClient.Remote remote = binding.Remote;
        binding.Remote = null;
        if (remote != null && remote.WorldPlayer == binding.Player)
        {
            SetPushHandle(remote, 0);
            remote.WorldPlayer = null;
            if (!remote.Ended)
            {
                BasisScreenShareClient.SetRoute(remote, BasisScreenShareClient.RouteNone);
                BasisScreenShareClient.Reattach(remote);
            }
        }
        BasisScreenShare local = binding.Local;
        binding.Local = null;
        if (local != null && local.WorldTarget == binding.Player)
        {
            local.WorldTarget = null;
        }
    }

    static void Drop(int index)
    {
        Binding binding = bindings[index];
        bindings.RemoveAt(index);
        Release(binding);
        BasisScreenShareClient.NotifyChanged();
    }
}
