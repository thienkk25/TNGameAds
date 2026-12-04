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

            TNAds.ShowBanner();
            Assert.IsTrue(TNAds.IsBannerRequested);

            TNAds.SetAdFree(true);
            Assert.IsFalse(TNAds.IsInterstitialReady, "ad-free blocks interstitials");
            AdResult? result = null;
            TNAds.ShowInterstitial("smoke", r => result = r);
            Assert.AreEqual(AdShowStatus.BlockedByAdFree, result.Value.Status);
        }
    }
}
