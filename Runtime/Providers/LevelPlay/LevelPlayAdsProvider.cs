// Compiled only when the TNGAMEADS_LEVELPLAY define is set (done automatically by the editor when the
// Unity LevelPlay 9.x SDK is detected). (Chỉ biên dịch khi có define TNGAMEADS_LEVELPLAY.)
using System;
using Unity.Services.LevelPlay;
using UnityEngine;

namespace TNGameAds.Providers
{
    /// <summary>
    /// Adapter for Unity LevelPlay (ironSource mediation) 9.x: Google, Unity Ads, AppLovin, Meta, ...
    /// Uses the per-ad impression / LevelPlayPrivacySettings APIs on 9.7.1+ and the older global ones before.
    /// (Adapter cho Unity LevelPlay 9.x — mediation nhiều mạng quảng cáo.)
    /// </summary>
    public sealed class LevelPlayAdsProvider : IAdsProvider, IServerSideVerificationProvider, IAdFormatSupport, IDisposable
    {
        /// <summary>
        /// Pass TNGameAds placement names to LevelPlay. Enable only if the same placements exist in your
        /// LevelPlay dashboard. (Chỉ bật khi dashboard LevelPlay có placement trùng tên.)
        /// </summary>
        public static bool PassPlacementToSdk = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() =>
            AdsProviderRegistry.Register(AdsProviderIds.LevelPlay, () => new LevelPlayAdsProvider());

        AdsProviderContext _ctx;
        Action<bool, string> _onInit;
        LevelPlayRewardedAd _rewarded;
        LevelPlayInterstitialAd _interstitial;
        LevelPlayBannerAd _banner;
        BannerPosition _bannerPosition;
        string _bannerPlacement;

        // Per-show state (ad objects are reused between loads). (Trạng thái của lần hiển thị hiện tại.)
        Action<AdShowStatus, string> _showCallback;
        AdFormat _showFormat;
        string _showPlacement;
        bool _earned;
        bool _initialized;
        string _appliedUserId;
        bool _warnedCustomData;

        public string Id => AdsProviderIds.LevelPlay;

        // ------------------------------------------------------------------ init

        public void Initialize(AdsProviderContext context, Action<bool, string> onCompleted)
        {
            _ctx = context;
            _onInit = onCompleted;

            var appKey = _ctx.Ids.appKey;
            if (string.IsNullOrEmpty(appKey))
            {
                onCompleted(false, "LevelPlay App Key is empty (Tools > TNGameAds > Settings)");
                return;
            }

            if (_ctx.Config.testMode) LevelPlay.SetMetaData("is_test_suite", "enable");
            SetPrivacy(_ctx.Privacy);

            // Initialize may be called again after a failure, avoid double subscriptions. (Tránh đăng ký trùng khi init lại.)
            LevelPlay.OnInitSuccess -= HandleInitSuccess;
            LevelPlay.OnInitFailed -= HandleInitFailed;
            LevelPlay.OnInitSuccess += HandleInitSuccess;
            LevelPlay.OnInitFailed += HandleInitFailed;
#if !TNGAMEADS_LEVELPLAY_NEW_API
            // LevelPlay < 9.7.1: one global impression event. (Bản cũ: sự kiện doanh thu toàn cục.)
            LevelPlay.OnImpressionDataReady -= HandleImpression;
            LevelPlay.OnImpressionDataReady += HandleImpression;
#endif
            // The user id is sent with LevelPlay server-to-server rewarded callbacks. (User id gửi kèm callback S2S.)
            _appliedUserId = string.IsNullOrEmpty(_ctx.UserId) ? null : _ctx.UserId;
            LevelPlay.Init(appKey, _appliedUserId);
        }

        void HandleInitSuccess(LevelPlayConfiguration _) => _ctx.Post(() =>
        {
            if (_ctx.Config.testMode) LevelPlay.ValidateIntegration();
            CreateFullscreenAds();
            _initialized = true;
            var cb = _onInit;
            _onInit = null;
            cb?.Invoke(true, null);
        });

        void HandleInitFailed(LevelPlayInitError error) => _ctx.Post(() =>
        {
            var cb = _onInit;
            _onInit = null;
            // TNAds retries Initialize later, so this handler must stay subscribed. (TNAds sẽ thử lại.)
            if (cb != null) cb(false, $"{error?.ErrorCode} {error?.ErrorMessage}");
        });

        void CreateFullscreenAds()
        {
            if (_rewarded == null && !string.IsNullOrEmpty(_ctx.Ids.rewarded))
            {
                _rewarded = new LevelPlayRewardedAd(_ctx.Ids.rewarded);
                _rewarded.OnAdLoaded += _ => _ctx.Post(() => _ctx.Listener.OnAdLoaded(AdFormat.Rewarded));
                _rewarded.OnAdLoadFailed += e => _ctx.Post(() => _ctx.Listener.OnAdLoadFailed(AdFormat.Rewarded, Describe(e)));
                _rewarded.OnAdDisplayed += _ => _ctx.Post(() => _ctx.Listener.OnAdOpened(AdFormat.Rewarded, _showPlacement));
                _rewarded.OnAdClicked += _ => _ctx.Post(() => _ctx.Listener.OnAdClicked(AdFormat.Rewarded, _showPlacement));
                _rewarded.OnAdDisplayFailed += (_, e) => _ctx.Post(() => FinishShow(AdFormat.Rewarded, AdShowStatus.Failed, Describe(e)));
                _rewarded.OnAdRewarded += (_, reward) => _ctx.Post(() =>
                {
                    _earned = true;
                    if (reward != null)
                        _ctx.Listener.OnAdRewarded(AdFormat.Rewarded, new AdReward(reward.Name, reward.Amount));
                });
                _rewarded.OnAdClosed += _ => _ctx.Post(OnRewardedClosed);
#if TNGAMEADS_LEVELPLAY_NEW_API
                _rewarded.OnAdImpressionDataReady += HandleImpression;
#endif
            }

            if (_interstitial == null && !string.IsNullOrEmpty(_ctx.Ids.interstitial))
            {
                _interstitial = new LevelPlayInterstitialAd(_ctx.Ids.interstitial);
                _interstitial.OnAdLoaded += _ => _ctx.Post(() => _ctx.Listener.OnAdLoaded(AdFormat.Interstitial));
                _interstitial.OnAdLoadFailed += e => _ctx.Post(() => _ctx.Listener.OnAdLoadFailed(AdFormat.Interstitial, Describe(e)));
                _interstitial.OnAdDisplayed += _ => _ctx.Post(() => _ctx.Listener.OnAdOpened(AdFormat.Interstitial, _showPlacement));
                _interstitial.OnAdClicked += _ => _ctx.Post(() => _ctx.Listener.OnAdClicked(AdFormat.Interstitial, _showPlacement));
                _interstitial.OnAdDisplayFailed += (_, e) => _ctx.Post(() => FinishShow(AdFormat.Interstitial, AdShowStatus.Failed, Describe(e)));
                _interstitial.OnAdClosed += _ => _ctx.Post(() => FinishShow(AdFormat.Interstitial, AdShowStatus.Completed, null));
#if TNGAMEADS_LEVELPLAY_NEW_API
                _interstitial.OnAdImpressionDataReady += HandleImpression;
#endif
            }
        }

        // ------------------------------------------------------------------ load / show

        public void Load(AdFormat format)
        {
            switch (format)
            {
                case AdFormat.Rewarded when _rewarded != null:
                    _rewarded.LoadAd();
                    break;
                case AdFormat.Interstitial when _interstitial != null:
                    _interstitial.LoadAd();
                    break;
                default:
                    // Missing id: warn once and stay "not ready" instead of retrying forever.
                    // (Thiếu ID: cảnh báo, không retry vô hạn.)
                    _ctx.Warn($"LevelPlay {format} ad unit id is empty — {format} ads are off.");
                    break;
            }
        }

        // LevelPlay's Unity SDK has no native ads. (SDK Unity của LevelPlay không có quảng cáo gốc.)
        public bool Supports(AdFormat format) =>
            format != AdFormat.Native && (_ctx == null || !string.IsNullOrEmpty(_ctx.Ids.Get(format)));

        /// <summary>
        /// LevelPlay SSV: the user id becomes the dynamic user id of server-to-server rewarded callbacks.
        /// LevelPlay has no per-show custom data. (LevelPlay: user id dùng cho callback S2S; không có custom data.)
        /// </summary>
        public void SetServerSideVerification(string userId, string customData)
        {
            if (!string.IsNullOrEmpty(customData) && !_warnedCustomData)
            {
                _warnedCustomData = true;
                _ctx?.Warn("LevelPlay does not support per-show custom data for server callbacks; only the user id is sent.");
            }

            if (!_initialized || string.IsNullOrEmpty(userId) || userId == _appliedUserId) return;
            if (LevelPlay.SetDynamicUserId(userId)) _appliedUserId = userId;
        }

        public bool IsReady(AdFormat format)
        {
            switch (format)
            {
                case AdFormat.Rewarded: return _rewarded != null && _rewarded.IsAdReady();
                case AdFormat.Interstitial: return _interstitial != null && _interstitial.IsAdReady();
                default: return false;
            }
        }

        public void Show(AdFormat format, string placement, Action<AdShowStatus, string> onFinished)
        {
            if (!IsReady(format))
            {
                onFinished(AdShowStatus.Failed, $"{format} not ready");
                return;
            }

            _showCallback = onFinished;
            _showFormat = format;
            _showPlacement = placement;
            _earned = false;

            var sdkPlacement = PassPlacementToSdk ? placement : null;
            if (format == AdFormat.Rewarded) _rewarded.ShowAd(sdkPlacement);
            else _interstitial.ShowAd(sdkPlacement);
        }

        void OnRewardedClosed()
        {
            if (_earned)
            {
                FinishShow(AdFormat.Rewarded, AdShowStatus.Completed, null);
                return;
            }

            // On some networks OnAdRewarded arrives after OnAdClosed. (Một số mạng gửi thưởng sau khi đóng.)
            _ctx.Delay(1f, () =>
                FinishShow(AdFormat.Rewarded, _earned ? AdShowStatus.Completed : AdShowStatus.Cancelled, null));
        }

        void FinishShow(AdFormat format, AdShowStatus status, string message)
        {
            if (_showCallback == null || _showFormat != format) return;
            var cb = _showCallback;
            _showCallback = null;
            cb(status, message);
        }

        // ------------------------------------------------------------------ banner

        public void ShowBanner(BannerPosition position, string placement)
        {
            if (_banner != null && _bannerPosition == position)
            {
                _banner.ShowAd();
                return;
            }

            DestroyBanner();

            if (string.IsNullOrEmpty(_ctx.Ids.banner))
            {
                _ctx.Warn("LevelPlay banner ad unit id is empty — banner is off.");
                return;
            }

            _bannerPosition = position;
            _bannerPlacement = placement;

            var config = new LevelPlayBannerAd.Config.Builder()
                .SetSize(_ctx.Config.adaptiveBanner ? LevelPlayAdSize.CreateAdaptiveAdSize() : LevelPlayAdSize.BANNER)
                .SetPosition(position == BannerPosition.Top
                    ? LevelPlayBannerPosition.TopCenter
                    : LevelPlayBannerPosition.BottomCenter)
                .SetPlacementName(PassPlacementToSdk ? placement : null)
                .SetDisplayOnLoad(true)
                .SetRespectSafeArea(true)
                .Build();

            var banner = new LevelPlayBannerAd(_ctx.Ids.banner, config);
            _banner = banner;
            banner.OnAdLoaded += _ => _ctx.Post(() =>
            {
                if (_banner == banner) _ctx.Listener.OnAdLoaded(AdFormat.Banner);
            });
            banner.OnAdLoadFailed += e => _ctx.Post(() =>
            {
                if (_banner == banner) _ctx.Listener.OnAdLoadFailed(AdFormat.Banner, Describe(e));
            });
            banner.OnAdClicked += _ => _ctx.Post(() => _ctx.Listener.OnAdClicked(AdFormat.Banner, _bannerPlacement));
#if TNGAMEADS_LEVELPLAY_NEW_API
            banner.OnAdImpressionDataReady += HandleImpression;
#endif
            banner.LoadAd();
        }

        public void HideBanner() => _banner?.HideAd();

        public void DestroyBanner()
        {
            _banner?.DestroyAd();
            _banner = null;
        }

        // ------------------------------------------------------------------ privacy / revenue / debug

        public void SetPrivacy(AdsPrivacy privacy)
        {
            if (privacy == null) return;
#if TNGAMEADS_LEVELPLAY_NEW_API
            if (privacy.HasConsent.HasValue) LevelPlayPrivacySettings.SetGDPRConsent(privacy.HasConsent.Value);
            if (privacy.DoNotSell.HasValue) LevelPlayPrivacySettings.SetCCPA(privacy.DoNotSell.Value);
            if (privacy.ChildDirected) LevelPlayPrivacySettings.SetCOPPA(true);
#else
            if (privacy.HasConsent.HasValue) LevelPlay.SetConsent(privacy.HasConsent.Value);
            if (privacy.DoNotSell.HasValue) LevelPlay.SetMetaData("do_not_sell", privacy.DoNotSell.Value ? "true" : "false");
            if (privacy.ChildDirected) LevelPlay.SetMetaData("is_child_directed", "true");
#endif
        }

        void HandleImpression(LevelPlayImpressionData data) => _ctx.Post(() =>
        {
            if (data == null) return;
            var format = ParseFormat(data.AdFormat);
            var placement = format == AdFormat.Banner ? _bannerPlacement : _showPlacement;
            _ctx.Listener.OnAdRevenuePaid(new AdRevenue(Id, data.AdNetwork, format, placement,
                data.MediationAdUnitId, data.Revenue ?? 0d, "USD", data.Precision));
        });

        static AdFormat ParseFormat(string value)
        {
            var v = (value ?? string.Empty).ToLowerInvariant();
            if (v.Contains("reward")) return AdFormat.Rewarded;
            if (v.Contains("inter")) return AdFormat.Interstitial;
            return AdFormat.Banner;
        }

        static string Describe(LevelPlayAdError e) => e == null ? "unknown" : $"{e.ErrorCode} {e.ErrorMessage}";

        public void OpenDebugger() => LevelPlay.LaunchTestSuite();

        public void Dispose()
        {
            LevelPlay.OnInitSuccess -= HandleInitSuccess;
            LevelPlay.OnInitFailed -= HandleInitFailed;
#if !TNGAMEADS_LEVELPLAY_NEW_API
            LevelPlay.OnImpressionDataReady -= HandleImpression;
#endif
            _rewarded?.DestroyAd();
            _interstitial?.DestroyAd();
            DestroyBanner();
            _rewarded = null;
            _interstitial = null;
        }
    }
}
