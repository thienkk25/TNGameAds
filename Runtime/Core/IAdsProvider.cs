using System;
using System.Collections.Generic;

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
    /// A group of ad unit ids of one format: "" = the default ids, otherwise the placement that has its own ids.
    /// (Một nhóm ID của một loại quảng cáo: "" = ID mặc định, còn lại là vị trí có ID riêng.)
    /// </summary>
    public readonly struct AdSlotInfo
    {
        public readonly string Name;
        /// <summary>Own load mode, or null = the one of the format. (Chế độ tải riêng, null = theo loại.)</summary>
        public readonly AdLoadMode? LoadMode;

        /// <summary>What to use when this slot has no ad. (Dùng gì khi nhóm này hết quảng cáo.)</summary>
        public readonly AdFallbackMode Fallback;
        /// <summary>The other slot, for <see cref="AdFallbackMode.Placement"/>. (Nhóm khác, khi dự phòng là Placement.)</summary>
        public readonly string FallbackSlot;

        public AdSlotInfo(string name, AdLoadMode? loadMode = null, AdFallbackMode fallback = AdFallbackMode.Default,
            string fallbackSlot = null)
        {
            Name = name ?? "";
            LoadMode = loadMode;
            Fallback = fallback;
            FallbackSlot = fallbackSlot;
        }

        /// <summary>
        /// Adds a slot once ("" goes first); a known slot only gets the settings it does not have yet.
        /// (Thêm một nhóm, không trùng; nhóm mặc định luôn đứng đầu.)
        /// </summary>
        public static void Add(List<AdSlotInfo> slots, AdSlotInfo slot)
        {
            var name = slot.Name ?? "";
            for (var i = 0; i < slots.Count; i++)
            {
                if (!string.Equals(slots[i].Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                var known = slots[i];
                var other = known.Fallback == AdFallbackMode.Default ? slot : known;
                slots[i] = new AdSlotInfo(known.Name, known.LoadMode ?? slot.LoadMode, other.Fallback, other.FallbackSlot);
                return;
            }

            if (name.Length == 0) slots.Insert(0, slot);
            else slots.Add(slot);
        }

        /// <summary>
        /// Slots to use, in order, when a slot has no ad: its fallback, then the fallback of that one... Loops stop by
        /// themselves; a fallback that does not exist counts as the default.
        /// (Các nhóm dùng thay theo thứ tự khi một nhóm hết quảng cáo. Vòng lặp tự dừng; nhóm không tồn tại coi như mặc định.)
        /// </summary>
        public static List<string> FallbackChain(IReadOnlyList<AdSlotInfo> slots, string name)
        {
            var chain = new List<string>();
            if (slots == null || slots.Count == 0) return chain;
            var current = IndexOf(slots, name);
            var first = current;
            while (current >= 0 && slots[current].Fallback != AdFallbackMode.None)
            {
                var next = slots[current].Fallback == AdFallbackMode.Placement
                    ? Math.Max(0, IndexOf(slots, slots[current].FallbackSlot))
                    : 0;
                var nextName = slots[next].Name ?? "";
                if (next == first || chain.Contains(nextName)) break;
                chain.Add(nextName);
                current = next;
            }

            return chain;
        }

        static int IndexOf(IReadOnlyList<AdSlotInfo> slots, string name)
        {
            for (var i = 0; i < slots.Count; i++)
                if (string.Equals(slots[i].Name ?? "", name ?? "", StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        /// <summary>The slot named like the placement, otherwise the first one. (Nhóm trùng tên vị trí, nếu không thì nhóm đầu.)</summary>
        public static string Resolve(IReadOnlyList<AdSlotInfo> slots, string placement)
        {
            if (slots == null || slots.Count == 0) return "";
            placement = placement?.Trim();
            if (!string.IsNullOrEmpty(placement))
            {
                foreach (var s in slots)
                    if (string.Equals(s.Name, placement, StringComparison.OrdinalIgnoreCase)) return s.Name;
            }

            return slots[0].Name ?? "";
        }
    }

    /// <summary>
    /// Optional: providers that use several ad unit ids per full-screen format. TNAds then loads and shows each slot
    /// (see <see cref="AdSlotInfo"/>) on its own; report results with <see cref="AdsProviderContext.ReportLoaded"/> /
    /// <see cref="AdsProviderContext.ReportLoadFailed"/>. For banners and native ads, pick the ids yourself with
    /// <c>context.Ids.ResolveSlot(format, placement)</c>. Providers without it use one id per format.
    /// (Tuỳ chọn: provider dùng nhiều ID cho mỗi loại quảng cáo toàn màn hình; mỗi nhóm ID được tải và hiện riêng.)
    /// </summary>
    public interface IMultiAdUnitProvider
    {
        /// <summary>Slots that have an id, never empty; usually <c>context.Ids.GetSlots(format)</c>. (Các nhóm ID.)</summary>
        IReadOnlyList<AdSlotInfo> GetSlots(AdFormat format);

        /// <summary>Slot used by a placement (null = default). (Nhóm ID của một vị trí.)</summary>
        string ResolveSlot(AdFormat format, string placement);

        void Load(AdFormat format, string slot);
        bool IsReady(AdFormat format, string slot);
        void Show(AdFormat format, string slot, string placement, Action<AdShowStatus, string> onFinished);
    }

    /// <summary>Load results per slot, see <see cref="IMultiAdUnitProvider"/>. (Kết quả tải theo từng nhóm ID.)</summary>
    public interface IMultiAdUnitListener : IAdsProviderListener
    {
        void OnAdLoaded(AdFormat format, string slot);
        void OnAdLoadFailed(AdFormat format, string slot, string error);
    }

    /// <summary>
    /// Optional: loads banners / native overlays in advance and keeps them hidden, so ShowBanner / ShowNativeOverlay
    /// with a placement of that slot shows at once. (Tuỳ chọn: tải sẵn banner / native overlay và giữ ẩn để hiện ngay.)
    /// </summary>
    public interface IPreloadProvider
    {
        /// <param name="slot">Ad unit id group, see <see cref="AdSlotInfo"/>. (Nhóm ID.)</param>
        /// <param name="onCompleted">
        /// (true, null) when loaded, already loaded or on screen; otherwise (false, error) and TNAds retries.
        /// Must be called on the main thread. (true khi đã có sẵn; false thì TNAds sẽ thử lại.)
        /// </param>
        void Preload(AdFormat format, string slot, Action<bool, string> onCompleted);

        /// <summary>Destroys what was preloaded and not shown yet. (Huỷ những quảng cáo tải sẵn chưa hiện.)</summary>
        void ClearPreloaded(AdFormat format);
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

        /// <summary>Reports that a slot has loaded (<see cref="IMultiAdUnitProvider"/>). (Báo một nhóm ID đã tải xong.)</summary>
        public void ReportLoaded(AdFormat format, string slot)
        {
            if (Listener is IMultiAdUnitListener multi) multi.OnAdLoaded(format, slot ?? "");
            else Listener.OnAdLoaded(format);
        }

        /// <summary>Reports that every id of a slot failed to load. (Báo mọi ID của nhóm đều tải lỗi.)</summary>
        public void ReportLoadFailed(AdFormat format, string slot, string error)
        {
            if (Listener is IMultiAdUnitListener multi) multi.OnAdLoadFailed(format, slot ?? "", error);
            else Listener.OnAdLoadFailed(format, error);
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
