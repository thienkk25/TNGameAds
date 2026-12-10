// Compiled only when the TNGAMEADS_LEVELPLAY define is set (done automatically by the editor when the
// Unity LevelPlay 9.x SDK is detected). (Chỉ biên dịch khi có define TNGAMEADS_LEVELPLAY.)
using System;
using System.Collections.Generic;
using Unity.Services.LevelPlay;
using UnityEngine;

namespace TNGameAds.Providers
{
    /// <summary>
    /// Adapter for Unity LevelPlay (ironSource mediation) 9.x: Google, Unity Ads, AppLovin, Meta, ...
    /// Uses the per-ad impression / LevelPlayPrivacySettings APIs on 9.7.1+ and the older global ones before.
    /// (Adapter cho Unity LevelPlay 9.x — mediation nhiều mạng quảng cáo.)
    /// </summary>
    public sealed class LevelPlayAdsProvider : IAdsProvider, IMultiAdUnitProvider, IPreloadProvider,
        IServerSideVerificationProvider, IAdFormatSupport, IDisposable
    {
        /// <summary>
        /// Pass TNGameAds placement names to LevelPlay. Enable only if the same placements exist in your
        /// LevelPlay dashboard. (Chỉ bật khi dashboard LevelPlay có placement trùng tên.)
        /// </summary>
        public static bool PassPlacementToSdk = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() =>
            AdsProviderRegistry.Register(AdsProviderIds.LevelPlay, () => new LevelPlayAdsProvider());

        /// <summary>The SDK ad object of one ad unit id. (Đối tượng quảng cáo của một ID.)</summary>
        sealed class FullscreenUnit
        {
            public AdFormat Format;
            public string Id;
            public LevelPlayRewardedAd Rewarded;
            public LevelPlayInterstitialAd Interstitial;
            public bool Loading;

            public bool IsReady => Rewarded?.IsAdReady() ?? Interstitial?.IsAdReady() ?? false;
        }

        /// <summary>One group of ids, see <see cref="AdSlotInfo"/>. (Một nhóm ID.)</summary>
        sealed class FullscreenSlot
        {
            public AdFormat Format;
            public string Name;
            public AdUnitWaterfall Waterfall;
        }

        /// <summary>Banner of one group of ids, on screen or preloaded. (Banner của một nhóm ID.)</summary>
        sealed class BannerUnit
        {
            public string Slot;
            public string Placement;
            public AdUnitWaterfall Load;
            public LevelPlayBannerAd Ad;
            public BannerPosition Position;
            public bool Visible;
            public bool Loaded;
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
                Ad?.DestroyAd();
                EndPreload(false, "destroyed");
            }
        }

        AdsProviderContext _ctx;
        Action<bool, string> _onInit;
        readonly Dictionary<AdFormat, List<AdSlotInfo>> _slotInfos = new Dictionary<AdFormat, List<AdSlotInfo>>();
        readonly List<FullscreenSlot> _slots = new List<FullscreenSlot>();
        readonly List<FullscreenUnit> _units = new List<FullscreenUnit>();
        BannerUnit _banner; // the one on screen (banner đang dùng)
        readonly Dictionary<string, BannerUnit> _preloadedBanners = new Dictionary<string, BannerUnit>();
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

        // ------------------------------------------------------------------ ad units

        public IReadOnlyList<AdSlotInfo> GetSlots(AdFormat format) => SlotInfos(format);

        public string ResolveSlot(AdFormat format, string placement) => AdSlotInfo.Resolve(SlotInfos(format), placement);

        List<AdSlotInfo> SlotInfos(AdFormat format)
        {
            if (_ctx == null) return new List<AdSlotInfo> { new AdSlotInfo("") };
            if (!_slotInfos.TryGetValue(format, out var slots)) _slotInfos[format] = slots = _ctx.Ids.GetSlots(format);
            return slots;
        }

        FullscreenSlot FindSlot(AdFormat format, string name)
        {
            foreach (var s in _slots)
                if (s.Format == format && string.Equals(s.Name, name ?? "", StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }

        FullscreenUnit FindUnit(AdFormat format, string id)
        {
            foreach (var u in _units)
                if (u.Format == format && u.Id == id) return u;
            return null;
        }

        /// <summary>Created on the first load, so ids that are never used cost nothing. (Chỉ tạo khi cần tải.)</summary>
        FullscreenUnit CreateUnit(AdFormat format, string id)
        {
            var unit = new FullscreenUnit { Format = format, Id = id };
            if (format == AdFormat.Rewarded)
            {
                var ad = new LevelPlayRewardedAd(id);
                unit.Rewarded = ad;
                ad.OnAdLoaded += _ => _ctx.Post(() => OnUnitLoaded(unit));
                ad.OnAdLoadFailed += e => _ctx.Post(() => OnUnitFailed(unit, Describe(e)));
                ad.OnAdDisplayed += _ => _ctx.Post(() => _ctx.Listener.OnAdOpened(format, _showPlacement));
                ad.OnAdClicked += _ => _ctx.Post(() => _ctx.Listener.OnAdClicked(format, _showPlacement));
                ad.OnAdDisplayFailed += (_, e) => _ctx.Post(() => FinishShow(format, AdShowStatus.Failed, Describe(e)));
                ad.OnAdRewarded += (_, reward) => _ctx.Post(() =>
                {
                    _earned = true;
                    if (reward != null)
                        _ctx.Listener.OnAdRewarded(format, new AdReward(reward.Name, reward.Amount));
                });
                ad.OnAdClosed += _ => _ctx.Post(OnRewardedClosed);
#if TNGAMEADS_LEVELPLAY_NEW_API
                ad.OnAdImpressionDataReady += HandleImpression;
#endif
            }
            else
            {
                var ad = new LevelPlayInterstitialAd(id);
                unit.Interstitial = ad;
                ad.OnAdLoaded += _ => _ctx.Post(() => OnUnitLoaded(unit));
                ad.OnAdLoadFailed += e => _ctx.Post(() => OnUnitFailed(unit, Describe(e)));
                ad.OnAdDisplayed += _ => _ctx.Post(() => _ctx.Listener.OnAdOpened(format, _showPlacement));
                ad.OnAdClicked += _ => _ctx.Post(() => _ctx.Listener.OnAdClicked(format, _showPlacement));
                ad.OnAdDisplayFailed += (_, e) => _ctx.Post(() => FinishShow(format, AdShowStatus.Failed, Describe(e)));
                ad.OnAdClosed += _ => _ctx.Post(() => FinishShow(format, AdShowStatus.Completed, null));
#if TNGAMEADS_LEVELPLAY_NEW_API
                ad.OnAdImpressionDataReady += HandleImpression;
#endif
            }

            _units.Add(unit);
            return unit;
        }

        // An id used by several slots has one ad object, so every slot waiting for it is told.
        // (Một ID dùng ở nhiều nhóm chỉ có một đối tượng quảng cáo, nên báo cho mọi nhóm đang chờ.)
        void OnUnitLoaded(FullscreenUnit unit)
        {
            unit.Loading = false;
            foreach (var slot in _slots.ToArray())
                if (slot.Format == unit.Format) slot.Waterfall.Loaded(unit.Id);
        }

        void OnUnitFailed(FullscreenUnit unit, string error)
        {
            unit.Loading = false;
            foreach (var slot in _slots.ToArray())
                if (slot.Format == unit.Format) slot.Waterfall.Failed(unit.Id, error);
        }

        // ------------------------------------------------------------------ load / show

        public void Load(AdFormat format) => Load(format, ResolveSlot(format, null));

        public void Load(AdFormat format, string slotName)
        {
            slotName = slotName ?? "";
            var fullscreen = format == AdFormat.Rewarded || format == AdFormat.Interstitial;
            var slot = fullscreen ? FindSlot(format, slotName) : null;
            if (slot == null)
            {
                var ids = _ctx.Ids.GetIds(format, slotName);
                if (!fullscreen || !_initialized || ids.Count == 0)
                {
                    // Missing id: warn once and stay "not ready" instead of retrying forever.
                    // (Thiếu ID: cảnh báo, không retry vô hạn.)
                    _ctx.Warn($"LevelPlay {format} ad unit id is empty — {format} ads are off.");
                    return;
                }

                slot = new FullscreenSlot { Format = format, Name = slotName };
                var target = slot;
                slot.Waterfall = new AdUnitWaterfall(ids, id => LoadUnit(target, id),
                    () => _ctx.ReportLoaded(format, slotName),
                    error => _ctx.ReportLoadFailed(format, slotName, error));
                _slots.Add(slot);
            }

            slot.Waterfall.Load();
        }

        void LoadUnit(FullscreenSlot slot, string id)
        {
            var unit = FindUnit(slot.Format, id) ?? CreateUnit(slot.Format, id);
            if (unit.IsReady)
            {
                slot.Waterfall.Loaded(id);
                return;
            }

            if (unit.Loading) return; // another slot is loading the same id (nhóm khác đang tải cùng ID)
            unit.Loading = true;
            if (unit.Rewarded != null) unit.Rewarded.LoadAd();
            else unit.Interstitial.LoadAd();
        }

        // LevelPlay's Unity SDK has no native ads. (SDK Unity của LevelPlay không có quảng cáo gốc.)
        public bool Supports(AdFormat format) =>
            format != AdFormat.Native && (_ctx == null || _ctx.Ids.HasAny(format));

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

        public bool IsReady(AdFormat format) => IsReady(format, ResolveSlot(format, null));

        public bool IsReady(AdFormat format, string slot) => ReadyUnit(format, slot) != null;

        FullscreenUnit ReadyUnit(AdFormat format, string slotName)
        {
            var slot = FindSlot(format, slotName);
            if (slot == null) return null;
            for (var i = 0; i < slot.Waterfall.Ids.Count; i++)
            {
                var unit = FindUnit(format, slot.Waterfall.Ids[i]);
                if (unit != null && unit.IsReady) return unit;
            }

            return null;
        }

        public void Show(AdFormat format, string placement, Action<AdShowStatus, string> onFinished) =>
            Show(format, ResolveSlot(format, placement), placement, onFinished);

        public void Show(AdFormat format, string slot, string placement, Action<AdShowStatus, string> onFinished)
        {
            var unit = ReadyUnit(format, slot);
            if (unit == null)
            {
                onFinished(AdShowStatus.Failed, $"{format} not ready");
                return;
            }

            _showCallback = onFinished;
            _showFormat = format;
            _showPlacement = placement;
            _earned = false;

            var sdkPlacement = PassPlacementToSdk ? placement : null;
            if (unit.Rewarded != null) unit.Rewarded.ShowAd(sdkPlacement);
            else unit.Interstitial.ShowAd(sdkPlacement);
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

        // ------------------------------------------------------------------ preload (tải sẵn)

        public void Preload(AdFormat format, string slot, Action<bool, string> onCompleted)
        {
            slot = slot ?? "";
            if (format != AdFormat.Banner || _banner != null && _banner.Slot == slot)
            {
                onCompleted(true, null);
                return;
            }

            if (_preloadedBanners.TryGetValue(slot, out var unit))
            {
                if (unit.Loaded) onCompleted(true, null);
                else unit.Preloaded += onCompleted;
                return;
            }

            unit = CreateBanner(slot, _ctx.Config.bannerPosition, slot.Length > 0 ? slot : null);
            if (unit == null) // no id: nothing to load (không có ID: không có gì để tải)
            {
                onCompleted(true, null);
                return;
            }

            unit.Preloaded = onCompleted;
            _preloadedBanners[slot] = unit;
            unit.Load.Load();
        }

        public void ClearPreloaded(AdFormat format)
        {
            if (format != AdFormat.Banner) return;
            var units = new List<BannerUnit>(_preloadedBanners.Values);
            _preloadedBanners.Clear();
            foreach (var unit in units) unit.Destroy();
        }

        BannerUnit TakePreloaded(string slot)
        {
            if (!_preloadedBanners.TryGetValue(slot, out var unit)) return null;
            _preloadedBanners.Remove(slot);
            return unit;
        }

        // ------------------------------------------------------------------ banner

        public void ShowBanner(BannerPosition position, string placement)
        {
            var slot = ResolveSlot(AdFormat.Banner, placement);
            // LevelPlay banners can't be moved. (Banner LevelPlay không đổi vị trí được.)
            if (_banner != null && (_banner.Slot != slot || _banner.Position != position)) DestroyBanner();
            _bannerPlacement = placement;

            if (_banner != null)
            {
                _banner.Visible = true;
                _banner.Ad?.ShowAd();
                return;
            }

            var ready = TakePreloaded(slot);
            if (ready != null && ready.Position != position)
            {
                ready.Destroy();
                ready = null;
            }

            _banner = ready ?? CreateBanner(slot, position, placement);
            if (_banner == null) return;
            _banner.Visible = true;
            if (ready == null)
            {
                _banner.Load.Load();
            }
            else if (ready.Loaded) // else it is shown when loaded (nếu chưa thì hiện khi tải xong)
            {
                ready.Ad.ShowAd();
                _ctx.Post(() => _ctx.Listener.OnAdLoaded(AdFormat.Banner));
            }
        }

        BannerUnit CreateBanner(string slot, BannerPosition position, string placement)
        {
            var ids = _ctx.Ids.GetIdsWithFallback(AdFormat.Banner, slot);
            if (ids.Count == 0)
            {
                _ctx.Warn("LevelPlay banner ad unit id is empty — banner is off.");
                return null;
            }

            var unit = new BannerUnit { Slot = slot, Position = position, Placement = placement };
            unit.Load = new AdUnitWaterfall(ids, id => LoadBanner(unit, id),
                () =>
                {
                    unit.Loaded = true;
                    unit.EndPreload(true, null);
                    if (unit == _banner) _ctx.Listener.OnAdLoaded(AdFormat.Banner);
                },
                error =>
                {
                    if (unit != _banner && TakePreloaded(slot) == unit) unit.EndPreload(false, error);
                    if (unit == _banner) _ctx.Listener.OnAdLoadFailed(AdFormat.Banner, error);
                    else unit.Destroy();
                });
            return unit;
        }

        void LoadBanner(BannerUnit unit, string unitId)
        {
            unit.Ad?.DestroyAd(); // the previous id had no ad (ID trước không có quảng cáo)

            var showOnLoad = unit.Visible;
            var config = new LevelPlayBannerAd.Config.Builder()
                .SetSize(_ctx.Config.adaptiveBanner ? LevelPlayAdSize.CreateAdaptiveAdSize() : LevelPlayAdSize.BANNER)
                .SetPosition(unit.Position == BannerPosition.Top
                    ? LevelPlayBannerPosition.TopCenter
                    : LevelPlayBannerPosition.BottomCenter)
                .SetPlacementName(PassPlacementToSdk ? unit.Placement : null)
                .SetDisplayOnLoad(showOnLoad)
                .SetRespectSafeArea(true)
                .Build();

            var banner = new LevelPlayBannerAd(unitId, config);
            unit.Ad = banner;
            banner.OnAdLoaded += _ => _ctx.Post(() =>
            {
                if (unit.Dead || unit.Ad != banner) return;
                if (!unit.Load.Loaded(unitId))
                {
                    // Not waiting: an automatic refresh. (Không chờ tải: banner tự làm mới.)
                    if (unit == _banner) _ctx.Listener.OnAdLoaded(AdFormat.Banner);
                    return;
                }

                // Shown while it was preloading. (Được gọi hiện khi đang tải sẵn.)
                if (unit.Visible && !showOnLoad) banner.ShowAd();
            });
            banner.OnAdLoadFailed += e => _ctx.Post(() =>
            {
                if (unit.Dead || unit.Ad != banner) return;
                if (!unit.Load.Failed(unitId, Describe(e)) && unit == _banner)
                    _ctx.Listener.OnAdLoadFailed(AdFormat.Banner, Describe(e));
            });
            banner.OnAdClicked += _ => _ctx.Post(() => _ctx.Listener.OnAdClicked(AdFormat.Banner, _bannerPlacement));
#if TNGAMEADS_LEVELPLAY_NEW_API
            banner.OnAdImpressionDataReady += HandleImpression;
#endif
            banner.LoadAd();
        }

        public void HideBanner()
        {
            if (_banner == null) return;
            _banner.Visible = false;
            _banner.Ad?.HideAd();
        }

        public void DestroyBanner()
        {
            var banner = _banner;
            _banner = null;
            banner?.Destroy();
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
            foreach (var unit in _units)
            {
                unit.Rewarded?.DestroyAd();
                unit.Interstitial?.DestroyAd();
            }

            _units.Clear();
            _slots.Clear();
            DestroyBanner();
            ClearPreloaded(AdFormat.Banner);
        }
    }
}
