using System;
using System.Collections.Generic;
using UnityEngine;

namespace TNGameAds
{
    /// <summary>
    /// Provider-independent ads logic: init, preload + retry, frequency cap, Ad-Free, banner state,
    /// pause/resume and analytics events. <see cref="TNAds"/> is a static facade over one instance.
    /// You only need this class directly for tests or advanced setups.
    /// (Toàn bộ logic quảng cáo không phụ thuộc SDK. TNAds là lớp tĩnh bọc ngoài.)
    /// </summary>
    public sealed class AdsManager : IMultiAdUnitListener, IDisposable
    {
        const string DefaultPlacement = "default";
        // OnDemand loads stop after this many retries, so a placement nobody shows stops requesting.
        // (Tải theo nhu cầu chỉ thử lại tối đa N lần, tránh tải mãi cho chỗ không ai xem.)
        const int OnDemandMaxRetries = 3;

        readonly TNGameAdsConfig _config;
        readonly IAdsProvider _provider;
        readonly IMultiAdUnitProvider _multi; // null: one ad unit id per format (mỗi loại một ID)
        readonly IAdsScheduler _scheduler;
        readonly AdFreeService _adFree;
        readonly IGamePauser _pauser;
        readonly AdsPrivacy _privacy;
        readonly InterstitialPolicy _policy;

        /// <summary>Load state of one group of ad unit ids, see <see cref="AdSlotInfo"/>. (Trạng thái tải của một nhóm ID.)</summary>
        sealed class Slot
        {
            public AdFormat Format;
            public string Name;
            public AdLoadMode? Mode;
            public bool Loading;
            public bool Wanted;
            public bool RetryScheduled;
            public int RetryCount;
            public int RetryGeneration;
            public List<Slot> Fallbacks; // in order, null = not computed (theo thứ tự, null = chưa tính)
            public int FallbackIndex;    // next fallback to load after a failure (nhóm dự phòng sẽ tải tiếp theo)
            public bool LoadedAsFallback; // only wanted by others, so no retries (chỉ tải hộ nhóm khác, không thử lại)
            public readonly List<Slot> Waiting = new List<Slot>(); // slots that need this one (các nhóm đang cần nhóm này)

            public string Placement => Name.Length == 0 ? null : Name; // in events (trong sự kiện)
        }

        readonly Dictionary<AdFormat, List<Slot>> _slots = new Dictionary<AdFormat, List<Slot>>();
        // Banner / native ads kept ready but hidden. (Banner / native tải sẵn, đang ẩn.)
        readonly Dictionary<AdFormat, List<Slot>> _preloads = new Dictionary<AdFormat, List<Slot>>();
        // Load() calls made before init. (Các lệnh Load trước khi init xong.)
        readonly List<(AdFormat format, string placement)> _earlyLoads = new List<(AdFormat, string)>();

        // A show waiting for an OnDemand load. (Lượt hiện đang chờ tải.)
        AdFormat? _waitFormat;
        Slot _waitSlot;
        string _waitPlacement;
        string _waitCustomData;
        Action<AdResult> _waitCallback;
        int _waitToken;

        int _initAttempts;
        bool _showingFullscreen;
        bool _bannerWanted;
        bool _bannerCreated;
        BannerPosition _bannerPosition;
        string _bannerPlacement = "banner";
        bool _nativeWanted;
        bool _nativeCreated;
        bool _warnedNoNativeOverlay;
        NativeOverlayOptions _nativeOptions = new NativeOverlayOptions();
        string _nativePlacement = "native";
        int _lastRewardedMask;
        bool _disposed;
        string _userId;
        AdsProviderContext _context;
        AdReward _currentReward;
        readonly List<Action<bool>> _initCallbacks = new List<Action<bool>>();

        public event Action<bool> InitCompleted;
        public event Action<AdEventInfo> AdEvent;
        public event Action<AdRevenue> RevenuePaid;
        public event Action<bool> RewardedAvailabilityChanged;
        public event Action<bool> FullscreenAdStateChanged;

        public AdsManager(TNGameAdsConfig config, IAdsProvider provider, IAdsScheduler scheduler,
            AdFreeService adFree, IGamePauser pauser = null, AdsPrivacy privacy = null)
        {
            _config = config ? config : throw new ArgumentNullException(nameof(config));
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _multi = provider as IMultiAdUnitProvider;
            _scheduler = scheduler ?? throw new ArgumentNullException(nameof(scheduler));
            _adFree = adFree ?? throw new ArgumentNullException(nameof(adFree));
            _pauser = pauser ?? new NoopGamePauser();
            _privacy = privacy ?? new AdsPrivacy();
            _privacy.ChildDirected |= config.privacy.childDirected;
            _privacy.UnderAgeOfConsent |= config.privacy.underAgeOfConsent;
            _bannerPosition = config.bannerPosition;
            _bannerWanted = config.showBannerOnStart;

            _policy = new InterstitialPolicy(() => _scheduler.Now, config.interstitialCooldown,
                config.firstInterstitialDelay, config.interstitialEveryNthRequest);

            foreach (AdFormat f in Enum.GetValues(typeof(AdFormat)))
            {
                _slots[f] = new List<Slot>();
                _preloads[f] = new List<Slot>();
            }

            _adFree.Changed += OnAdFreeChanged;
        }

        // ------------------------------------------------------------------ state

        public AdsInitState State { get; private set; } = AdsInitState.NotInitialized;
        public string ProviderId => _provider.Id;
        public IAdsProvider Provider => _provider;
        public InterstitialPolicy InterstitialPolicy => _policy;
        public bool IsShowingFullscreenAd => _showingFullscreen;
        public bool IsBannerRequested => _bannerWanted;
        public bool IsNativeOverlayRequested => _nativeWanted;
        /// <summary>A show is waiting for an OnDemand load. (Đang chờ tải để hiện.)</summary>
        public bool IsWaitingToShow => _waitFormat.HasValue;
        public string UserId => _userId;
        public TNGameAdsConfig Config => _config;

        /// <summary>The default ad is ready; ask <see cref="IsRewardedReadyFor"/> for a placement with its own ids. (Quảng cáo mặc định đã sẵn sàng.)</summary>
        public bool IsRewardedReady => IsRewardedReadyFor(null);

        /// <summary>
        /// Same for one placement, which may have its own ad unit ids; its fallbacks count too.
        /// (Riêng cho một vị trí — vị trí có thể có ID riêng; tính cả các ID dự phòng.)
        /// </summary>
        public bool IsRewardedReadyFor(string placement)
        {
            if (!_config.enableRewarded || _showingFullscreen) return false;
            if (_adFree.IsAdFree && _config.adFreeGrantsRewardsInstantly) return true;
            return State == AdsInitState.Initialized && ReadySlot(AdFormat.Rewarded, placement) != null;
        }

        public bool IsInterstitialReady => IsInterstitialReadyFor(null);

        /// <summary>Same for one placement. (Riêng cho một vị trí.)</summary>
        public bool IsInterstitialReadyFor(string placement) =>
            State == AdsInitState.Initialized && _config.enableInterstitial && !_adFree.IsAdFree &&
            !_showingFullscreen && ReadySlot(AdFormat.Interstitial, placement) != null;

        /// <summary>Ready AND allowed by the frequency cap right now. (Sẵn sàng và không bị giới hạn tần suất.)</summary>
        public bool CanShowInterstitial => IsInterstitialReady && _policy.IsTimeAllowed;

        // ------------------------------------------------------------------ init

        public void Initialize(Action<bool> onCompleted = null)
        {
            if (onCompleted != null)
            {
                if (State == AdsInitState.Initialized)
                {
                    onCompleted(true);
                    return;
                }

                _initCallbacks.Add(onCompleted);
            }

            if (State == AdsInitState.Initializing || State == AdsInitState.Initialized) return;
            StartProviderInit();
        }

        void StartProviderInit()
        {
            if (_disposed) return;
            State = AdsInitState.Initializing;
            _initAttempts++;
            var ids = _config.FindProfile(_provider.Id)?.Current;
            var context = new AdsProviderContext(_config, ids, this, _scheduler, _privacy, _userId);
            _context = context;
            var done = false;
            TNAdsLog.Info($"Initializing provider '{_provider.Id}' (attempt {_initAttempts})...");

            try
            {
                _provider.Initialize(context, (ok, error) => _scheduler.Post(() =>
                {
                    if (done) return;
                    done = true;
                    OnProviderInitialized(ok, error);
                }));
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
                if (!done)
                {
                    done = true;
                    OnProviderInitialized(false, e.Message);
                }
            }
        }

        void OnProviderInitialized(bool ok, string error)
        {
            if (_disposed) return;

            if (!ok)
            {
                State = AdsInitState.Failed;
                var delay = RetryDelay(_initAttempts);
                TNAdsLog.Warn($"Provider '{_provider.Id}' failed to initialize: {error}. Retrying in {delay:0}s.");
                FireInitCallbacks(false);
                _scheduler.Delay(delay, () =>
                {
                    if (State == AdsInitState.Failed) StartProviderInit();
                });
                return;
            }

            State = AdsInitState.Initialized;
            TNAdsLog.Info($"Provider '{_provider.Id}' initialized. Ad-Free: {_adFree.IsAdFree}");
            var early = _earlyLoads.ToArray();
            _earlyLoads.Clear();
            foreach (var (format, placement) in early) Load(format, placement);
            RequestLoadAll(AdFormat.Rewarded);
            RequestLoadAll(AdFormat.Interstitial);
            ApplyBanner();
            ApplyNativeOverlay();
            PreloadOnScreen();
            NotifyRewardedAvailability();
            FireInitCallbacks(true);
        }

        void FireInitCallbacks(bool ok)
        {
            // Each callback is called once, with the first outcome. (Mỗi callback chỉ gọi một lần.)
            var callbacks = _initCallbacks.ToArray();
            _initCallbacks.Clear();
            foreach (var cb in callbacks) SafeInvoke(cb, ok);
            SafeInvoke(InitCompleted, ok);
        }

        // ------------------------------------------------------------------ full-screen

        /// <param name="customData">Sent to your server with the SSV callback (AdMob). (Dữ liệu gửi kèm callback SSV.)</param>
        public void ShowRewarded(string placement, Action<AdResult> onFinished, string customData = null) =>
            ShowFullscreen(AdFormat.Rewarded, placement, onFinished, customData);

        public void ShowInterstitial(string placement, Action<AdResult> onFinished) =>
            ShowFullscreen(AdFormat.Interstitial, placement, onFinished, null);

        void ShowFullscreen(AdFormat format, string placement, Action<AdResult> onFinished, string customData,
            bool afterWait = false)
        {
            placement = string.IsNullOrEmpty(placement) ? DefaultPlacement : placement;
            if (!afterWait) Emit(AdEventType.ShowRequested, format, placement);

            if (!_config.IsFormatEnabled(format))
            {
                Reject(format, placement, AdShowStatus.Disabled, "format disabled in config", onFinished);
                return;
            }

            if (_adFree.IsAdFree)
            {
                if (format == AdFormat.Interstitial)
                {
                    Reject(format, placement, AdShowStatus.BlockedByAdFree, "ad-free", onFinished);
                    return;
                }

                if (_config.adFreeGrantsRewardsInstantly)
                {
                    Emit(AdEventType.Rewarded, format, placement, "ad-free instant reward");
                    Deliver(onFinished, new AdResult(format, placement, AdShowStatus.Rewarded, "ad-free"));
                    return;
                }
            }

            if (State != AdsInitState.Initialized)
            {
                Reject(format, placement, AdShowStatus.NotInitialized, State.ToString(), onFinished);
                return;
            }

            if (_showingFullscreen || _waitFormat.HasValue)
            {
                Reject(format, placement, AdShowStatus.Busy,
                    _showingFullscreen ? "another ad is showing" : "another ad is loading to show", onFinished);
                return;
            }

            if (format == AdFormat.Interstitial && !_policy.IsTimeAllowed)
            {
                Reject(format, placement, AdShowStatus.BlockedByFrequencyCap,
                    $"wait {_policy.SecondsUntilAllowed:0.#}s", onFinished);
                return;
            }

            var ownSlot = SlotFor(format, placement);
            var slot = ReadySlot(format, placement);
            if (slot == null)
            {
                var onDemand = LoadModeOf(ownSlot) == AdLoadMode.OnDemand;
                if (onDemand) Want(ownSlot);
                else RequestLoad(ownSlot);

                var wait = onDemand && !afterWait ? _config.OnDemandWaitOf(format) : 0f;
                if (wait <= 0f || !ownSlot.Loading)
                {
                    Reject(format, placement, AdShowStatus.NotReady, "no ad loaded", onFinished);
                    return;
                }

                BeginWait(ownSlot, placement, onFinished, customData, wait);
                return;
            }

            if (format == AdFormat.Interstitial && !_policy.TryConsumeRequest(out var capReason))
            {
                Reject(format, placement, AdShowStatus.BlockedByFrequencyCap, capReason, onFinished);
                return;
            }

            if (format == AdFormat.Rewarded) ApplyServerSideVerification(customData);

            _showingFullscreen = true;
            _currentReward = default;
            if (_config.pauseGameDuringAds) _pauser.Pause();
            SafeInvoke(FullscreenAdStateChanged, true);
            NotifyRewardedAvailability();

            var finished = false;
            void Finish(AdShowStatus status, string message)
            {
                if (finished) return;
                finished = true;
                OnFullscreenFinished(slot, placement, status, message, onFinished);
            }

            void Done(AdShowStatus status, string message) => _scheduler.Post(() => Finish(status, message));

            try
            {
                if (_multi != null) _multi.Show(format, slot.Name, placement, Done);
                else _provider.Show(format, placement, Done);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
                Finish(AdShowStatus.Failed, e.Message);
            }
        }

        void OnFullscreenFinished(Slot slot, string placement, AdShowStatus status, string message,
            Action<AdResult> onFinished)
        {
            var format = slot.Format;
            _showingFullscreen = false;
            if (_config.pauseGameDuringAds) _pauser.Resume();
            SafeInvoke(FullscreenAdStateChanged, false);

            // Providers report "Completed"; for rewarded ads that means the reward was earned.
            // (Provider trả "Completed"; với rewarded nghĩa là đã nhận thưởng.)
            if (format == AdFormat.Rewarded && status == AdShowStatus.Completed) status = AdShowStatus.Rewarded;

            var shown = status == AdShowStatus.Completed || status == AdShowStatus.Rewarded ||
                        status == AdShowStatus.Cancelled;
            if (shown)
            {
                if (format == AdFormat.Interstitial || _config.rewardedResetsInterstitialCooldown) _policy.MarkShown();
                if (status == AdShowStatus.Rewarded) Emit(AdEventType.Rewarded, format, placement);
                Emit(AdEventType.Closed, format, placement, status.ToString());
            }
            else
            {
                Emit(AdEventType.ShowFailed, format, placement, message);
            }

            var reward = status == AdShowStatus.Rewarded ? _currentReward : default;
            _currentReward = default;
            // OnDemand: the ad was used, load again only when asked. (Đã dùng quảng cáo, chỉ tải lại khi được yêu cầu.)
            if (LoadModeOf(slot) == AdLoadMode.OnDemand) slot.Wanted = false;
            Deliver(onFinished, new AdResult(format, placement, status, message, reward));
            RequestLoadAll(format); // ids may share one ad, e.g. in a fallback chain (các ID có thể dùng chung một quảng cáo)
            NotifyRewardedAvailability();
        }

        void Reject(AdFormat format, string placement, AdShowStatus status, string reason, Action<AdResult> cb)
        {
            Emit(AdEventType.Blocked, format, placement, $"{status}: {reason}");
            Deliver(cb, new AdResult(format, placement, status, reason));
        }

        // ------------------------------------------------------------------ banner

        public void ShowBanner(BannerPosition? position = null, string placement = null)
        {
            _bannerWanted = true;
            if (position.HasValue) _bannerPosition = position.Value;
            var moved = !string.IsNullOrEmpty(placement) && placement != _bannerPlacement;
            if (moved) _bannerPlacement = placement;
            ApplyBanner();
            if (moved) RequestPreloads(AdFormat.Banner); // the previous placement needs a new one (vị trí cũ cần cái mới)
        }

        public void HideBanner()
        {
            _bannerWanted = false;
            ApplyBanner();
        }

        void ApplyBanner()
        {
            if (State != AdsInitState.Initialized) return;

            var allowed = _bannerWanted && _config.enableBanner && !_adFree.IsAdFree;
            try
            {
                if (allowed)
                {
                    _provider.ShowBanner(_bannerPosition, _bannerPlacement);
                    _bannerCreated = true;
                }
                else if (_bannerCreated)
                {
                    if (_adFree.IsAdFree)
                    {
                        _provider.DestroyBanner();
                        _bannerCreated = false;
                    }
                    else
                    {
                        _provider.HideBanner();
                    }
                }
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }
        }

        // ------------------------------------------------------------------ native (quảng cáo gốc)

        /// <summary>A. Shows (or moves) the native overlay. Safe before init / while Ad-Free. (Hiện / di chuyển native overlay.)</summary>
        public void ShowNativeOverlay(NativeOverlayOptions options = null, string placement = null)
        {
            _nativeWanted = true;
            if (options != null) _nativeOptions = options.Clone();
            var moved = !string.IsNullOrEmpty(placement) && placement != _nativePlacement;
            if (moved) _nativePlacement = placement;
            ApplyNativeOverlay();
            if (moved) RequestPreloads(AdFormat.Native);
        }

        public void HideNativeOverlay()
        {
            _nativeWanted = false;
            ApplyNativeOverlay();
        }

        void ApplyNativeOverlay()
        {
            if (State != AdsInitState.Initialized) return;
            if (!(_provider is INativeOverlayProvider overlay))
            {
                if (_nativeWanted && !_warnedNoNativeOverlay)
                {
                    _warnedNoNativeOverlay = true;
                    TNAdsLog.Warn($"Provider '{_provider.Id}' has no native overlay ads (only AdMob / Mock do).");
                }

                return;
            }

            var allowed = _nativeWanted && _config.enableNative && !_adFree.IsAdFree;
            try
            {
                if (allowed)
                {
                    _nativeCreated = true; // before the call: a failure may be reported synchronously (lỗi có thể báo ngay)
                    overlay.ShowNativeOverlay(_nativeOptions.Clone(), _nativePlacement);
                }
                else if (_nativeCreated)
                {
                    if (_adFree.IsAdFree)
                    {
                        overlay.DestroyNativeOverlay();
                        _nativeCreated = false;
                    }
                    else
                    {
                        overlay.HideNativeOverlay();
                    }
                }
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }
        }

        /// <summary>
        /// B. Loads a custom native ad (assets) for your own UI. The callback runs once on the main thread.
        /// (Tải quảng cáo gốc dạng dữ liệu để tự dựng giao diện. Callback chạy 1 lần trên main thread.)
        /// </summary>
        public void LoadNativeAd(string placement, Action<NativeAdResult> onCompleted)
        {
            placement = string.IsNullOrEmpty(placement) ? "native" : placement;
            Emit(AdEventType.ShowRequested, AdFormat.Native, placement);

            NativeAdResult Fail(AdShowStatus status, string message)
            {
                Emit(AdEventType.Blocked, AdFormat.Native, placement, $"{status}: {message}");
                return new NativeAdResult(status, null, message);
            }

            if (!_config.enableNative) { SafeInvoke(onCompleted, Fail(AdShowStatus.Disabled, "native disabled in config")); return; }
            if (_adFree.IsAdFree) { SafeInvoke(onCompleted, Fail(AdShowStatus.BlockedByAdFree, "ad-free")); return; }
            if (State != AdsInitState.Initialized) { SafeInvoke(onCompleted, Fail(AdShowStatus.NotInitialized, State.ToString())); return; }
            if (!(_provider is ICustomNativeAdProvider custom))
            {
                SafeInvoke(onCompleted, Fail(AdShowStatus.Disabled,
                    $"provider '{_provider.Id}' has no custom native ads — use your own provider (see README)"));
                return;
            }

            Emit(AdEventType.LoadRequested, AdFormat.Native, placement);
            var done = false;

            void Complete(NativeAdData data, string error)
            {
                if (done) return;
                done = true;
                if (data == null)
                {
                    Emit(AdEventType.LoadFailed, AdFormat.Native, placement, error);
                    SafeInvoke(onCompleted, new NativeAdResult(AdShowStatus.NotReady, null, error ?? "no fill"));
                    return;
                }

                // A fallback chain tells which child served it. (Chuỗi dự phòng cho biết provider nào phục vụ.)
                var owner = custom is CompositeAdsProvider composite ? composite.OwnerOf(data) : null;
                var ad = new TNNativeAd(data, placement, owner?.Id ?? _provider.Id, custom,
                    (type, message) => Emit(type, AdFormat.Native, placement, message));
                Emit(AdEventType.Loaded, AdFormat.Native, placement);
                SafeInvoke(onCompleted, new NativeAdResult(AdShowStatus.Completed, ad, null));
            }

            try
            {
                custom.LoadNativeAd(placement, (data, error) => _scheduler.Post(() => Complete(data, error)));
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
                Complete(null, e.Message);
            }
        }

        // ------------------------------------------------------------------ loading

        /// <summary>
        /// Loads an ad now, e.g. when the screen that may show it opens. Needed for OnDemand formats; with Preload the
        /// ad is already loading. Banner / native stay hidden until shown. Safe before init.
        /// (Tải quảng cáo ngay, ví dụ khi mở màn hình có thể hiện nó. Cần cho OnDemand; Preload thì đã tự tải.)
        /// </summary>
        /// <param name="placement">Loads the ad of this placement (it may have its own ids). (Tải cho vị trí này.)</param>
        public void Load(AdFormat format, string placement = null)
        {
            var onScreen = format == AdFormat.Banner || format == AdFormat.Native;
            if (onScreen && !(_provider is IPreloadProvider))
            {
                TNAdsLog.Info($"Load({format}): banner / native load when shown. (Banner / native tải khi hiện.)");
                return;
            }

            if (State != AdsInitState.Initialized)
            {
                if (!_earlyLoads.Contains((format, placement))) _earlyLoads.Add((format, placement));
                return;
            }

            if (onScreen)
            {
                RequestPreload(format, PreloadSlotFor(format, placement));
                return;
            }

            var slot = SlotFor(format, placement);
            if (LoadModeOf(slot) == AdLoadMode.OnDemand) Want(slot);
            else RequestLoad(slot);
        }

        // ---- slots (nhóm ID)

        Slot SlotOf(AdFormat format, string name)
        {
            name = name ?? "";
            var list = _slots[format];
            foreach (var s in list)
                if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) return s;
            var slot = new Slot { Format = format, Name = name };
            list.Add(slot);
            return slot;
        }

        /// <summary>Slot of a placement (null = default). Call after init. (Nhóm ID của một vị trí; gọi sau khi init.)</summary>
        Slot SlotFor(AdFormat format, string placement)
        {
            if (_multi == null || format == AdFormat.Banner || format == AdFormat.Native) return SlotOf(format, "");
            try
            {
                var known = _slots[format].Count;
                var slot = SlotOf(format, _multi.ResolveSlot(format, placement));
                if (_slots[format].Count != known) SyncSlots(format); // new slot: read its load mode (đọc chế độ tải)
                return slot;
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
                return SlotOf(format, "");
            }
        }

        /// <summary>Every slot the provider has for a full-screen format. (Mọi nhóm ID của một loại.)</summary>
        List<Slot> SyncSlots(AdFormat format)
        {
            var result = new List<Slot>();
            try
            {
                if (_multi != null)
                {
                    foreach (var info in _multi.GetSlots(format))
                    {
                        var slot = SlotOf(format, info.Name);
                        slot.Mode = info.LoadMode;
                        slot.Fallbacks = null;
                        result.Add(slot);
                    }
                }
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }

            if (result.Count == 0) result.Add(SlotOf(format, ""));
            return result;
        }

        AdLoadMode LoadModeOf(Slot slot) => slot.Mode ?? _config.LoadModeOf(slot.Format);

        /// <summary>
        /// Slot to show at a placement: its own one, else the first fallback with an ad, else null.
        /// (Nhóm để hiện ở một vị trí: ID riêng, hết quảng cáo thì nhóm dự phòng đầu tiên có quảng cáo, không nữa thì null.)
        /// </summary>
        Slot ReadySlot(AdFormat format, string placement)
        {
            var own = SlotFor(format, placement);
            if (SafeIsReady(own)) return own;
            foreach (var fallback in FallbacksOf(own))
                if (SafeIsReady(fallback)) return fallback;
            return null;
        }

        List<Slot> FallbacksOf(Slot slot)
        {
            if (slot.Fallbacks != null) return slot.Fallbacks;
            var list = new List<Slot>();
            if (_multi != null)
            {
                try
                {
                    foreach (var name in AdSlotInfo.FallbackChain(_multi.GetSlots(slot.Format), slot.Name))
                        list.Add(SlotOf(slot.Format, name));
                }
                catch (Exception e)
                {
                    TNAdsLog.Exception(e);
                }
            }

            return slot.Fallbacks = list;
        }

        /// <summary>
        /// After a failed load: loads the next fallback that is not loaded by itself (OnDemand), one at a time.
        /// (Sau khi tải lỗi: tải nhóm dự phòng OnDemand tiếp theo, mỗi lần một nhóm.)
        /// </summary>
        void LoadNextFallback(Slot slot)
        {
            var fallbacks = FallbacksOf(slot);
            while (slot.FallbackIndex < fallbacks.Count)
            {
                var next = fallbacks[slot.FallbackIndex++];
                if (SafeIsReady(next)) return;
                if (!next.Loading)
                {
                    // Preload slots retry by themselves; a pending retry has just failed.
                    // (Nhóm Preload tự thử lại; đang chờ thử lại nghĩa là vừa lỗi.)
                    if (LoadModeOf(next) == AdLoadMode.Preload || next.RetryScheduled) continue;
                    if (!next.Wanted)
                    {
                        next.Wanted = true;
                        next.LoadedAsFallback = true;
                        next.RetryCount = 0;
                    }

                    if (!next.Waiting.Contains(slot)) next.Waiting.Add(slot);
                    RequestLoad(next);
                    return;
                }

                if (!next.Waiting.Contains(slot)) next.Waiting.Add(slot);
                return;
            }
        }

        // ---- preload of banner / native (tải sẵn banner / native)

        void PreloadOnScreen()
        {
            RequestPreloads(AdFormat.Banner);
            RequestPreloads(AdFormat.Native);
        }

        /// <summary>Keeps one hidden ad ready for each slot set to Preload. (Giữ sẵn một quảng cáo cho mỗi nhóm Preload.)</summary>
        void RequestPreloads(AdFormat format)
        {
            if (_disposed || State != AdsInitState.Initialized || !(_provider is IPreloadProvider preloader)) return;
            try
            {
                if (_adFree.IsAdFree || !_config.IsFormatEnabled(format))
                {
                    preloader.ClearPreloaded(format);
                    return;
                }

                if (_multi == null)
                {
                    if (_config.LoadModeOf(format) == AdLoadMode.Preload) RequestPreload(format, "");
                    return;
                }

                foreach (var info in _multi.GetSlots(format))
                    if ((info.LoadMode ?? _config.LoadModeOf(format)) == AdLoadMode.Preload)
                        RequestPreload(format, info.Name ?? "");
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }
        }

        string PreloadSlotFor(AdFormat format, string placement) => _multi?.ResolveSlot(format, placement) ?? "";

        bool IsPreloadMode(AdFormat format, string name)
        {
            if (_multi != null)
            {
                foreach (var info in _multi.GetSlots(format))
                    if (string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase))
                        return (info.LoadMode ?? _config.LoadModeOf(format)) == AdLoadMode.Preload;
            }

            return _config.LoadModeOf(format) == AdLoadMode.Preload;
        }

        void RequestPreload(AdFormat format, string name)
        {
            if (_disposed || State != AdsInitState.Initialized || !(_provider is IPreloadProvider preloader)) return;
            if (_adFree.IsAdFree || !_config.IsFormatEnabled(format)) return;

            var slot = _preloads[format].Find(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (slot == null) _preloads[format].Add(slot = new Slot { Format = format, Name = name });
            if (slot.Loading || slot.RetryScheduled) return;

            slot.Loading = true;
            var done = false;

            void Completed(bool ok, string error)
            {
                if (done) return;
                done = true;
                slot.Loading = false;
                if (ok || _disposed)
                {
                    slot.RetryCount = 0;
                    return;
                }

                TNAdsLog.Info($"{format}{(name.Length > 0 ? $"[{name}]" : "")} preload failed: {error}");
                // Loaded by an explicit Load(): it is loaded again when shown. (Do gọi Load(): sẽ tải lại khi hiện.)
                if (!IsPreloadMode(format, name)) return;
                slot.RetryScheduled = true;
                _scheduler.Delay(RetryDelay(++slot.RetryCount), () =>
                {
                    slot.RetryScheduled = false;
                    RequestPreload(format, name);
                });
            }

            try
            {
                preloader.Preload(format, name, Completed);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
                Completed(false, e.Message);
            }
        }

        // Explicit request for an OnDemand format: skip a pending back-off so the player does not wait for it.
        // (Yêu cầu trực tiếp: bỏ qua thời gian chờ thử lại để người chơi không phải đợi.)
        void Want(Slot slot)
        {
            if (!slot.Wanted) slot.RetryCount = 0;
            slot.Wanted = true;
            slot.LoadedAsFallback = false;
            if (slot.RetryScheduled)
            {
                slot.RetryGeneration++; // the pending retry timer becomes a no-op (bỏ lượt thử lại đang chờ)
                slot.RetryScheduled = false;
            }

            RequestLoad(slot);
        }

        void BeginWait(Slot slot, string placement, Action<AdResult> onFinished, string customData, float seconds)
        {
            var format = slot.Format;
            _waitFormat = format;
            _waitSlot = slot;
            _waitPlacement = placement;
            _waitCallback = onFinished;
            _waitCustomData = customData;
            var token = ++_waitToken;
            TNAdsLog.Info($"{format}[{placement}] not loaded — waiting up to {seconds:0.#}s. (Đang tải, chờ tối đa {seconds:0.#}s.)");
            _scheduler.Delay(seconds, () =>
            {
                if (token == _waitToken && _waitFormat.HasValue) EndWait(AdShowStatus.NotReady, "load timeout");
            });
        }

        void EndWait(AdShowStatus status, string reason)
        {
            if (!_waitFormat.HasValue) return;
            var format = _waitFormat.Value;
            var placement = _waitPlacement;
            var callback = _waitCallback;
            ClearWait();
            Reject(format, placement, status, reason, callback);
        }

        void ResumeWait()
        {
            var format = _waitFormat.Value;
            var placement = _waitPlacement;
            var callback = _waitCallback;
            var customData = _waitCustomData;
            ClearWait();
            ShowFullscreen(format, placement, callback, customData, true);
        }

        void ClearWait()
        {
            _waitFormat = null;
            _waitSlot = null;
            _waitPlacement = null;
            _waitCallback = null;
            _waitCustomData = null;
            _waitToken++;
        }

        void RequestLoadAll(AdFormat format)
        {
            if (_disposed || State != AdsInitState.Initialized) return;
            foreach (var slot in SyncSlots(format)) RequestLoad(slot);
        }

        void RequestLoad(Slot slot)
        {
            var format = slot.Format;
            if (_disposed || State != AdsInitState.Initialized || format == AdFormat.Banner || format == AdFormat.Native) return;
            if (!_config.IsFormatEnabled(format)) return;
            if (LoadModeOf(slot) == AdLoadMode.OnDemand && !slot.Wanted) return;
            if (format == AdFormat.Interstitial && _adFree.IsAdFree) return;
            if (_config.adFreeGrantsRewardsInstantly && _adFree.IsAdFree && format == AdFormat.Rewarded) return;
            if (slot.Loading || slot.RetryScheduled || SafeIsReady(slot)) return;

            slot.Loading = true;
            Emit(AdEventType.LoadRequested, format, slot.Placement);
            try
            {
                if (_multi != null) _multi.Load(format, slot.Name);
                else _provider.Load(format);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
                HandleLoadFailed(slot, e.Message);
            }
        }

        void ScheduleRetry(Slot slot)
        {
            if (slot.RetryScheduled) return;
            var attempt = ++slot.RetryCount;
            var delay = RetryDelay(attempt);
            var generation = ++slot.RetryGeneration;
            slot.RetryScheduled = true;
            _scheduler.Delay(delay, () =>
            {
                if (generation != slot.RetryGeneration) return;
                slot.RetryScheduled = false;
                if (slot.Format == AdFormat.Banner) ApplyBanner();
                else if (slot.Format == AdFormat.Native) ApplyNativeOverlay();
                else RequestLoad(slot);
            });
        }

        float RetryDelay(int attempt) =>
            Mathf.Min(Mathf.Max(1f, _config.maxRetryDelay), Mathf.Pow(2f, Mathf.Clamp(attempt, 1, 10)));

        // ------------------------------------------------------------------ provider callbacks

        // Without a slot: the default one. (Không nêu nhóm: nhóm mặc định.)
        void IAdsProviderListener.OnAdLoaded(AdFormat format) => HandleLoaded(SlotFor(format, null));

        void IAdsProviderListener.OnAdLoadFailed(AdFormat format, string error) =>
            HandleLoadFailed(SlotFor(format, null), error);

        void IMultiAdUnitListener.OnAdLoaded(AdFormat format, string slot) => HandleLoaded(Reported(format, slot));

        void IMultiAdUnitListener.OnAdLoadFailed(AdFormat format, string slot, string error) =>
            HandleLoadFailed(Reported(format, slot), error);

        // Banner / native have one state, whatever the id. (Banner / native chỉ có một trạng thái.)
        Slot Reported(AdFormat format, string slot) =>
            format == AdFormat.Banner || format == AdFormat.Native ? SlotOf(format, "") : SlotOf(format, slot);

        void HandleLoaded(Slot slot)
        {
            var format = slot.Format;
            slot.Loading = false;
            slot.RetryCount = 0;
            slot.Waiting.Clear();
            Emit(AdEventType.Loaded, format, slot.Placement);

            if (format == AdFormat.Banner)
            {
                // A banner may finish loading after HideBanner / Ad-Free. (Banner có thể tải xong sau khi đã ẩn.)
                if (!_bannerWanted || _adFree.IsAdFree || !_config.enableBanner) ApplyBannerHidden();
                return;
            }

            if (format == AdFormat.Native)
            {
                // May finish loading after HideNativeOverlay / Ad-Free. (Có thể tải xong sau khi đã ẩn.)
                if (!_nativeWanted || _adFree.IsAdFree || !_config.enableNative)
                {
                    try
                    {
                        var overlay = _provider as INativeOverlayProvider;
                        if (_adFree.IsAdFree)
                        {
                            overlay?.DestroyNativeOverlay();
                            _nativeCreated = false;
                        }
                        else
                        {
                            overlay?.HideNativeOverlay();
                        }
                    }
                    catch (Exception e)
                    {
                        TNAdsLog.Exception(e);
                    }
                }

                return;
            }

            if (format == AdFormat.Rewarded) NotifyRewardedAvailability();
            // A fallback may serve the waiting placement too. (Nhóm dự phòng cũng dùng được cho vị trí đang chờ.)
            if (_waitFormat == format && (slot == _waitSlot || FallbacksOf(_waitSlot).Contains(slot))) ResumeWait();
        }

        void ApplyBannerHidden()
        {
            try
            {
                if (_adFree.IsAdFree)
                {
                    _provider.DestroyBanner();
                    _bannerCreated = false;
                }
                else
                {
                    _provider.HideBanner();
                }
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }
        }

        void HandleLoadFailed(Slot slot, string error)
        {
            var format = slot.Format;
            slot.Loading = false;
            Emit(AdEventType.LoadFailed, format, slot.Placement, error);

            if (format == AdFormat.Native)
            {
                try
                {
                    (_provider as INativeOverlayProvider)?.DestroyNativeOverlay();
                }
                catch (Exception e)
                {
                    TNAdsLog.Exception(e);
                }

                _nativeCreated = false;
                if (_nativeWanted) ScheduleRetry(slot);
                return;
            }

            if (format == AdFormat.Banner)
            {
                try
                {
                    _provider.DestroyBanner();
                }
                catch (Exception e)
                {
                    TNAdsLog.Exception(e);
                }

                _bannerCreated = false;
                if (_bannerWanted) ScheduleRetry(slot);
                return;
            }

            // Set the retry before trying fallbacks, so two slots that back each other up can't load in a circle.
            // (Hẹn thử lại trước khi dùng dự phòng, để hai nhóm dự phòng cho nhau không tải vòng lặp.)
            var asFallback = slot.LoadedAsFallback;
            if (asFallback)
            {
                // Not retried: the slots that wanted it retry and come back here. (Không thử lại: nhóm cần nó sẽ thử lại.)
                slot.LoadedAsFallback = false;
                slot.Wanted = false;
            }
            else
            {
                RetryLater(slot);
            }

            var waiting = slot.Waiting.ToArray();
            slot.Waiting.Clear();
            if (!asFallback)
            {
                slot.FallbackIndex = 0;
                LoadNextFallback(slot);
            }

            foreach (var other in waiting)
                if (!SafeIsReady(other)) LoadNextFallback(other);

            if (_waitFormat == format && !_waitSlot.Loading && !FallbacksOf(_waitSlot).Exists(s => s.Loading))
                EndWait(AdShowStatus.NotReady, error);
        }

        void RetryLater(Slot slot)
        {
            if (LoadModeOf(slot) == AdLoadMode.OnDemand)
            {
                if (!slot.Wanted) return;
                if (slot.RetryCount >= OnDemandMaxRetries)
                {
                    TNAdsLog.Info($"{slot.Format}{(slot.Name.Length > 0 ? $"[{slot.Name}]" : "")}: no ad after " +
                                  $"{OnDemandMaxRetries} retries — stopped until the next Load / Show. " +
                                  "(Dừng tải cho tới lần Load / Show sau.)");
                    slot.Wanted = false;
                    return;
                }
            }

            ScheduleRetry(slot);
        }

        void IAdsProviderListener.OnAdOpened(AdFormat format, string placement) =>
            Emit(AdEventType.Opened, format, placement);

        void IAdsProviderListener.OnAdClicked(AdFormat format, string placement) =>
            Emit(AdEventType.Clicked, format, placement);

        void IAdsProviderListener.OnAdRewarded(AdFormat format, AdReward reward)
        {
            if (_showingFullscreen && format == AdFormat.Rewarded) _currentReward = reward;
        }

        void IAdsProviderListener.OnAdRevenuePaid(AdRevenue revenue)
        {
            TNAdsLog.Info($"Revenue: {revenue}");
            SafeInvoke(RevenuePaid, revenue);
        }

        // ------------------------------------------------------------------ ad-free / privacy

        void OnAdFreeChanged(bool adFree)
        {
            TNAdsLog.Info($"Ad-Free changed: {adFree}");
            ApplyBanner();
            ApplyNativeOverlay();
            PreloadOnScreen();
            if (!adFree)
            {
                RequestLoadAll(AdFormat.Interstitial);
                RequestLoadAll(AdFormat.Rewarded);
            }

            NotifyRewardedAvailability();
        }

        // ------------------------------------------------------------------ server (SSV / remote settings)

        /// <summary>
        /// Player id for server-side reward verification. Safe before or after init.
        /// (ID người chơi cho xác thực phần thưởng phía server; gọi trước hay sau init đều được.)
        /// </summary>
        public void SetUserId(string userId)
        {
            _userId = string.IsNullOrEmpty(userId) ? null : userId;
            if (_context != null) _context.UserId = _userId;
            if (State == AdsInitState.Initialized) ApplyServerSideVerification(null);
        }

        void ApplyServerSideVerification(string customData)
        {
            if (!(_provider is IServerSideVerificationProvider ssv)) return;
            if (_userId == null && customData == null) return;
            try
            {
                ssv.SetServerSideVerification(_userId, customData);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }
        }

        /// <summary>
        /// Re-reads runtime-changeable settings from the config (frequency cap, enabled formats, banner).
        /// Called by TNAds.ApplyRemoteSettings. (Đọc lại các thiết lập đổi được lúc chạy.)
        /// </summary>
        public void RefreshSettings()
        {
            _policy.Cooldown = _config.interstitialCooldown;
            _policy.FirstDelay = _config.firstInterstitialDelay;
            _policy.EveryNth = Math.Max(1, _config.interstitialEveryNthRequest);
            TNAdsLog.Verbose = _config.verboseLogging;
            ApplyBanner();
            ApplyNativeOverlay();
            PreloadOnScreen();
            RequestLoadAll(AdFormat.Rewarded);
            RequestLoadAll(AdFormat.Interstitial);
            NotifyRewardedAvailability();
        }

        public void ApplyPrivacy()
        {
            try
            {
                _provider.SetPrivacy(_privacy);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }
        }

        // ------------------------------------------------------------------ helpers

        void NotifyRewardedAvailability()
        {
            var ready = IsRewardedReady;
            // One bit per placement with its own ids, so its buttons refresh too. (Mỗi vị trí có ID riêng một bit.)
            var mask = ready ? 1 : 0;
            if (_multi != null && State == AdsInitState.Initialized)
            {
                var bit = 1;
                foreach (var slot in SyncSlots(AdFormat.Rewarded))
                {
                    if (IsRewardedReadyFor(slot.Name)) mask |= 1 << bit;
                    bit = bit % 30 + 1;
                }
            }

            if (mask == _lastRewardedMask) return;
            _lastRewardedMask = mask;
            SafeInvoke(RewardedAvailabilityChanged, ready);
        }

        bool SafeIsReady(Slot slot)
        {
            try
            {
                return _multi != null ? _multi.IsReady(slot.Format, slot.Name) : _provider.IsReady(slot.Format);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
                return false;
            }
        }

        void Emit(AdEventType type, AdFormat format, string placement, string message = null)
        {
            var info = new AdEventInfo(type, format, placement, message);
            if (type == AdEventType.LoadFailed || type == AdEventType.ShowFailed) TNAdsLog.Warn(info.ToString());
            else TNAdsLog.Info(info.ToString());
            SafeInvoke(AdEvent, info);
        }

        static void Deliver(Action<AdResult> callback, AdResult result)
        {
            TNAdsLog.Info($"Result: {result}");
            SafeInvoke(callback, result);
        }

        static void SafeInvoke<T>(Action<T> action, T arg)
        {
            if (action == null) return;
            try
            {
                action(arg);
            }
            catch (Exception e)
            {
                // A bug in game code must never break the ads flow. (Lỗi trong code game không được phá luồng quảng cáo.)
                TNAdsLog.Exception(e);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _adFree.Changed -= OnAdFreeChanged;
            EndWait(AdShowStatus.NotInitialized, "disposed");
            if (_showingFullscreen && _config.pauseGameDuringAds) _pauser.Resume();
            try
            {
                _provider.DestroyBanner();
                (_provider as INativeOverlayProvider)?.DestroyNativeOverlay();
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }

            if (_provider is IDisposable d) d.Dispose();
        }
    }
}
