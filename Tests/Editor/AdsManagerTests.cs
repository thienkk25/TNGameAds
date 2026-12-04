using NUnit.Framework;
using UnityEngine;

namespace TNGameAds.Tests
{
    public sealed class AdsManagerTests
    {
        TNGameAdsConfig _config;
        FakeProvider _provider;
        ManualScheduler _scheduler;
        AdFreeService _adFree;
        CountingPauser _pauser;
        AdsManager _manager;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            _config.verboseLogging = false;
            _config.firstInterstitialDelay = 0;
            _config.interstitialCooldown = 30;
            _provider = new FakeProvider();
            _scheduler = new ManualScheduler();
            _adFree = new AdFreeService(new MemoryAdFreeStorage());
            _pauser = new CountingPauser();
            TNAdsLog.Verbose = false;
        }

        [TearDown]
        public void TearDown()
        {
            _manager?.Dispose();
            Object.DestroyImmediate(_config);
        }

        AdsManager Create(bool init = true)
        {
            _manager = new AdsManager(_config, _provider, _scheduler, _adFree, _pauser);
            if (init) _manager.Initialize();
            return _manager;
        }

        [Test]
        public void Initialize_PreloadsRewardedAndInterstitial()
        {
            Create();
            Assert.AreEqual(AdsInitState.Initialized, _manager.State);
            Assert.AreEqual(1, _provider.Loads(AdFormat.Rewarded));
            Assert.AreEqual(1, _provider.Loads(AdFormat.Interstitial));
        }

        [Test]
        public void Initialize_Failure_RetriesLater()
        {
            _provider.InitSucceeds = false;
            bool? result = null;
            Create(false);
            _manager.Initialize(ok => result = ok);
            Assert.AreEqual(false, result);
            Assert.AreEqual(AdsInitState.Failed, _manager.State);

            _provider.InitSucceeds = true;
            _scheduler.Advance(2);
            Assert.AreEqual(2, _provider.InitCalls);
            Assert.AreEqual(AdsInitState.Initialized, _manager.State);
        }

        [Test]
        public void Rewarded_WatchedToEnd_IsRewarded_AndReloads()
        {
            Create();
            _provider.CompleteLoad(AdFormat.Rewarded);
            Assert.IsTrue(_manager.IsRewardedReady);

            AdResult? result = null;
            _manager.ShowRewarded("double_coins", r => result = r);
            Assert.AreEqual(1, _pauser.Paused);
            Assert.IsNull(result, "callback must wait for the ad to close");

            _provider.FinishShow(AdShowStatus.Completed);
            Assert.IsTrue(result.Value.IsRewarded);
            Assert.AreEqual("double_coins", result.Value.Placement);
            Assert.AreEqual(1, _pauser.Resumed);
            Assert.AreEqual(2, _provider.Loads(AdFormat.Rewarded), "should preload the next ad");
        }

        [Test]
        public void Rewarded_ClosedEarly_IsCancelled()
        {
            Create();
            _provider.CompleteLoad(AdFormat.Rewarded);
            AdResult? result = null;
            _manager.ShowRewarded("x", r => result = r);
            _provider.FinishShow(AdShowStatus.Cancelled);
            Assert.AreEqual(AdShowStatus.Cancelled, result.Value.Status);
            Assert.IsFalse(result.Value.IsRewarded);
        }

        [Test]
        public void Rewarded_NotLoaded_ReturnsNotReady()
        {
            Create();
            AdResult? result = null;
            _manager.ShowRewarded("x", r => result = r);
            Assert.AreEqual(AdShowStatus.NotReady, result.Value.Status);
        }

        [Test]
        public void Show_BeforeInit_ReturnsNotInitialized()
        {
            Create(false);
            AdResult? result = null;
            _manager.ShowInterstitial("x", r => result = r);
            Assert.AreEqual(AdShowStatus.NotInitialized, result.Value.Status);
        }

        [Test]
        public void Interstitial_RespectsCooldown()
        {
            Create();
            _provider.CompleteLoad(AdFormat.Interstitial);
            AdResult? first = null;
            _manager.ShowInterstitial("lvl", r => first = r);
            _provider.FinishShow(AdShowStatus.Completed);
            Assert.AreEqual(AdShowStatus.Completed, first.Value.Status);

            _provider.CompleteLoad(AdFormat.Interstitial);
            AdResult? second = null;
            _manager.ShowInterstitial("lvl", r => second = r);
            Assert.AreEqual(AdShowStatus.BlockedByFrequencyCap, second.Value.Status);

            _scheduler.Advance(31);
            AdResult? third = null;
            _manager.ShowInterstitial("lvl", r => third = r);
            Assert.IsNull(third, "ad is on screen after the cooldown");
            _provider.FinishShow(AdShowStatus.Completed);
            Assert.AreEqual(AdShowStatus.Completed, third.Value.Status);
        }

        [Test]
        public void Interstitial_FirstDelay_BlocksEarlyAds()
        {
            _config.firstInterstitialDelay = 60;
            Create();
            _provider.CompleteLoad(AdFormat.Interstitial);
            AdResult? result = null;
            _manager.ShowInterstitial("lvl", r => result = r);
            Assert.AreEqual(AdShowStatus.BlockedByFrequencyCap, result.Value.Status);
        }

        [Test]
        public void Interstitial_EveryNthRequest()
        {
            _config.interstitialEveryNthRequest = 3;
            _config.interstitialCooldown = 0;
            Create();
            _provider.CompleteLoad(AdFormat.Interstitial);

            AdResult? r1 = null, r2 = null, r3 = null;
            _manager.ShowInterstitial("lvl", r => r1 = r);
            _manager.ShowInterstitial("lvl", r => r2 = r);
            _manager.ShowInterstitial("lvl", r => r3 = r);
            Assert.AreEqual(AdShowStatus.BlockedByFrequencyCap, r1.Value.Status);
            Assert.AreEqual(AdShowStatus.BlockedByFrequencyCap, r2.Value.Status);
            Assert.IsNull(r3, "third request shows the ad");
            _provider.FinishShow(AdShowStatus.Completed);
            Assert.AreEqual(AdShowStatus.Completed, r3.Value.Status);
        }

        [Test]
        public void Rewarded_ResetsInterstitialCooldown()
        {
            Create();
            _provider.CompleteLoad(AdFormat.Rewarded);
            _manager.ShowRewarded("x", _ => { });
            _provider.FinishShow(AdShowStatus.Completed);

            _provider.CompleteLoad(AdFormat.Interstitial);
            AdResult? result = null;
            _manager.ShowInterstitial("lvl", r => result = r);
            Assert.AreEqual(AdShowStatus.BlockedByFrequencyCap, result.Value.Status);
        }

        [Test]
        public void AdFree_BlocksInterstitial_AndDestroysBanner()
        {
            Create();
            _manager.ShowBanner();
            Assert.IsTrue(_provider.BannerVisible);

            _adFree.Set(true);
            Assert.IsFalse(_provider.BannerVisible);
            Assert.AreEqual(1, _provider.BannerDestroyed);

            _provider.CompleteLoad(AdFormat.Interstitial);
            AdResult? result = null;
            _manager.ShowInterstitial("lvl", r => result = r);
            Assert.AreEqual(AdShowStatus.BlockedByAdFree, result.Value.Status);

            _manager.ShowBanner();
            Assert.IsFalse(_provider.BannerVisible, "no banner while ad-free");
        }

        [Test]
        public void AdFree_KeepsRewardedAvailable()
        {
            Create();
            _adFree.Set(true);
            _provider.CompleteLoad(AdFormat.Rewarded);
            AdResult? result = null;
            _manager.ShowRewarded("x", r => result = r);
            _provider.FinishShow(AdShowStatus.Completed);
            Assert.IsTrue(result.Value.IsRewarded);
        }

        [Test]
        public void AdFree_InstantRewardOption()
        {
            _config.adFreeGrantsRewardsInstantly = true;
            Create();
            _adFree.Set(true);
            AdResult? result = null;
            _manager.ShowRewarded("x", r => result = r);
            Assert.IsTrue(result.Value.IsRewarded);
            Assert.IsNull(_provider.LastShown);
        }

        [Test]
        public void Banner_RequestedBeforeInit_ShowsAfterInit()
        {
            Create(false);
            _manager.ShowBanner(BannerPosition.Top);
            Assert.IsFalse(_provider.BannerVisible);
            _manager.Initialize();
            Assert.IsTrue(_provider.BannerVisible);
        }

        [Test]
        public void LoadFailure_RetriesWithBackoff()
        {
            Create();
            _provider.CompleteLoad(AdFormat.Rewarded, false);
            Assert.AreEqual(1, _provider.Loads(AdFormat.Rewarded));
            _scheduler.Advance(1.9);
            Assert.AreEqual(1, _provider.Loads(AdFormat.Rewarded));
            _scheduler.Advance(0.2);
            Assert.AreEqual(2, _provider.Loads(AdFormat.Rewarded));

            _provider.CompleteLoad(AdFormat.Rewarded, false);
            _scheduler.Advance(3.9);
            Assert.AreEqual(2, _provider.Loads(AdFormat.Rewarded), "second retry waits 4s");
            _scheduler.Advance(0.2);
            Assert.AreEqual(3, _provider.Loads(AdFormat.Rewarded));
        }

        [Test]
        public void Busy_WhileAnotherAdIsShowing()
        {
            Create();
            _provider.CompleteLoad(AdFormat.Rewarded);
            _provider.CompleteLoad(AdFormat.Interstitial);
            _manager.ShowRewarded("a", _ => { });
            AdResult? result = null;
            _manager.ShowInterstitial("b", r => result = r);
            Assert.AreEqual(AdShowStatus.Busy, result.Value.Status);
        }

        [Test]
        public void GameCallbackException_DoesNotBreakFlow()
        {
            Create();
            _provider.CompleteLoad(AdFormat.Rewarded);
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            _manager.ShowRewarded("x", _ => throw new System.Exception("game bug"));
            _provider.FinishShow(AdShowStatus.Completed);
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
            Assert.IsFalse(_manager.IsShowingFullscreenAd);
            Assert.AreEqual(1, _pauser.Resumed);
        }

        [Test]
        public void ShowCallback_IsCalledOnlyOnce()
        {
            Create();
            _provider.CompleteLoad(AdFormat.Rewarded);
            var calls = 0;
            _manager.ShowRewarded("x", _ => calls++);
            var cb = _provider.PendingShow;
            cb(AdShowStatus.Completed, null);
            cb(AdShowStatus.Failed, null);
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void RewardedAvailabilityChanged_Fires()
        {
            Create();
            var last = false;
            _manager.RewardedAvailabilityChanged += ready => last = ready;
            _provider.CompleteLoad(AdFormat.Rewarded);
            Assert.IsTrue(last);
            _manager.ShowRewarded("x", _ => { });
            Assert.IsFalse(last);
        }

        [Test]
        public void DisabledFormat_ReturnsDisabled()
        {
            _config.enableInterstitial = false;
            Create();
            Assert.AreEqual(0, _provider.Loads(AdFormat.Interstitial));
            AdResult? result = null;
            _manager.ShowInterstitial("x", r => result = r);
            Assert.AreEqual(AdShowStatus.Disabled, result.Value.Status);
        }
    }

    public sealed class InterstitialPolicyTests
    {
        [Test]
        public void SecondsUntilAllowed_CountsDown()
        {
            double now = 0;
            var policy = new InterstitialPolicy(() => now, 30, 10, 1);
            Assert.AreEqual(10, policy.SecondsUntilAllowed, 0.001);
            now = 10;
            Assert.IsTrue(policy.IsTimeAllowed);
            policy.MarkShown();
            now = 25;
            Assert.AreEqual(15, policy.SecondsUntilAllowed, 0.001);
        }
    }

    public sealed class AdFreeServiceTests
    {
        [Test]
        public void Set_PersistsAndNotifies()
        {
            var storage = new MemoryAdFreeStorage();
            var service = new AdFreeService(storage);
            bool? changed = null;
            service.Changed += v => changed = v;
            service.Set(true);
            Assert.IsTrue(service.IsAdFree);
            Assert.IsTrue(storage.Load());
            Assert.AreEqual(true, changed);
        }

        [Test]
        public void LoadsSavedValue()
        {
            var storage = new MemoryAdFreeStorage();
            storage.Save(true);
            Assert.IsTrue(new AdFreeService(storage).IsAdFree);
        }
    }
}
