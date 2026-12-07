using NUnit.Framework;
using UnityEngine;

namespace TNGameAds.Tests
{
    /// <summary>Preload vs OnDemand loading. (Tải sẵn và tải theo nhu cầu.)</summary>
    public sealed class LoadModeTests
    {
        TNGameAdsConfig _config;
        FakeProvider _provider;
        ManualScheduler _scheduler;
        AdFreeService _adFree;
        AdsManager _manager;

        [SetUp]
        public void SetUp()
        {
            TNAdsLog.Verbose = false;
            _config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            _config.verboseLogging = false;
            _config.firstInterstitialDelay = 0;
            _config.interstitialCooldown = 0;
            _config.rewardedLoadMode = AdLoadMode.OnDemand;
            _config.interstitialLoadMode = AdLoadMode.OnDemand;
            _config.rewardedOnDemandWait = 5;
            _config.interstitialOnDemandWait = 0;
            _provider = new FakeProvider();
            _scheduler = new ManualScheduler();
            _adFree = new AdFreeService(new MemoryAdFreeStorage());
        }

        [TearDown]
        public void TearDown()
        {
            _manager?.Dispose();
            Object.DestroyImmediate(_config);
        }

        void Create(bool init = true)
        {
            _manager = new AdsManager(_config, _provider, _scheduler, _adFree);
            if (init) _manager.Initialize();
        }

        [Test]
        public void OnDemand_NothingLoadedAtInit()
        {
            Create();
            Assert.AreEqual(0, _provider.Loads(AdFormat.Rewarded));
            Assert.AreEqual(0, _provider.Loads(AdFormat.Interstitial));
        }

        [Test]
        public void Preload_StillLoadsAtInit_AndAfterShow()
        {
            _config.rewardedLoadMode = AdLoadMode.Preload;
            Create();
            Assert.AreEqual(1, _provider.Loads(AdFormat.Rewarded));
            _provider.CompleteLoad(AdFormat.Rewarded);
            _manager.ShowRewarded("p", _ => { });
            _provider.FinishShow(AdShowStatus.Completed);
            Assert.AreEqual(2, _provider.Loads(AdFormat.Rewarded));
        }

        [Test]
        public void OnDemand_Load_LoadsOnce_AndDoesNotReloadAfterShow()
        {
            Create();
            _manager.Load(AdFormat.Rewarded);
            _manager.Load(AdFormat.Rewarded);
            Assert.AreEqual(1, _provider.Loads(AdFormat.Rewarded));

            _provider.CompleteLoad(AdFormat.Rewarded);
            AdResult? result = null;
            _manager.ShowRewarded("p", r => result = r);
            _provider.FinishShow(AdShowStatus.Completed);

            Assert.AreEqual(AdShowStatus.Rewarded, result?.Status);
            Assert.AreEqual(1, _provider.Loads(AdFormat.Rewarded), "no reload after show (không tự tải lại)");
            _scheduler.Advance(1000);
            Assert.AreEqual(1, _provider.Loads(AdFormat.Rewarded));
        }

        [Test]
        public void OnDemand_LoadBeforeInit_LoadsAtInit()
        {
            Create(false);
            _manager.Load(AdFormat.Interstitial);
            Assert.AreEqual(0, _provider.Loads(AdFormat.Interstitial));
            _manager.Initialize();
            Assert.AreEqual(1, _provider.Loads(AdFormat.Interstitial));
            Assert.AreEqual(0, _provider.Loads(AdFormat.Rewarded));
        }

        [Test]
        public void OnDemand_ShowWaitsForLoad_ThenShows()
        {
            Create();
            AdResult? result = null;
            _manager.ShowRewarded("shop", r => result = r);

            Assert.AreEqual(1, _provider.Loads(AdFormat.Rewarded));
            Assert.IsNull(result);
            Assert.IsTrue(_manager.IsWaitingToShow);

            _provider.CompleteLoad(AdFormat.Rewarded);
            Assert.AreEqual(AdFormat.Rewarded, _provider.LastShown);
            Assert.IsFalse(_manager.IsWaitingToShow);
            _provider.FinishShow(AdShowStatus.Completed);
            Assert.AreEqual(AdShowStatus.Rewarded, result?.Status);
        }

        [Test]
        public void OnDemand_ShowWait_Timeout_ReturnsNotReady_AndLateAdIsKept()
        {
            Create();
            AdResult? result = null;
            _manager.ShowRewarded("shop", r => result = r);
            _scheduler.Advance(5);
            Assert.AreEqual(AdShowStatus.NotReady, result?.Status);
            Assert.IsFalse(_manager.IsWaitingToShow);

            // The ad that arrives late is not shown by itself, it waits for the next tap. (Quảng cáo về muộn chờ lần bấm sau.)
            _provider.CompleteLoad(AdFormat.Rewarded);
            Assert.IsNull(_provider.LastShown);
            Assert.IsTrue(_manager.IsRewardedReady);
        }

        [Test]
        public void OnDemand_ShowWait_LoadFails_ReturnsNotReadyAtOnce()
        {
            Create();
            AdResult? result = null;
            _manager.ShowRewarded("shop", r => result = r);
            _provider.CompleteLoad(AdFormat.Rewarded, false);
            Assert.AreEqual(AdShowStatus.NotReady, result?.Status);
        }

        [Test]
        public void OnDemand_SecondShowWhileWaiting_IsBusy()
        {
            Create();
            _manager.ShowRewarded("a", _ => { });
            AdResult? second = null;
            _manager.ShowInterstitial("b", r => second = r);
            Assert.AreEqual(AdShowStatus.Busy, second?.Status);
        }

        [Test]
        public void OnDemand_ZeroWait_NotReadyAtOnce_ButStartsLoading()
        {
            Create();
            AdResult? result = null;
            _manager.ShowInterstitial("lvl", r => result = r);
            Assert.AreEqual(AdShowStatus.NotReady, result?.Status);
            Assert.AreEqual(1, _provider.Loads(AdFormat.Interstitial));

            _provider.CompleteLoad(AdFormat.Interstitial);
            _manager.ShowInterstitial("lvl", r => result = r);
            Assert.AreEqual(AdFormat.Interstitial, _provider.LastShown);
        }

        [Test]
        public void OnDemand_StopsRetrying_AfterLimit()
        {
            Create();
            _manager.Load(AdFormat.Rewarded);
            for (var i = 0; i < 10; i++)
            {
                _provider.CompleteLoad(AdFormat.Rewarded, false);
                _scheduler.Advance(100);
            }

            Assert.AreEqual(4, _provider.Loads(AdFormat.Rewarded), "1 load + 3 retries (1 lần tải + 3 lần thử lại)");
            Assert.AreEqual(0, _scheduler.PendingTimers);

            _manager.Load(AdFormat.Rewarded);
            Assert.AreEqual(5, _provider.Loads(AdFormat.Rewarded), "a new Load starts again (Load mới thì tải lại)");
        }

        [Test]
        public void OnDemand_ExplicitLoad_SkipsPendingBackoff()
        {
            Create();
            _manager.Load(AdFormat.Rewarded);
            _provider.CompleteLoad(AdFormat.Rewarded, false);
            Assert.AreEqual(1, _provider.Loads(AdFormat.Rewarded));

            _manager.Load(AdFormat.Rewarded); // player opened the shop again (mở lại shop)
            Assert.AreEqual(2, _provider.Loads(AdFormat.Rewarded));

            _scheduler.Advance(100); // the old retry timer must not load again (lượt thử lại cũ không tải nữa)
            Assert.AreEqual(2, _provider.Loads(AdFormat.Rewarded));
        }

        [Test]
        public void OnDemand_AdFreeInterstitial_NeverLoads()
        {
            _adFree.Set(true);
            Create();
            _manager.Load(AdFormat.Interstitial);
            Assert.AreEqual(0, _provider.Loads(AdFormat.Interstitial));
        }

        [Test]
        public void Dispose_WhileWaiting_CallsBackOnce()
        {
            Create();
            var calls = 0;
            _manager.ShowRewarded("shop", _ => calls++);
            _manager.Dispose();
            _manager = null;
            _scheduler.Advance(10);
            Assert.AreEqual(1, calls);
        }
    }
}
