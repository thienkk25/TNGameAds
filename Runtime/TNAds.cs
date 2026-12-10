using System;
using System.Collections.Generic;
using System.Linq;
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
        static string _userId;
        static bool _waitingForRemote;
        static readonly List<RemoteSettingsPatch> _pendingRemotePatches = new List<RemoteSettingsPatch>();
        static readonly List<(AdFormat format, string placement)> _pendingLoads = new List<(AdFormat, string)>();
        static bool _pendingNative;
        static NativeOverlayOptions _pendingNativeOptions;
        static string _pendingNativePlacement;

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
        /// <summary>
        /// A rewarded ad can be shown at this placement: from its own ad unit ids or from its fallback.
        /// (Hiện được video thưởng ở vị trí này: từ ID riêng hoặc ID dự phòng.)
        /// </summary>
        public static bool IsRewardedReadyFor(string placement) => _manager != null && _manager.IsRewardedReadyFor(placement);
        /// <summary>Same for interstitials. (Tương tự cho interstitial.)</summary>
        public static bool IsInterstitialReadyFor(string placement) => _manager != null && _manager.IsInterstitialReadyFor(placement);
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
            _userId = null;
            _waitingForRemote = false;
            _pendingRemotePatches.Clear();
            _pendingLoads.Clear();
            _pendingNative = false;
            _pendingNativeOptions = null;
            _pendingNativePlacement = null;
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

            if (!config.autoInitialize) return;

            if (config.waitForRemoteSettings)
            {
                // Wait for TNAds.ApplyRemoteSettings(json) from the game's server, or start with the local config.
                // (Chờ cấu hình từ server của game, hết thời gian thì chạy bằng cấu hình local.)
                _waitingForRemote = true;
                TNAdsLog.Verbose = config.verboseLogging;
                TNAdsLog.Info($"Waiting up to {config.remoteSettingsTimeout:0.#}s for TNAds.ApplyRemoteSettings...");
                TNAdsRunner.Instance.Delay(config.remoteSettingsTimeout, () =>
                {
                    if (!_waitingForRemote) return;
                    TNAdsLog.Warn("Remote settings timeout — starting with the local config.");
                    _waitingForRemote = false;
                    Initialize(config);
                });
                return;
            }

            Initialize(config);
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
            _waitingForRemote = false;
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

            // Work on a runtime copy so remote settings never modify the asset. (Dùng bản sao để không sửa file asset.)
            config = config.CreateRuntimeCopy();
            foreach (var patch in _pendingRemotePatches)
            {
                if (patch.TryApply(config, out var jsonError))
                    TNAdsLog.Info("Remote settings applied.");
                else
                    TNAdsLog.Warn($"Remote settings ignored: {jsonError}");
            }

            _pendingRemotePatches.Clear();

            _config = config;
            TNAdsLog.Verbose = config.verboseLogging;

            if (config.testMode && !Application.isEditor && !Debug.isDebugBuild)
                TNAdsLog.Warn("Test mode is ON in a release build! Turn it off in TNGameAdsConfig before publishing.");

            if (provider == null) provider = CreateProvider(config);
            if (provider == null)
            {
                TNAdsLog.Error($"Ads provider '{string.Join(", ", config.ResolveProviderChain())}' is not available. " +
                               "Install its SDK and check Tools > TNGameAds > Settings (the adapter compiles only " +
                               "when the SDK is present). Ads are disabled for this session.");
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
            if (_userId != null) _manager.SetUserId(_userId);
            foreach (var (format, placement) in _pendingLoads) _manager.Load(format, placement);
            _pendingLoads.Clear();

            if (_pendingBanner) _manager.ShowBanner(_pendingBannerPosition, _pendingBannerPlacement);
            _pendingBanner = false;
            if (_pendingNative) _manager.ShowNativeOverlay(_pendingNativeOptions, _pendingNativePlacement);
            _pendingNative = false;
            _pendingNativeOptions = null;

            _manager.Initialize(onCompleted);
        }

        /// <summary>Creates the active provider, or a fallback chain when fallbacks are configured. (Tạo provider / chuỗi dự phòng.)</summary>
        static IAdsProvider CreateProvider(TNGameAdsConfig config)
        {
            var providers = new List<IAdsProvider>();
            foreach (var id in config.ResolveProviderChain())
            {
                var p = AdsProviderRegistry.Create(id);
                if (p != null) providers.Add(p);
                else TNAdsLog.Warn($"Provider '{id}' is not available (SDK not installed?) — skipped.");
            }

            if (providers.Count == 0) return null;
            return providers.Count == 1 ? providers[0] : new CompositeAdsProvider(providers);
        }

        // ------------------------------------------------------------------ server (server riêng)

        /// <summary>
        /// Player id used for server-side reward verification (SSV) and server callbacks. Call it as soon as you
        /// know the player (before or after init). (ID người chơi cho xác thực phần thưởng phía server.)
        /// </summary>
        public static void SetUserId(string userId)
        {
            _userId = string.IsNullOrEmpty(userId) ? null : userId;
            _manager?.SetUserId(_userId);
        }

        public static string UserId => _userId;

        /// <summary>
        /// Applies settings from your server, as JSON with the same field names as TNGameAdsConfig. Only the fields
        /// present are changed. Before init (see waitForRemoteSettings) everything applies, including provider and
        /// ad unit ids; after init only runtime settings (frequency cap, formats, banner, ad-free reward, logging).
        /// (Áp dụng cấu hình từ server — JSON cùng tên trường với TNGameAdsConfig, chỉ đổi các trường có trong JSON.
        /// Trước init: áp dụng tất cả. Sau init: chỉ các thiết lập đổi được lúc chạy.)
        /// </summary>
        /// <returns>False if the JSON is invalid. (False nếu JSON lỗi.)</returns>
        public static bool ApplyRemoteSettings(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                TNAdsLog.Warn("ApplyRemoteSettings: empty json.");
                return false;
            }

            return ApplyRemotePatches(new List<RemoteSettingsPatch> { new RemoteSettingsPatch { Json = json } });
        }

        /// <summary>
        /// Applies flat key/value parameters, e.g. from Firebase Remote Config: <c>tnads_interstitial_cooldown = "45"</c>.
        /// <paramref name="jsonKey"/> (optional) holds a whole JSON like <see cref="ApplyRemoteSettings(string)"/>;
        /// per-field keys win over it. Keys without the prefix are ignored. With nothing to apply, a pending
        /// waitForRemoteSettings start goes on with the local config. See <see cref="RemoteValueMapper"/>.
        /// (Áp dụng tham số dạng key/giá trị, ví dụ từ Firebase Remote Config. jsonKey chứa cả JSON; tham số từng trường
        /// được ưu tiên. Không có gì để áp dụng thì quảng cáo khởi động luôn bằng cấu hình local.)
        /// </summary>
        /// <returns>False if a value or the JSON is invalid; the valid ones still apply. (False nếu có giá trị lỗi; giá trị đúng vẫn được áp dụng.)</returns>
        public static bool ApplyRemoteValues(IDictionary<string, string> values, string keyPrefix, string jsonKey = null) =>
            ApplyRemoteValues(values, (IEnumerable<RemoteKeyMapping>)null, keyPrefix, jsonKey);

        /// <summary>
        /// Same, with YOUR parameter names: each mapping sets a config field or an ad unit id, e.g.
        /// <c>new RemoteKeyMapping("inter_capping_time", "interstitialCooldown")</c>,
        /// <c>new RemoteKeyMapping("admob_rewarded_android", "admob.android.rewarded")</c>.
        /// Order: <paramref name="jsonKey"/> JSON, then fields, then ad unit ids. <paramref name="keyPrefix"/> null = mapped keys only.
        /// (Dùng tên tham số của game: mỗi ánh xạ đặt một trường cấu hình hoặc một ID quảng cáo.)
        /// </summary>
        public static bool ApplyRemoteValues(IDictionary<string, string> values, IEnumerable<RemoteKeyMapping> mappings,
            string keyPrefix = null, string jsonKey = null)
        {
            var patches = new List<RemoteSettingsPatch>();
            var ok = true;
            IEnumerable<KeyValuePair<string, string>> fields = values ?? new Dictionary<string, string>();

            if (!string.IsNullOrEmpty(jsonKey) && values != null && values.TryGetValue(jsonKey, out var whole) &&
                !string.IsNullOrWhiteSpace(whole))
            {
                patches.Add(new RemoteSettingsPatch { Json = whole });
                fields = fields.Where(p => !string.Equals(p.Key, jsonKey, StringComparison.OrdinalIgnoreCase));
            }

            var warnings = new List<string>();
            var mapped = RemoteValueMapper.Map(fields, keyPrefix, mappings, warnings);
            foreach (var w in warnings) TNAdsLog.Warn("Remote value " + w);
            ok &= warnings.Count == 0;
            if (!mapped.IsEmpty) patches.Add(mapped);

            if (patches.Count > 0) ok &= ApplyRemotePatches(patches);
            // A key/value source sends everything it has at once: nothing more will come. (Nguồn key/giá trị gửi một lần là đủ.)
            ProceedWithoutRemoteSettings();
            return ok;
        }

        /// <summary>
        /// True while auto-initialize waits for remote settings (waitForRemoteSettings).
        /// (Đang chờ cấu hình từ server.)
        /// </summary>
        public static bool IsWaitingForRemoteSettings => _waitingForRemote;

        /// <summary>
        /// Your remote source failed: start now with the local config (and any settings already applied) instead of
        /// waiting for the timeout. Does nothing when not waiting.
        /// (Nguồn cấu hình lỗi: khởi động ngay bằng cấu hình local, không chờ hết timeout.)
        /// </summary>
        public static void ProceedWithoutRemoteSettings()
        {
            if (!_waitingForRemote) return;
            TNAdsLog.Info("No remote settings — starting with the local config.");
            Initialize(TNGameAdsConfig.Load());
        }

        static bool ApplyRemotePatches(List<RemoteSettingsPatch> patches)
        {
            var ok = true;
            if (_manager == null)
            {
                // Validate on a throwaway copy, apply for real at Initialize. (Kiểm tra trước, áp dụng khi khởi tạo.)
                var probe = TNGameAdsConfig.CreateDefault();
                var added = false;
                foreach (var patch in patches)
                {
                    if (patch.TryApply(probe, out var error))
                    {
                        _pendingRemotePatches.Add(patch);
                        added = true;
                    }
                    else
                    {
                        TNAdsLog.Warn($"ApplyRemoteSettings: invalid json ({error}).");
                        ok = false;
                    }
                }

                if (Application.isPlaying) UnityEngine.Object.Destroy(probe);
                else UnityEngine.Object.DestroyImmediate(probe);

                if (_waitingForRemote && added) Initialize(TNGameAdsConfig.Load());
                return ok;
            }

            var before = ProviderSignature(_config);
            var applied = false;
            foreach (var patch in patches)
            {
                if (patch.TryApply(_config, out var applyError)) applied = true;
                else
                {
                    TNAdsLog.Warn($"ApplyRemoteSettings: invalid json ({applyError}).");
                    ok = false;
                }
            }

            if (!applied) return false;

            if (ProviderSignature(_config) != before)
                TNAdsLog.Warn("ApplyRemoteSettings: provider / ad unit id changes take effect on the next launch. " +
                              "Use waitForRemoteSettings to apply them at startup.");

            _manager.RefreshSettings();
            TNAdsLog.Info("Remote settings applied.");
            return ok;
        }

        static string ProviderSignature(TNGameAdsConfig c) =>
            c.activeProvider + "|" + string.Join(",", c.fallbackProviders ?? new List<string>()) + "|" +
            string.Join(",", (c.providers ?? new List<ProviderProfile>()).Select(JsonUtility.ToJson));

        // ------------------------------------------------------------------ loading (tải quảng cáo)

        /// <summary>
        /// Loads a rewarded / interstitial ad now — call it when the screen that may show it opens (shop, level end...).
        /// Needed for formats set to OnDemand in the config; with Preload it does nothing extra. Safe before init.
        /// (Tải quảng cáo ngay — gọi khi mở màn hình có thể hiện nó. Cần cho loại đặt OnDemand; Preload thì không cần.)
        /// </summary>
        public static void Load(AdFormat format) => Load(format, null);

        /// <summary>
        /// Same, for a placement that may have its own ad unit ids. (Tương tự, cho vị trí có thể có ID riêng.)
        /// </summary>
        public static void Load(AdFormat format, string placement)
        {
            if (_manager == null)
            {
                if (!_pendingLoads.Contains((format, placement))) _pendingLoads.Add((format, placement));
                return;
            }

            _manager.Load(format, placement);
        }

        /// <summary>A show is waiting for an OnDemand load — keep your spinner on. (Đang chờ tải để hiện.)</summary>
        public static bool IsWaitingToShow => _manager != null && _manager.IsWaitingToShow;

        // ------------------------------------------------------------------ rewarded (video thưởng)

        /// <summary>
        /// Shows a rewarded video. Give the reward only when <c>result.IsRewarded</c>.
        /// (Hiện video thưởng. Chỉ trao thưởng khi result.IsRewarded.)
        /// </summary>
        /// <param name="customData">
        /// Optional data sent to your server with the SSV callback (AdMob), e.g. a transaction id.
        /// (Dữ liệu tuỳ chọn gửi kèm callback SSV về server, ví dụ mã giao dịch.)
        /// </param>
        public static void ShowRewarded(string placement, Action<AdResult> onFinished, string customData = null)
        {
            if (_manager == null)
            {
                Deliver(onFinished, new AdResult(AdFormat.Rewarded, placement, AdShowStatus.NotInitialized));
                return;
            }

            _manager.ShowRewarded(placement, onFinished, customData);
        }

        /// <summary>
        /// Short form: <paramref name="onRewarded"/> runs only when the reward is earned.
        /// (Dạng ngắn: onRewarded chỉ chạy khi được thưởng.)
        /// </summary>
        public static void ShowRewarded(string placement, Action onRewarded, Action<AdResult> onNotRewarded = null,
            string customData = null)
        {
            ShowRewarded(placement, result =>
            {
                if (result.IsRewarded) onRewarded?.Invoke();
                else onNotRewarded?.Invoke(result);
            }, customData);
        }

        /// <summary>Awaitable version. (Phiên bản async/await.)</summary>
        public static Task<AdResult> ShowRewardedAsync(string placement = null, string customData = null)
        {
            var tcs = new TaskCompletionSource<AdResult>();
            ShowRewarded(placement, (Action<AdResult>)(r => tcs.TrySetResult(r)), customData);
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

        // ------------------------------------------------------------------ native (quảng cáo gốc)

        /// <summary>
        /// A. Native overlay drawn by the SDK from a template (AdMob, Mock). Call again to move / restyle it.
        /// Safe before init or while Ad-Free. Note: it is drawn ON TOP of your Canvas.
        /// (Quảng cáo gốc overlay do SDK vẽ theo mẫu. Gọi lại để đổi vị trí / kiểu. Luôn nằm trên Canvas.)
        /// </summary>
        public static void ShowNativeOverlay(NativeOverlayOptions options = null, string placement = null)
        {
            if (_manager == null)
            {
                _pendingNative = true;
                if (options != null) _pendingNativeOptions = options.Clone();
                _pendingNativePlacement = placement;
                return;
            }

            _manager.ShowNativeOverlay(options, placement);
        }

        public static void HideNativeOverlay()
        {
            _pendingNative = false;
            _manager?.HideNativeOverlay();
        }

        public static bool IsNativeOverlayRequested => _manager?.IsNativeOverlayRequested ?? _pendingNative;

        /// <summary>
        /// B. Loads a custom native ad (headline, body, icon...) to show in YOUR UI — see TNNativeAdView.
        /// Needs a provider with <see cref="ICustomNativeAdProvider"/> (e.g. your own server; Mock in the Editor).
        /// Dispose the ad when you no longer show it.
        /// (Tải quảng cáo gốc dạng dữ liệu để hiện trong UI của bạn. Cần provider hỗ trợ, ví dụ server riêng.)
        /// </summary>
        public static void LoadNativeAd(string placement, Action<NativeAdResult> onCompleted)
        {
            if (_manager == null)
            {
                if (onCompleted == null) return;
                try
                {
                    onCompleted(new NativeAdResult(AdShowStatus.NotInitialized, null, "TNAds is not initialized"));
                }
                catch (Exception e)
                {
                    TNAdsLog.Exception(e);
                }

                return;
            }

            _manager.LoadNativeAd(placement, onCompleted);
        }

        /// <summary>Awaitable version. (Phiên bản async/await.)</summary>
        public static Task<NativeAdResult> LoadNativeAdAsync(string placement = null)
        {
            var tcs = new TaskCompletionSource<NativeAdResult>();
            LoadNativeAd(placement, r => tcs.TrySetResult(r));
            return tcs.Task;
        }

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
