using System;
using System.Collections.Generic;
using UnityEngine;

namespace TNGameAds
{
    /// <summary>
    /// One more ad unit id of a format, for a placement of your game. Several ids with the same placement back each
    /// other up in order: the next one is tried when the previous has no ad.
    /// (Một ID quảng cáo bổ sung, gắn với một vị trí trong game. Nhiều ID cùng vị trí sẽ dự phòng cho nhau theo thứ tự.)
    /// </summary>
    [Serializable]
    public sealed class AdUnit
    {
        [Tooltip("Placement that uses this id, the name you pass to TNAds.Show... Empty = backup of the default id. " +
                 "(Vị trí dùng ID này, là tên bạn truyền vào TNAds.Show... Để trống = dự phòng cho ID mặc định.)")]
        public string placement = "";

        [Tooltip("Ad unit id. (ID quảng cáo.)")]
        public string id = "";

        [Tooltip("When to load it. (Khi nào tải.)")]
        public AdUnitLoadMode loadMode = AdUnitLoadMode.FormatDefault;

        [Tooltip("What to use when this placement has no ad: the default id, nothing, or the ids of another placement. " +
                 "(Khi vị trí này hết quảng cáo thì dùng: ID mặc định, không dùng gì, hoặc ID của vị trí khác.)")]
        public AdFallbackMode fallback = AdFallbackMode.Default;

        [Tooltip("The other placement, when Fallback is Placement. (Vị trí khác, khi Fallback là Placement.)")]
        public string fallbackPlacement = "";

        public AdUnit() { }

        /// <summary>Sets <see cref="fallback"/>; null or "" = none. (Đặt vị trí dự phòng; null hoặc "" = không có.)</summary>
        public AdUnit WithFallback(string otherPlacement)
        {
            fallback = string.IsNullOrWhiteSpace(otherPlacement) ? AdFallbackMode.None : AdFallbackMode.Placement;
            fallbackPlacement = otherPlacement ?? "";
            return this;
        }

        public AdUnit(string placement, string id, AdUnitLoadMode loadMode = AdUnitLoadMode.FormatDefault)
        {
            this.placement = placement;
            this.id = id;
            this.loadMode = loadMode;
        }
    }

    /// <summary>
    /// Ad unit ids of one provider on one platform: one default id per format, plus any number of extra ids
    /// (<see cref="AdUnit"/>) for your placements.
    /// (Bộ ID quảng cáo của một nhà cung cấp trên một nền tảng: mỗi loại một ID mặc định, cộng bao nhiêu ID bổ sung tuỳ ý.)
    /// </summary>
    [Serializable]
    public sealed class AdUnitIds
    {
        [Tooltip("LevelPlay App Key, or the key of your own provider. AdMob does not use it: set its App ID in " +
                 "Assets > Google Mobile Ads > Settings. (App Key của LevelPlay hoặc provider riêng. AdMob không dùng: " +
                 "điền App ID trong Google Mobile Ads Settings.)")]
        public string appKey = "";
        [Tooltip("Default rewarded ad unit id. (ID mặc định của quảng cáo xem video nhận thưởng.)")]
        public string rewarded = "";
        [Tooltip("Default interstitial ad unit id. (ID mặc định của quảng cáo toàn màn hình.)")]
        public string interstitial = "";
        [Tooltip("Default banner ad unit id. (ID mặc định của quảng cáo biểu ngữ.)")]
        public string banner = "";
        [Tooltip("Default native ad unit id (AdMob native overlay). (ID mặc định của quảng cáo gốc.)")]
        public string native = "";

        public List<AdUnit> rewardedUnits = new List<AdUnit>();
        public List<AdUnit> interstitialUnits = new List<AdUnit>();
        public List<AdUnit> bannerUnits = new List<AdUnit>();
        public List<AdUnit> nativeUnits = new List<AdUnit>();

        /// <summary>The main id of a format: the default one, or the first extra one. (ID chính của một loại.)</summary>
        public string Get(AdFormat format)
        {
            var id = DefaultId(format);
            if (!string.IsNullOrWhiteSpace(id)) return id.Trim();
            foreach (var u in UnitsOf(format))
                if (u != null && !string.IsNullOrWhiteSpace(u.id)) return u.id.Trim();
            return "";
        }

        /// <summary>The extra ids of a format; add to it to configure ids in code. (Các ID bổ sung của một loại.)</summary>
        public List<AdUnit> UnitsOf(AdFormat format)
        {
            switch (format)
            {
                case AdFormat.Rewarded: return rewardedUnits ?? (rewardedUnits = new List<AdUnit>());
                case AdFormat.Interstitial: return interstitialUnits ?? (interstitialUnits = new List<AdUnit>());
                case AdFormat.Banner: return bannerUnits ?? (bannerUnits = new List<AdUnit>());
                default: return nativeUnits ?? (nativeUnits = new List<AdUnit>());
            }
        }

        /// <summary>
        /// Ids of one slot, in the order to try them. The slot is a placement name from <see cref="GetSlots"/>, or ""
        /// for the default ids. (Các ID của một nhóm, theo thứ tự thử. Nhóm là tên vị trí, hoặc "" cho ID mặc định.)
        /// </summary>
        public List<string> GetIds(AdFormat format, string slot)
        {
            slot = slot ?? "";
            var ids = new List<string>();

            void Add(string id)
            {
                if (string.IsNullOrWhiteSpace(id)) return;
                id = id.Trim();
                if (!ids.Contains(id)) ids.Add(id);
            }

            if (slot.Length == 0) Add(DefaultId(format));
            foreach (var u in UnitsOf(format))
                if (u != null && string.Equals(NameOf(u), slot, StringComparison.OrdinalIgnoreCase)) Add(u.id);
            return ids;
        }

        /// <summary>
        /// Slots of a format that have an id: "" (default) first, then one per placement. Never empty.
        /// (Các nhóm ID của một loại: "" (mặc định) trước, rồi tới từng vị trí. Không bao giờ rỗng.)
        /// </summary>
        public List<AdSlotInfo> GetSlots(AdFormat format)
        {
            var slots = new List<AdSlotInfo>();
            if (GetIds(format, "").Count > 0) slots.Add(new AdSlotInfo(""));
            foreach (var u in UnitsOf(format))
            {
                if (u == null || string.IsNullOrWhiteSpace(u.id)) continue;
                var name = NameOf(u);
                if (name.Length == 0) continue;
                AdLoadMode? mode = null;
                if (u.loadMode == AdUnitLoadMode.Preload) mode = AdLoadMode.Preload;
                else if (u.loadMode == AdUnitLoadMode.OnDemand) mode = AdLoadMode.OnDemand;
                AdSlotInfo.Add(slots, new AdSlotInfo(name, mode, u.fallback, u.fallbackPlacement?.Trim()));
            }

            if (slots.Count == 0) slots.Add(new AdSlotInfo(""));
            return slots;
        }

        /// <summary>
        /// Ids of a slot, then those of its fallbacks — the whole list to try for a banner or a native ad.
        /// (Các ID của một nhóm, rồi tới các nhóm dự phòng của nó.)
        /// </summary>
        public List<string> GetIdsWithFallback(AdFormat format, string slot)
        {
            var ids = GetIds(format, slot);
            foreach (var other in AdSlotInfo.FallbackChain(GetSlots(format), slot))
                foreach (var id in GetIds(format, other))
                    if (!ids.Contains(id)) ids.Add(id);
            return ids;
        }

        /// <summary>
        /// Slot a placement uses: its own ids, otherwise the default ones (or the first slot when there is no default id).
        /// (Nhóm ID của một vị trí: ID riêng, nếu không có thì ID mặc định, hoặc nhóm đầu tiên khi không có mặc định.)
        /// </summary>
        public string ResolveSlot(AdFormat format, string placement) => AdSlotInfo.Resolve(GetSlots(format), placement);

        /// <summary>True when the format has at least one id. (Loại này có ít nhất một ID.)</summary>
        public bool HasAny(AdFormat format) => Get(format).Length > 0;

        static string NameOf(AdUnit unit) => unit.placement?.Trim() ?? "";

        string DefaultId(AdFormat format)
        {
            switch (format)
            {
                case AdFormat.Rewarded: return rewarded;
                case AdFormat.Interstitial: return interstitial;
                case AdFormat.Banner: return banner;
                case AdFormat.Native: return native;
                default: return null;
            }
        }
    }

    /// <summary>
    /// Ids for one provider (Android + iOS). Every provider keeps its own profile, so switching
    /// providers never loses the ids of the other one.
    /// (Mỗi nhà cung cấp có một profile riêng, đổi provider không mất ID của provider kia.)
    /// </summary>
    [Serializable]
    public sealed class ProviderProfile
    {
        public string providerId = "";
        public AdUnitIds android = new AdUnitIds();
        public AdUnitIds ios = new AdUnitIds();

        public ProviderProfile() { }

        public ProviderProfile(string id)
        {
            providerId = id;
        }

        /// <summary>Ids for the platform the game is running / building on. (ID theo nền tảng hiện tại.)</summary>
        public AdUnitIds Current
        {
            get
            {
#if UNITY_IOS
                return ios;
#else
                return android;
#endif
            }
        }
    }

    /// <summary>Privacy options applied before the SDK starts. (Thiết lập quyền riêng tư.)</summary>
    [Serializable]
    public sealed class PrivacyOptions
    {
        [Tooltip("Show the consent form (GDPR / UMP) on start when the provider supports it (AdMob). " +
                 "(Tự hiện form xin đồng ý GDPR khi khởi động — AdMob UMP.)")]
        public bool requestConsentOnStart = true;

        [Tooltip("Your game targets children (COPPA / Families). (Game dành cho trẻ em.)")]
        public bool childDirected;

        [Tooltip("Users are under the age of consent (EEA). (Người dùng dưới tuổi đồng ý.)")]
        public bool underAgeOfConsent;
    }

    /// <summary>
    /// Firebase Remote Config bridge (works only when the Firebase Remote Config SDK is installed).
    /// (Cầu nối Firebase Remote Config — chỉ chạy khi đã cài Firebase Remote Config SDK.)
    /// </summary>
    [Serializable]
    public sealed class FirebaseRemoteConfigOptions
    {
        [Tooltip("Read ads settings from Firebase Remote Config. Tick Wait For Remote Settings too, so provider / ad unit id " +
                 "changes apply at startup. (Đọc cấu hình quảng cáo từ Firebase Remote Config. Nên tick thêm Wait For Remote " +
                 "Settings để đổi provider / ID ngay khi mở app.)")]
        public bool enabled;

        [Tooltip("Your own parameter names: each one sets a config field (interstitialCooldown) or an ad unit id " +
                 "(admob.android.rewarded, admob.current.banner). Use the names your game already has in Firebase. " +
                 "(Tên tham số của game: mỗi tham số đặt một trường cấu hình hoặc một ID quảng cáo. Dùng đúng tên game đã có.)")]
        public List<RemoteKeyMapping> keyMappings = new List<RemoteKeyMapping>();

        [Tooltip("Parameters named <prefix><field> override one field each, e.g. tnads_interstitial_cooldown = 45 " +
                 "(snake_case or camelCase). Empty = no per-field parameters. (Mỗi tham số <prefix><tên trường> ghi đè một " +
                 "trường, ví dụ tnads_interstitial_cooldown = 45. Để trống = không dùng.)")]
        public string keyPrefix = "tnads_";

        [Tooltip("Optional parameter holding a whole JSON (same format as TNAds.ApplyRemoteSettings). Per-field " +
                 "parameters win over it. Empty = not used. (Tham số chứa cả JSON cấu hình; tham số từng trường được ưu tiên hơn.)")]
        public string jsonKey = "tnads_config";

        [Tooltip("TNGameAds calls FetchAndActivate at startup. Turn OFF if your game already fetches Remote Config, " +
                 "then call TNFirebaseRemoteConfig.ApplyActivatedValues() after your own activate. " +
                 "(Tự fetch khi khởi động. TẮT nếu game đã tự fetch, rồi gọi TNFirebaseRemoteConfig.ApplyActivatedValues().)")]
        public bool fetchOnStart = true;

        [Tooltip("Minimum seconds between two fetches (Firebase cache). Firebase recommends 3600+ in production. " +
                 "(Số giây tối thiểu giữa 2 lần fetch.)")]
        [Min(0)] public int minimumFetchIntervalSeconds = 3600;

        [Tooltip("Fetch every time in the Editor and development builds, so console changes show up at once. " +
                 "(Trong Editor và bản development luôn fetch mới để thấy thay đổi ngay.)")]
        public bool noFetchIntervalInDebugBuilds = true;

        [Tooltip("Apply changes published in the console while the game runs (Firebase Unity SDK 11+). " +
                 "(Áp dụng thay đổi ngay khi publish trên console — SDK 11+.)")]
        public bool listenForRealtimeUpdates = true;

        [Tooltip("Remember the last values and apply them at the next launch before ads start, even offline. " +
                 "(Nhớ giá trị lần trước và áp dụng ở lần mở sau, kể cả khi không có mạng.)")]
        public bool cacheLastValues = true;
    }

    /// <summary>
    /// The single settings asset of TNGameAds. Keep it at Assets/Resources/TNGameAdsConfig.asset
    /// (menu: Tools > TNGameAds > Settings) and the ads system starts by itself.
    /// (File cấu hình duy nhất. Đặt ở Resources/TNGameAdsConfig để tự khởi động.)
    /// </summary>
    [CreateAssetMenu(fileName = ResourcesName, menuName = "TNGameAds/Config", order = 0)]
    public sealed class TNGameAdsConfig : ScriptableObject
    {
        public const string ResourcesName = "TNGameAdsConfig";

        [Header("Provider (Nhà cung cấp)")]
        [Tooltip("Active provider id: admob, levelplay, mock or your own. (Provider đang dùng.)")]
        public string activeProvider = AdsProviderIds.AdMob;

        [Tooltip("Providers tried in order when the active one has no ad (e.g. your own house-ads server, then AdMob). " +
                 "(Provider dự phòng, thử lần lượt khi provider chính không có quảng cáo.)")]
        public List<string> fallbackProviders = new List<string>();

        [Tooltip("Use the mock provider inside the Unity Editor so you can test flows without an SDK. " +
                 "(Dùng quảng cáo giả trong Editor để test luồng mà không cần SDK.)")]
        public bool useMockInEditor = true;

        [Tooltip("Test ads: AdMob uses Google test units, LevelPlay enables the test suite. Turn OFF for release! " +
                 "(Chế độ test — nhớ TẮT khi phát hành!)")]
        public bool testMode = true;

        [Tooltip("Device ids that always receive test ads (AdMob). (Thiết bị luôn nhận quảng cáo test.)")]
        public List<string> testDeviceIds = new List<string>();

        public List<ProviderProfile> providers = new List<ProviderProfile>
        {
            new ProviderProfile(AdsProviderIds.AdMob),
            new ProviderProfile(AdsProviderIds.LevelPlay),
        };

        [Header("Startup (Khởi động)")]
        [Tooltip("Initialize automatically before the first scene loads. (Tự khởi tạo trước khi load scene đầu.)")]
        public bool autoInitialize = true;

        [Tooltip("Auto-initialize waits for TNAds.ApplyRemoteSettings(json) from your server, up to the timeout. " +
                 "(Tự khởi tạo sẽ chờ cấu hình từ server của bạn, tối đa đến timeout.)")]
        public bool waitForRemoteSettings;

        [Tooltip("Seconds to wait for remote settings before starting with the local config. (Số giây chờ cấu hình từ server.)")]
        [Min(0)] public float remoteSettingsTimeout = 5f;

        [Tooltip("Firebase Remote Config as the source of remote settings. (Lấy cấu hình từ Firebase Remote Config.)")]
        public FirebaseRemoteConfigOptions firebaseRemoteConfig = new FirebaseRemoteConfigOptions();

        [Tooltip("Show the banner as soon as the SDK is ready. (Tự hiện banner khi SDK sẵn sàng.)")]
        public bool showBannerOnStart;

        [Header("Formats (Loại quảng cáo)")]
        public bool enableRewarded = true;
        public bool enableInterstitial = true;
        public bool enableBanner = true;
        [Tooltip("Native ads (overlay + custom). (Quảng cáo gốc.)")]
        public bool enableNative = true;

        [Header("Banner")]
        public BannerPosition bannerPosition = BannerPosition.Bottom;
        [Tooltip("Adaptive (full width) banner instead of 320x50. (Banner co giãn theo chiều ngang màn hình.)")]
        public bool adaptiveBanner = true;

        [Header("Interstitial frequency (Tần suất quảng cáo toàn màn hình)")]
        [Tooltip("Minimum seconds between two interstitials. (Số giây tối thiểu giữa 2 lần.)")]
        [Min(0)] public float interstitialCooldown = 30f;

        [Tooltip("No interstitial during the first N seconds of a session. (Không hiện trong N giây đầu phiên chơi.)")]
        [Min(0)] public float firstInterstitialDelay = 30f;

        [Tooltip("Show only every Nth eligible request, 1 = every time. (Chỉ hiện mỗi lần thứ N, 1 = mọi lần.)")]
        [Min(1)] public int interstitialEveryNthRequest = 1;

        [Tooltip("Watching a rewarded video restarts the interstitial cooldown. (Xem video thưởng sẽ reset thời gian giãn cách.)")]
        public bool rewardedResetsInterstitialCooldown = true;

        [Header("Ad-Free (Không quảng cáo)")]
        [Tooltip("Ad-Free players get rewards instantly without watching. (Người chơi Ad-Free nhận thưởng ngay, không cần xem.)")]
        public bool adFreeGrantsRewardsInstantly;

        [Header("Gameplay")]
        [Tooltip("Set Time.timeScale = 0 and mute audio while a full-screen ad is open. (Tạm dừng game và âm thanh khi quảng cáo mở.)")]
        public bool pauseGameDuringAds = true;

        [Header("Loading (Tải quảng cáo)")]
        [Tooltip("Preload: loaded at start and after each show (instant). OnDemand: loaded only when you call " +
                 "TNAds.Load(AdFormat.Rewarded) or show it, no wasted requests. (Preload: tải sẵn, hiện ngay. " +
                 "OnDemand: chỉ tải khi gọi TNAds.Load hoặc khi hiện, không tải thừa.)")]
        public AdLoadMode rewardedLoadMode = AdLoadMode.Preload;

        [Tooltip("Same for interstitials. (Tương tự cho interstitial.)")]
        public AdLoadMode interstitialLoadMode = AdLoadMode.Preload;

        [Tooltip("OnDemand: loaded when shown. Preload: loaded hidden at start so it shows at once (a hidden banner may " +
                 "still refresh itself). (OnDemand: tải khi hiện. Preload: tải sẵn và giữ ẩn để hiện ngay — banner ẩn " +
                 "vẫn có thể tự làm mới.)")]
        public AdLoadMode bannerLoadMode = AdLoadMode.OnDemand;

        [Tooltip("Same for the native overlay (AdMob). (Tương tự cho native overlay — AdMob.)")]
        public AdLoadMode nativeLoadMode = AdLoadMode.OnDemand;

        [Tooltip("OnDemand: when ShowRewarded finds no ad, load it and show it if it arrives within N seconds (show a " +
                 "spinner meanwhile). 0 = answer NotReady at once. (OnDemand: chưa có quảng cáo thì tải và chờ tối đa N giây " +
                 "rồi hiện. 0 = trả NotReady ngay.)")]
        [Min(0)] public float rewardedOnDemandWait = 5f;

        [Tooltip("Same for interstitials; 0 keeps your game flow from waiting. (Tương tự cho interstitial; 0 = không bắt game chờ.)")]
        [Min(0)] public float interstitialOnDemandWait;

        [Tooltip("Max delay of the exponential retry after a failed load. (Thời gian chờ tối đa khi tải lại.)")]
        [Min(1)] public float maxRetryDelay = 64f;

        [Header("Privacy (Quyền riêng tư)")]
        public PrivacyOptions privacy = new PrivacyOptions();

        [Header("Debug")]
        public bool verboseLogging = true;

        /// <summary>Returns the profile for a provider id, or null. Never modifies the config. (Tìm profile, không tạo mới.)</summary>
        public ProviderProfile FindProfile(string providerId)
        {
            if (providers == null) return null;
            foreach (var p in providers)
            {
                if (p != null && string.Equals(p.providerId, providerId, StringComparison.OrdinalIgnoreCase))
                    return p;
            }

            return null;
        }

        /// <summary>Returns the profile for a provider id, creating it if missing. (Lấy profile theo provider.)</summary>
        public ProviderProfile GetProfile(string providerId)
        {
            if (providers == null) providers = new List<ProviderProfile>();
            foreach (var p in providers)
            {
                if (p != null && string.Equals(p.providerId, providerId, StringComparison.OrdinalIgnoreCase))
                    return p;
            }

            var created = new ProviderProfile(providerId);
            providers.Add(created);
            return created;
        }

        public bool IsFormatEnabled(AdFormat format)
        {
            switch (format)
            {
                case AdFormat.Rewarded: return enableRewarded;
                case AdFormat.Interstitial: return enableInterstitial;
                case AdFormat.Banner: return enableBanner;
                case AdFormat.Native: return enableNative;
                default: return false;
            }
        }

        /// <summary>Load mode of rewarded / interstitial. (Chế độ tải của từng loại.)</summary>
        public AdLoadMode LoadModeOf(AdFormat format)
        {
            switch (format)
            {
                case AdFormat.Rewarded: return rewardedLoadMode;
                case AdFormat.Interstitial: return interstitialLoadMode;
                case AdFormat.Banner: return bannerLoadMode;
                case AdFormat.Native: return nativeLoadMode;
                default: return AdLoadMode.OnDemand;
            }
        }

        /// <summary>Seconds a show waits for an OnDemand load. (Số giây chờ tải khi hiện.)</summary>
        public float OnDemandWaitOf(AdFormat format)
        {
            switch (format)
            {
                case AdFormat.Rewarded: return Mathf.Max(0f, rewardedOnDemandWait);
                case AdFormat.Interstitial: return Mathf.Max(0f, interstitialOnDemandWait);
                default: return 0f;
            }
        }

        /// <summary>Provider id that will really be used (mock in Editor when enabled). (Provider thực sự được dùng.)</summary>
        public string ResolveProviderId()
        {
#if UNITY_EDITOR
            if (useMockInEditor) return AdsProviderIds.Mock;
#endif
            return string.IsNullOrEmpty(activeProvider) ? AdsProviderIds.Mock : activeProvider.Trim().ToLowerInvariant();
        }

        /// <summary>
        /// Provider ids to use, in priority order: active provider then fallbacks (mock only in Editor).
        /// (Danh sách provider theo thứ tự ưu tiên: provider chính rồi tới dự phòng.)
        /// </summary>
        public List<string> ResolveProviderChain() => BuildChain(ResolveProviderId());

        /// <summary>The chain used on device, ignoring the Editor mock. (Chuỗi provider dùng trên thiết bị.)</summary>
        public List<string> ResolveProviderChainForDevice() =>
            BuildChain(string.IsNullOrEmpty(activeProvider) ? AdsProviderIds.Mock : activeProvider.Trim().ToLowerInvariant());

        List<string> BuildChain(string primary)
        {
            var chain = new List<string> { primary };
            if (chain[0] == AdsProviderIds.Mock) return chain;
            if (fallbackProviders == null) return chain;
            foreach (var id in fallbackProviders)
            {
                if (string.IsNullOrWhiteSpace(id)) continue;
                var normalized = id.Trim().ToLowerInvariant();
                if (!chain.Contains(normalized)) chain.Add(normalized);
            }

            return chain;
        }

        /// <summary>
        /// Overwrites only the fields present in <paramref name="json"/> (same names as this asset).
        /// Lists such as providers / fallbackProviders are replaced as a whole.
        /// (Ghi đè chỉ các trường có trong JSON — tên trường giống file cấu hình; danh sách bị thay cả cụm.)
        /// </summary>
        public bool TryApplyJson(string json, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "empty json";
                return false;
            }

            try
            {
                JsonUtility.FromJsonOverwrite(json, this);
                if (providers == null) providers = new List<ProviderProfile>();
                if (fallbackProviders == null) fallbackProviders = new List<string>();
                if (testDeviceIds == null) testDeviceIds = new List<string>();
                if (privacy == null) privacy = new PrivacyOptions();
                if (firebaseRemoteConfig == null) firebaseRemoteConfig = new FirebaseRemoteConfigOptions();
                if (firebaseRemoteConfig.keyMappings == null) firebaseRemoteConfig.keyMappings = new List<RemoteKeyMapping>();
                interstitialEveryNthRequest = Math.Max(1, interstitialEveryNthRequest);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }

        /// <summary>
        /// Sets one ad unit id. <paramref name="platform"/>: android, ios or current (the platform the game runs on);
        /// <paramref name="slot"/>: appKey, rewarded, interstitial, banner, native, or <c>format.placement</c> for the id of
        /// one placement (<c>rewarded.revive</c>). Creates what is missing.
        /// (Đặt một ID quảng cáo. platform: android, ios hoặc current — nền tảng đang chạy; slot có thể là rewarded.revive
        /// để đặt ID của một vị trí.)
        /// </summary>
        public bool TrySetAdUnitId(string providerId, string platform, string slot, string value, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(providerId))
            {
                error = "empty provider id";
                return false;
            }

            var profile = GetProfile(providerId.Trim().ToLowerInvariant());
            AdUnitIds ids;
            switch ((platform ?? "").Trim().ToLowerInvariant())
            {
                case "android": ids = profile.android; break;
                case "ios": ids = profile.ios; break;
                case "current": ids = profile.Current; break;
                default:
                    error = $"platform '{platform}' must be android, ios or current";
                    return false;
            }

            value = value?.Trim() ?? "";
            var dot = (slot ?? "").IndexOf('.');
            if (dot >= 0) return TrySetPlacementId(ids, slot.Substring(0, dot), slot.Substring(dot + 1).Trim(), value, out error);

            switch ((slot ?? "").Trim().ToLowerInvariant())
            {
                case "appkey": ids.appKey = value; return true;
                case "rewarded": ids.rewarded = value; return true;
                case "interstitial": ids.interstitial = value; return true;
                case "banner": ids.banner = value; return true;
                case "native": ids.native = value; return true;
                default:
                    error = $"'{slot}' must be appKey, rewarded, interstitial, banner or native";
                    return false;
            }
        }

        static bool TrySetPlacementId(AdUnitIds ids, string formatName, string placement, string value, out string error)
        {
            error = null;
            if (placement.Length == 0 || !Enum.TryParse(formatName.Trim(), true, out AdFormat format) ||
                !Enum.IsDefined(typeof(AdFormat), format))
            {
                error = $"'{formatName}.{placement}' must be rewarded, interstitial, banner or native, then a placement name";
                return false;
            }

            var units = ids.UnitsOf(format);
            var unit = units.Find(u => u != null &&
                                       string.Equals(u.placement?.Trim(), placement, StringComparison.OrdinalIgnoreCase));
            if (unit == null) units.Add(new AdUnit(placement, value));
            else unit.id = value;
            return true;
        }

        /// <summary>Runtime copy, so remote changes never touch the asset on disk. (Bản sao lúc chạy, không sửa file asset.)</summary>
        public TNGameAdsConfig CreateRuntimeCopy()
        {
            var copy = Instantiate(this);
            copy.name = name;
            return copy;
        }

        /// <summary>Loads the config from Resources/TNGameAdsConfig. (Đọc cấu hình từ Resources.)</summary>
        public static TNGameAdsConfig Load() => Resources.Load<TNGameAdsConfig>(ResourcesName);

        /// <summary>Creates an in-memory config with default values. (Tạo cấu hình mặc định trong bộ nhớ.)</summary>
        public static TNGameAdsConfig CreateDefault() => CreateInstance<TNGameAdsConfig>();
    }
}
