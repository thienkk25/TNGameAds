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
        IMultiAdUnitProvider, IPreloadProvider, IAdFormatSupport, INativeOverlayProvider, IDisposable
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

        /// <summary>Full-screen ad of one group of ids, see <see cref="AdSlotInfo"/>. (Quảng cáo của một nhóm ID.)</summary>
        sealed class FullscreenSlot
        {
            public string Name;
            public AdUnitWaterfall Waterfall;
            public RewardedAd Rewarded;
            public InterstitialAd Interstitial;

            public bool CanShow => Rewarded != null && Rewarded.CanShowAd() || Interstitial != null && Interstitial.CanShowAd();

            public void Destroy()
            {
                Rewarded?.Destroy();
                Interstitial?.Destroy();
                Rewarded = null;
                Interstitial = null;
            }
        }

        // Google's ads expire after one hour. (Quảng cáo của Google hết hạn sau một giờ.)
        const float NativeLifetime = 3300f;

        /// <summary>Banner / native of one group of ids, on screen or preloaded. (Banner / native của một nhóm ID.)</summary>
        abstract class OnScreenUnit
        {
            public string Slot;
            public AdUnitWaterfall Load;
            public bool Dead;
            public Action<bool, string> Preloaded;

            public void EndPreload(bool ok, string error)
            {
                var cb = Preloaded;
                Preloaded = null;
                cb?.Invoke(ok, error);
            }

            public void Destroy()
            {
                if (Dead) return;
                Dead = true;
                Load?.Cancel();
                DestroyAd();
                EndPreload(false, "destroyed");
            }

            protected abstract void DestroyAd();
        }

        sealed class BannerUnit : OnScreenUnit
        {
            public BannerView View;
            public BannerPosition Position;
            public bool Visible;
            public bool Loaded;

            protected override void DestroyAd() => View?.Destroy();
        }

        sealed class NativeUnit : OnScreenUnit
        {
            public NativeOverlayAd Ad;
            public NativeOverlayOptions Rendered;
            public float LoadedAt;

            public bool Expired => Ad != null && Time.realtimeSinceStartup - LoadedAt > NativeLifetime;

            protected override void DestroyAd()
            {
                Ad?.Destroy();
                Ad = null;
            }
        }

        AdsProviderContext _ctx;
        readonly Dictionary<AdFormat, List<AdSlotInfo>> _slotInfos = new Dictionary<AdFormat, List<AdSlotInfo>>();
        readonly Dictionary<AdFormat, List<FullscreenSlot>> _fullscreen = new Dictionary<AdFormat, List<FullscreenSlot>>();
        BannerUnit _banner; // the one on screen (banner đang dùng)
        readonly Dictionary<string, BannerUnit> _preloadedBanners = new Dictionary<string, BannerUnit>();
        string _bannerPlacement;
        string _fullscreenPlacement;
        NativeUnit _native; // the one on screen (native đang dùng)
        readonly Dictionary<string, NativeUnit> _preloadedNatives = new Dictionary<string, NativeUnit>();
        NativeOverlayOptions _nativeOptions;
        string _nativePlacement;
        string _ssvUserId;
        string _ssvCustomData;

        public string Id => AdsProviderIds.AdMob;

        /// <summary>Ids of a slot, in the order to try them. (Các ID của một nhóm, theo thứ tự thử.)</summary>
        IReadOnlyList<string> UnitIds(AdFormat format, string slot) =>
            _ctx.Config.testMode ? new List<string> { TestUnitId(format) } :
            // Full-screen fallbacks are loaded and shown by TNAds. (Dự phòng toàn màn hình do TNAds xử lý.)
            format == AdFormat.Banner || format == AdFormat.Native ? _ctx.Ids.GetIdsWithFallback(format, slot) :
            _ctx.Ids.GetIds(format, slot);

        static string TestUnitId(AdFormat format)
        {
            switch (format)
            {
                case AdFormat.Rewarded: return TestRewarded;
                case AdFormat.Interstitial: return TestInterstitial;
                case AdFormat.Banner: return TestBanner;
                default: return TestNative;
            }
        }

        // ------------------------------------------------------------------ slots (nhóm ID)

        public IReadOnlyList<AdSlotInfo> GetSlots(AdFormat format) => SlotInfos(format);

        public string ResolveSlot(AdFormat format, string placement) => AdSlotInfo.Resolve(SlotInfos(format), placement);

        List<AdSlotInfo> SlotInfos(AdFormat format)
        {
            if (_ctx == null) return new List<AdSlotInfo> { new AdSlotInfo("") };
            if (!_slotInfos.TryGetValue(format, out var slots)) _slotInfos[format] = slots = _ctx.Ids.GetSlots(format);
            return slots;
        }

        FullscreenSlot FindSlot(AdFormat format, string slot)
        {
            if (!_fullscreen.TryGetValue(format, out var list)) return null;
            foreach (var s in list)
                if (string.Equals(s.Name, slot ?? "", StringComparison.OrdinalIgnoreCase)) return s;
            return null;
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

        public bool Supports(AdFormat format) => _ctx == null || _ctx.Config.testMode || _ctx.Ids.HasAny(format);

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

        public void Load(AdFormat format) => Load(format, ResolveSlot(format, null));

        public void Load(AdFormat format, string slotName)
        {
            slotName = slotName ?? "";
            if (format != AdFormat.Rewarded && format != AdFormat.Interstitial)
            {
                _ctx.Listener.OnAdLoadFailed(format, "use ShowBanner for banners");
                return;
            }

            var slot = FindSlot(format, slotName);
            if (slot == null)
            {
                var ids = UnitIds(format, slotName);
                if (ids.Count == 0)
                {
                    // Missing id: warn and stay "not ready" instead of retrying forever. (Thiếu ID: chỉ cảnh báo.)
                    _ctx.Warn($"AdMob {format} ad unit id is empty — {format} ads are off.");
                    return;
                }

                slot = new FullscreenSlot { Name = slotName };
                var target = slot;
                slot.Waterfall = new AdUnitWaterfall(ids, id => LoadUnit(format, target, id),
                    () => _ctx.ReportLoaded(format, slotName),
                    error => _ctx.ReportLoadFailed(format, slotName, error));
                if (!_fullscreen.TryGetValue(format, out var list)) _fullscreen[format] = list = new List<FullscreenSlot>();
                list.Add(slot);
            }

            slot.Waterfall.Load();
        }

        void LoadUnit(AdFormat format, FullscreenSlot slot, string unitId)
        {
            if (format == AdFormat.Rewarded)
            {
                RewardedAd.Load(unitId, new AdRequest(), (ad, error) => _ctx.Post(() =>
                {
                    if (error != null || ad == null)
                    {
                        slot.Waterfall.Failed(unitId, error?.GetMessage() ?? "null ad");
                        return;
                    }

                    slot.Destroy();
                    slot.Rewarded = ad;
                    ad.OnAdPaid += v => _ctx.Post(() => ReportRevenue(v, format, ad.GetResponseInfo(), unitId));
                    slot.Waterfall.Loaded(unitId);
                }));
                return;
            }

            InterstitialAd.Load(unitId, new AdRequest(), (ad, error) => _ctx.Post(() =>
            {
                if (error != null || ad == null)
                {
                    slot.Waterfall.Failed(unitId, error?.GetMessage() ?? "null ad");
                    return;
                }

                slot.Destroy();
                slot.Interstitial = ad;
                ad.OnAdPaid += v => _ctx.Post(() => ReportRevenue(v, format, ad.GetResponseInfo(), unitId));
                slot.Waterfall.Loaded(unitId);
            }));
        }

        public bool IsReady(AdFormat format) => IsReady(format, ResolveSlot(format, null));

        public bool IsReady(AdFormat format, string slot) => FindSlot(format, slot)?.CanShow ?? false;

        // ------------------------------------------------------------------ show

        public void Show(AdFormat format, string placement, Action<AdShowStatus, string> onFinished) =>
            Show(format, ResolveSlot(format, placement), placement, onFinished);

        public void Show(AdFormat format, string slot, string placement, Action<AdShowStatus, string> onFinished)
        {
            if (format == AdFormat.Rewarded) ShowRewarded(FindSlot(format, slot), placement, onFinished);
            else if (format == AdFormat.Interstitial) ShowInterstitial(FindSlot(format, slot), placement, onFinished);
            else onFinished(AdShowStatus.Failed, "unsupported format");
        }

        void ShowRewarded(FullscreenSlot slot, string placement, Action<AdShowStatus, string> onFinished)
        {
            _fullscreenPlacement = placement;
            var ad = slot?.Rewarded;
            if (slot != null) slot.Rewarded = null;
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

        void ShowInterstitial(FullscreenSlot slot, string placement, Action<AdShowStatus, string> onFinished)
        {
            _fullscreenPlacement = placement;
            var ad = slot?.Interstitial;
            if (slot != null) slot.Interstitial = null;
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

        // ------------------------------------------------------------------ preload (tải sẵn)

        public void Preload(AdFormat format, string slot, Action<bool, string> onCompleted)
        {
            slot = slot ?? "";
            if (format == AdFormat.Banner)
            {
                if (_banner != null && _banner.Slot == slot)
                {
                    onCompleted(true, null);
                    return;
                }

                if (_preloadedBanners.TryGetValue(slot, out var banner))
                {
                    if (banner.Loaded) onCompleted(true, null);
                    else banner.Preloaded += onCompleted;
                    return;
                }

                banner = CreateBanner(slot, _ctx.Config.bannerPosition);
                Start(_preloadedBanners, banner, onCompleted);
                return;
            }

            if (format != AdFormat.Native || _native != null && _native.Slot == slot)
            {
                onCompleted(true, null);
                return;
            }

            if (_preloadedNatives.TryGetValue(slot, out var native))
            {
                if (native.Expired)
                {
                    _preloadedNatives.Remove(slot);
                    native.Destroy();
                }
                else
                {
                    if (native.Ad != null) onCompleted(true, null);
                    else native.Preloaded += onCompleted;
                    return;
                }
            }

            Start(_preloadedNatives, CreateNative(slot), onCompleted);
        }

        static void Start<T>(Dictionary<string, T> preloaded, T unit, Action<bool, string> onCompleted) where T : OnScreenUnit
        {
            if (unit == null) // no id: nothing to load (không có ID: không có gì để tải)
            {
                onCompleted(true, null);
                return;
            }

            unit.Preloaded = onCompleted;
            preloaded[unit.Slot] = unit;
            unit.Load.Load();
        }

        public void ClearPreloaded(AdFormat format)
        {
            if (format == AdFormat.Banner) Clear(_preloadedBanners);
            else if (format == AdFormat.Native) Clear(_preloadedNatives);
        }

        static void Clear<T>(Dictionary<string, T> preloaded) where T : OnScreenUnit
        {
            var units = new List<T>(preloaded.Values);
            preloaded.Clear();
            foreach (var unit in units) unit.Destroy();
        }

        static T Take<T>(Dictionary<string, T> preloaded, string slot) where T : OnScreenUnit
        {
            if (!preloaded.TryGetValue(slot, out var unit)) return null;
            preloaded.Remove(slot);
            return unit;
        }

        // ------------------------------------------------------------------ banner

        public void ShowBanner(BannerPosition position, string placement)
        {
            var slot = ResolveSlot(AdFormat.Banner, placement);
            if (_banner != null && _banner.Slot != slot) DestroyBanner(); // another placement with its own ids (vị trí khác có ID riêng)
            _bannerPlacement = placement;

            var isNew = false;
            if (_banner == null)
            {
                _banner = Take(_preloadedBanners, slot);
                if (_banner == null)
                {
                    _banner = CreateBanner(slot, position);
                    isNew = true;
                }
                else if (_banner.Loaded)
                {
                    _ctx.Post(() => _ctx.Listener.OnAdLoaded(AdFormat.Banner));
                }
            }

            var banner = _banner;
            if (banner == null) return;
            banner.Visible = true;
            if (banner.Position != position)
            {
                banner.Position = position;
                banner.View?.SetPosition(ToAdPosition(position));
            }

            if (isNew) banner.Load.Load();
            else banner.View?.Show();
        }

        static AdPosition ToAdPosition(BannerPosition p) => p == BannerPosition.Top ? AdPosition.Top : AdPosition.Bottom;

        BannerUnit CreateBanner(string slot, BannerPosition position)
        {
            var ids = UnitIds(AdFormat.Banner, slot);
            if (ids.Count == 0)
            {
                _ctx.Warn("AdMob banner ad unit id is empty — banner is off.");
                return null;
            }

            var unit = new BannerUnit { Slot = slot, Position = position };
            unit.Load = new AdUnitWaterfall(ids, id => LoadBanner(unit, id),
                () =>
                {
                    unit.Loaded = true;
                    unit.EndPreload(true, null);
                    if (unit == _banner) _ctx.Listener.OnAdLoaded(AdFormat.Banner);
                },
                error =>
                {
                    if (unit != _banner && Take(_preloadedBanners, slot) == unit) unit.EndPreload(false, error);
                    if (unit == _banner) _ctx.Listener.OnAdLoadFailed(AdFormat.Banner, error);
                    else unit.Destroy();
                });
            return unit;
        }

        void LoadBanner(BannerUnit unit, string unitId)
        {
            unit.View?.Destroy(); // the previous id had no ad (ID trước không có quảng cáo)

            var size = _ctx.Config.adaptiveBanner
                ? AdSize.GetCurrentOrientationAnchoredAdaptiveBannerAdSizeWithWidth(AdSize.FullWidth)
                : AdSize.Banner;
            var view = new BannerView(unitId, size, ToAdPosition(unit.Position));
            unit.View = view;

            view.OnBannerAdLoaded += () => _ctx.Post(() =>
            {
                if (unit.Dead || unit.View != view) return;
                if (!unit.Visible) view.Hide();
                // Not waiting: an automatic refresh. (Không chờ tải: banner tự làm mới.)
                if (!unit.Load.Loaded(unitId) && unit == _banner) _ctx.Listener.OnAdLoaded(AdFormat.Banner);
            });
            view.OnBannerAdLoadFailed += e => _ctx.Post(() =>
            {
                if (unit.Dead || unit.View != view) return;
                if (!unit.Load.Failed(unitId, e?.GetMessage()) && unit == _banner)
                    _ctx.Listener.OnAdLoadFailed(AdFormat.Banner, e?.GetMessage());
            });
            view.OnAdClicked += () => _ctx.Post(() => _ctx.Listener.OnAdClicked(AdFormat.Banner, _bannerPlacement));
            view.OnAdPaid += v => _ctx.Post(() => ReportRevenue(v, AdFormat.Banner, view.GetResponseInfo(), unitId));
            if (!unit.Visible) view.Hide(); // a banner shows itself once loaded (banner tự hiện khi tải xong)
            view.LoadAd(new AdRequest());
        }

        public void HideBanner()
        {
            if (_banner == null) return;
            _banner.Visible = false;
            _banner.View?.Hide();
        }

        public void DestroyBanner()
        {
            var banner = _banner;
            _banner = null;
            banner?.Destroy();
        }

        // ------------------------------------------------------------------ native overlay (quảng cáo gốc)

        public void ShowNativeOverlay(NativeOverlayOptions options, string placement)
        {
            var slot = ResolveSlot(AdFormat.Native, placement);
            if (_native != null && _native.Slot != slot) DestroyNativeOverlay(); // another placement with its own ids (vị trí khác có ID riêng)
            _nativeOptions = options ?? new NativeOverlayOptions();
            _nativePlacement = placement;

            if (_native == null)
            {
                var ready = Take(_preloadedNatives, slot);
                if (ready != null && ready.Expired)
                {
                    ready.Destroy();
                    ready = null;
                }

                _native = ready ?? CreateNative(slot);
                if (_native == null) return;
                if (ready == null) _native.Load.Load();
                else if (ready.Ad != null) _ctx.Post(() => _ctx.Listener.OnAdLoaded(AdFormat.Native));
            }

            // Still loading: rendered with the latest options when loaded. (Đang tải: vẽ khi tải xong.)
            if (_native?.Ad != null) RenderNative();
        }

        NativeUnit CreateNative(string slot)
        {
            var ids = UnitIds(AdFormat.Native, slot);
            if (ids.Count == 0)
            {
                _ctx.Warn("AdMob native ad unit id is empty — native overlay is off.");
                return null;
            }

            var unit = new NativeUnit { Slot = slot };
            unit.Load = new AdUnitWaterfall(ids, id => LoadNative(unit, id),
                () =>
                {
                    unit.EndPreload(true, null);
                    if (unit != _native) return;
                    RenderNative();
                    _ctx.Listener.OnAdLoaded(AdFormat.Native);
                },
                error =>
                {
                    if (unit != _native && Take(_preloadedNatives, slot) == unit) unit.EndPreload(false, error);
                    if (unit == _native) _ctx.Listener.OnAdLoadFailed(AdFormat.Native, error);
                    else unit.Destroy();
                });
            return unit;
        }

        void LoadNative(NativeUnit unit, string unitId)
        {
            NativeOverlayAd.Load(unitId, new AdRequest(), new NativeAdOptions(), (ad, error) => _ctx.Post(() =>
            {
                if (unit.Dead)
                {
                    ad?.Destroy(); // destroyed or replaced while loading (đã huỷ hoặc thay thế khi đang tải)
                    return;
                }

                if (error != null || ad == null)
                {
                    unit.Load.Failed(unitId, error?.GetMessage() ?? "null ad");
                    return;
                }

                unit.Ad = ad;
                unit.LoadedAt = Time.realtimeSinceStartup;
                ad.OnAdClicked += () => _ctx.Post(() => _ctx.Listener.OnAdClicked(AdFormat.Native, _nativePlacement));
                ad.OnAdImpressionRecorded += () => _ctx.Post(() => _ctx.Listener.OnAdOpened(AdFormat.Native, _nativePlacement));
                ad.OnAdPaid += v => _ctx.Post(() => ReportRevenue(v, AdFormat.Native, ad.GetResponseInfo(), unitId));
                unit.Load.Loaded(unitId);
            }));
        }

        void RenderNative()
        {
            var o = _nativeOptions;
            if (_native.Rendered != null && o.SameStyleAs(_native.Rendered))
            {
                // Same look: just move it. (Cùng giao diện: chỉ di chuyển.)
                if (o.position == NativeOverlayPosition.Custom)
                {
                    ToDp(o.screenRect, out var x, out var y, out _, out _);
                    _native.Ad.SetTemplatePosition(x, y);
                }
                else
                {
                    _native.Ad.SetTemplatePosition(ToAdPosition(o.position));
                }
            }
            else
            {
                if (_native.Rendered != null)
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
                    _native.Ad.RenderTemplate(style, new AdSize(w, h), x, y);
                }
                else
                {
                    _native.Ad.RenderTemplate(style, ToAdPosition(o.position));
                }

                _native.Rendered = o.Clone();
            }

            _native.Ad.Show();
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

        public void HideNativeOverlay() => _native?.Ad?.Hide();

        public void DestroyNativeOverlay()
        {
            var native = _native;
            _native = null;
            native?.Destroy();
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

            var placement = format == AdFormat.Banner ? _bannerPlacement :
                format == AdFormat.Native ? _nativePlacement : _fullscreenPlacement;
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
            foreach (var list in _fullscreen.Values)
                foreach (var slot in list) slot.Destroy();
            DestroyBanner();
            DestroyNativeOverlay();
            Clear(_preloadedBanners);
            Clear(_preloadedNatives);
        }
    }
}
