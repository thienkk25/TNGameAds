using System;
using System.Collections.Generic;
using System.Linq;

namespace TNGameAds
{
    /// <summary>
    /// Fallback chain ("waterfall") over several providers: loads from the first one, moves to the next when it
    /// has no ad, and shows from the first provider that is ready. TNAds builds it automatically when the config
    /// has fallback providers, e.g. your own house-ads server first, then AdMob.
    /// (Chuỗi dự phòng nhiều provider: tải từ provider đầu, không có quảng cáo thì chuyển sang provider tiếp theo.
    /// TNAds tự tạo khi cấu hình có provider dự phòng — ví dụ server quảng cáo riêng trước, AdMob sau.)
    /// </summary>
    public sealed class CompositeAdsProvider : IAdsProvider, IMultiAdUnitProvider, IPreloadProvider, IServerSideVerificationProvider,
        IPrivacyOptionsProvider, INativeOverlayProvider, ICustomNativeAdProvider, IDisposable
    {
        sealed class Child
        {
            public IAdsProvider Provider;
            public bool Initialized;
            public ChildListener Listener;
        }

        /// <summary>Intercepts load results of one child so the chain can move on. (Chặn kết quả tải của từng provider con.)</summary>
        sealed class ChildListener : IMultiAdUnitListener
        {
            readonly CompositeAdsProvider _owner;
            readonly int _index;

            public ChildListener(CompositeAdsProvider owner, int index)
            {
                _owner = owner;
                _index = index;
            }

            public void OnAdLoaded(AdFormat format) => _owner.OnChildLoaded(_index, format, null);
            public void OnAdLoadFailed(AdFormat format, string error) => _owner.OnChildLoadFailed(_index, format, null, error);
            public void OnAdLoaded(AdFormat format, string slot) => _owner.OnChildLoaded(_index, format, slot);
            public void OnAdLoadFailed(AdFormat format, string slot, string error) =>
                _owner.OnChildLoadFailed(_index, format, slot, error);
            public void OnAdOpened(AdFormat format, string placement) => _owner._listener.OnAdOpened(format, placement);
            public void OnAdClicked(AdFormat format, string placement) => _owner._listener.OnAdClicked(format, placement);
            public void OnAdRevenuePaid(AdRevenue revenue) => _owner._listener.OnAdRevenuePaid(revenue);
            public void OnAdRewarded(AdFormat format, AdReward reward) => _owner._listener.OnAdRewarded(format, reward);
        }

        /// <summary>Where one load is in the chain. (Một lượt tải đang ở đâu trong chuỗi.)</summary>
        sealed class LoadState
        {
            public AdFormat Format;
            public string Slot;
            public bool Loading;
            public int Index;
            public string ChildSlot;
            public readonly List<string> Errors = new List<string>();
        }

        readonly List<Child> _children;
        readonly List<LoadState> _loads = new List<LoadState>();
        readonly Dictionary<AdFormat, List<AdSlotInfo>> _slotCache = new Dictionary<AdFormat, List<AdSlotInfo>>();
        IAdsProviderListener _listener;
        AdsProviderContext _context;
        Action<bool, string> _onInit;
        int _initPending;

        /// <summary>
        /// After the first provider is ready, wait this long for the others before reporting success, so the first
        /// load round can use the whole chain. (Chờ thêm các provider khác sau khi provider đầu tiên sẵn sàng.)
        /// </summary>
        public static float InitGraceSeconds = 3f;

        int _nativeIndex = -1;
        NativeOverlayOptions _nativeOptions;
        string _nativePlacement;
        readonly Dictionary<NativeAdData, Child> _nativeOwners = new Dictionary<NativeAdData, Child>();

        int _bannerIndex = -1;
        BannerPosition _bannerPosition;
        string _bannerPlacement;

        public CompositeAdsProvider(IEnumerable<IAdsProvider> providers)
        {
            _children = (providers ?? Enumerable.Empty<IAdsProvider>())
                .Where(p => p != null)
                .Select(p => new Child { Provider = p })
                .ToList();
            if (_children.Count == 0) throw new ArgumentException("At least one provider is required", nameof(providers));
            Id = string.Join(">", _children.Select(c => c.Provider.Id));
        }

        /// <summary>e.g. "house>admob". (Ví dụ "house>admob".)</summary>
        public string Id { get; }

        public IReadOnlyList<IAdsProvider> Providers => _children.Select(c => c.Provider).ToList();

        // ------------------------------------------------------------------ init

        /// <summary>Succeeds as soon as one provider is ready; the others join when they finish. (Thành công khi có ít nhất 1 provider sẵn sàng.)</summary>
        public void Initialize(AdsProviderContext context, Action<bool, string> onCompleted)
        {
            _context = context;
            _listener = context.Listener;
            _onInit = onCompleted;
            var pending = _children.Where(c => !c.Initialized).ToList();
            _initPending = pending.Count;
            if (_initPending == 0)
            {
                Complete(true, null);
                return;
            }

            var errors = new List<string>();
            for (var i = 0; i < _children.Count; i++)
            {
                var child = _children[i];
                if (child.Initialized) continue;
                child.Listener = child.Listener ?? new ChildListener(this, i);
                var ids = context.Config.FindProfile(child.Provider.Id)?.Current;
                var childContext = new AdsProviderContext(context.Config, ids, child.Listener, context.Scheduler,
                    context.Privacy, context.UserId);
                var done = false;

                void OnChildInit(bool ok, string error)
                {
                    if (done) return;
                    done = true;
                    _initPending--;
                    if (ok)
                    {
                        child.Initialized = true;
                        TNAdsLog.Info($"Fallback chain: '{child.Provider.Id}' ready.");
                        // Don't let one slow SDK block ads forever. (Không để một SDK chậm chặn quảng cáo.)
                        if (_initPending > 0) context.Delay(InitGraceSeconds, () => Complete(true, null));
                    }
                    else
                    {
                        errors.Add($"{child.Provider.Id}: {error}");
                        TNAdsLog.Warn($"Fallback chain: '{child.Provider.Id}' failed to initialize: {error}");
                    }

                    if (_initPending == 0)
                    {
                        var any = _children.Any(c => c.Initialized);
                        Complete(any, any ? null : string.Join("; ", errors));
                    }
                }

                try
                {
                    child.Provider.Initialize(childContext, (ok, error) => context.Post(() => OnChildInit(ok, error)));
                }
                catch (Exception e)
                {
                    TNAdsLog.Exception(e);
                    OnChildInit(false, e.Message);
                }

                _slotCache.Clear(); // this provider knows its ids now (provider này đã biết ID của mình)
            }
        }

        void Complete(bool ok, string error)
        {
            var cb = _onInit;
            _onInit = null;
            cb?.Invoke(ok, error);
        }

        // ------------------------------------------------------------------ load waterfall

        LoadState StateOf(AdFormat format, string slot)
        {
            foreach (var s in _loads)
                if (s.Format == format && string.Equals(s.Slot, slot, StringComparison.OrdinalIgnoreCase)) return s;
            var state = new LoadState { Format = format, Slot = slot };
            _loads.Add(state);
            return state;
        }

        /// <summary>The child's own slot for a slot of the chain. (Nhóm ID tương ứng trong provider con.)</summary>
        static string ChildSlot(Child child, AdFormat format, string slot) =>
            child.Provider is IMultiAdUnitProvider multi ? multi.ResolveSlot(format, slot) ?? "" : "";

        static bool SameSlot(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>Slots of every provider in the chain. (Nhóm ID của mọi provider trong chuỗi.)</summary>
        public IReadOnlyList<AdSlotInfo> GetSlots(AdFormat format)
        {
            if (_slotCache.TryGetValue(format, out var cached)) return cached;
            var slots = new List<AdSlotInfo>();
            foreach (var c in _children)
            {
                if (!Supports(c, format)) continue;
                if (c.Provider is IMultiAdUnitProvider multi)
                    foreach (var slot in multi.GetSlots(format)) AdSlotInfo.Add(slots, slot);
                else
                    AdSlotInfo.Add(slots, new AdSlotInfo(""));
            }

            if (slots.Count == 0) slots.Add(new AdSlotInfo(""));
            _slotCache[format] = slots;
            return slots;
        }

        public string ResolveSlot(AdFormat format, string placement) => AdSlotInfo.Resolve(GetSlots(format), placement);

        public void Load(AdFormat format) => Load(format, ResolveSlot(format, null));

        public void Load(AdFormat format, string slot)
        {
            var state = StateOf(format, slot ?? "");
            state.Index = -1;
            state.Errors.Clear();
            state.Loading = true;
            LoadNext(state);
        }

        void LoadNext(LoadState state)
        {
            var format = state.Format;
            for (var i = state.Index + 1; i < _children.Count; i++)
            {
                var child = _children[i];
                if (!child.Initialized || !Supports(child, format)) continue;
                state.Index = i;
                var childSlot = ChildSlot(child, format, state.Slot);
                state.ChildSlot = childSlot;
                if (SafeIsReady(child, format, childSlot))
                {
                    Loaded(state);
                    return;
                }

                // Two slots of the chain may use the same ad of this provider: request it once.
                // (Hai nhóm có thể dùng chung một quảng cáo của provider này: chỉ tải một lần.)
                if (_loads.Any(o => o != state && o.Loading && o.Format == format && o.Index == i &&
                                    SameSlot(o.ChildSlot, childSlot))) return;

                try
                {
                    if (child.Provider is IMultiAdUnitProvider multi) multi.Load(format, childSlot);
                    else child.Provider.Load(format);
                }
                catch (Exception e)
                {
                    TNAdsLog.Exception(e);
                    OnChildLoadFailed(i, format, childSlot, e.Message);
                }

                return;
            }

            // Every provider failed: let TNAds schedule a retry of the whole chain. (Tất cả đều lỗi: TNAds sẽ thử lại cả chuỗi.)
            state.Loading = false;
            _context.ReportLoadFailed(format, state.Slot,
                state.Errors.Count > 0 ? string.Join("; ", state.Errors) : "no initialized provider");
        }

        void Loaded(LoadState state)
        {
            state.Loading = false;
            _context.ReportLoaded(state.Format, state.Slot);
        }

        List<LoadState> WaitingFor(int index, AdFormat format, string childSlot) =>
            _loads.FindAll(s => s.Loading && s.Format == format && s.Index == index && SameSlot(s.ChildSlot, childSlot));

        // childSlot null: the provider does not say which one. (null: provider không nêu nhóm.)
        void OnChildLoaded(int index, AdFormat format, string childSlot)
        {
            if (format == AdFormat.Banner)
            {
                if (index == _bannerIndex) _listener.OnAdLoaded(format);
                return;
            }

            if (format == AdFormat.Native)
            {
                if (index == _nativeIndex) _listener.OnAdLoaded(format);
                return;
            }

            foreach (var state in WaitingFor(index, format, childSlot ?? ChildSlot(_children[index], format, "")))
                if (state.Loading) Loaded(state);
        }

        void OnChildLoadFailed(int index, AdFormat format, string childSlot, string error)
        {
            if (format == AdFormat.Banner)
            {
                OnBannerFailed(index, error);
                return;
            }

            if (format == AdFormat.Native)
            {
                OnNativeOverlayFailed(index, error);
                return;
            }

            foreach (var state in WaitingFor(index, format, childSlot ?? ChildSlot(_children[index], format, "")))
            {
                state.Errors.Add($"{_children[index].Provider.Id}: {error}");
                TNAdsLog.Info($"Fallback chain: '{_children[index].Provider.Id}' has no {format} ({error}), trying next.");
                LoadNext(state);
            }
        }

        public bool IsReady(AdFormat format) => IsReady(format, ResolveSlot(format, null));

        public bool IsReady(AdFormat format, string slot) => ReadyChild(format, slot) != null;

        Child ReadyChild(AdFormat format, string slot)
        {
            foreach (var c in _children)
                if (c.Initialized && SafeIsReady(c, format, ChildSlot(c, format, slot))) return c;
            return null;
        }

        public void Show(AdFormat format, string placement, Action<AdShowStatus, string> onFinished) =>
            Show(format, ResolveSlot(format, placement), placement, onFinished);

        public void Show(AdFormat format, string slot, string placement, Action<AdShowStatus, string> onFinished)
        {
            var child = ReadyChild(format, slot);
            if (child == null) onFinished(AdShowStatus.Failed, "no provider ready");
            else if (child.Provider is IMultiAdUnitProvider multi)
                multi.Show(format, ChildSlot(child, format, slot), placement, onFinished);
            else child.Provider.Show(format, placement, onFinished);
        }

        static bool Supports(Child child, AdFormat format) =>
            !(child.Provider is IAdFormatSupport support) || support.Supports(format);

        static bool SafeIsReady(Child child, AdFormat format, string childSlot)
        {
            try
            {
                return child.Provider is IMultiAdUnitProvider multi
                    ? multi.IsReady(format, childSlot)
                    : child.Provider.IsReady(format);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
                return false;
            }
        }

        // ------------------------------------------------------------------ preload of banner / native

        /// <summary>
        /// Preloads from the provider that would show the ad: the current one, else the first that can; the next one
        /// when it has no ad. (Tải sẵn từ provider sẽ hiện quảng cáo; không có quảng cáo thì tới provider tiếp theo.)
        /// </summary>
        public void Preload(AdFormat format, string slot, Action<bool, string> onCompleted)
        {
            var current = format == AdFormat.Banner ? _bannerIndex : format == AdFormat.Native ? _nativeIndex : -1;
            PreloadFrom(Math.Max(0, current), format, slot, new List<string>(), onCompleted);
        }

        void PreloadFrom(int start, AdFormat format, string slot, List<string> errors, Action<bool, string> onCompleted)
        {
            for (var i = start; i < _children.Count; i++)
            {
                var child = _children[i];
                var canShow = format == AdFormat.Banner
                    ? child.Initialized && Supports(child, format)
                    : format == AdFormat.Native && CanServeNative<INativeOverlayProvider>(child);
                if (!canShow) continue;

                // It is shown first and loads when shown: nothing to prepare. (Nó được hiện trước và chỉ tải khi hiện.)
                if (!(child.Provider is IPreloadProvider preloader)) break;

                var next = i + 1;
                preloader.Preload(format, ChildSlot(child, format, slot), (ok, error) =>
                {
                    if (ok)
                    {
                        onCompleted(true, null);
                        return;
                    }

                    errors.Add($"{child.Provider.Id}: {error}");
                    PreloadFrom(next, format, slot, errors, onCompleted);
                });
                return;
            }

            onCompleted(errors.Count == 0, errors.Count == 0 ? null : string.Join("; ", errors));
        }

        public void ClearPreloaded(AdFormat format)
        {
            foreach (var c in _children)
                if (c.Initialized && c.Provider is IPreloadProvider preloader) preloader.ClearPreloaded(format);
        }

        // ------------------------------------------------------------------ banner waterfall

        public void ShowBanner(BannerPosition position, string placement)
        {
            _bannerPosition = position;
            _bannerPlacement = placement;
            if (_bannerIndex >= 0)
            {
                _children[_bannerIndex].Provider.ShowBanner(position, placement);
                return;
            }

            ShowBannerFrom(0);
        }

        void ShowBannerFrom(int start)
        {
            for (var i = start; i < _children.Count; i++)
            {
                if (!_children[i].Initialized || !Supports(_children[i], AdFormat.Banner)) continue;
                _bannerIndex = i;
                _children[i].Provider.ShowBanner(_bannerPosition, _bannerPlacement);
                return;
            }

            _bannerIndex = -1;
            _listener.OnAdLoadFailed(AdFormat.Banner, "no provider has a banner");
        }

        void OnBannerFailed(int index, string error)
        {
            if (index != _bannerIndex) return;
            TNAdsLog.Info($"Fallback chain: '{_children[index].Provider.Id}' has no banner ({error}), trying next.");
            _children[index].Provider.DestroyBanner();
            ShowBannerFrom(index + 1);
        }

        public void HideBanner()
        {
            if (_bannerIndex >= 0) _children[_bannerIndex].Provider.HideBanner();
        }

        public void DestroyBanner()
        {
            if (_bannerIndex >= 0) _children[_bannerIndex].Provider.DestroyBanner();
            _bannerIndex = -1;
        }

        // ------------------------------------------------------------------ native overlay waterfall

        bool CanServeNative<T>(Child c) where T : class =>
            c.Initialized && c.Provider is T && Supports(c, AdFormat.Native);

        public void ShowNativeOverlay(NativeOverlayOptions options, string placement)
        {
            _nativeOptions = options;
            _nativePlacement = placement;
            if (_nativeIndex >= 0)
            {
                ((INativeOverlayProvider)_children[_nativeIndex].Provider).ShowNativeOverlay(options, placement);
                return;
            }

            ShowNativeOverlayFrom(0);
        }

        void ShowNativeOverlayFrom(int start)
        {
            for (var i = start; i < _children.Count; i++)
            {
                if (!CanServeNative<INativeOverlayProvider>(_children[i])) continue;
                _nativeIndex = i;
                ((INativeOverlayProvider)_children[i].Provider).ShowNativeOverlay(_nativeOptions, _nativePlacement);
                return;
            }

            _nativeIndex = -1;
            _listener.OnAdLoadFailed(AdFormat.Native, "no provider has a native overlay");
        }

        void OnNativeOverlayFailed(int index, string error)
        {
            if (index != _nativeIndex) return;
            TNAdsLog.Info($"Fallback chain: '{_children[index].Provider.Id}' has no native ad ({error}), trying next.");
            ((INativeOverlayProvider)_children[index].Provider).DestroyNativeOverlay();
            ShowNativeOverlayFrom(index + 1);
        }

        public void HideNativeOverlay()
        {
            if (_nativeIndex >= 0) ((INativeOverlayProvider)_children[_nativeIndex].Provider).HideNativeOverlay();
        }

        public void DestroyNativeOverlay()
        {
            if (_nativeIndex >= 0) ((INativeOverlayProvider)_children[_nativeIndex].Provider).DestroyNativeOverlay();
            _nativeIndex = -1;
        }

        // ------------------------------------------------------------------ custom native waterfall

        public void LoadNativeAd(string placement, Action<NativeAdData, string> onCompleted)
        {
            var errors = new List<string>();

            void TryFrom(int start)
            {
                for (var i = start; i < _children.Count; i++)
                {
                    var child = _children[i];
                    if (!CanServeNative<ICustomNativeAdProvider>(child)) continue;
                    var index = i;
                    var done = false;
                    try
                    {
                        ((ICustomNativeAdProvider)child.Provider).LoadNativeAd(placement, (data, error) =>
                        {
                            if (done) return;
                            done = true;
                            if (data != null)
                            {
                                _nativeOwners[data] = child;
                                onCompleted(data, null);
                                return;
                            }

                            errors.Add($"{child.Provider.Id}: {error}");
                            TryFrom(index + 1);
                        });
                    }
                    catch (Exception e)
                    {
                        TNAdsLog.Exception(e);
                        if (!done)
                        {
                            done = true;
                            errors.Add($"{child.Provider.Id}: {e.Message}");
                            TryFrom(index + 1);
                        }
                    }

                    return;
                }

                onCompleted(null, errors.Count > 0 ? string.Join("; ", errors) : "no provider has custom native ads");
            }

            TryFrom(0);
        }

        /// <summary>The provider that served a custom native ad. (Provider đã cung cấp quảng cáo gốc này.)</summary>
        public IAdsProvider OwnerOf(NativeAdData data) =>
            data != null && _nativeOwners.TryGetValue(data, out var child) ? child.Provider : null;

        ICustomNativeAdProvider CustomOwner(NativeAdData data) => OwnerOf(data) as ICustomNativeAdProvider;

        public void OnNativeImpression(NativeAdData ad) => CustomOwner(ad)?.OnNativeImpression(ad);
        public void OnNativeClick(NativeAdData ad) => CustomOwner(ad)?.OnNativeClick(ad);

        public void DestroyNativeAd(NativeAdData ad)
        {
            CustomOwner(ad)?.DestroyNativeAd(ad);
            if (ad != null) _nativeOwners.Remove(ad);
        }

        // ------------------------------------------------------------------ pass-through

        public void SetPrivacy(AdsPrivacy privacy)
        {
            foreach (var c in _children) c.Provider.SetPrivacy(privacy);
        }

        public void SetServerSideVerification(string userId, string customData)
        {
            foreach (var c in _children)
                if (c.Provider is IServerSideVerificationProvider ssv)
                    ssv.SetServerSideVerification(userId, customData);
        }

        IPrivacyOptionsProvider PrivacyProvider =>
            _children.Select(c => c.Provider).OfType<IPrivacyOptionsProvider>().FirstOrDefault();

        public bool IsPrivacyOptionsRequired => PrivacyProvider?.IsPrivacyOptionsRequired ?? false;

        public void ShowPrivacyOptions(Action<string> onClosed)
        {
            var p = PrivacyProvider;
            if (p != null) p.ShowPrivacyOptions(onClosed);
            else onClosed?.Invoke("Privacy options are not supported by these providers.");
        }

        public void OpenDebugger()
        {
            var child = _children.FirstOrDefault(c => c.Initialized) ?? _children[0];
            child.Provider.OpenDebugger();
        }

        public void Dispose()
        {
            foreach (var c in _children)
                if (c.Provider is IDisposable d)
                    d.Dispose();
        }
    }
}
