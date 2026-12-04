using NUnit.Framework;
using UnityEngine;

namespace TNGameAds.Tests
{
    /// <summary>Fallback chain behaviour. (Kiểm thử chuỗi provider dự phòng.)</summary>
    public sealed class CompositeProviderTests
    {
        TNGameAdsConfig _config;
        FakeProvider _house;
        FakeProvider _admob;
        ManualScheduler _scheduler;
        AdsManager _manager;

        [SetUp]
        public void SetUp()
        {
            TNAdsLog.Verbose = false;
            _config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            _config.verboseLogging = false;
            _config.firstInterstitialDelay = 0;
            _config.interstitialCooldown = 0;
            _house = new FakeProvider("house");
            _admob = new FakeProvider("admob");
            _scheduler = new ManualScheduler();
        }

        [TearDown]
        public void TearDown()
        {
            _manager?.Dispose();
            Object.DestroyImmediate(_config);
        }

        CompositeAdsProvider Create()
        {
            var composite = new CompositeAdsProvider(new IAdsProvider[] { _house, _admob });
            _manager = new AdsManager(_config, composite, _scheduler, new AdFreeService(new MemoryAdFreeStorage()));
            _manager.Initialize();
            return composite;
        }

        [Test]
        public void Id_JoinsChildren()
        {
            Assert.AreEqual("house>admob", Create().Id);
        }

        [Test]
        public void Init_SucceedsWhenOnlyFallbackWorks()
        {
            _house.InitSucceeds = false;
            Create();
            Assert.AreEqual(AdsInitState.Initialized, _manager.State);
            Assert.AreEqual(0, _house.Loads(AdFormat.Rewarded), "failed provider is skipped");
            Assert.AreEqual(1, _admob.Loads(AdFormat.Rewarded));
        }

        [Test]
        public void Init_SlowFallback_DoesNotBlockForever()
        {
            _admob.HoldInit = true;
            Create();
            Assert.AreEqual(AdsInitState.Initializing, _manager.State, "waits for the rest of the chain");
            _scheduler.Advance(CompositeAdsProvider.InitGraceSeconds + 0.1);
            Assert.AreEqual(AdsInitState.Initialized, _manager.State);
            Assert.AreEqual(1, _house.Loads(AdFormat.Rewarded));
        }

        [Test]
        public void Init_FailsWhenAllFail()
        {
            _house.InitSucceeds = false;
            _admob.InitSucceeds = false;
            Create();
            Assert.AreEqual(AdsInitState.Failed, _manager.State);
        }

        [Test]
        public void Load_PrimaryNoFill_FallsBackToSecondary()
        {
            Create();
            Assert.AreEqual(1, _house.Loads(AdFormat.Rewarded));
            Assert.AreEqual(0, _admob.Loads(AdFormat.Rewarded));

            _house.CompleteLoad(AdFormat.Rewarded, false);
            Assert.AreEqual(1, _admob.Loads(AdFormat.Rewarded), "moves on immediately");

            _admob.CompleteLoad(AdFormat.Rewarded);
            Assert.IsTrue(_manager.IsRewardedReady);

            AdResult? result = null;
            _manager.ShowRewarded("x", r => result = r);
            Assert.AreEqual(AdFormat.Rewarded, _admob.LastShown);
            Assert.IsNull(_house.LastShown);
            _admob.FinishShow(AdShowStatus.Completed);
            Assert.IsTrue(result.Value.IsRewarded);
        }

        [Test]
        public void Load_AllFail_ManagerRetriesWholeChain()
        {
            Create();
            _house.CompleteLoad(AdFormat.Rewarded, false);
            _admob.CompleteLoad(AdFormat.Rewarded, false);
            Assert.IsFalse(_manager.IsRewardedReady);

            _scheduler.Advance(2.1);
            Assert.AreEqual(2, _house.Loads(AdFormat.Rewarded), "retry starts from the primary again");
        }

        [Test]
        public void Load_PrimarySuccess_DoesNotTouchSecondary()
        {
            Create();
            _house.CompleteLoad(AdFormat.Interstitial);
            Assert.IsTrue(_manager.IsInterstitialReady);
            Assert.AreEqual(0, _admob.Loads(AdFormat.Interstitial));
        }

        [Test]
        public void Load_SkipsProviderThatDoesNotSupportFormat()
        {
            _house.Unsupported.Add(AdFormat.Interstitial);
            Create();
            Assert.AreEqual(0, _house.Loads(AdFormat.Interstitial));
            Assert.AreEqual(1, _admob.Loads(AdFormat.Interstitial));
        }

        [Test]
        public void Banner_PrimaryFails_FallsBack()
        {
            Create();
            _manager.ShowBanner();
            Assert.IsTrue(_house.BannerVisible);
            _house.FailBanner();
            Assert.IsFalse(_house.BannerVisible);
            Assert.IsTrue(_admob.BannerVisible);

            _manager.HideBanner();
            Assert.IsFalse(_admob.BannerVisible);
        }

        [Test]
        public void Ssv_ForwardedToAllChildren()
        {
            Create();
            _manager.SetUserId("p1");
            Assert.AreEqual("p1", _house.SsvUserId);
            Assert.AreEqual("p1", _admob.SsvUserId);
        }

        [Test]
        public void ChildContexts_GetTheirOwnIds()
        {
            _config.GetProfile("admob").android.rewarded = "admob-rewarded";
            _config.GetProfile("admob").ios.rewarded = "admob-rewarded";
            Create();
            Assert.AreEqual("admob-rewarded", _admob.Context.Ids.rewarded);
            Assert.AreEqual("", _house.Context.Ids.rewarded);
        }
    }
}
