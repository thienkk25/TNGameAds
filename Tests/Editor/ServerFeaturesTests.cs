using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace TNGameAds.Tests
{
    /// <summary>SSV, reward info and remote settings. (Kiểm thử SSV, phần thưởng và cấu hình từ server.)</summary>
    public sealed class ServerFeaturesTests
    {
        TNGameAdsConfig _config;
        FakeProvider _provider;
        ManualScheduler _scheduler;
        AdsManager _manager;

        [SetUp]
        public void SetUp()
        {
            TNAdsLog.Verbose = false;
            _config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            _config.verboseLogging = false;
            _config.firstInterstitialDelay = 0;
            _provider = new FakeProvider();
            _scheduler = new ManualScheduler();
            _manager = new AdsManager(_config, _provider, _scheduler, new AdFreeService(new MemoryAdFreeStorage()));
        }

        [TearDown]
        public void TearDown()
        {
            _manager.Dispose();
            Object.DestroyImmediate(_config);
        }

        [Test]
        public void UserId_SetBeforeInit_IsPassedToProviderContext()
        {
            _manager.SetUserId("player-42");
            _manager.Initialize();
            Assert.AreEqual("player-42", _provider.Context.UserId);
        }

        [Test]
        public void Ssv_UserIdAndCustomData_SentBeforeRewardedShow()
        {
            _manager.Initialize();
            _manager.SetUserId("player-42");
            _provider.CompleteLoad(AdFormat.Rewarded);
            _manager.ShowRewarded("revive", _ => { }, "txn-001");
            Assert.AreEqual("player-42", _provider.SsvUserId);
            Assert.AreEqual("txn-001", _provider.SsvCustomData);
            Assert.AreEqual(AdFormat.Rewarded, _provider.LastShown);
        }

        [Test]
        public void Ssv_NotCalledForInterstitial()
        {
            _manager.Initialize();
            _provider.CompleteLoad(AdFormat.Interstitial);
            _manager.ShowInterstitial("lvl", _ => { });
            Assert.AreEqual(0, _provider.SsvCalls);
        }

        [Test]
        public void Reward_FromSdk_IsInResult()
        {
            _manager.Initialize();
            _provider.CompleteLoad(AdFormat.Rewarded);
            AdResult? result = null;
            _manager.ShowRewarded("x", r => result = r);
            _provider.Reward("gems", 5);
            _provider.FinishShow(AdShowStatus.Completed);
            Assert.IsTrue(result.Value.IsRewarded);
            Assert.AreEqual("gems", result.Value.Reward.Type);
            Assert.AreEqual(5, result.Value.Reward.Amount);
        }

        [Test]
        public void Reward_ClearedWhenCancelled_AndBetweenShows()
        {
            _manager.Initialize();
            _provider.CompleteLoad(AdFormat.Rewarded);
            AdResult? first = null;
            _manager.ShowRewarded("x", r => first = r);
            _provider.Reward("gems", 5);
            _provider.FinishShow(AdShowStatus.Cancelled);
            Assert.IsTrue(first.Value.Reward.IsEmpty);

            _provider.CompleteLoad(AdFormat.Rewarded);
            AdResult? second = null;
            _manager.ShowRewarded("x", r => second = r);
            _provider.FinishShow(AdShowStatus.Completed);
            Assert.IsTrue(second.Value.IsRewarded);
            Assert.IsTrue(second.Value.Reward.IsEmpty);
        }

        [Test]
        public void RefreshSettings_UpdatesFrequencyCap()
        {
            _config.interstitialCooldown = 30;
            _manager.Initialize();
            _provider.CompleteLoad(AdFormat.Interstitial);
            _manager.ShowInterstitial("lvl", _ => { });
            _provider.FinishShow(AdShowStatus.Completed);
            _provider.CompleteLoad(AdFormat.Interstitial);
            Assert.IsFalse(_manager.CanShowInterstitial);

            _config.interstitialCooldown = 0;
            _manager.RefreshSettings();
            Assert.IsTrue(_manager.CanShowInterstitial);
        }

        [Test]
        public void RefreshSettings_EnablingFormat_StartsLoading()
        {
            _config.enableInterstitial = false;
            _manager.Initialize();
            Assert.AreEqual(0, _provider.Loads(AdFormat.Interstitial));
            _config.enableInterstitial = true;
            _manager.RefreshSettings();
            Assert.AreEqual(1, _provider.Loads(AdFormat.Interstitial));
        }
    }

    public sealed class RemoteSettingsJsonTests
    {
        [Test]
        public void TryApplyJson_OverwritesOnlyPresentFields()
        {
            var config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            config.interstitialCooldown = 30;
            config.enableBanner = true;
            var ok = config.TryApplyJson(
                "{\"activeProvider\":\"levelplay\",\"interstitialCooldown\":45,\"privacy\":{\"childDirected\":true}}",
                out var error);
            Assert.IsTrue(ok, error);
            Assert.AreEqual("levelplay", config.activeProvider);
            Assert.AreEqual(45, config.interstitialCooldown);
            Assert.IsTrue(config.enableBanner, "untouched field keeps its value");
            Assert.IsTrue(config.privacy.childDirected);
            Assert.IsTrue(config.privacy.requestConsentOnStart, "untouched nested field keeps its value");
            Object.DestroyImmediate(config);
        }

        [Test]
        public void TryApplyJson_CanTurnOffNative()
        {
            var config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            Assert.IsTrue(config.TryApplyJson("{\"enableNative\":false}", out var error), error);
            Assert.IsFalse(config.IsFormatEnabled(AdFormat.Native));
            Object.DestroyImmediate(config);
        }

        [Test]
        public void TryApplyJson_ReplacesProviderProfiles()
        {
            var config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            var ok = config.TryApplyJson(
                "{\"providers\":[{\"providerId\":\"levelplay\",\"android\":{\"appKey\":\"k1\",\"rewarded\":\"r1\"}}]," +
                "\"fallbackProviders\":[\"admob\"]}", out _);
            Assert.IsTrue(ok);
            Assert.AreEqual(1, config.providers.Count);
            Assert.AreEqual("k1", config.FindProfile("levelplay").android.appKey);
            Assert.AreEqual("r1", config.FindProfile("levelplay").android.rewarded);
            CollectionAssert.AreEqual(new[] { "admob" }, config.fallbackProviders);
            Object.DestroyImmediate(config);
        }

        [Test]
        public void TryApplyJson_InvalidJson_ReturnsFalse()
        {
            var config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            Assert.IsFalse(config.TryApplyJson("{not json", out var error));
            Assert.IsNotNull(error);
            Assert.IsFalse(config.TryApplyJson("", out _));
            Object.DestroyImmediate(config);
        }

        [Test]
        public void RuntimeCopy_DoesNotChangeOriginal()
        {
            var config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            config.interstitialCooldown = 30;
            var copy = config.CreateRuntimeCopy();
            copy.TryApplyJson("{\"interstitialCooldown\":5}", out _);
            Assert.AreEqual(30, config.interstitialCooldown);
            Assert.AreEqual(5, copy.interstitialCooldown);
            Object.DestroyImmediate(copy);
            Object.DestroyImmediate(config);
        }

        [Test]
        public void ProviderChain_IncludesFallbacksInOrder_WithoutDuplicates()
        {
            var config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            config.useMockInEditor = false;
            config.activeProvider = "house";
            config.fallbackProviders = new List<string> { "admob", " ", "HOUSE", "levelplay" };
            CollectionAssert.AreEqual(new[] { "house", "admob", "levelplay" }, config.ResolveProviderChain());
            Object.DestroyImmediate(config);
        }

        [Test]
        public void ProviderChain_MockInEditor_IgnoresFallbacks()
        {
            var config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            config.useMockInEditor = true;
            config.fallbackProviders = new List<string> { "levelplay" };
            CollectionAssert.AreEqual(new[] { "mock" }, config.ResolveProviderChain());
            CollectionAssert.AreEqual(new[] { "admob", "levelplay" }, config.ResolveProviderChainForDevice());
            Object.DestroyImmediate(config);
        }
    }
}
