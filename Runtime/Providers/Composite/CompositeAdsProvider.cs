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
    public sealed class CompositeAdsProvider : IAdsProvider, IServerSideVerificationProvider, IPrivacyOptionsProvider,
        INativeOverlayProvider, ICustomNativeAdProvider, IDisposable
    {
        sealed class Child
        {
            public IAdsProvider Provider;
            public bool Initialized;
            public ChildListener Listener;
        }

        /// <summary>Intercepts load results of one child so the chain can move on. (Chặn kết quả tải của từng provider con.)</summary>
        sealed class ChildListener : IAdsProviderListener
        {
            readonly CompositeAdsProvider _owner;
            readonly int _index;

            public ChildListener(CompositeAdsProvider owner, int index)
            {
                _owner = owner;
                _index = index;
            }

            public void OnAdLoaded(AdFormat format) => _owner.OnChildLoaded(_index, format);
            public void OnAdLoadFailed(AdFormat format, string error) => _owner.OnChildLoadFailed(_index, format, error);
            public void OnAdOpened(AdFormat format, string placement) => _owner._listener.OnAdOpened(format, placement);
            public void OnAdClicked(AdFormat format, string placement) => _owner._listener.OnAdClicked(format, placement);
            public void OnAdRevenuePaid(AdRevenue revenue) => _owner._listener.OnAdRevenuePaid(revenue);
            public void OnAdRewarded(AdFormat format, AdReward reward) => _owner._listener.OnAdRewarded(format, reward);
        }

        readonly List<Child> _children;
        readonly Dictionary<AdFormat, int> _loadIndex = new Dictionary<AdFormat, int>();
        readonly Dictionary<AdFormat, bool> _loading = new Dictionary<AdFormat, bool>();
        readonly Dictionary<AdFormat, List<string>> _errors = new Dictionary<AdFormat, List<string>>();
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
            }
        }

        void Complete(bool ok, string error)
        {
            var cb = _onInit;
            _onInit = null;
            cb?.Invoke(ok, error);
        }

        // ------------------------------------------------------------------ load waterfall

        public void Load(AdFormat format)
        {
            _loadIndex[format] = -1;
            _errors[format] = new List<string>();
            _loading[format] = true;
            LoadNext(format);
        }

        void LoadNext(AdFormat format)
        {
            for (var i = _loadIndex[format] + 1; i < _children.Count; i++)
            {
                var child = _children[i];
                if (!child.Initialized || !Supports(child, format)) continue;
                _loadIndex[format] = i;
                if (SafeIsReady(child, format))
                {
                    OnChildLoaded(i, format);
                    return;
                }

                try
                {
                    child.Provider.Load(format);
                }
                catch (Exception e)
                {
                    TNAdsLog.Exception(e);
                    OnChildLoadFailed(i, format, e.Message);
                }

                return;
            }

            // Every provider failed: let TNAds schedule a retry of the whole chain. (Tất cả đều lỗi: TNAds sẽ thử lại cả chuỗi.)
            _loading[format] = false;
            var errors = _errors.TryGetValue(format, out var list) && list.Count > 0
                ? string.Join("; ", list)
                : "no initialized provider";
            _listener.OnAdLoadFailed(format, errors);
        }

        void OnChildLoaded(int index, AdFormat format)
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

            if (!_loading.TryGetValue(format, out var loading) || !loading || _loadIndex[format] != index) return;
            _loading[format] = false;
            _listener.OnAdLoaded(format);
        }

        void OnChildLoadFailed(int index, AdFormat format, string error)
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

            if (!_loading.TryGetValue(format, out var loading) || !loading || _loadIndex[format] != index) return;
            _errors[format].Add($"{_children[index].Provider.Id}: {error}");
            TNAdsLog.Info($"Fallback chain: '{_children[index].Provider.Id}' has no {format} ({error}), trying next.");
            LoadNext(format);
        }

        public bool IsReady(AdFormat format) => _children.Any(c => c.Initialized && SafeIsReady(c, format));

        public void Show(AdFormat format, string placement, Action<AdShowStatus, string> onFinished)
        {
            var child = _children.FirstOrDefault(c => c.Initialized && SafeIsReady(c, format));
            if (child == null)
            {
                onFinished(AdShowStatus.Failed, "no provider ready");
                return;
            }

            child.Provider.Show(format, placement, onFinished);
        }

        static bool Supports(Child child, AdFormat format) =>
            !(child.Provider is IAdFormatSupport support) || support.Supports(format);

        static bool SafeIsReady(Child child, AdFormat format)
        {
            try
            {
                return child.Provider.IsReady(format);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
                return false;
            }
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
