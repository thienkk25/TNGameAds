// Compiled only when the TNGAMEADS_ADMOB define is set (done automatically by the editor when the
// Google Mobile Ads SDK is detected). (Chỉ biên dịch khi có define TNGAMEADS_ADMOB — tự thêm khi phát hiện SDK.)
using System;
using System.Collections.Generic;
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
using UnityEngine;

namespace TNGameAds.Providers
{
    /// <summary>
    /// Adapter for the Google Mobile Ads (AdMob) Unity plugin, v9+ API.
    /// (Adapter cho Google Mobile Ads — AdMob.)
    /// </summary>
    public sealed class AdMobAdsProvider : IAdsProvider, IPrivacyOptionsProvider, IServerSideVerificationProvider,
        IAdFormatSupport, INativeOverlayProvider, IDisposable
    {
        // Google's official sample ad units, used when testMode is on. (ID test chính thức của Google.)
#if UNITY_IOS
        const string TestRewarded = "ca-app-pub-3940256099942544/1712485313";
        const string TestInterstitial = "ca-app-pub-3940256099942544/4411468910";
        const string TestBanner = "ca-app-pub-3940256099942544/2435281174";
        const string TestNative = "ca-app-pub-3940256099942544/3986624511";
#else
        const string TestRewarded = "ca-app-pub-3940256099942544/5224354917";
        const string TestInterstitial = "ca-app-pub-3940256099942544/1033173712";
        const string TestBanner = "ca-app-pub-3940256099942544/9214589741";
        const string TestNative = "ca-app-pub-3940256099942544/2247696110";
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() => AdsProviderRegistry.Register(AdsProviderIds.AdMob, () => new AdMobAdsProvider());

        AdsProviderContext _ctx;
        RewardedAd _rewarded;
        InterstitialAd _interstitial;
        BannerView _banner;
        BannerPosition _bannerPosition;
        string _bannerPlacement;
        string _fullscreenPlacement;
        NativeOverlayAd _native;
        bool _nativeLoading;
        NativeOverlayOptions _nativeOptions;
        NativeOverlayOptions _nativeRendered;
        string _nativePlacement;
        string _ssvUserId;
        string _ssvCustomData;

        public string Id => AdsProviderIds.AdMob;

        string UnitId(AdFormat format)
        {
            if (_ctx.Config.testMode)
            {
                switch (format)
                {
                    case AdFormat.Rewarded: return TestRewarded;
                    case AdFormat.Interstitial: return TestInterstitial;
                    case AdFormat.Banner: return TestBanner;
                    case AdFormat.Native: return TestNative;
                }
            }

            return _ctx.Ids.Get(format);
        }

        // ------------------------------------------------------------------ init

        public void Initialize(AdsProviderContext context, Action<bool, string> onCompleted)
        {
            _ctx = context;
            _ssvUserId = context.UserId;
            // Every SDK callback below is marshalled with _ctx.Post, so the SDK may raise them on any thread.
            // (Mọi callback đều qua _ctx.Post nên SDK gọi từ luồng nào cũng được.)
            ApplyRequestConfiguration();

            if (_ctx.Config.privacy.requestConsentOnStart) GatherConsent(() => StartSdk(onCompleted));
            else StartSdk(onCompleted);
        }

        void GatherConsent(Action next)
        {
            var request = new ConsentRequestParameters
            {
                TagForUnderAgeOfConsent = _ctx.Privacy.UnderAgeOfConsent
            };

            if (_ctx.Config.testMode && _ctx.Config.testDeviceIds.Count > 0)
            {
                request.ConsentDebugSettings = new ConsentDebugSettings
                {
                    DebugGeography = DebugGeography.EEA,
                    TestDeviceHashedIds = new List<string>(_ctx.Config.testDeviceIds)
                };
            }

            ConsentInformation.Update(request, updateError => _ctx.Post(() =>
            {
                if (updateError != null)
                {
                    _ctx.Warn($"AdMob consent update failed: {updateError.Message}");
                    next();
                    return;
                }

                ConsentForm.LoadAndShowConsentFormIfRequired(formError => _ctx.Post(() =>
                {
                    if (formError != null) _ctx.Warn($"AdMob consent form error: {formError.Message}");
                    next();
                }));
            }));
        }

        void StartSdk(Action<bool, string> onCompleted)
        {
            if (_ctx.Config.privacy.requestConsentOnStart && !ConsentInformation.CanRequestAds())
            {
                // Google policy: do not request ads until consent allows it. (Chưa được phép thì không tải quảng cáo.)
                onCompleted(false, "AdMob consent does not allow requesting ads yet");
                return;
            }

            MobileAds.Initialize(_ => _ctx.Post(() => onCompleted(true, null)));
        }

        void ApplyRequestConfiguration()
        {
            var config = new RequestConfiguration
            {
                TestDeviceIds = new List<string>(_ctx.Config.testDeviceIds)
            };

            // The Tag* fields are deprecated in v11 but kept so the adapter also builds on AdMob v9 / v10.
            // (Giữ API cũ để tương thích AdMob v9/v10.)
#pragma warning disable CS0618
            if (_ctx.Privacy.ChildDirected)
                config.TagForChildDirectedTreatment = TagForChildDirectedTreatment.True;
            if (_ctx.Privacy.UnderAgeOfConsent)
                config.TagForUnderAgeOfConsent = TagForUnderAgeOfConsent.True;
#pragma warning restore CS0618

            MobileAds.SetRequestConfiguration(config);
        }

        public void SetPrivacy(AdsPrivacy privacy)
        {
            // AdMob reads GDPR / US-state consent from UMP (IAB TCF / GPP strings); manual flags are ignored.
            // (AdMob lấy đồng ý từ UMP; cờ thủ công không dùng.)
            if (_ctx != null) ApplyRequestConfiguration();
        }

        public bool Supports(AdFormat format) => _ctx == null || _ctx.Config.testMode || !string.IsNullOrEmpty(_ctx.Ids.Get(format));

        /// <summary>
        /// AdMob SSV: user id + custom data are sent to the callback URL set on the rewarded ad unit in the AdMob console.
        /// (AdMob SSV: user id và custom data được gửi tới callback URL cấu hình trên ad unit.)
        /// </summary>
        public void SetServerSideVerification(string userId, string customData)
        {
            _ssvUserId = userId;
            _ssvCustomData = customData;
        }

        public bool IsPrivacyOptionsRequired =>
            ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;

        public void ShowPrivacyOptions(Action<string> onClosed)
        {
            ConsentForm.ShowPrivacyOptionsForm(error => _ctx.Post(() => onClosed?.Invoke(error?.Message)));
        }

        // ------------------------------------------------------------------ load

        public void Load(AdFormat format)
        {
            var unitId = UnitId(format);
            if (string.IsNullOrEmpty(unitId))
            {
                // Missing id: warn and stay "not ready" instead of retrying forever. (Thiếu ID: chỉ cảnh báo.)
                _ctx.Warn($"AdMob {format} ad unit id is empty — {format} ads are off.");
                return;
            }

            switch (format)
            {
                case AdFormat.Rewarded:
                    RewardedAd.Load(unitId, new AdRequest(), (ad, error) => _ctx.Post(() =>
                    {
                        if (error != null || ad == null)
                        {
                            _ctx.Listener.OnAdLoadFailed(format, error?.GetMessage() ?? "null ad");
                            return;
                        }

                        _rewarded?.Destroy();
                        _rewarded = ad;
                        ad.OnAdPaid += v => _ctx.Post(() => ReportRevenue(v, format, ad.GetResponseInfo(), unitId));
                        _ctx.Listener.OnAdLoaded(format);
                    }));
                    break;

                case AdFormat.Interstitial:
                    InterstitialAd.Load(unitId, new AdRequest(), (ad, error) => _ctx.Post(() =>
                    {
                        if (error != null || ad == null)
                        {
                            _ctx.Listener.OnAdLoadFailed(format, error?.GetMessage() ?? "null ad");
                            return;
                        }

                        _interstitial?.Destroy();
                        _interstitial = ad;
                        ad.OnAdPaid += v => _ctx.Post(() => ReportRevenue(v, format, ad.GetResponseInfo(), unitId));
                        _ctx.Listener.OnAdLoaded(format);
                    }));
                    break;

                default:
                    _ctx.Listener.OnAdLoadFailed(format, "use ShowBanner for banners");
                    break;
            }
        }

        public bool IsReady(AdFormat format)
        {
            switch (format)
            {
                case AdFormat.Rewarded: return _rewarded != null && _rewarded.CanShowAd();
                case AdFormat.Interstitial: return _interstitial != null && _interstitial.CanShowAd();
                default: return false;
            }
        }

        // ------------------------------------------------------------------ show

        public void Show(AdFormat format, string placement, Action<AdShowStatus, string> onFinished)
        {
            if (format == AdFormat.Rewarded) ShowRewarded(placement, onFinished);
            else if (format == AdFormat.Interstitial) ShowInterstitial(placement, onFinished);
            else onFinished(AdShowStatus.Failed, "unsupported format");
        }

        void ShowRewarded(string placement, Action<AdShowStatus, string> onFinished)
        {
            _fullscreenPlacement = placement;
            var ad = _rewarded;
            _rewarded = null;
            if (ad == null || !ad.CanShowAd())
            {
                ad?.Destroy();
                onFinished(AdShowStatus.Failed, "rewarded not ready");
                return;
            }

            var earned = false;
            var done = false;

            void Finish(AdShowStatus status, string message)
            {
                if (done) return;
                done = true;
                ad.Destroy();
                onFinished(status, message);
            }

            ad.OnAdFullScreenContentOpened += () => _ctx.Post(() => _ctx.Listener.OnAdOpened(AdFormat.Rewarded, placement));
            ad.OnAdClicked += () => _ctx.Post(() => _ctx.Listener.OnAdClicked(AdFormat.Rewarded, placement));
            ad.OnAdFullScreenContentFailed += e => _ctx.Post(() => Finish(AdShowStatus.Failed, e?.GetMessage()));
            ad.OnAdFullScreenContentClosed += () => _ctx.Post(() =>
            {
                if (earned)
                {
                    Finish(AdShowStatus.Completed, null);
                    return;
                }

                // The reward callback can arrive just after "closed". (Callback thưởng có thể đến sau "đóng".)
                _ctx.Delay(0.5f, () => Finish(earned ? AdShowStatus.Completed : AdShowStatus.Cancelled, null));
            });

            if (_ssvUserId != null || _ssvCustomData != null)
            {
                ad.SetServerSideVerificationOptions(new ServerSideVerificationOptions
                {
                    UserId = _ssvUserId ?? string.Empty,
                    CustomData = _ssvCustomData ?? string.Empty
                });
            }

            _ssvCustomData = null; // custom data is per show (dữ liệu tuỳ chỉnh chỉ dùng cho 1 lần hiển thị)

            ad.Show(reward => _ctx.Post(() =>
            {
                earned = true;
                if (reward != null)
                    _ctx.Listener.OnAdRewarded(AdFormat.Rewarded, new AdReward(reward.Type, reward.Amount));
            }));
        }

        void ShowInterstitial(string placement, Action<AdShowStatus, string> onFinished)
        {
            _fullscreenPlacement = placement;
            var ad = _interstitial;
            _interstitial = null;
            if (ad == null || !ad.CanShowAd())
            {
                ad?.Destroy();
                onFinished(AdShowStatus.Failed, "interstitial not ready");
                return;
            }

            var done = false;

            void Finish(AdShowStatus status, string message)
            {
                if (done) return;
                done = true;
                ad.Destroy();
                onFinished(status, message);
            }

            ad.OnAdFullScreenContentOpened += () => _ctx.Post(() => _ctx.Listener.OnAdOpened(AdFormat.Interstitial, placement));
            ad.OnAdClicked += () => _ctx.Post(() => _ctx.Listener.OnAdClicked(AdFormat.Interstitial, placement));
            ad.OnAdFullScreenContentFailed += e => _ctx.Post(() => Finish(AdShowStatus.Failed, e?.GetMessage()));
            ad.OnAdFullScreenContentClosed += () => _ctx.Post(() => Finish(AdShowStatus.Completed, null));
            ad.Show();
        }

        // ------------------------------------------------------------------ banner

        public void ShowBanner(BannerPosition position, string placement)
        {
            if (_banner != null && _bannerPosition == position)
            {
                _banner.Show();
                return;
            }

            DestroyBanner();

            var unitId = UnitId(AdFormat.Banner);
            if (string.IsNullOrEmpty(unitId))
            {
                _ctx.Warn("AdMob banner ad unit id is empty — banner is off.");
                return;
            }

            _bannerPosition = position;
            _bannerPlacement = placement;

            var size = _ctx.Config.adaptiveBanner
                ? AdSize.GetCurrentOrientationAnchoredAdaptiveBannerAdSizeWithWidth(AdSize.FullWidth)
                : AdSize.Banner;
            var banner = new BannerView(unitId, size, position == BannerPosition.Top ? AdPosition.Top : AdPosition.Bottom);
            _banner = banner;

            banner.OnBannerAdLoaded += () => _ctx.Post(() =>
            {
                if (_banner == banner) _ctx.Listener.OnAdLoaded(AdFormat.Banner);
            });
            banner.OnBannerAdLoadFailed += e => _ctx.Post(() =>
            {
                if (_banner == banner) _ctx.Listener.OnAdLoadFailed(AdFormat.Banner, e?.GetMessage());
            });
            banner.OnAdClicked += () => _ctx.Post(() => _ctx.Listener.OnAdClicked(AdFormat.Banner, _bannerPlacement));
            banner.OnAdPaid += v => _ctx.Post(() => ReportRevenue(v, AdFormat.Banner, banner.GetResponseInfo(), unitId));
            banner.LoadAd(new AdRequest());
        }

        public void HideBanner() => _banner?.Hide();

        public void DestroyBanner()
        {
            _banner?.Destroy();
            _banner = null;
        }

        // ------------------------------------------------------------------ native overlay (quảng cáo gốc)

        public void ShowNativeOverlay(NativeOverlayOptions options, string placement)
        {
            _nativeOptions = options ?? new NativeOverlayOptions();
            _nativePlacement = placement;

            if (_native != null)
            {
                RenderNative();
                return;
            }

            if (_nativeLoading) return; // rendered with the latest options when loaded (vẽ khi tải xong)

            var unitId = UnitId(AdFormat.Native);
            if (string.IsNullOrEmpty(unitId))
            {
                _ctx.Warn("AdMob native ad unit id is empty — native overlay is off.");
                return;
            }

            _nativeLoading = true;
            NativeOverlayAd.Load(unitId, new AdRequest(), new NativeAdOptions(), (ad, error) => _ctx.Post(() =>
            {
                _nativeLoading = false;
                if (error != null || ad == null)
                {
                    _ctx.Listener.OnAdLoadFailed(AdFormat.Native, error?.GetMessage() ?? "null ad");
                    return;
                }

                _native = ad;
                _nativeRendered = null;
                ad.OnAdClicked += () => _ctx.Post(() => _ctx.Listener.OnAdClicked(AdFormat.Native, _nativePlacement));
                ad.OnAdImpressionRecorded += () => _ctx.Post(() => _ctx.Listener.OnAdOpened(AdFormat.Native, _nativePlacement));
                ad.OnAdPaid += v => _ctx.Post(() => ReportRevenue(v, AdFormat.Native, ad.GetResponseInfo(), unitId));
                RenderNative();
                _ctx.Listener.OnAdLoaded(AdFormat.Native);
            }));
        }

        void RenderNative()
        {
            var o = _nativeOptions;
            if (_nativeRendered != null && o.SameStyleAs(_nativeRendered))
            {
                // Same look: just move it. (Cùng giao diện: chỉ di chuyển.)
                if (o.position == NativeOverlayPosition.Custom)
                {
                    ToDp(o.screenRect, out var x, out var y, out _, out _);
                    _native.SetTemplatePosition(x, y);
                }
                else
                {
                    _native.SetTemplatePosition(ToAdPosition(o.position));
                }
            }
            else
            {
                if (_nativeRendered != null)
                {
                    // A template can be rendered once; reload for a new look. (Mẫu chỉ vẽ một lần; đổi kiểu thì tải lại.)
                    DestroyNativeOverlay();
                    ShowNativeOverlay(o, _nativePlacement);
                    return;
                }

                var style = BuildStyle(o);
                if (o.position == NativeOverlayPosition.Custom)
                {
                    ToDp(o.screenRect, out var x, out var y, out var w, out var h);
                    _native.RenderTemplate(style, new AdSize(w, h), x, y);
                }
                else
                {
                    _native.RenderTemplate(style, ToAdPosition(o.position));
                }

                _nativeRendered = o.Clone();
            }

            _native.Show();
        }

        static NativeTemplateStyle BuildStyle(NativeOverlayOptions o)
        {
            NativeTemplateTextStyle Text(Color text, Color background, NativeTemplateFontStyle font)
            {
                var t = new NativeTemplateTextStyle { TextColor = text, BackgroundColor = background, Style = font };
                if (o.fontSize > 0) t.FontSize = o.fontSize;
                return t;
            }

            return new NativeTemplateStyle
            {
                TemplateId = o.template == NativeTemplate.Small ? NativeTemplateId.Small : NativeTemplateId.Medium,
                MainBackgroundColor = o.backgroundColor,
                PrimaryText = Text(o.primaryTextColor, o.backgroundColor, NativeTemplateFontStyle.Bold),
                SecondaryText = Text(o.secondaryTextColor, o.backgroundColor, NativeTemplateFontStyle.Normal),
                TertiaryText = Text(o.secondaryTextColor, o.backgroundColor, NativeTemplateFontStyle.Normal),
                CallToActionText = Text(o.callToActionTextColor, o.callToActionBackground, NativeTemplateFontStyle.Bold)
            };
        }

        static AdPosition ToAdPosition(NativeOverlayPosition p) =>
            p == NativeOverlayPosition.Top ? AdPosition.Top :
            p == NativeOverlayPosition.Center ? AdPosition.Center : AdPosition.Bottom;

        /// <summary>Unity pixels (bottom-left origin) → AdMob dp (top-left origin). (Đổi pixel Unity sang dp của AdMob.)</summary>
        static void ToDp(Rect r, out int x, out int y, out int w, out int h)
        {
            var scale = MobileAds.Utils.GetDeviceScale();
            if (scale <= 0f) scale = 1f;
            x = Mathf.RoundToInt(r.xMin / scale);
            y = Mathf.RoundToInt((Screen.height - r.yMax) / scale);
            w = Mathf.RoundToInt(r.width / scale);
            h = Mathf.RoundToInt(r.height / scale);
        }

        public void HideNativeOverlay() => _native?.Hide();

        public void DestroyNativeOverlay()
        {
            _native?.Destroy();
            _native = null;
            _nativeRendered = null;
        }

        // ------------------------------------------------------------------ misc

        void ReportRevenue(AdValue value, AdFormat format, ResponseInfo info, string unitId)
        {
            if (value == null) return;
            string network = null;
            try
            {
                network = info?.GetLoadedAdapterResponseInfo()?.AdSourceName;
            }
            catch (Exception)
            {
                // Response info is optional. (Thông tin phản hồi không bắt buộc.)
            }

            var placement = format == AdFormat.Banner ? _bannerPlacement : _fullscreenPlacement;
            _ctx.Listener.OnAdRevenuePaid(new AdRevenue(Id, network ?? "admob", format, placement, unitId,
                value.Value / 1_000_000d, value.CurrencyCode, value.Precision.ToString()));
        }

        public void OpenDebugger()
        {
            MobileAds.OpenAdInspector(error =>
            {
                if (error != null) _ctx?.Post(() => _ctx.Warn($"Ad Inspector: {error.GetMessage()}"));
            });
        }

        public void Dispose()
        {
            _rewarded?.Destroy();
            _interstitial?.Destroy();
            DestroyBanner();
            DestroyNativeOverlay();
            _rewarded = null;
            _interstitial = null;
        }
    }
}
