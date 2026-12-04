using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TNGameAds
{
    /// <summary>
    /// Fake provider for the Unity Editor (and for QA builds if you want). Draws simple overlays so you can
    /// test every flow — reward, cancel, no-fill — without any SDK or internet.
    /// (Provider giả cho Editor: vẽ overlay đơn giản để test mọi luồng mà không cần SDK hay mạng.)
    /// </summary>
    public sealed class MockAdsProvider : IAdsProvider, IServerSideVerificationProvider, INativeOverlayProvider,
        ICustomNativeAdProvider, IDisposable
    {
        /// <summary>Seconds to "load" an ad. (Thời gian giả lập tải.)</summary>
        public static float LoadSeconds = 1f;
        /// <summary>Probability that a load succeeds, 0..1. (Tỉ lệ tải thành công.)</summary>
        public static float FillRate = 1f;
        /// <summary>Seconds before the rewarded "Claim" button appears. (Số giây trước khi được nhận thưởng.)</summary>
        public static float RewardedSeconds = 3f;
        /// <summary>Reward reported when a mock rewarded ad completes. (Phần thưởng giả lập.)</summary>
        public static string RewardType = "coins";
        public static double RewardAmount = 1;
        /// <summary>Returned by LoadNativeAd; edit it to preview your own layout. (Dữ liệu quảng cáo gốc giả lập.)</summary>
        public static NativeAdData SampleNativeAd = new NativeAdData
        {
            id = "mock-native",
            headline = "Mock Native Ad (Quảng cáo gốc giả lập)",
            body = "This is how a native ad looks in your own layout. (Quảng cáo gốc trong giao diện của bạn.)",
            callToAction = "Install (Cài đặt)",
            advertiser = "TNGameAds",
            starRating = 4.5f,
            price = "Free",
            store = "Store"
        };

        AdsProviderContext _ctx;
        bool _rewardedReady;
        bool _interstitialReady;
        MockAdsOverlay _overlay;

        public string Id => AdsProviderIds.Mock;

        public void Initialize(AdsProviderContext context, Action<bool, string> onCompleted)
        {
            _ctx = context;
            _ctx.Log("Mock provider active — ads are simulated. (Đang dùng quảng cáo giả lập.)");
            var go = new GameObject("[TNGameAds Mock]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _overlay = go.AddComponent<MockAdsOverlay>();
            _ctx.Delay(0.2f, () => onCompleted(true, null));
        }

        public void Load(AdFormat format)
        {
            _ctx.Delay(LoadSeconds, () =>
            {
                if (UnityEngine.Random.value > FillRate)
                {
                    _ctx.Listener.OnAdLoadFailed(format, "mock no fill");
                    return;
                }

                if (format == AdFormat.Rewarded) _rewardedReady = true;
                if (format == AdFormat.Interstitial) _interstitialReady = true;
                _ctx.Listener.OnAdLoaded(format);
            });
        }

        public bool IsReady(AdFormat format) =>
            format == AdFormat.Rewarded ? _rewardedReady :
            format == AdFormat.Interstitial && _interstitialReady;

        public void Show(AdFormat format, string placement, Action<AdShowStatus, string> onFinished)
        {
            if (!IsReady(format) || _overlay == null)
            {
                onFinished(AdShowStatus.Failed, "mock not ready");
                return;
            }

            if (format == AdFormat.Rewarded) _rewardedReady = false;
            else _interstitialReady = false;

            _ctx.Listener.OnAdOpened(format, placement);
            _overlay.ShowFullscreen(format, placement, RewardedSeconds, status => _ctx.Post(() =>
            {
                if (format == AdFormat.Rewarded && status == AdShowStatus.Completed)
                    _ctx.Listener.OnAdRewarded(format, new AdReward(RewardType, RewardAmount));
                onFinished(status, "mock");
            }));
        }

        public void ShowBanner(BannerPosition position, string placement)
        {
            if (_overlay == null) return;
            var wasVisible = _overlay.BannerVisible;
            _overlay.ShowBanner(position);
            if (!wasVisible) _ctx.Delay(0.3f, () => _ctx.Listener.OnAdLoaded(AdFormat.Banner));
        }

        public void HideBanner()
        {
            if (_overlay != null) _overlay.HideBanner();
        }

        public void DestroyBanner() => HideBanner();

        // ---- native overlay (quảng cáo gốc overlay)
        public void ShowNativeOverlay(NativeOverlayOptions options, string placement)
        {
            if (_overlay == null) return;
            var wasVisible = _overlay.NativeOptions != null;
            _overlay.NativeOptions = options;
            if (!wasVisible) _ctx.Delay(0.3f, () => _ctx.Listener.OnAdLoaded(AdFormat.Native));
        }

        public void HideNativeOverlay()
        {
            if (_overlay != null) _overlay.NativeOptions = null;
        }

        public void DestroyNativeOverlay() => HideNativeOverlay();

        // ---- custom native (quảng cáo gốc tự thiết kế)
        public void LoadNativeAd(string placement, Action<NativeAdData, string> onCompleted)
        {
            _ctx.Delay(LoadSeconds, () =>
            {
                if (UnityEngine.Random.value > FillRate)
                {
                    onCompleted(null, "mock no fill");
                    return;
                }

                var json = JsonUtility.ToJson(SampleNativeAd);
                onCompleted(JsonUtility.FromJson<NativeAdData>(json), null);
            });
        }

        public void OnNativeImpression(NativeAdData ad) => _ctx?.Log($"Mock native impression: {ad.headline}");
        public void OnNativeClick(NativeAdData ad) => _ctx?.Log($"Mock native click: {ad.headline}");
        public void DestroyNativeAd(NativeAdData ad) { }

        public void SetPrivacy(AdsPrivacy privacy) =>
            _ctx?.Log($"Mock privacy: consent={privacy.HasConsent}, doNotSell={privacy.DoNotSell}, child={privacy.ChildDirected}");

        public void OpenDebugger() => _ctx?.Log("Mock provider has no debugger.");

        public void SetServerSideVerification(string userId, string customData) =>
            _ctx?.Log($"Mock SSV: userId={userId}, customData={customData}");

        public void Dispose()
        {
            if (_overlay != null) UnityEngine.Object.Destroy(_overlay.gameObject);
        }
    }

    /// <summary>IMGUI overlay used by <see cref="MockAdsProvider"/>. (Overlay IMGUI cho quảng cáo giả.)</summary>
    [AddComponentMenu("")]
    internal sealed class MockAdsOverlay : MonoBehaviour
    {
        AdFormat _format;
        string _placement;
        bool _fullscreen;
        double _openedAt;
        float _rewardSeconds;
        Action<AdShowStatus> _onClosed;
        EventSystem _disabledEventSystem;

        BannerPosition _bannerPosition;
        public bool BannerVisible { get; private set; }
        /// <summary>Non-null while the mock native overlay is visible. (Khác null khi overlay giả đang hiện.)</summary>
        public NativeOverlayOptions NativeOptions { get; set; }

        public void ShowFullscreen(AdFormat format, string placement, float rewardSeconds, Action<AdShowStatus> onClosed)
        {
            _format = format;
            _placement = placement;
            _rewardSeconds = rewardSeconds;
            _onClosed = onClosed;
            _openedAt = Time.realtimeSinceStartupAsDouble;
            _fullscreen = true;

            // Block clicks reaching the game UI below. (Chặn click xuyên xuống UI game.)
            var es = EventSystem.current;
            if (es != null && es.enabled)
            {
                es.enabled = false;
                _disabledEventSystem = es;
            }
        }

        public void ShowBanner(BannerPosition position)
        {
            _bannerPosition = position;
            BannerVisible = true;
        }

        public void HideBanner() => BannerVisible = false;

        void Close(AdShowStatus status)
        {
            _fullscreen = false;
            if (_disabledEventSystem != null) _disabledEventSystem.enabled = true;
            _disabledEventSystem = null;
            var cb = _onClosed;
            _onClosed = null;
            cb?.Invoke(status);
        }

        void DrawNative()
        {
            var o = NativeOptions;
            var h = o.template == NativeTemplate.Small ? Screen.height * 0.12f : Screen.height * 0.3f;
            Rect r;
            switch (o.position)
            {
                case NativeOverlayPosition.Custom:
                    r = new Rect(o.screenRect.xMin, Screen.height - o.screenRect.yMax, o.screenRect.width, o.screenRect.height);
                    break;
                case NativeOverlayPosition.Top:
                    r = new Rect(0, 0, Screen.width, h);
                    break;
                case NativeOverlayPosition.Center:
                    r = new Rect(0, (Screen.height - h) / 2f, Screen.width, h);
                    break;
                default:
                    r = new Rect(0, Screen.height - h, Screen.width, h);
                    break;
            }

            var old = GUI.color;
            GUI.color = o.backgroundColor;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
            var style = new GUIStyle(GUI.skin.label) { wordWrap = true, normal = { textColor = o.primaryTextColor } };
            GUI.Label(new Rect(r.x + 10, r.y + 6, r.width - 20, r.height - 50),
                $"[Ad] Mock Native {o.template} (Quảng cáo gốc giả lập)", style);
            GUI.color = o.callToActionBackground;
            var cta = new Rect(r.x + 10, r.yMax - 40, r.width - 20, 32);
            GUI.DrawTexture(cta, Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(cta, "  Install (Cài đặt)", new GUIStyle(GUI.skin.label) { normal = { textColor = o.callToActionTextColor } });
        }

        void OnGUI()
        {
            if (NativeOptions != null && !_fullscreen)
            {
                GUI.matrix = Matrix4x4.identity;
                DrawNative();
            }

            var scale = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var w = Screen.width / scale;
            var h = Screen.height / scale;

            if (BannerVisible && !_fullscreen)
            {
                var rect = _bannerPosition == BannerPosition.Top ? new Rect(0, 0, w, 50) : new Rect(0, h - 50, w, 50);
                GUI.Box(rect, GUIContent.none);
                GUI.Label(new Rect(rect.x + 10, rect.y + 15, w - 20, 25), "TNGameAds — Mock Banner (Banner giả lập)");
            }

            if (!_fullscreen) return;

            GUI.depth = -1000;
            GUI.Box(new Rect(0, 0, w, h), GUIContent.none);
            GUI.Box(new Rect(0, 0, w, h), GUIContent.none);

            var title = _format == AdFormat.Rewarded
                ? "Mock Rewarded Video (Video thưởng giả lập)"
                : "Mock Interstitial (Quảng cáo toàn màn hình giả lập)";
            GUI.Label(new Rect(20, h * 0.3f, w - 40, 30), title);
            GUI.Label(new Rect(20, h * 0.3f + 30, w - 40, 30), $"Placement: {_placement}");

            var bw = Mathf.Min(320f, w - 40f);
            var bx = (w - bw) / 2f;

            if (_format == AdFormat.Rewarded)
            {
                var remain = _rewardSeconds - (Time.realtimeSinceStartupAsDouble - _openedAt);
                if (remain > 0)
                {
                    GUI.Label(new Rect(20, h * 0.5f, w - 40, 30), $"Reward in {remain:0.0}s (Nhận thưởng sau {remain:0.0}s)");
                }
                else if (GUI.Button(new Rect(bx, h * 0.5f, bw, 50), "Claim reward (Nhận thưởng)"))
                {
                    Close(AdShowStatus.Completed);
                    return;
                }

                if (GUI.Button(new Rect(bx, h * 0.5f + 60, bw, 40), "Close early — no reward (Đóng sớm)"))
                    Close(AdShowStatus.Cancelled);
            }
            else if (GUI.Button(new Rect(bx, h * 0.5f, bw, 50), "Close (Đóng)"))
            {
                Close(AdShowStatus.Completed);
            }
        }

        void OnDestroy()
        {
            if (_fullscreen) Close(AdShowStatus.Failed);
        }
    }
}
