using System;

namespace TNGameAds
{
    /// <summary>
    /// The adapter contract. One class per ad SDK (AdMob, LevelPlay, ...). Gameplay code never sees it:
    /// the game talks to <see cref="TNAds"/>, TNAds talks to the active provider.
    /// (Hợp đồng của Adapter. Mỗi SDK một class. Game chỉ gọi TNAds, TNAds gọi provider.)
    ///
    /// Rules for implementers (Quy tắc khi viết adapter):
    /// - Report every callback through <see cref="AdsProviderContext.Post"/> so it lands on the main thread.
    ///   (Mọi callback phải đi qua context.Post để về main thread.)
    /// - Call the show callback exactly once. (Callback Show chỉ gọi đúng một lần.)
    /// - Do not retry loads yourself: report <see cref="IAdsProviderListener.OnAdLoadFailed"/> and TNAds
    ///   schedules the retry with exponential backoff. (Không tự retry, TNAds sẽ tự tải lại.)
    /// </summary>
    public interface IAdsProvider
    {
        /// <summary>Provider id, e.g. "admob". (Mã provider.)</summary>
        string Id { get; }

        /// <summary>Starts the SDK. Call <paramref name="onCompleted"/>(success, error) once. (Khởi động SDK.)</summary>
        void Initialize(AdsProviderContext context, Action<bool, string> onCompleted);

        /// <summary>Starts loading a full-screen ad (Rewarded / Interstitial). (Bắt đầu tải quảng cáo.)</summary>
        void Load(AdFormat format);

        /// <summary>True when a full-screen ad of this format can be shown now. (Đã sẵn sàng hiển thị chưa.)</summary>
        bool IsReady(AdFormat format);

        /// <summary>
        /// Shows a full-screen ad. Report Completed (watched / closed), Cancelled (rewarded closed early)
        /// or Failed. (Hiển thị quảng cáo toàn màn hình và trả kết quả.)
        /// </summary>
        void Show(AdFormat format, string placement, Action<AdShowStatus, string> onFinished);

        /// <summary>Loads (if needed) and displays the banner. (Tải nếu cần và hiện banner.)</summary>
        void ShowBanner(BannerPosition position, string placement);

        /// <summary>Hides the banner but keeps it loaded. (Ẩn banner, vẫn giữ trong bộ nhớ.)</summary>
        void HideBanner();

        /// <summary>Destroys the banner (e.g. after Ad-Free purchase). (Huỷ banner.)</summary>
        void DestroyBanner();

        /// <summary>Applies runtime privacy flags. (Áp dụng cài đặt quyền riêng tư.)</summary>
        void SetPrivacy(AdsPrivacy privacy);

        /// <summary>Opens the SDK debugger / test suite if any. (Mở công cụ debug của SDK.)</summary>
        void OpenDebugger();
    }

    /// <summary>Callbacks a provider reports to TNAds. (Các callback provider báo về cho TNAds.)</summary>
    public interface IAdsProviderListener
    {
        void OnAdLoaded(AdFormat format);
        void OnAdLoadFailed(AdFormat format, string error);
        void OnAdOpened(AdFormat format, string placement);
        void OnAdClicked(AdFormat format, string placement);
        void OnAdRevenuePaid(AdRevenue revenue);

        /// <summary>
        /// Optional: the reward reported by the SDK while a rewarded ad is showing. Still report
        /// Completed in the Show callback. (Tuỳ chọn: báo phần thưởng SDK trả về; vẫn phải báo Completed.)
        /// </summary>
        void OnAdRewarded(AdFormat format, AdReward reward);
    }

    /// <summary>
    /// Optional: tells whether a format is usable (e.g. its ad unit id is filled). The fallback chain skips
    /// providers that cannot serve a format. (Tuỳ chọn: provider có phục vụ được loại quảng cáo này không.)
    /// </summary>
    public interface IAdFormatSupport
    {
        bool Supports(AdFormat format);
    }

    /// <summary>
    /// Optional: providers that support server-side verification (SSV) of rewards. TNAds calls it when the
    /// user id changes and right before every rewarded ad, so your server receives the SDK's signed callback.
    /// (Tuỳ chọn: provider hỗ trợ xác thực phần thưởng phía server — SSV.)
    /// </summary>
    public interface IServerSideVerificationProvider
    {
        /// <param name="userId">Your player id, passed to your SSV callback URL. (ID người chơi.)</param>
        /// <param name="customData">Per-show custom data, may be null. (Dữ liệu tuỳ chỉnh cho lần hiển thị này.)</param>
        void SetServerSideVerification(string userId, string customData);
    }

    /// <summary>
    /// Optional: providers that can show a privacy options form (e.g. AdMob UMP "Privacy settings" button).
    /// (Tuỳ chọn: provider có form tuỳ chỉnh quyền riêng tư.)
    /// </summary>
    public interface IPrivacyOptionsProvider
    {
        bool IsPrivacyOptionsRequired { get; }
        void ShowPrivacyOptions(Action<string> onClosed);
    }

    /// <summary>Runtime privacy flags; null = not set. (Cờ quyền riêng tư lúc chạy; null = chưa đặt.)</summary>
    public sealed class AdsPrivacy
    {
        /// <summary>GDPR consent. (Đồng ý GDPR.)</summary>
        public bool? HasConsent;
        /// <summary>CCPA "Do not sell my data". (Không bán dữ liệu — CCPA.)</summary>
        public bool? DoNotSell;
        /// <summary>COPPA / child-directed. (Dành cho trẻ em.)</summary>
        public bool ChildDirected;
        /// <summary>Under the age of consent. (Dưới tuổi đồng ý.)</summary>
        public bool UnderAgeOfConsent;

        public AdsPrivacy Clone() => (AdsPrivacy)MemberwiseClone();
    }

    /// <summary>Everything a provider needs from TNGameAds. (Mọi thứ provider cần từ TNGameAds.)</summary>
    public sealed class AdsProviderContext
    {
        public TNGameAdsConfig Config { get; }
        /// <summary>Ids of this provider for the current platform. (ID của provider cho nền tảng hiện tại.)</summary>
        public AdUnitIds Ids { get; }
        public IAdsProviderListener Listener { get; }
        public AdsPrivacy Privacy { get; }
        /// <summary>Player id for SSV / server callbacks, set with TNAds.SetUserId. (ID người chơi cho SSV.)</summary>
        public string UserId { get; internal set; }
        readonly IAdsScheduler _scheduler;

        public AdsProviderContext(TNGameAdsConfig config, AdUnitIds ids, IAdsProviderListener listener,
            IAdsScheduler scheduler, AdsPrivacy privacy, string userId = null)
        {
            UserId = userId;
            Config = config;
            Ids = ids ?? new AdUnitIds();
            Listener = listener;
            _scheduler = scheduler;
            Privacy = privacy ?? new AdsPrivacy();
        }

        /// <summary>Runs an action on the Unity main thread (thread-safe). (Chạy trên main thread.)</summary>
        public void Post(Action action) => _scheduler.Post(action);

        /// <summary>Runs an action after a real-time delay on the main thread. (Chạy sau một khoảng thời gian.)</summary>
        public void Delay(float seconds, Action action) => _scheduler.Delay(seconds, action);

        /// <summary>The shared scheduler (used by composite providers). (Bộ hẹn giờ dùng chung.)</summary>
        public IAdsScheduler Scheduler => _scheduler;

        public void Log(string message) => TNAdsLog.Info(message);
        public void Warn(string message) => TNAdsLog.Warn(message);
    }
}
