using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace TNGameAds.Tests
{
    /// <summary>End-to-end smoke test of TNAds + runner + mock provider. (Kiểm thử đầu-cuối với provider giả.)</summary>
    public sealed class TNAdsMockPlayTests
    {
        [UnityTest]
        public IEnumerator Mock_InitializesAndLoadsAds()
        {
            var config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            config.activeProvider = AdsProviderIds.Mock;
            config.useMockInEditor = true;
            config.verboseLogging = false;
            config.firstInterstitialDelay = 0;
            TNAds.SetAdFreeStorage(new MemoryAdFreeStorage());

            bool? initResult = null;
            TNAds.Initialize(config, ok => initResult = ok);

            var timeout = Time.realtimeSinceStartup + 10f;
            while ((!TNAds.IsRewardedReady || !TNAds.IsInterstitialReady) && Time.realtimeSinceStartup < timeout)
                yield return null;

            Assert.AreEqual(true, initResult);
            Assert.AreEqual(AdsProviderIds.Mock, TNAds.ProviderId);
            Assert.IsTrue(TNAds.IsRewardedReady, "rewarded should load");
            Assert.IsTrue(TNAds.IsInterstitialReady, "interstitial should load");

            // Remote settings after init: runtime copy changes, the original config does not.
            // (Cấu hình từ server sau init: bản sao thay đổi, config gốc giữ nguyên.)
            Assert.IsTrue(TNAds.ApplyRemoteSettings("{\"interstitialCooldown\":99}"));
            Assert.AreEqual(99, TNAds.Config.interstitialCooldown);
            Assert.AreNotEqual(99, config.interstitialCooldown);
            Assert.IsFalse(TNAds.ApplyRemoteSettings("{broken"));

            // Key/value parameters (Firebase Remote Config): per-field keys win over the JSON key.
            // (Tham số key/giá trị: tham số từng trường được ưu tiên hơn tham số JSON.)
            Assert.IsTrue(TNAds.ApplyRemoteValues(new System.Collections.Generic.Dictionary<string, string>
            {
                { "tnads_config", "{\"interstitialCooldown\":5,\"firstInterstitialDelay\":7}" },
                { "tnads_interstitial_cooldown", "11" },
                { "game_level_count", "40" },
            }, "tnads_", "tnads_config"));
            Assert.AreEqual(11, TNAds.Config.interstitialCooldown);
            Assert.AreEqual(7, TNAds.Config.firstInterstitialDelay);

            // The game's own parameter names (tên tham số riêng của game).
            Assert.IsTrue(TNAds.ApplyRemoteValues(new System.Collections.Generic.Dictionary<string, string>
            {
                { "inter_capping_time", "21" },
            }, new[] { new RemoteKeyMapping("inter_capping_time", "interstitialCooldown") }));
            Assert.AreEqual(21, TNAds.Config.interstitialCooldown);

            TNAds.SetUserId("player-1");
            Assert.AreEqual("player-1", TNAds.Manager.UserId);

            TNAds.ShowBanner();
            Assert.IsTrue(TNAds.IsBannerRequested);

            // A. Native overlay (quảng cáo gốc overlay)
            var nativeLoaded = false;
            void OnEvent(AdEventInfo e)
            {
                if (e.Format == AdFormat.Native && e.Type == AdEventType.Loaded) nativeLoaded = true;
            }

            TNAds.OnAdEvent += OnEvent;
            TNAds.ShowNativeOverlay(new NativeOverlayOptions { template = NativeTemplate.Small });
            Assert.IsTrue(TNAds.IsNativeOverlayRequested);
            timeout = Time.realtimeSinceStartup + 5f;
            while (!nativeLoaded && Time.realtimeSinceStartup < timeout) yield return null;
            TNAds.OnAdEvent -= OnEvent;
            Assert.IsTrue(nativeLoaded, "mock native overlay should load");
            TNAds.HideNativeOverlay();
            Assert.IsFalse(TNAds.IsNativeOverlayRequested);

            // B. Custom native (quảng cáo gốc tự thiết kế)
            var oldFill = MockAdsProvider.FillRate;
            MockAdsProvider.FillRate = 1f;
            var task = TNAds.LoadNativeAdAsync("card");
            timeout = Time.realtimeSinceStartup + 5f;
            while (!task.IsCompleted && Time.realtimeSinceStartup < timeout) yield return null;
            MockAdsProvider.FillRate = oldFill;
            Assert.IsTrue(task.IsCompleted, "custom native should answer");
            Assert.IsTrue(task.Result.IsLoaded, task.Result.ToString());
            Assert.AreEqual(MockAdsProvider.SampleNativeAd.headline, task.Result.Ad.Data.headline);
            Assert.AreNotSame(MockAdsProvider.SampleNativeAd, task.Result.Ad.Data, "each load gets its own copy");
            task.Result.Ad.Dispose();

            TNAds.SetAdFree(true);
            Assert.IsFalse(TNAds.IsInterstitialReady, "ad-free blocks interstitials");
            AdResult? result = null;
            TNAds.ShowInterstitial("smoke", r => result = r);
            Assert.AreEqual(AdShowStatus.BlockedByAdFree, result.Value.Status);
        }
    }
}
