using TNGameAds;
using UnityEngine;

namespace TNGameAds.Samples
{
    /// <summary>
    /// Zero-setup demo: add this to any GameObject and press Play.
    /// (Demo không cần setup: gắn vào GameObject bất kỳ rồi bấm Play.)
    ///
    /// Shows the 4 things a game usually needs:
    /// 1. Watch video (xem video) to get coins — Rewarded
    /// 2. Interstitial between levels — Interstitial (qua màn)
    /// 3. Banner on / off — Banner (biểu ngữ)
    /// 4. Remove Ads purchase — Ad-Free (không quảng cáo)
    /// </summary>
    public sealed class QuickStartDemo : MonoBehaviour
    {
        int _coins;
        int _level = 1;
        string _status = "Ready (Sẵn sàng)";

        void OnEnable()
        {
            TNAds.OnRewardedAvailabilityChanged += OnRewardedAvailability;
            TNAds.OnAdRevenuePaid += OnRevenue;
        }

        void OnDisable()
        {
            TNAds.OnRewardedAvailabilityChanged -= OnRewardedAvailability;
            TNAds.OnAdRevenuePaid -= OnRevenue;
        }

        // 1. Watch video (xem video) → +100 coins
        public void WatchVideoForCoins()
        {
            TNAds.ShowRewarded("free_coins", result =>
            {
                if (result.IsRewarded)
                {
                    _coins += 100;
                    // result.Reward = amount/type from the ad dashboard, if any (phần thưởng cấu hình trên dashboard)
                    _status = $"+100 coins! (Nhận 100 xu!) SDK reward: {result.Reward}";
                }
                else
                {
                    _status = $"No reward: {result.Status} (Không có thưởng)";
                }
            });
        }

        // 2. Level complete → maybe an interstitial → next level (luôn sang màn tiếp theo)
        public void CompleteLevel()
        {
            TNAds.ShowInterstitial("level_complete", result =>
            {
                // Always called, ad or no ad. (Luôn được gọi, dù có quảng cáo hay không.)
                _level++;
                _status = $"Level {_level} — interstitial: {result.Status}";
            });
        }

        // 3. Banner (biểu ngữ)
        public void ToggleBanner()
        {
            if (TNAds.IsBannerRequested) TNAds.HideBanner();
            else TNAds.ShowBanner(BannerPosition.Bottom);
        }

        // 4. Call this from your IAP success callback. (Gọi trong callback mua IAP thành công.)
        public void BuyRemoveAds()
        {
            TNAds.SetAdFree(true);
            _status = "Ads removed! (Đã xoá quảng cáo!)";
        }

        void OnRewardedAvailability(bool ready) =>
            Debug.Log($"[Demo] Rewarded ready: {ready} (Video thưởng sẵn sàng: {ready})");

        static void OnRevenue(AdRevenue revenue) =>
            // Forward to Firebase / AppsFlyer / Adjust here. (Gửi doanh thu sang analytics tại đây.)
            Debug.Log($"[Demo] Ad revenue {revenue.Value} {revenue.Currency} from {revenue.AdNetwork}");

        void OnGUI()
        {
            var scale = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            GUILayout.BeginArea(new Rect(20, 60, 360, 600));

            GUILayout.Label($"Provider: {TNAds.ProviderId ?? "-"}  |  State: {TNAds.State}");
            GUILayout.Label($"Coins (Xu): {_coins}   Level (Màn): {_level}   Ad-Free: {TNAds.IsAdFree}");
            GUILayout.Label(_status);
            GUILayout.Space(10);

            GUI.enabled = TNAds.IsRewardedReady;
            if (GUILayout.Button("Watch video +100 coins (Xem video +100 xu)", GUILayout.Height(44))) WatchVideoForCoins();
            GUI.enabled = true;

            if (GUILayout.Button("Complete level (Qua màn)", GUILayout.Height(44))) CompleteLevel();
            if (GUILayout.Button("Toggle banner (Bật/tắt banner)", GUILayout.Height(44))) ToggleBanner();
            if (!TNAds.IsAdFree && GUILayout.Button("Remove Ads (Xoá quảng cáo)", GUILayout.Height(44))) BuyRemoveAds();
            if (TNAds.IsAdFree && GUILayout.Button("Reset Ad-Free (test)", GUILayout.Height(30))) TNAds.SetAdFree(false);
            if (GUILayout.Button("Open SDK debugger (Mở công cụ debug)", GUILayout.Height(30))) TNAds.OpenDebugger();

            GUILayout.EndArea();
        }
    }
}
