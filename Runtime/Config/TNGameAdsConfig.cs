using System;
using System.Collections.Generic;
using UnityEngine;

namespace TNGameAds
{
    /// <summary>
    /// Ad unit ids of one provider on one platform.
    /// (Bộ ID quảng cáo của một nhà cung cấp trên một nền tảng.)
    /// </summary>
    [Serializable]
    public sealed class AdUnitIds
    {
        [Tooltip("App ID / App Key. AdMob: the App ID must also be set in Assets > Google Mobile Ads > Settings. LevelPlay: App Key. " +
                 "(AdMob: App ID cũng phải điền trong Google Mobile Ads Settings. LevelPlay: App Key.)")]
        public string appKey = "";
        [Tooltip("Rewarded ad unit id. (ID quảng cáo xem video nhận thưởng.)")]
        public string rewarded = "";
        [Tooltip("Interstitial ad unit id. (ID quảng cáo toàn màn hình.)")]
        public string interstitial = "";
        [Tooltip("Banner ad unit id. (ID quảng cáo biểu ngữ.)")]
        public string banner = "";

        public string Get(AdFormat format)
        {
            switch (format)
            {
                case AdFormat.Rewarded: return rewarded;
                case AdFormat.Interstitial: return interstitial;
                case AdFormat.Banner: return banner;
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

        [Tooltip("Show the banner as soon as the SDK is ready. (Tự hiện banner khi SDK sẵn sàng.)")]
        public bool showBannerOnStart;

        [Header("Formats (Loại quảng cáo)")]
        public bool enableRewarded = true;
        public bool enableInterstitial = true;
        public bool enableBanner = true;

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
        [Tooltip("Max delay of the exponential retry after a failed load. (Thời gian chờ tối đa khi tải lại.)")]
        [Min(1)] public float maxRetryDelay = 64f;

        [Header("Privacy (Quyền riêng tư)")]
        public PrivacyOptions privacy = new PrivacyOptions();

        [Header("Debug")]
        public bool verboseLogging = true;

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
                default: return false;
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

        /// <summary>Loads the config from Resources/TNGameAdsConfig. (Đọc cấu hình từ Resources.)</summary>
        public static TNGameAdsConfig Load() => Resources.Load<TNGameAdsConfig>(ResourcesName);

        /// <summary>Creates an in-memory config with default values. (Tạo cấu hình mặc định trong bộ nhớ.)</summary>
        public static TNGameAdsConfig CreateDefault() => CreateInstance<TNGameAdsConfig>();
    }
}
