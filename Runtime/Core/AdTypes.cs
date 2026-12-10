namespace TNGameAds
{
    /// <summary>Ad formats supported by TNGameAds. (Các loại quảng cáo được hỗ trợ.)</summary>
    public enum AdFormat
    {
        /// <summary>Rewarded video, the player opts in for a reward. (Xem video nhận thưởng.)</summary>
        Rewarded,
        /// <summary>Full-screen ad between game moments. (Quảng cáo toàn màn hình.)</summary>
        Interstitial,
        /// <summary>Small banner anchored to the top or bottom. (Quảng cáo biểu ngữ.)</summary>
        Banner,
        /// <summary>Native ad: template overlay or custom UI. (Quảng cáo gốc: theo mẫu hoặc tự thiết kế.)</summary>
        Native
    }

    /// <summary>Native overlay template size. (Kích thước mẫu quảng cáo gốc.)</summary>
    public enum NativeTemplate
    {
        Small,
        Medium
    }

    /// <summary>Where the native overlay is placed. (Vị trí quảng cáo gốc dạng overlay.)</summary>
    public enum NativeOverlayPosition
    {
        Bottom,
        Top,
        Center,
        /// <summary>Use <see cref="NativeOverlayOptions.screenRect"/> (e.g. from TNNativeAdSpot). (Theo vùng màn hình tuỳ chỉnh.)</summary>
        Custom
    }

    /// <summary>
    /// When a full-screen ad (rewarded / interstitial) is loaded. (Khi nào tải quảng cáo toàn màn hình.)
    /// </summary>
    public enum AdLoadMode
    {
        /// <summary>
        /// Loaded at startup and again after each show: always instant, but ads that are never shown were requested
        /// for nothing. (Tải sẵn khi khởi động và sau mỗi lần hiện: hiện ngay, nhưng có thể tải thừa.)
        /// </summary>
        Preload,
        /// <summary>
        /// Loaded only when you call TNAds.Load or Show, never reloaded by itself: no wasted requests, but the first
        /// show may wait for the load. (Chỉ tải khi gọi TNAds.Load hoặc Show, không tự tải lại: không thừa, nhưng có thể phải chờ.)
        /// </summary>
        OnDemand
    }

    /// <summary>Load mode of one ad unit id. (Chế độ tải của một ID quảng cáo.)</summary>
    public enum AdUnitLoadMode
    {
        /// <summary>Same as its format: rewardedLoadMode / interstitialLoadMode. (Theo loại quảng cáo.)</summary>
        [UnityEngine.InspectorName("As default")]
        FormatDefault,
        /// <summary>See <see cref="AdLoadMode.Preload"/>. (Tải sẵn.)</summary>
        Preload,
        /// <summary>See <see cref="AdLoadMode.OnDemand"/>. (Tải khi cần.)</summary>
        OnDemand
    }

    /// <summary>What a placement uses when its own ids have no ad. (Vị trí dùng gì khi ID riêng hết quảng cáo.)</summary>
    public enum AdFallbackMode
    {
        /// <summary>The default id of the format. (ID mặc định.)</summary>
        Default,
        /// <summary>Nothing: the show fails. (Không dùng gì.)</summary>
        None,
        /// <summary>The ids of another placement, then that one's own fallback. (ID của một vị trí khác.)</summary>
        Placement
    }

    /// <summary>Where the banner is anchored. (Vị trí banner.)</summary>
    public enum BannerPosition
    {
        Bottom,
        Top
    }

    /// <summary>Final outcome of a show request. (Kết quả cuối cùng của một lần hiển thị.)</summary>
    public enum AdShowStatus
    {
        /// <summary>Interstitial was shown and closed. (Đã hiển thị và đóng.)</summary>
        Completed,
        /// <summary>Rewarded ad was watched to the end, give the reward. (Xem hết, được nhận thưởng.)</summary>
        Rewarded,
        /// <summary>Rewarded ad was closed early, no reward. (Đóng sớm, không có thưởng.)</summary>
        Cancelled,
        /// <summary>No ad is loaded yet. (Chưa có quảng cáo sẵn sàng.)</summary>
        NotReady,
        /// <summary>The SDK failed to show the ad. (SDK hiển thị lỗi.)</summary>
        Failed,
        /// <summary>TNAds.Initialize has not finished. (Chưa khởi tạo xong.)</summary>
        NotInitialized,
        /// <summary>The player owns Ad-Free. (Người chơi đã mua gói không quảng cáo.)</summary>
        BlockedByAdFree,
        /// <summary>Interstitial cooldown / frequency cap is active. (Đang trong thời gian giãn cách.)</summary>
        BlockedByFrequencyCap,
        /// <summary>Format is disabled in the config. (Loại quảng cáo đang tắt trong cấu hình.)</summary>
        Disabled,
        /// <summary>Another full-screen ad is already showing. (Đang có quảng cáo khác hiển thị.)</summary>
        Busy
    }

    /// <summary>Lifecycle events for analytics. (Sự kiện vòng đời dùng cho analytics.)</summary>
    public enum AdEventType
    {
        LoadRequested,
        Loaded,
        LoadFailed,
        ShowRequested,
        Opened,
        Clicked,
        Closed,
        Rewarded,
        ShowFailed,
        Blocked
    }

    /// <summary>Lifecycle state of the ads system. (Trạng thái khởi tạo.)</summary>
    public enum AdsInitState
    {
        NotInitialized,
        Initializing,
        Initialized,
        Failed
    }

    /// <summary>Well-known provider ids used in the config. (Mã nhà cung cấp dùng trong cấu hình.)</summary>
    public static class AdsProviderIds
    {
        public const string AdMob = "admob";
        public const string LevelPlay = "levelplay";
        public const string Mock = "mock";
    }
}
