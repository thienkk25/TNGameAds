using System;
using System.Threading.Tasks;
using UnityEngine;

namespace TNGameAds
{
    /// <summary>
    /// The only class gameplay code needs. (Lớp duy nhất mà code gameplay cần dùng.)
    /// <code>
    /// // Watch video (xem video) to double coins
    /// TNAds.ShowRewarded("double_coins", result =>
    /// {
    ///     if (result.IsRewarded) coins *= 2;
    /// });
    ///
    /// // Interstitial between levels — onClosed is ALWAYS called, even when no ad is shown
    /// TNAds.ShowInterstitial("level_complete", _ => LoadNextLevel());
    ///
    /// TNAds.ShowBanner();          // banner
    /// TNAds.SetAdFree(true);       // after the "Remove Ads" purchase
    /// </code>
    /// </summary>
    public static class TNAds
    {
        static AdsManager _manager;
        static AdFreeService _adFree;
        static AdsPrivacy _privacy = new AdsPrivacy();
        static TNGameAdsConfig _config;
        static IGamePauser _customPauser;
        static bool _pendingBanner;
        static BannerPosition? _pendingBannerPosition;
        static string _pendingBannerPlacement;

        // ------------------------------------------------------------------ events (sự kiện)

        /// <summary>Fired after each init outcome (true = ready). (Gọi sau mỗi lần khởi tạo xong.)</summary>
        public static event Action<bool> OnInitialized;
        /// <summary>Rewarded availability changed — enable/disable your "Watch video" button. (Trạng thái sẵn sàng của video thưởng.)</summary>
        public static event Action<bool> OnRewardedAvailabilityChanged;
        /// <summary>Every lifecycle event, plug it into your analytics. (Mọi sự kiện, dùng cho analytics.)</summary>
        public static event Action<AdEventInfo> OnAdEvent;
        /// <summary>Impression-level revenue (ILRD), forward it to Firebase / AppsFlyer / Adjust. (Doanh thu từng lượt hiển thị.)</summary>
        public static event Action<AdRevenue> OnAdRevenuePaid;
        /// <summary>Ad-Free changed. (Trạng thái Không quảng cáo thay đổi.)</summary>
        public static event Action<bool> OnAdFreeChanged;
        /// <summary>A full-screen ad opened (true) or closed (false). (Quảng cáo toàn màn hình mở/đóng.)</summary>
        public static event Action<bool> OnFullscreenAdStateChanged;

        // ------------------------------------------------------------------ state (trạng thái)

        public static AdsInitState State => _manager?.State ?? AdsInitState.NotInitialized;
        public static bool IsInitialized => State == AdsInitState.Initialized;
        /// <summary>Id of the provider in use, e.g. "admob". (Provider đang dùng.)</summary>
        public static string ProviderId => _manager?.ProviderId;
        public static TNGameAdsConfig Config => _config;
        /// <summary>Advanced access for tests / tools. (Truy cập nâng cao.)</summary>
        public static AdsManager Manager => _manager;

        public static bool IsRewardedReady => _manager != null && _manager.IsRewardedReady;
        public static bool IsInterstitialReady => _manager != null && _manager.IsInterstitialReady;
        /// <summary>Interstitial loaded AND not blocked by cooldown. (Đã tải và không bị giãn cách.)</summary>
        public static bool CanShowInterstitial => _manager != null && _manager.CanShowInterstitial;
        public static bool IsShowingFullscreenAd => _manager != null && _manager.IsShowingFullscreenAd;

        // ------------------------------------------------------------------ init (khởi tạo)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            // Supports "Enter Play Mode Options" with domain reload disabled. (Hỗ trợ tắt Domain Reload.)
            _manager?.Dispose();
            _manager = null;
            _adFree = null;
            _privacy = new AdsPrivacy();
            _config = null;
            _customPauser = null;
            _pendingBanner = false;
            _pendingBannerPosition = null;
            _pendingBannerPlacement = null;
            OnInitialized = null;
            OnRewardedAvailabilityChanged = null;
            OnAdEvent = null;
            OnAdRevenuePaid = null;
            OnAdFreeChanged = null;
            OnFullscreenAdStateChanged = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void AutoInitialize()
        {
            var config = TNGameAdsConfig.Load();
            if (config == null)
            {
                TNAdsLog.Info("No Resources/TNGameAdsConfig found. Create one via Tools > TNGameAds > Settings, " +
                              "or call TNAds.Initialize(config) yourself.");
                return;
            }

            if (config.autoInitialize) Initialize(config);
        }

        /// <summary>Initializes with Resources/TNGameAdsConfig. (Khởi tạo với cấu hình trong Resources.)</summary>
        public static void Initialize(Action<bool> onCompleted = null) => Initialize(null, null, onCompleted);

        /// <summary>Initializes with a given config. (Khởi tạo với cấu hình chỉ định.)</summary>
        public static void Initialize(TNGameAdsConfig config, Action<bool> onCompleted = null) =>
            Initialize(config, null, onCompleted);

        /// <summary>
        /// Initializes with a custom provider instance (your own adapter). Safe to call many times —
        /// later calls just wait for the first one. (Khởi tạo với provider tuỳ chỉnh. Gọi nhiều lần vẫn an toàn.)
        /// </summary>
        public static void Initialize(TNGameAdsConfig config, IAdsProvider provider, Action<bool> onCompleted = null)
        {
            if (_manager != null)
            {
                _manager.Initialize(onCompleted);
                return;
            }

            if (config == null) config = TNGameAdsConfig.Load();
            if (config == null)
            {
                TNAdsLog.Warn("No TNGameAdsConfig found, using defaults (mock in Editor). " +
                              "Create one via Tools > TNGameAds > Settings.");
                config = TNGameAdsConfig.CreateDefault();
            }

            _config = config;
            TNAdsLog.Verbose = config.verboseLogging;

            if (config.testMode && !Application.isEditor && !Debug.isDebugBuild)
                TNAdsLog.Warn("Test mode is ON in a release build! Turn it off in TNGameAdsConfig before publishing.");

            var providerId = config.ResolveProviderId();
            if (provider == null) provider = AdsProviderRegistry.Create(providerId);
            if (provider == null)
            {
                TNAdsLog.Error($"Ads provider '{providerId}' is not available. Install its SDK and check " +
                               "Tools > TNGameAds > Settings (the adapter compiles only when the SDK is present). " +
                               "Ads are disabled for this session.");
                onCompleted?.Invoke(false);
                return;
            }

            var pauser = _customPauser ?? new TimeScaleGamePauser();
            _manager = new AdsManager(config, provider, TNAdsRunner.Instance, AdFree, pauser, _privacy);
            _manager.InitCompleted += ok => OnInitialized?.Invoke(ok);
            _manager.AdEvent += e => OnAdEvent?.Invoke(e);
            _manager.RevenuePaid += r => OnAdRevenuePaid?.Invoke(r);
            _manager.RewardedAvailabilityChanged += ready => OnRewardedAvailabilityChanged?.Invoke(ready);
            _manager.FullscreenAdStateChanged += open => OnFullscreenAdStateChanged?.Invoke(open);

            if (_pendingBanner) _manager.ShowBanner(_pendingBannerPosition, _pendingBannerPlacement);
            _pendingBanner = false;

            _manager.Initialize(onCompleted);
        }

        // ------------------------------------------------------------------ rewarded (video thưởng)

        /// <summary>
        /// Shows a rewarded video. Give the reward only when <c>result.IsRewarded</c>.
        /// (Hiện video thưởng. Chỉ trao thưởng khi result.IsRewarded.)
        /// </summary>
        public static void ShowRewarded(string placement, Action<AdResult> onFinished)
        {
            if (_manager == null)
            {
                Deliver(onFinished, new AdResult(AdFormat.Rewarded, placement, AdShowStatus.NotInitialized));
                return;
            }

            _manager.ShowRewarded(placement, onFinished);
        }

        /// <summary>
        /// Short form: <paramref name="onRewarded"/> runs only when the reward is earned.
        /// (Dạng ngắn: onRewarded chỉ chạy khi được thưởng.)
        /// </summary>
        public static void ShowRewarded(string placement, Action onRewarded, Action<AdResult> onNotRewarded = null)
        {
            ShowRewarded(placement, result =>
            {
                if (result.IsRewarded) onRewarded?.Invoke();
                else onNotRewarded?.Invoke(result);
            });
        }

        /// <summary>Awaitable version. (Phiên bản async/await.)</summary>
        public static Task<AdResult> ShowRewardedAsync(string placement = null)
        {
            var tcs = new TaskCompletionSource<AdResult>();
            ShowRewarded(placement, (Action<AdResult>)(r => tcs.TrySetResult(r)));
            return tcs.Task;
        }

        // ------------------------------------------------------------------ interstitial (toàn màn hình)

        /// <summary>
        /// Shows an interstitial if allowed (not Ad-Free, cooldown passed, loaded).
        /// <paramref name="onClosed"/> is ALWAYS called, so continue your game flow there.
        /// (Hiện interstitial nếu được phép. onClosed LUÔN được gọi — hãy tiếp tục luồng game trong đó.)
        /// </summary>
        public static void ShowInterstitial(string placement = null, Action<AdResult> onClosed = null)
        {
            if (_manager == null)
            {
                Deliver(onClosed, new AdResult(AdFormat.Interstitial, placement, AdShowStatus.NotInitialized));
                return;
            }

            _manager.ShowInterstitial(placement, onClosed);
        }

        /// <summary>Awaitable version. (Phiên bản async/await.)</summary>
        public static Task<AdResult> ShowInterstitialAsync(string placement = null)
        {
            var tcs = new TaskCompletionSource<AdResult>();
            ShowInterstitial(placement, r => tcs.TrySetResult(r));
            return tcs.Task;
        }

        // ------------------------------------------------------------------ banner (biểu ngữ)

        /// <summary>
        /// Requests the banner. Safe to call before init or while Ad-Free (it will simply not show).
        /// (Yêu cầu hiện banner. Gọi trước khi init hay khi Ad-Free đều an toàn.)
        /// </summary>
        public static void ShowBanner(BannerPosition? position = null, string placement = null)
        {
            if (_manager == null)
            {
                _pendingBanner = true;
                _pendingBannerPosition = position;
                _pendingBannerPlacement = placement;
                return;
            }

            _manager.ShowBanner(position, placement);
        }

        public static void HideBanner()
        {
            _pendingBanner = false;
            _manager?.HideBanner();
        }

        public static bool IsBannerRequested => _manager?.IsBannerRequested ?? _pendingBanner;

        // ------------------------------------------------------------------ ad-free (không quảng cáo)

        static AdFreeService AdFree
        {
            get
            {
                if (_adFree != null) return _adFree;
                _adFree = new AdFreeService(new PlayerPrefsAdFreeStorage());
                _adFree.Changed += v => OnAdFreeChanged?.Invoke(v);
                return _adFree;
            }
        }

        /// <summary>True when the player bought "Remove Ads". (Người chơi đã mua gói bỏ quảng cáo.)</summary>
        public static bool IsAdFree => AdFree.IsAdFree;

        /// <summary>
        /// Call after a successful IAP (or restore). Saved automatically; hides banner and stops interstitials.
        /// (Gọi sau khi mua IAP thành công. Tự lưu, ẩn banner và chặn interstitial.)
        /// </summary>
        public static void SetAdFree(bool isAdFree) => AdFree.Set(isAdFree);

        /// <summary>Use your own save system for Ad-Free. Call before Initialize. (Dùng hệ thống save riêng.)</summary>
        public static void SetAdFreeStorage(IAdFreeStorage storage) => AdFree.SetStorage(storage);

        // ------------------------------------------------------------------ privacy (quyền riêng tư)

        /// <summary>GDPR consent from your own consent UI. (Đồng ý GDPR từ UI của bạn.)</summary>
        public static void SetConsent(bool hasConsent)
        {
            _privacy.HasConsent = hasConsent;
            _manager?.ApplyPrivacy();
        }

        /// <summary>CCPA "Do not sell my personal information". (CCPA — không bán dữ liệu.)</summary>
        public static void SetDoNotSell(bool doNotSell)
        {
            _privacy.DoNotSell = doNotSell;
            _manager?.ApplyPrivacy();
        }

        /// <summary>True when you must show a "Privacy settings" button (AdMob UMP). (Có cần nút Cài đặt quyền riêng tư.)</summary>
        public static bool IsPrivacyOptionsRequired =>
            _manager?.Provider is IPrivacyOptionsProvider p && p.IsPrivacyOptionsRequired;

        /// <summary>Opens the provider's privacy options form. (Mở form quyền riêng tư.)</summary>
        public static void ShowPrivacyOptions(Action<string> onClosed = null)
        {
            if (_manager?.Provider is IPrivacyOptionsProvider p) p.ShowPrivacyOptions(onClosed);
            else onClosed?.Invoke("Privacy options are not supported by this provider.");
        }

        // ------------------------------------------------------------------ misc

        /// <summary>Replace the default pause (timeScale + audio). Call before Initialize. (Thay cách tạm dừng game.)</summary>
        public static void SetGamePauser(IGamePauser pauser) => _customPauser = pauser;

        /// <summary>Opens AdMob Ad Inspector / LevelPlay Test Suite. (Mở công cụ debug của SDK.)</summary>
        public static void OpenDebugger() => _manager?.Provider.OpenDebugger();

        static void Deliver(Action<AdResult> callback, AdResult result)
        {
            if (callback == null) return;
            try
            {
                callback(result);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }
        }
    }
}
