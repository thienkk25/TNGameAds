using System;
using System.Collections.Generic;
using System.Linq;

namespace TNGameAds.Tests
{
    /// <summary>Scheduler driven by hand: Post runs immediately, Delay waits for Advance. (Bộ hẹn giờ điều khiển tay.)</summary>
    internal sealed class ManualScheduler : IAdsScheduler
    {
        readonly List<(double at, Action action)> _timers = new List<(double, Action)>();
        public double Now { get; private set; }

        public void Post(Action action) => action();

        public void Delay(float seconds, Action action) => _timers.Add((Now + seconds, action));

        public void Advance(double seconds)
        {
            Now += seconds;
            while (true)
            {
                var due = _timers.Where(t => t.at <= Now).OrderBy(t => t.at).ToList();
                if (due.Count == 0) return;
                foreach (var t in due)
                {
                    _timers.Remove(t);
                    t.action();
                }
            }
        }

        public int PendingTimers => _timers.Count;
    }

    /// <summary>Scriptable fake provider. (Provider giả lập để test.)</summary>
    internal sealed class FakeProvider : IAdsProvider, IServerSideVerificationProvider, IAdFormatSupport,
        INativeOverlayProvider, ICustomNativeAdProvider
    {
        readonly string _id;
        public FakeProvider(string id = "fake") => _id = id;
        public readonly HashSet<AdFormat> Unsupported = new HashSet<AdFormat>();
        public string SsvUserId, SsvCustomData;
        public int SsvCalls;

        public bool InitSucceeds = true;
        public bool HoldInit;
        public int InitCalls;
        public readonly Dictionary<AdFormat, int> LoadCalls = new Dictionary<AdFormat, int>();
        public readonly HashSet<AdFormat> Ready = new HashSet<AdFormat>();
        public Action<AdShowStatus, string> PendingShow;
        public AdFormat? LastShown;
        public bool BannerVisible;
        public int BannerDestroyed;
        public AdsProviderContext Context;
        public AdsPrivacy LastPrivacy;

        public string Id => _id;
        public bool Supports(AdFormat format) => !Unsupported.Contains(format);

        public void SetServerSideVerification(string userId, string customData)
        {
            SsvCalls++;
            SsvUserId = userId;
            SsvCustomData = customData;
        }

        public void Reward(string type, double amount) =>
            Context.Listener.OnAdRewarded(AdFormat.Rewarded, new AdReward(type, amount));

        public void FailBanner() => Context.Listener.OnAdLoadFailed(AdFormat.Banner, "no banner");
        public void LoadBanner() => Context.Listener.OnAdLoaded(AdFormat.Banner);

        public void Initialize(AdsProviderContext context, Action<bool, string> onCompleted)
        {
            Context = context;
            InitCalls++;
            if (HoldInit) return; // simulates an SDK that never answers (SDK không phản hồi)
            onCompleted(InitSucceeds, InitSucceeds ? null : "boom");
        }

        public void Load(AdFormat format)
        {
            LoadCalls.TryGetValue(format, out var n);
            LoadCalls[format] = n + 1;
        }

        public int Loads(AdFormat f) => LoadCalls.TryGetValue(f, out var n) ? n : 0;

        public void CompleteLoad(AdFormat format, bool success = true)
        {
            if (success)
            {
                Ready.Add(format);
                Context.Listener.OnAdLoaded(format);
            }
            else
            {
                Context.Listener.OnAdLoadFailed(format, "no fill");
            }
        }

        public bool IsReady(AdFormat format) => Ready.Contains(format);

        public void Show(AdFormat format, string placement, Action<AdShowStatus, string> onFinished)
        {
            Ready.Remove(format);
            LastShown = format;
            PendingShow = onFinished;
        }

        public void FinishShow(AdShowStatus status)
        {
            var cb = PendingShow;
            PendingShow = null;
            cb(status, null);
        }

        public void ShowBanner(BannerPosition position, string placement) => BannerVisible = true;
        public void HideBanner() => BannerVisible = false;

        public void DestroyBanner()
        {
            BannerVisible = false;
            BannerDestroyed++;
        }

        public void SetPrivacy(AdsPrivacy privacy) => LastPrivacy = privacy;
        public void OpenDebugger() { }

        // ---- native overlay (quảng cáo gốc overlay)
        public NativeOverlayOptions NativeOptions;
        public string NativePlacement;
        public bool NativeVisible;
        public int NativeShowCalls, NativeDestroyed;

        public void ShowNativeOverlay(NativeOverlayOptions options, string placement)
        {
            NativeShowCalls++;
            NativeOptions = options;
            NativePlacement = placement;
            NativeVisible = true;
        }

        public void HideNativeOverlay() => NativeVisible = false;

        public void DestroyNativeOverlay()
        {
            NativeVisible = false;
            NativeDestroyed++;
        }

        public void LoadNativeOverlay() => Context.Listener.OnAdLoaded(AdFormat.Native);
        public void FailNativeOverlay() => Context.Listener.OnAdLoadFailed(AdFormat.Native, "no native");

        // ---- custom native (quảng cáo gốc tự thiết kế)
        public Action<NativeAdData, string> PendingNativeLoad;
        public int NativeLoadCalls;
        public readonly List<NativeAdData> Impressions = new List<NativeAdData>();
        public readonly List<NativeAdData> Clicks = new List<NativeAdData>();
        public readonly List<NativeAdData> DestroyedAds = new List<NativeAdData>();

        public void LoadNativeAd(string placement, Action<NativeAdData, string> onCompleted)
        {
            NativeLoadCalls++;
            PendingNativeLoad = onCompleted;
        }

        public NativeAdData CompleteNativeLoad(string headline = "Ad")
        {
            var data = new NativeAdData
            {
                headline = headline,
                clickUrl = "https://example.com/store",
                impressionTrackingUrls = new List<string> { "https://t.example.com/imp" },
                clickTrackingUrls = new List<string> { "https://t.example.com/click" }
            };
            var cb = PendingNativeLoad;
            PendingNativeLoad = null;
            cb(data, null);
            return data;
        }

        public void FailNativeLoad()
        {
            var cb = PendingNativeLoad;
            PendingNativeLoad = null;
            cb(null, "no fill");
        }

        public void OnNativeImpression(NativeAdData ad) => Impressions.Add(ad);
        public void OnNativeClick(NativeAdData ad) => Clicks.Add(ad);
        public void DestroyNativeAd(NativeAdData ad) => DestroyedAds.Add(ad);
    }

    /// <summary>Provider with only the required interface (no native). (Provider tối thiểu, không có native.)</summary>
    internal sealed class MinimalProvider : IAdsProvider
    {
        public string Id => "minimal";
        public void Initialize(AdsProviderContext context, Action<bool, string> onCompleted) => onCompleted(true, null);
        public void Load(AdFormat format) { }
        public bool IsReady(AdFormat format) => false;
        public void Show(AdFormat format, string placement, Action<AdShowStatus, string> onFinished) =>
            onFinished(AdShowStatus.NotReady, null);
        public void ShowBanner(BannerPosition position, string placement) { }
        public void HideBanner() { }
        public void DestroyBanner() { }
        public void SetPrivacy(AdsPrivacy privacy) { }
        public void OpenDebugger() { }
    }

    internal sealed class CountingPauser : IGamePauser
    {
        public int Paused, Resumed;
        public void Pause() => Paused++;
        public void Resume() => Resumed++;
    }
}
