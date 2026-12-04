using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace TNGameAds
{
    // =====================================================================================================
    // A. Native overlay — the SDK draws a template (Small / Medium) on top of the game (AdMob).
    //    (Quảng cáo gốc dạng overlay — SDK tự vẽ theo mẫu, đè lên game.)
    // =====================================================================================================

    /// <summary>Look and placement of a native overlay. (Giao diện và vị trí của quảng cáo gốc overlay.)</summary>
    [Serializable]
    public sealed class NativeOverlayOptions
    {
        public NativeTemplate template = NativeTemplate.Medium;
        public NativeOverlayPosition position = NativeOverlayPosition.Bottom;

        [Tooltip("Screen rect in pixels (origin bottom-left) for position = Custom. Filled by TNNativeAdSpot. " +
                 "(Vùng màn hình theo pixel, gốc dưới-trái, dùng khi position = Custom.)")]
        public Rect screenRect;

        [Header("Style (Kiểu dáng)")]
        public Color backgroundColor = Color.white;
        public Color primaryTextColor = new Color(0.1f, 0.1f, 0.1f);
        public Color secondaryTextColor = new Color(0.4f, 0.4f, 0.4f);
        public Color callToActionBackground = new Color(0.16f, 0.5f, 0.95f);
        public Color callToActionTextColor = Color.white;
        [Tooltip("0 = SDK default. (0 = mặc định của SDK.)")]
        [Min(0)] public int fontSize;

        public NativeOverlayOptions Clone() => (NativeOverlayOptions)MemberwiseClone();

        /// <summary>Same look (everything except the position). (Cùng giao diện, chỉ khác vị trí.)</summary>
        public bool SameStyleAs(NativeOverlayOptions other) =>
            other != null && template == other.template && backgroundColor == other.backgroundColor &&
            primaryTextColor == other.primaryTextColor && secondaryTextColor == other.secondaryTextColor &&
            callToActionBackground == other.callToActionBackground &&
            callToActionTextColor == other.callToActionTextColor && fontSize == other.fontSize;
    }

    /// <summary>
    /// Optional provider capability: native overlay ads. Report load results with
    /// <see cref="IAdsProviderListener.OnAdLoaded"/> / OnAdLoadFailed using <see cref="AdFormat.Native"/>.
    /// (Tuỳ chọn: provider hỗ trợ quảng cáo gốc dạng overlay.)
    /// </summary>
    public interface INativeOverlayProvider
    {
        /// <summary>Loads if needed, then displays (or moves) the overlay. (Tải nếu cần rồi hiện / di chuyển overlay.)</summary>
        void ShowNativeOverlay(NativeOverlayOptions options, string placement);
        void HideNativeOverlay();
        void DestroyNativeOverlay();
    }

    // =====================================================================================================
    // B. Custom native — the provider returns the ad assets, your game builds the UI (TNNativeAdView).
    //    (Quảng cáo gốc tự thiết kế — provider trả dữ liệu, game tự dựng giao diện.)
    // =====================================================================================================

    /// <summary>
    /// Assets of one custom native ad. Fill it in your own provider (e.g. from your server).
    /// (Dữ liệu của một quảng cáo gốc tự thiết kế — provider của bạn điền, ví dụ lấy từ server.)
    /// </summary>
    [Serializable]
    public sealed class NativeAdData
    {
        public string id;
        public string headline;
        public string body;
        public string callToAction;
        public string advertiser;
        public string iconUrl;
        public string imageUrl;
        /// <summary>0..5, 0 = none. (Số sao, 0 = không có.)</summary>
        public float starRating;
        public string price;
        public string store;
        /// <summary>Opened on click (store page, website...). (Link mở khi bấm.)</summary>
        public string clickUrl;
        /// <summary>Pinged (GET) once when the ad is shown. (Gọi GET một lần khi quảng cáo hiển thị.)</summary>
        public List<string> impressionTrackingUrls = new List<string>();
        /// <summary>Pinged (GET) on each click. (Gọi GET mỗi lần bấm.)</summary>
        public List<string> clickTrackingUrls = new List<string>();

        /// <summary>Provider-private state, never serialized. (Dữ liệu riêng của provider.)</summary>
        [NonSerialized] public object providerState;
    }

    /// <summary>
    /// Optional provider capability: custom native ads (assets only). Typical for your own ad server.
    /// (Tuỳ chọn: provider trả dữ liệu quảng cáo gốc — thường là server quảng cáo của bạn.)
    /// </summary>
    public interface ICustomNativeAdProvider
    {
        /// <summary>Call <paramref name="onCompleted"/>(data, null) or (null, error) once, via ctx.Post. (Gọi đúng 1 lần.)</summary>
        void LoadNativeAd(string placement, Action<NativeAdData, string> onCompleted);
        /// <summary>The ad became visible (tracking URLs are pinged by TNGameAds). (Quảng cáo đã hiển thị.)</summary>
        void OnNativeImpression(NativeAdData ad);
        /// <summary>The ad was clicked (clickUrl is opened by TNGameAds). (Quảng cáo được bấm.)</summary>
        void OnNativeClick(NativeAdData ad);
        void DestroyNativeAd(NativeAdData ad);
    }

    /// <summary>Result of <see cref="TNAds.LoadNativeAd"/>. (Kết quả tải quảng cáo gốc.)</summary>
    public readonly struct NativeAdResult
    {
        /// <summary>Completed = loaded; otherwise why not. (Completed = đã tải; còn lại là lý do không có.)</summary>
        public readonly AdShowStatus Status;
        public readonly TNNativeAd Ad;
        public readonly string Message;

        public NativeAdResult(AdShowStatus status, TNNativeAd ad, string message)
        {
            Status = status;
            Ad = ad;
            Message = message;
        }

        public bool IsLoaded => Status == AdShowStatus.Completed && Ad != null;

        public override string ToString() => IsLoaded ? $"Native loaded: {Ad.Data.headline}" : $"Native {Status} ({Message})";
    }

    /// <summary>
    /// A loaded custom native ad. Show <see cref="Data"/> in your UI, call <see cref="RecordImpression"/> when it is
    /// visible, <see cref="PerformClick"/> on click and <see cref="Dispose"/> when done (TNNativeAdView does all this).
    /// (Một quảng cáo gốc đã tải: hiển thị Data, gọi RecordImpression khi hiện, PerformClick khi bấm, Dispose khi xong.)
    /// </summary>
    public sealed class TNNativeAd : IDisposable
    {
        /// <summary>Sends tracking requests; replace for tests. (Gửi request tracking; có thể thay khi test.)</summary>
        public static Action<string> UrlPinger = DefaultPing;
        /// <summary>Opens the click URL; replace for tests. (Mở link khi bấm.)</summary>
        public static Action<string> UrlOpener = Application.OpenURL;

        readonly ICustomNativeAdProvider _provider;
        readonly Action<AdEventType, string> _emit;

        internal TNNativeAd(NativeAdData data, string placement, string providerId, ICustomNativeAdProvider provider,
            Action<AdEventType, string> emit)
        {
            Data = data;
            Placement = placement;
            ProviderId = providerId;
            _provider = provider;
            _emit = emit;
        }

        public NativeAdData Data { get; }
        public string Placement { get; }
        public string ProviderId { get; }
        public bool ImpressionRecorded { get; private set; }
        public bool IsDisposed { get; private set; }

        /// <summary>Call once when the ad is on screen. Extra calls are ignored. (Gọi khi quảng cáo hiện; gọi thêm sẽ bị bỏ qua.)</summary>
        public void RecordImpression()
        {
            if (ImpressionRecorded || IsDisposed) return;
            ImpressionRecorded = true;
            Ping(Data.impressionTrackingUrls);
            Safe(() => _provider.OnNativeImpression(Data));
            _emit?.Invoke(AdEventType.Opened, null);
        }

        /// <summary>Call when the player taps the ad. (Gọi khi người chơi bấm quảng cáo.)</summary>
        public void PerformClick()
        {
            if (IsDisposed) return;
            if (!ImpressionRecorded) RecordImpression();
            Ping(Data.clickTrackingUrls);
            Safe(() => _provider.OnNativeClick(Data));
            _emit?.Invoke(AdEventType.Clicked, null);
            if (!string.IsNullOrEmpty(Data.clickUrl)) Safe(() => UrlOpener?.Invoke(Data.clickUrl));
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            Safe(() => _provider.DestroyNativeAd(Data));
        }

        static void Ping(List<string> urls)
        {
            if (urls == null) return;
            foreach (var url in urls)
                if (!string.IsNullOrEmpty(url))
                    Safe(() => UrlPinger?.Invoke(url));
        }

        static void DefaultPing(string url)
        {
            var request = UnityWebRequest.Get(url);
            request.SendWebRequest().completed += _ => request.Dispose();
        }

        static void Safe(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }
        }
    }
}
