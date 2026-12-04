using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace TNGameAds.Tests
{
    /// <summary>Native overlay (A) and custom native (B). (Kiểm thử quảng cáo gốc overlay và tự thiết kế.)</summary>
    public sealed class NativeAdsTests
    {
        TNGameAdsConfig _config;
        FakeProvider _provider;
        ManualScheduler _scheduler;
        AdFreeService _adFree;
        AdsManager _manager;
        readonly List<AdEventInfo> _events = new List<AdEventInfo>();
        readonly List<string> _pinged = new List<string>();
        readonly List<string> _opened = new List<string>();
        Action<string> _oldPinger, _oldOpener;

        [SetUp]
        public void SetUp()
        {
            TNAdsLog.Verbose = false;
            _config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            _config.verboseLogging = false;
            _provider = new FakeProvider();
            _scheduler = new ManualScheduler();
            _adFree = new AdFreeService(new MemoryAdFreeStorage());
            _events.Clear();
            _pinged.Clear();
            _opened.Clear();
            _oldPinger = TNNativeAd.UrlPinger;
            _oldOpener = TNNativeAd.UrlOpener;
            TNNativeAd.UrlPinger = _pinged.Add;
            TNNativeAd.UrlOpener = _opened.Add;
        }

        [TearDown]
        public void TearDown()
        {
            TNNativeAd.UrlPinger = _oldPinger;
            TNNativeAd.UrlOpener = _oldOpener;
            _manager?.Dispose();
            UnityEngine.Object.DestroyImmediate(_config);
        }

        AdsManager Create(IAdsProvider provider = null, bool init = true)
        {
            _manager = new AdsManager(_config, provider ?? _provider, _scheduler, _adFree);
            _manager.AdEvent += _events.Add;
            if (init) _manager.Initialize();
            return _manager;
        }

        NativeAdResult? Load(string placement = "card")
        {
            NativeAdResult? result = null;
            _manager.LoadNativeAd(placement, r => result = r);
            return result;
        }

        // ------------------------------------------------------------------ A. overlay

        [Test]
        public void Overlay_RequestedBeforeInit_ShowsAfterInit()
        {
            Create(init: false);
            _manager.ShowNativeOverlay(new NativeOverlayOptions { template = NativeTemplate.Small }, "menu");
            Assert.AreEqual(0, _provider.NativeShowCalls);
            Assert.IsTrue(_manager.IsNativeOverlayRequested);

            _manager.Initialize();
            Assert.AreEqual(1, _provider.NativeShowCalls);
            Assert.AreEqual(NativeTemplate.Small, _provider.NativeOptions.template);
            Assert.AreEqual("menu", _provider.NativePlacement);
        }

        [Test]
        public void Overlay_OptionsAreCopied()
        {
            Create();
            var options = new NativeOverlayOptions();
            _manager.ShowNativeOverlay(options);
            options.template = NativeTemplate.Small;
            Assert.AreNotSame(options, _provider.NativeOptions);
            Assert.AreEqual(NativeTemplate.Medium, _provider.NativeOptions.template, "later edits must not leak");
        }

        [Test]
        public void Overlay_Hide_HidesWithoutDestroying()
        {
            Create();
            _manager.ShowNativeOverlay();
            _provider.LoadNativeOverlay();
            _manager.HideNativeOverlay();
            Assert.IsFalse(_provider.NativeVisible);
            Assert.AreEqual(0, _provider.NativeDestroyed);
            Assert.IsFalse(_manager.IsNativeOverlayRequested);
        }

        [Test]
        public void Overlay_AdFree_Destroys()
        {
            Create();
            _manager.ShowNativeOverlay();
            _provider.LoadNativeOverlay();
            _adFree.Set(true);
            Assert.IsFalse(_provider.NativeVisible);
            Assert.AreEqual(1, _provider.NativeDestroyed);

            _manager.ShowNativeOverlay();
            Assert.IsFalse(_provider.NativeVisible, "never shown while Ad-Free");
        }

        [Test]
        public void Overlay_LoadedAfterHide_IsHiddenAgain()
        {
            Create();
            _manager.ShowNativeOverlay();
            _manager.HideNativeOverlay();
            _provider.NativeVisible = true; // SDK shows it when the load finishes (SDK tự hiện khi tải xong)
            _provider.LoadNativeOverlay();
            Assert.IsFalse(_provider.NativeVisible);
        }

        [Test]
        public void Overlay_LoadFailed_RetriesLater()
        {
            Create();
            _manager.ShowNativeOverlay();
            _provider.FailNativeOverlay();
            Assert.AreEqual(1, _provider.NativeDestroyed);
            Assert.AreEqual(1, _provider.NativeShowCalls);
            _scheduler.Advance(_config.maxRetryDelay + 1);
            Assert.AreEqual(2, _provider.NativeShowCalls);
        }

        [Test]
        public void Overlay_DisabledInConfig_DoesNotShow()
        {
            _config.enableNative = false;
            Create();
            _manager.ShowNativeOverlay();
            Assert.AreEqual(0, _provider.NativeShowCalls);
        }

        [Test]
        public void Overlay_ProviderWithoutNative_DoesNotThrow()
        {
            Create(new MinimalProvider());
            Assert.DoesNotThrow(() => _manager.ShowNativeOverlay());
            Assert.DoesNotThrow(() => _manager.HideNativeOverlay());
        }

        // ------------------------------------------------------------------ B. custom native

        [Test]
        public void Custom_Loaded_ReturnsAdOnce()
        {
            Create();
            var calls = 0;
            NativeAdResult result = default;
            _manager.LoadNativeAd("card", r =>
            {
                calls++;
                result = r;
            });
            Assert.AreEqual(0, calls, "waits for the provider");

            _provider.CompleteNativeLoad("Hello");
            Assert.AreEqual(1, calls);
            Assert.IsTrue(result.IsLoaded);
            Assert.AreEqual("Hello", result.Ad.Data.headline);
            Assert.AreEqual("card", result.Ad.Placement);
            Assert.AreEqual("fake", result.Ad.ProviderId);
            Assert.IsTrue(_events.Exists(e => e.Type == AdEventType.Loaded && e.Format == AdFormat.Native));
        }

        [Test]
        public void Custom_NoFill_ReturnsNotReady()
        {
            Create();
            NativeAdResult? result = null;
            _manager.LoadNativeAd("card", r => result = r);
            _provider.FailNativeLoad();
            Assert.AreEqual(AdShowStatus.NotReady, result.Value.Status);
            Assert.IsFalse(result.Value.IsLoaded);
        }

        [Test]
        public void Custom_Impression_IsRecordedOnce()
        {
            Create();
            NativeAdResult? result = null;
            _manager.LoadNativeAd("card", r => result = r);
            var data = _provider.CompleteNativeLoad();
            var ad = result.Value.Ad;

            ad.RecordImpression();
            ad.RecordImpression();
            Assert.IsTrue(ad.ImpressionRecorded);
            Assert.AreEqual(1, _provider.Impressions.Count);
            Assert.AreSame(data, _provider.Impressions[0]);
            CollectionAssert.AreEqual(new[] { "https://t.example.com/imp" }, _pinged);
            Assert.AreEqual(1, _events.FindAll(e => e.Type == AdEventType.Opened).Count);
        }

        [Test]
        public void Custom_Click_RecordsImpressionPingsAndOpens()
        {
            Create();
            NativeAdResult? result = null;
            _manager.LoadNativeAd("card", r => result = r);
            _provider.CompleteNativeLoad();
            var ad = result.Value.Ad;

            ad.PerformClick();
            Assert.AreEqual(1, _provider.Impressions.Count, "click implies an impression");
            Assert.AreEqual(1, _provider.Clicks.Count);
            CollectionAssert.AreEqual(new[] { "https://t.example.com/imp", "https://t.example.com/click" }, _pinged);
            CollectionAssert.AreEqual(new[] { "https://example.com/store" }, _opened);
            Assert.IsTrue(_events.Exists(e => e.Type == AdEventType.Clicked && e.Format == AdFormat.Native));
        }

        [Test]
        public void Custom_Dispose_ReleasesOnceAndBlocksClicks()
        {
            Create();
            NativeAdResult? result = null;
            _manager.LoadNativeAd("card", r => result = r);
            _provider.CompleteNativeLoad();
            var ad = result.Value.Ad;

            ad.Dispose();
            ad.Dispose();
            ad.PerformClick();
            Assert.AreEqual(1, _provider.DestroyedAds.Count);
            Assert.AreEqual(0, _provider.Clicks.Count);
            Assert.IsTrue(ad.IsDisposed);
        }

        [Test]
        public void Custom_Blocked_WhenAdFreeDisabledOrNotInitialized()
        {
            Create(init: false);
            Assert.AreEqual(AdShowStatus.NotInitialized, Load().Value.Status);

            _manager.Initialize();
            _adFree.Set(true);
            Assert.AreEqual(AdShowStatus.BlockedByAdFree, Load().Value.Status);

            _adFree.Set(false);
            _config.enableNative = false;
            Assert.AreEqual(AdShowStatus.Disabled, Load().Value.Status);
            Assert.AreEqual(0, _provider.NativeLoadCalls);
        }

        [Test]
        public void Custom_ProviderWithoutCustomNative_ReturnsDisabled()
        {
            Create(new MinimalProvider());
            Assert.AreEqual(AdShowStatus.Disabled, Load().Value.Status);
        }

        [Test]
        public void Custom_ProviderAnswersTwice_CallbackRunsOnce()
        {
            Create();
            var calls = 0;
            _manager.LoadNativeAd("card", _ => calls++);
            var cb = _provider.PendingNativeLoad;
            cb(new NativeAdData { headline = "a" }, null);
            cb(null, "late error");
            Assert.AreEqual(1, calls);
        }
    }

    /// <summary>Native through the fallback chain. (Quảng cáo gốc qua chuỗi dự phòng.)</summary>
    public sealed class CompositeNativeTests
    {
        TNGameAdsConfig _config;
        FakeProvider _house, _admob;
        ManualScheduler _scheduler;
        AdsManager _manager;
        Action<string> _oldPinger;

        [SetUp]
        public void SetUp()
        {
            TNAdsLog.Verbose = false;
            _config = ScriptableObject.CreateInstance<TNGameAdsConfig>();
            _config.verboseLogging = false;
            _house = new FakeProvider("house");
            _admob = new FakeProvider("admob");
            _scheduler = new ManualScheduler();
            _oldPinger = TNNativeAd.UrlPinger;
            TNNativeAd.UrlPinger = _ => { };
        }

        [TearDown]
        public void TearDown()
        {
            TNNativeAd.UrlPinger = _oldPinger;
            _manager?.Dispose();
            UnityEngine.Object.DestroyImmediate(_config);
        }

        void Create()
        {
            var composite = new CompositeAdsProvider(new IAdsProvider[] { _house, _admob });
            _manager = new AdsManager(_config, composite, _scheduler, new AdFreeService(new MemoryAdFreeStorage()));
            _manager.Initialize();
        }

        [Test]
        public void Overlay_PrimaryFails_FallsBackToSecondary()
        {
            Create();
            _manager.ShowNativeOverlay();
            Assert.AreEqual(1, _house.NativeShowCalls);
            Assert.AreEqual(0, _admob.NativeShowCalls);

            _house.FailNativeOverlay();
            Assert.AreEqual(1, _house.NativeDestroyed);
            Assert.AreEqual(1, _admob.NativeShowCalls);

            _manager.ShowNativeOverlay(); // move / restyle goes to the serving child (đổi vị trí → provider đang phục vụ)
            Assert.AreEqual(2, _admob.NativeShowCalls);
            Assert.AreEqual(1, _house.NativeShowCalls);
        }

        [Test]
        public void Overlay_SkipsChildThatDoesNotSupportNative()
        {
            _house.Unsupported.Add(AdFormat.Native);
            Create();
            _manager.ShowNativeOverlay();
            Assert.AreEqual(0, _house.NativeShowCalls);
            Assert.AreEqual(1, _admob.NativeShowCalls);
        }

        [Test]
        public void Custom_PrimaryNoFill_FallsBack_AndRoutesEventsToOwner()
        {
            Create();
            NativeAdResult? result = null;
            _manager.LoadNativeAd("card", r => result = r);
            Assert.AreEqual(1, _house.NativeLoadCalls);
            _house.FailNativeLoad();
            Assert.IsNull(result, "still trying the next provider");
            Assert.AreEqual(1, _admob.NativeLoadCalls);

            _admob.CompleteNativeLoad("from admob");
            Assert.IsTrue(result.Value.IsLoaded);
            Assert.AreEqual("admob", result.Value.Ad.ProviderId);

            result.Value.Ad.PerformClick();
            result.Value.Ad.Dispose();
            Assert.AreEqual(1, _admob.Clicks.Count);
            Assert.AreEqual(1, _admob.DestroyedAds.Count);
            Assert.AreEqual(0, _house.Clicks.Count);
        }

        [Test]
        public void Custom_AllNoFill_ReportsAllErrors()
        {
            Create();
            NativeAdResult? result = null;
            _manager.LoadNativeAd("card", r => result = r);
            _house.FailNativeLoad();
            _admob.FailNativeLoad();
            Assert.AreEqual(AdShowStatus.NotReady, result.Value.Status);
            StringAssert.Contains("house", result.Value.Message);
            StringAssert.Contains("admob", result.Value.Message);
        }
    }
}
