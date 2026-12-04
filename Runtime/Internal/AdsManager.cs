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
    public sealed class AdsManager : IAdsProviderListener, IDisposable
    {
        const string DefaultPlacement = "default";

        readonly TNGameAdsConfig _config;
        readonly IAdsProvider _provider;
        readonly IAdsScheduler _scheduler;
        readonly AdFreeService _adFree;
        readonly IGamePauser _pauser;
        readonly AdsPrivacy _privacy;
        readonly InterstitialPolicy _policy;

        readonly Dictionary<AdFormat, bool> _loading = new Dictionary<AdFormat, bool>();
        readonly Dictionary<AdFormat, int> _retryCount = new Dictionary<AdFormat, int>();
        readonly Dictionary<AdFormat, bool> _retryScheduled = new Dictionary<AdFormat, bool>();

        int _initAttempts;
        bool _showingFullscreen;
        bool _bannerWanted;
        bool _bannerCreated;
        BannerPosition _bannerPosition;
        string _bannerPlacement = "banner";
        bool _lastRewardedReady;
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
                _loading[f] = false;
                _retryCount[f] = 0;
                _retryScheduled[f] = false;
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
        public string UserId => _userId;
        public TNGameAdsConfig Config => _config;

        public bool IsRewardedReady
        {
            get
            {
                if (!_config.enableRewarded || _showingFullscreen) return false;
                if (_adFree.IsAdFree && _config.adFreeGrantsRewardsInstantly) return true;
                return State == AdsInitState.Initialized && SafeIsReady(AdFormat.Rewarded);
            }
        }

        public bool IsInterstitialReady =>
            State == AdsInitState.Initialized && _config.enableInterstitial && !_adFree.IsAdFree &&
            !_showingFullscreen && SafeIsReady(AdFormat.Interstitial);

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
            RequestLoad(AdFormat.Rewarded);
            RequestLoad(AdFormat.Interstitial);
            ApplyBanner();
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

        void ShowFullscreen(AdFormat format, string placement, Action<AdResult> onFinished, string customData)
        {
            placement = string.IsNullOrEmpty(placement) ? DefaultPlacement : placement;
            Emit(AdEventType.ShowRequested, format, placement);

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

            if (_showingFullscreen)
            {
                Reject(format, placement, AdShowStatus.Busy, "another ad is showing", onFinished);
                return;
            }

            if (format == AdFormat.Interstitial && !_policy.IsTimeAllowed)
            {
                Reject(format, placement, AdShowStatus.BlockedByFrequencyCap,
                    $"wait {_policy.SecondsUntilAllowed:0.#}s", onFinished);
                return;
            }

            if (!SafeIsReady(format))
            {
                RequestLoad(format);
                Reject(format, placement, AdShowStatus.NotReady, "no ad loaded", onFinished);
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
                OnFullscreenFinished(format, placement, status, message, onFinished);
            }

            try
            {
                _provider.Show(format, placement, (status, message) => _scheduler.Post(() => Finish(status, message)));
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
                Finish(AdShowStatus.Failed, e.Message);
            }
        }

        void OnFullscreenFinished(AdFormat format, string placement, AdShowStatus status, string message,
            Action<AdResult> onFinished)
        {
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
            Deliver(onFinished, new AdResult(format, placement, status, message, reward));
            RequestLoad(format);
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
            if (!string.IsNullOrEmpty(placement)) _bannerPlacement = placement;
            ApplyBanner();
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

        // ------------------------------------------------------------------ loading

        void RequestLoad(AdFormat format)
        {
            if (_disposed || State != AdsInitState.Initialized || format == AdFormat.Banner) return;
            if (!_config.IsFormatEnabled(format)) return;
            if (format == AdFormat.Interstitial && _adFree.IsAdFree) return;
            if (_config.adFreeGrantsRewardsInstantly && _adFree.IsAdFree && format == AdFormat.Rewarded) return;
            if (_loading[format] || _retryScheduled[format] || SafeIsReady(format)) return;

            _loading[format] = true;
            Emit(AdEventType.LoadRequested, format, null);
            try
            {
                _provider.Load(format);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
                ((IAdsProviderListener)this).OnAdLoadFailed(format, e.Message);
            }
        }

        void ScheduleRetry(AdFormat format)
        {
            if (_retryScheduled[format]) return;
            var attempt = ++_retryCount[format];
            var delay = RetryDelay(attempt);
            _retryScheduled[format] = true;
            _scheduler.Delay(delay, () =>
            {
                _retryScheduled[format] = false;
                if (format == AdFormat.Banner) ApplyBanner();
                else RequestLoad(format);
            });
        }

        float RetryDelay(int attempt) =>
            Mathf.Min(Mathf.Max(1f, _config.maxRetryDelay), Mathf.Pow(2f, Mathf.Clamp(attempt, 1, 10)));

        // ------------------------------------------------------------------ provider callbacks

        void IAdsProviderListener.OnAdLoaded(AdFormat format)
        {
            _loading[format] = false;
            _retryCount[format] = 0;
            Emit(AdEventType.Loaded, format, null);

            if (format == AdFormat.Banner)
            {
                // A banner may finish loading after HideBanner / Ad-Free. (Banner có thể tải xong sau khi đã ẩn.)
                if (!_bannerWanted || _adFree.IsAdFree || !_config.enableBanner) ApplyBannerHidden();
                return;
            }

            if (format == AdFormat.Rewarded) NotifyRewardedAvailability();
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

        void IAdsProviderListener.OnAdLoadFailed(AdFormat format, string error)
        {
            _loading[format] = false;
            Emit(AdEventType.LoadFailed, format, null, error);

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
                if (_bannerWanted) ScheduleRetry(format);
                return;
            }

            ScheduleRetry(format);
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
            if (!adFree)
            {
                RequestLoad(AdFormat.Interstitial);
                RequestLoad(AdFormat.Rewarded);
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
            RequestLoad(AdFormat.Rewarded);
            RequestLoad(AdFormat.Interstitial);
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
            if (ready == _lastRewardedReady) return;
            _lastRewardedReady = ready;
            SafeInvoke(RewardedAvailabilityChanged, ready);
        }

        bool SafeIsReady(AdFormat format)
        {
            try
            {
                return _provider.IsReady(format);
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
            if (_showingFullscreen && _config.pauseGameDuringAds) _pauser.Resume();
            try
            {
                _provider.DestroyBanner();
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }

            if (_provider is IDisposable d) d.Dispose();
        }
    }
}
