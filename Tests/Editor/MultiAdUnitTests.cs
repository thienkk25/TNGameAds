using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TNGameAds.Tests
{
    /// <summary>Several ad unit ids per format. (Nhiều ID cho mỗi loại quảng cáo.)</summary>
    public sealed class MultiAdUnitTests
    {
        /// <summary>Fake provider with slots taken from its ids. (Provider giả có nhiều nhóm ID.)</summary>
        sealed class MultiFake : IAdsProvider, IMultiAdUnitProvider, IPreloadProvider, INativeOverlayProvider
        {
            readonly string _id;
            public MultiFake(string id = "multi") => _id = id;

            public AdsProviderContext Context;
            public readonly List<string> Loads = new List<string>(); // "Rewarded:revive"
            public readonly HashSet<string> Ready = new HashSet<string>();
            public string LastShown, LastPlacement;
            public Action<AdShowStatus, string> PendingShow;

            static string Key(AdFormat format, string slot) => $"{format}:{slot}";
            public int LoadCount(string key) => Loads.Count(l => l == key);

            public string Id => _id;
            public void Initialize(AdsProviderContext context, Action<bool, string> onCompleted)
            {
                Context = context;
                onCompleted(true, null);
            }

            public IReadOnlyList<AdSlotInfo> GetSlots(AdFormat format) =>
                Context == null ? new List<AdSlotInfo> { new AdSlotInfo("") } : Context.Ids.GetSlots(format);
            public string ResolveSlot(AdFormat format, string placement) => AdSlotInfo.Resolve(GetSlots(format), placement);
            public void Load(AdFormat format, string slot) => Loads.Add(Key(format, slot));
            public bool IsReady(AdFormat format, string slot) => Ready.Contains(Key(format, slot));
            public void Show(AdFormat format, string slot, string placement, Action<AdShowStatus, string> onFinished)
            {
                Ready.Remove(Key(format, slot));
                LastShown = Key(format, slot);
                LastPlacement = placement;
                PendingShow = onFinished;
            }

            public void Complete(AdFormat format, string slot, bool success = true)
            {
                if (success)
                {
                    Ready.Add(Key(format, slot));
                    Context.ReportLoaded(format, slot);
                }
                else
                {
                    Context.ReportLoadFailed(format, slot, "no fill");
                }
            }

            public void Finish(AdShowStatus status = AdShowStatus.Completed)
            {
                var cb = PendingShow;
                PendingShow = null;
                cb(status, null);
            }

            public void Load(AdFormat format) => Load(format, ResolveSlot(format, null));
            public bool IsReady(AdFormat format) => IsReady(format, ResolveSlot(format, null));
            public void Show(AdFormat format, string placement, Action<AdShowStatus, string> onFinished) =>
                Show(format, ResolveSlot(format, placement), placement, onFinished);
            // ---- banner / native
            public readonly List<string> Preloads = new List<string>();
            public readonly Dictionary<string, Action<bool, string>> PendingPreloads = new Dictionary<string, Action<bool, string>>();
            public readonly List<AdFormat> Cleared = new List<AdFormat>();

            public void Preload(AdFormat format, string slot, Action<bool, string> onCompleted)
            {
                Preloads.Add(Key(format, slot));
                PendingPreloads[Key(format, slot)] = onCompleted;
            }

            public void ClearPreloaded(AdFormat format) => Cleared.Add(format);

            public void EndPreload(string key, bool ok)
            {
                var cb = PendingPreloads[key];
                PendingPreloads.Remove(key);
                cb(ok, ok ? null : "no fill");
            }

            public void ShowNativeOverlay(NativeOverlayOptions options, string placement) { }
            public void HideNativeOverlay() { }
            public void DestroyNativeOverlay() { }
            public void ShowBanner(BannerPosition position, string placement) { }
            public void HideBanner() { }
            public void DestroyBanner() { }
            public void SetPrivacy(AdsPrivacy privacy) { }
            public void OpenDebugger() { }
        }

        TNGameAdsConfig _config;
        MultiFake _provider;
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
            _config.rewardedOnDemandWait = 5;
            _provider = new MultiFake();
            _scheduler = new ManualScheduler();
            _failures.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            _manager?.Dispose();
            Object.DestroyImmediate(_config);
        }

        /// <summary>Same ids on both platforms. (Cùng ID cho cả hai nền tảng.)</summary>
        void SetIds(string provider, Action<AdUnitIds> set)
        {
            var profile = _config.GetProfile(provider);
            set(profile.android);
            set(profile.ios);
        }

        void Create(IAdsProvider provider = null, bool init = true)
        {
            _manager = new AdsManager(_config, provider ?? _provider, _scheduler, new AdFreeService(new MemoryAdFreeStorage()));
            if (init) _manager.Initialize();
        }

        void ThreeRewarded() => SetIds("multi", ids =>
        {
            ids.rewarded = "r-default";
            ids.rewardedUnits.Add(new AdUnit("revive", "r-revive"));
            ids.rewardedUnits.Add(new AdUnit("shop", "r-shop"));
        });

        // ------------------------------------------------------------------ config

        [Test]
        public void Ids_OneIdPerFormat_StillWorks()
        {
            var ids = new AdUnitIds { rewarded = " r1 " };
            Assert.AreEqual("r1", ids.Get(AdFormat.Rewarded));
            CollectionAssert.AreEqual(new[] { "" }, ids.GetSlots(AdFormat.Rewarded).Select(s => s.Name));
            CollectionAssert.AreEqual(new[] { "r1" }, ids.GetIds(AdFormat.Rewarded, ""));
            Assert.IsFalse(ids.HasAny(AdFormat.Native));
        }

        [Test]
        public void Ids_GroupedByPlacement_AndInOrder()
        {
            var ids = new AdUnitIds { rewarded = "r1" };
            ids.rewardedUnits.Add(new AdUnit("revive", "v1"));
            ids.rewardedUnits.Add(new AdUnit("", "r2"));
            ids.rewardedUnits.Add(new AdUnit(" Revive ", "v2"));
            ids.rewardedUnits.Add(new AdUnit("revive", "v1")); // repeated (trùng)
            ids.rewardedUnits.Add(new AdUnit("empty", " "));   // no id (chưa có ID)

            CollectionAssert.AreEqual(new[] { "", "revive" }, ids.GetSlots(AdFormat.Rewarded).Select(s => s.Name));
            CollectionAssert.AreEqual(new[] { "r1", "r2" }, ids.GetIds(AdFormat.Rewarded, ""));
            CollectionAssert.AreEqual(new[] { "v1", "v2" }, ids.GetIds(AdFormat.Rewarded, "REVIVE"));
            Assert.AreEqual("revive", ids.ResolveSlot(AdFormat.Rewarded, "Revive"));
            Assert.AreEqual("", ids.ResolveSlot(AdFormat.Rewarded, "unknown"));
        }

        [Test]
        public void Ids_OnlyNamedOnes_FirstIsTheDefault()
        {
            var ids = new AdUnitIds();
            ids.nativeUnits.Add(new AdUnit("menu", "n1"));
            ids.nativeUnits.Add(new AdUnit("end", "n2"));
            Assert.AreEqual("n1", ids.Get(AdFormat.Native));
            Assert.AreEqual("menu", ids.ResolveSlot(AdFormat.Native, "unknown"));
            Assert.AreEqual("end", ids.ResolveSlot(AdFormat.Native, "end"));
        }

        [Test]
        public void Ids_OldJsonWithoutLists_StillLoads()
        {
            Assert.IsTrue(_config.TryApplyJson(
                "{\"providers\":[{\"providerId\":\"admob\",\"android\":{\"rewarded\":\"r1\"}}]}", out var error), error);
            var ids = _config.FindProfile("admob").android;
            Assert.AreEqual("r1", ids.Get(AdFormat.Rewarded));
            Assert.AreEqual(1, ids.GetSlots(AdFormat.Rewarded).Count);
        }

        [Test]
        public void Remote_MappingSetsTheIdOfAPlacement()
        {
            SetIds("admob", ids => ids.rewardedUnits.Add(new AdUnit("revive", "old", AdUnitLoadMode.OnDemand)));
            var warnings = new List<string>();
            var patch = RemoteValueMapper.Map(new Dictionary<string, string> { { "a", "new" }, { "b", "n2" }, { "c", "x" } }, null, new[]
            {
                new RemoteKeyMapping("a", "admob.android.rewarded.Revive"),
                new RemoteKeyMapping("b", "admob.android.native.menu"),
                new RemoteKeyMapping("c", "admob.android.appKey.menu"),
            }, warnings);
            Assert.IsTrue(patch.TryApply(_config, out var error), error);

            var android = _config.FindProfile("admob").android;
            Assert.AreEqual(1, android.rewardedUnits.Count);
            Assert.AreEqual("new", android.rewardedUnits[0].id);
            Assert.AreEqual(AdUnitLoadMode.OnDemand, android.rewardedUnits[0].loadMode);
            CollectionAssert.AreEqual(new[] { "n2" }, android.GetIds(AdFormat.Native, "menu"));
            Assert.AreEqual(1, warnings.Count);
        }

        // ------------------------------------------------------------------ waterfall

        [Test]
        public void Waterfall_TriesTheNextId_OnlyWhenTheFirstFails()
        {
            var requested = new List<string>();
            var loaded = 0;
            string failed = null;
            var w = new AdUnitWaterfall(new[] { "a", "b" }, requested.Add, () => loaded++, e => failed = e);

            w.Load();
            w.Load(); // already loading (đang tải)
            CollectionAssert.AreEqual(new[] { "a" }, requested);
            Assert.IsFalse(w.Loaded("b"), "not the id being loaded");
            w.Failed("a", "no fill");
            CollectionAssert.AreEqual(new[] { "a", "b" }, requested);
            w.Loaded("b");
            Assert.AreEqual(1, loaded);
            Assert.IsNull(failed);

            w.Load();
            Assert.AreEqual("a", w.LoadingId, "the next load starts from the first id again");
            w.Failed("a", "x");
            w.Failed("b", "y");
            Assert.AreEqual("a: x; b: y", failed);
            Assert.IsFalse(w.IsLoading);
        }

        [Test]
        public void Waterfall_LoadThatThrows_MovesOn()
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            var loaded = false;
            AdUnitWaterfall w = null;
            w = new AdUnitWaterfall(new[] { "a", "b" }, id =>
            {
                if (id == "a") throw new InvalidOperationException("boom");
                w.Loaded(id);
            }, () => loaded = true, null);
            w.Load();
            Assert.IsTrue(loaded);
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
        }

        // ------------------------------------------------------------------ placements

        [Test]
        public void Show_UsesTheIdOfItsPlacement()
        {
            ThreeRewarded();
            Create();
            foreach (var slot in new[] { "", "revive", "shop" }) _provider.Complete(AdFormat.Rewarded, slot);

            AdResult? result = null;
            _manager.ShowRewarded("Revive", r => result = r);
            Assert.AreEqual("Rewarded:revive", _provider.LastShown);
            Assert.AreEqual("Revive", _provider.LastPlacement);
            _provider.Finish();
            Assert.IsTrue(result.Value.IsRewarded);
            Assert.AreEqual("Revive", result.Value.Placement);

            _manager.ShowRewarded("somewhere_else", _ => { });
            Assert.AreEqual("Rewarded:", _provider.LastShown);
        }

        [Test]
        public void Preload_LoadsEachPlacementOnce_AndReloadsOnlyTheOneShown()
        {
            ThreeRewarded();
            Create();
            CollectionAssert.AreEquivalent(new[] { "Rewarded:", "Rewarded:revive", "Rewarded:shop", "Interstitial:" },
                _provider.Loads);
            foreach (var slot in new[] { "", "revive", "shop" }) _provider.Complete(AdFormat.Rewarded, slot);
            _manager.ShowRewarded("shop", _ => { });
            _provider.Finish();

            Assert.AreEqual(2, _provider.LoadCount("Rewarded:shop"));
            Assert.AreEqual(1, _provider.LoadCount("Rewarded:revive"));
            Assert.AreEqual(1, _provider.LoadCount("Rewarded:"));
        }

        [Test]
        public void OnDemandId_IsNotLoadedUntilAsked()
        {
            SetIds("multi", ids =>
            {
                ids.rewarded = "r-default";
                ids.rewardedUnits.Add(new AdUnit("revive", "r-revive", AdUnitLoadMode.OnDemand));
            });
            Create();
            Assert.AreEqual(1, _provider.LoadCount("Rewarded:"));
            Assert.AreEqual(0, _provider.LoadCount("Rewarded:revive"));

            _manager.Load(AdFormat.Rewarded, "revive");
            Assert.AreEqual(1, _provider.LoadCount("Rewarded:revive"));
            _provider.Complete(AdFormat.Rewarded, "revive");
            _manager.ShowRewarded("revive", _ => { });
            _provider.Finish();
            Assert.AreEqual(1, _provider.LoadCount("Rewarded:revive"), "not reloaded by itself");
        }

        [Test]
        public void PreloadId_InsideAnOnDemandFormat()
        {
            _config.rewardedLoadMode = AdLoadMode.OnDemand;
            SetIds("multi", ids =>
            {
                ids.rewarded = "r-default";
                ids.rewardedUnits.Add(new AdUnit("revive", "r-revive", AdUnitLoadMode.Preload));
            });
            Create();
            Assert.AreEqual(0, _provider.LoadCount("Rewarded:"));
            Assert.AreEqual(1, _provider.LoadCount("Rewarded:revive"));
        }

        [Test]
        public void LoadBeforeInit_KeepsThePlacement()
        {
            _config.rewardedLoadMode = AdLoadMode.OnDemand;
            ThreeRewarded();
            Create(init: false);
            _manager.Load(AdFormat.Rewarded, "shop");
            Assert.IsEmpty(_provider.Loads);
            _manager.Initialize();
            Assert.AreEqual(1, _provider.LoadCount("Rewarded:shop"));
            Assert.AreEqual(0, _provider.LoadCount("Rewarded:revive"));
        }

        [Test]
        public void Placement_FallsBackToTheDefaultAd_UnlessToldOtherwise()
        {
            ThreeRewarded();
            Create();
            _provider.Complete(AdFormat.Rewarded, "shop");
            Assert.IsTrue(_manager.IsRewardedReadyFor("shop"));
            Assert.IsFalse(_manager.IsRewardedReadyFor("revive"));
            Assert.IsFalse(_manager.IsRewardedReady);

            AdResult? result = null;
            _manager.ShowRewarded("revive", r => result = r);
            Assert.AreEqual(AdShowStatus.NotReady, result.Value.Status);

            _provider.Complete(AdFormat.Rewarded, "");
            Assert.IsTrue(_manager.IsRewardedReadyFor("revive"));
            _manager.ShowRewarded("revive", _ => { });
            Assert.AreEqual("Rewarded:", _provider.LastShown);
            Assert.AreEqual("revive", _provider.LastPlacement);
        }

        [Test]
        public void FailedId_RetriesOnItsOwn()
        {
            ThreeRewarded();
            Create();
            _provider.Complete(AdFormat.Rewarded, "");
            _provider.Complete(AdFormat.Rewarded, "revive", false);
            _scheduler.Advance(2.1);
            Assert.AreEqual(2, _provider.LoadCount("Rewarded:revive"));
            Assert.AreEqual(1, _provider.LoadCount("Rewarded:"));
            Assert.AreEqual(1, _provider.LoadCount("Rewarded:shop"));
        }

        [Test]
        public void AvailabilityChanged_IsRaisedForEachPlacement()
        {
            ThreeRewarded();
            Create();
            var raised = 0;
            _manager.RewardedAvailabilityChanged += _ => raised++;
            _provider.Complete(AdFormat.Rewarded, "revive");
            Assert.AreEqual(1, raised);
            _provider.Complete(AdFormat.Rewarded, "shop");
            Assert.AreEqual(2, raised);
        }

        [Test]
        public void OnDemandShow_WaitsForItsOwnId_OrTheDefaultOne()
        {
            _config.rewardedLoadMode = AdLoadMode.OnDemand;
            ThreeRewarded();
            Create();
            _manager.ShowRewarded("revive", _ => { });
            CollectionAssert.AreEqual(new[] { "Rewarded:revive" }, _provider.Loads.Where(l => l.StartsWith("Rewarded")));
            Assert.IsTrue(_manager.IsWaitingToShow);

            _manager.Load(AdFormat.Rewarded, "shop");
            _provider.Complete(AdFormat.Rewarded, "shop");
            Assert.IsTrue(_manager.IsWaitingToShow, "the ad of another placement is not used");
            _provider.Complete(AdFormat.Rewarded, "revive");
            Assert.AreEqual("Rewarded:revive", _provider.LastShown);
        }

        [Test]
        public void OnDemandShow_FailedLoadOfAnotherPlacement_KeepsWaiting()
        {
            _config.rewardedLoadMode = AdLoadMode.OnDemand;
            ThreeRewarded();
            Create();
            AdResult? result = null;
            _manager.ShowRewarded("revive", r => result = r);
            _manager.Load(AdFormat.Rewarded, "shop");
            _provider.Complete(AdFormat.Rewarded, "shop", false);
            Assert.IsNull(result);
            _provider.Complete(AdFormat.Rewarded, "revive", false);
            Assert.IsNull(result, "its fallback, the default id, is loading now");
            _provider.Complete(AdFormat.Rewarded, "", false);
            Assert.AreEqual(AdShowStatus.NotReady, result.Value.Status);
        }

        // ------------------------------------------------------------------ fallback

        /// <summary>revive → shop → default, vip → nothing. (vip không có dự phòng.)</summary>
        void WithFallbacks() => SetIds("multi", ids =>
        {
            ids.rewarded = "r-default";
            ids.rewardedUnits.Add(new AdUnit("revive", "r-revive").WithFallback("shop"));
            ids.rewardedUnits.Add(new AdUnit("shop", "r-shop"));
            ids.rewardedUnits.Add(new AdUnit("vip", "r-vip").WithFallback(null));
        });

        [Test]
        public void Fallback_Chain()
        {
            var slots = new List<AdSlotInfo>
            {
                new AdSlotInfo(""),
                new AdSlotInfo("revive", null, AdFallbackMode.Placement, "SHOP"),
                new AdSlotInfo("shop"),
                new AdSlotInfo("vip", null, AdFallbackMode.None),
                new AdSlotInfo("a", null, AdFallbackMode.Placement, "b"),
                new AdSlotInfo("b", null, AdFallbackMode.Placement, "a"),
                new AdSlotInfo("typo", null, AdFallbackMode.Placement, "deleted"),
                new AdSlotInfo("self", null, AdFallbackMode.Placement, "self"),
            };
            List<string> Chain(string name) => AdSlotInfo.FallbackChain(slots, name);

            CollectionAssert.AreEqual(new[] { "shop", "" }, Chain("Revive"));
            CollectionAssert.AreEqual(new[] { "" }, Chain("shop"));
            CollectionAssert.IsEmpty(Chain("vip"));
            CollectionAssert.IsEmpty(Chain(""));
            CollectionAssert.AreEqual(new[] { "b" }, Chain("a"), "a loop stops");
            CollectionAssert.AreEqual(new[] { "" }, Chain("typo"), "a missing placement counts as the default");
            CollectionAssert.IsEmpty(Chain("self"));
            CollectionAssert.IsEmpty(Chain("unknown"));
        }

        [Test]
        public void Fallback_BannerAndNative_IdsInOrder()
        {
            var ids = new AdUnitIds { native = "n0" };
            ids.nativeUnits.Add(new AdUnit("end", "n-end").WithFallback("menu"));
            ids.nativeUnits.Add(new AdUnit("menu", "n-menu").WithFallback(null));
            ids.nativeUnits.Add(new AdUnit("shop", "n-shop"));
            CollectionAssert.AreEqual(new[] { "n-end", "n-menu" }, ids.GetIdsWithFallback(AdFormat.Native, "end"));
            CollectionAssert.AreEqual(new[] { "n-shop", "n0" }, ids.GetIdsWithFallback(AdFormat.Native, "shop"));
            CollectionAssert.AreEqual(new[] { "n0" }, ids.GetIdsWithFallback(AdFormat.Native, ""));
        }

        [Test]
        public void Fallback_FromJson()
        {
            Assert.IsTrue(_config.TryApplyJson("{\"providers\":[{\"providerId\":\"admob\",\"android\":{\"rewardedUnits\":[" +
                "{\"placement\":\"a\",\"id\":\"1\",\"fallback\":2,\"fallbackPlacement\":\"b\"},{\"placement\":\"b\",\"id\":\"2\",\"fallback\":1}]}}]}",
                out var error), error);
            CollectionAssert.AreEqual(new[] { "b" },
                AdSlotInfo.FallbackChain(_config.FindProfile("admob").android.GetSlots(AdFormat.Rewarded), "a"));
        }

        [Test]
        public void Fallback_ToAnotherPlacement_ThenItsOwnFallback()
        {
            WithFallbacks();
            Create();
            _provider.Complete(AdFormat.Rewarded, "");
            _provider.Complete(AdFormat.Rewarded, "shop");
            _manager.ShowRewarded("revive", _ => { });
            Assert.AreEqual("Rewarded:shop", _provider.LastShown, "the chosen placement comes before the default");
            _provider.Finish();
            _manager.ShowRewarded("revive", _ => { });
            Assert.AreEqual("Rewarded:", _provider.LastShown, "then the fallback of that placement");
        }

        [Test]
        public void Fallback_None_OnlyUsesItsOwnId()
        {
            WithFallbacks();
            Create();
            _provider.Complete(AdFormat.Rewarded, "");
            Assert.IsTrue(_manager.IsRewardedReady);
            Assert.IsFalse(_manager.IsRewardedReadyFor("vip"));
            AdResult? result = null;
            _manager.ShowRewarded("vip", r => result = r);
            Assert.AreEqual(AdShowStatus.NotReady, result.Value.Status);
            _provider.Complete(AdFormat.Rewarded, "vip");
            Assert.IsTrue(_manager.IsRewardedReadyFor("vip"));
        }

        [Test]
        public void Fallback_OnDemand_IsLoadedOnlyAfterAFailure_OneByOne()
        {
            _config.rewardedLoadMode = AdLoadMode.OnDemand;
            WithFallbacks();
            Create();
            List<string> Rewarded() => _provider.Loads.Where(l => l.StartsWith("Rewarded")).ToList();

            _manager.ShowRewarded("revive", _ => { });
            CollectionAssert.AreEqual(new[] { "Rewarded:revive" }, Rewarded());
            _provider.Complete(AdFormat.Rewarded, "revive", false);
            CollectionAssert.AreEqual(new[] { "Rewarded:revive", "Rewarded:shop" }, Rewarded());
            _provider.Complete(AdFormat.Rewarded, "shop", false);
            CollectionAssert.AreEqual(new[] { "Rewarded:revive", "Rewarded:shop", "Rewarded:" }, Rewarded());
            Assert.IsTrue(_manager.IsWaitingToShow);
            _provider.Complete(AdFormat.Rewarded, "");
            Assert.AreEqual("Rewarded:", _provider.LastShown);
        }

        [Test]
        public void Fallback_OnDemand_None_EndsTheWaitAtOnce()
        {
            _config.rewardedLoadMode = AdLoadMode.OnDemand;
            WithFallbacks();
            Create();
            AdResult? result = null;
            _manager.ShowRewarded("vip", r => result = r);
            _provider.Complete(AdFormat.Rewarded, "vip", false);
            Assert.AreEqual(AdShowStatus.NotReady, result.Value.Status);
            Assert.AreEqual(0, _provider.LoadCount("Rewarded:"));
        }

        [Test]
        public void Fallback_TwoPlacementsBackingEachOtherUp_StopRequesting()
        {
            _config.rewardedLoadMode = AdLoadMode.OnDemand;
            SetIds("multi", ids =>
            {
                ids.rewarded = "r-default";
                ids.rewardedUnits.Add(new AdUnit("a", "1").WithFallback("b"));
                ids.rewardedUnits.Add(new AdUnit("b", "2").WithFallback("a"));
            });
            Create();
            _manager.Load(AdFormat.Rewarded, "a");
            _manager.Load(AdFormat.Rewarded, "b");
            for (var i = 0; i < 60; i++)
            {
                foreach (var slot in new[] { "a", "b" })
                    if (_provider.LoadCount("Rewarded:" + slot) > failed(slot)) Fail(slot);
                _scheduler.Advance(5);
            }

            Assert.LessOrEqual(_provider.LoadCount("Rewarded:a") + _provider.LoadCount("Rewarded:b"), 12);

            int failed(string slot) => _failures.TryGetValue(slot, out var n) ? n : 0;
            void Fail(string slot)
            {
                _failures[slot] = failed(slot) + 1;
                _provider.Complete(AdFormat.Rewarded, slot, false);
            }
        }

        readonly Dictionary<string, int> _failures = new Dictionary<string, int>();

        [Test]
        public void LoadEvents_NameThePlacement()
        {
            ThreeRewarded();
            Create();
            AdEventInfo last = default;
            _manager.AdEvent += e => last = e;
            _provider.Complete(AdFormat.Rewarded, "revive");
            Assert.AreEqual("revive", last.Placement);
            _provider.Complete(AdFormat.Rewarded, "");
            Assert.IsNull(last.Placement);
        }

        // ------------------------------------------------------------------ banner / native load mode

        void TwoNatives() => SetIds("multi", ids =>
        {
            ids.native = "n-default";
            ids.nativeUnits.Add(new AdUnit("end", "n-end", AdUnitLoadMode.Preload));
        });

        [Test]
        public void OnScreen_OnDemandByDefault()
        {
            SetIds("multi", ids => { ids.banner = "b"; ids.native = "n"; });
            Create();
            Assert.IsEmpty(_provider.Preloads);
        }

        [Test]
        public void OnScreen_PreloadsOnlyTheIdsSetToPreload()
        {
            TwoNatives();
            Create();
            CollectionAssert.AreEqual(new[] { "Native:end" }, _provider.Preloads);
        }

        [Test]
        public void OnScreen_PreloadMode_OfTheFormat()
        {
            _config.bannerLoadMode = AdLoadMode.Preload;
            SetIds("multi", ids =>
            {
                ids.banner = "b";
                ids.bannerUnits.Add(new AdUnit("shop", "b-shop", AdUnitLoadMode.OnDemand));
                ids.bannerUnits.Add(new AdUnit("menu", "b-menu"));
            });
            Create();
            CollectionAssert.AreEqual(new[] { "Banner:", "Banner:menu" }, _provider.Preloads);
        }

        [Test]
        public void Preload_Failure_Retries_OneAtATime()
        {
            TwoNatives();
            Create();
            _manager.RefreshSettings();
            Assert.AreEqual(1, _provider.Preloads.Count, "already loading");
            _provider.EndPreload("Native:end", false);
            _manager.RefreshSettings();
            Assert.AreEqual(1, _provider.Preloads.Count, "waits for the back-off");
            _scheduler.Advance(2.1);
            Assert.AreEqual(2, _provider.Preloads.Count);
        }

        [Test]
        public void Preload_AgainWhenAnotherPlacementIsShown()
        {
            TwoNatives();
            Create();
            _provider.EndPreload("Native:end", true);
            _manager.ShowNativeOverlay(null, "end");
            _provider.EndPreload("Native:end", true); // on screen (đang hiện)
            var count = _provider.Preloads.Count;
            for (var i = 0; i < 5; i++) _manager.ShowNativeOverlay(null, "end"); // moved every frame (di chuyển mỗi khung hình)
            Assert.AreEqual(count, _provider.Preloads.Count);
            _manager.ShowNativeOverlay(null, "menu");
            Assert.AreEqual(count + 1, _provider.Preloads.Count);
        }

        [Test]
        public void Preload_StopsWhenAdFreeOrDisabled()
        {
            TwoNatives();
            _config.enableNative = false;
            Create();
            Assert.IsEmpty(_provider.Preloads);
            CollectionAssert.Contains(_provider.Cleared, AdFormat.Native);
        }

        [Test]
        public void Load_PreloadsABannerOrNative_OnRequest_WithoutRetrying()
        {
            SetIds("multi", ids => ids.native = "n");
            Create(init: false);
            _manager.Load(AdFormat.Native, "anywhere");
            _manager.Initialize();
            CollectionAssert.AreEqual(new[] { "Native:" }, _provider.Preloads);
            _provider.EndPreload("Native:", false);
            _scheduler.Advance(100);
            Assert.AreEqual(1, _provider.Preloads.Count);
        }

        [Test]
        public void Chain_PreloadsFromTheNextProvider_WhenTheFirstHasNoAd()
        {
            _config.nativeLoadMode = AdLoadMode.Preload;
            var first = new MultiFake("one");
            var second = new MultiFake("two");
            SetIds("one", ids => ids.native = "1");
            SetIds("two", ids => ids.native = "2");
            Chain(first, second);
            CollectionAssert.AreEqual(new[] { "Native:" }, first.Preloads);
            Assert.IsEmpty(second.Preloads);
            first.EndPreload("Native:", false);
            CollectionAssert.AreEqual(new[] { "Native:" }, second.Preloads);
            second.EndPreload("Native:", true);
            _scheduler.Advance(100);
            Assert.AreEqual(1, first.Preloads.Count);
        }

        [Test]
        public void Chain_FirstProviderCannotPreload_NothingIsWasted()
        {
            _config.bannerLoadMode = AdLoadMode.Preload;
            SetIds("multi", ids => ids.banner = "b");
            Chain(new FakeProvider("house"), _provider);
            Assert.IsEmpty(_provider.Preloads, "the first provider shows its banner first");
        }

        // ------------------------------------------------------------------ fallback chain

        CompositeAdsProvider Chain(params IAdsProvider[] providers)
        {
            var chain = new CompositeAdsProvider(providers);
            Create(chain);
            return chain;
        }

        [Test]
        public void Chain_EachPlacementMovesOnAlone()
        {
            var first = new MultiFake("one");
            var second = new MultiFake("two");
            foreach (var id in new[] { "one", "two" })
                SetIds(id, ids =>
                {
                    ids.rewarded = id;
                    ids.rewardedUnits.Add(new AdUnit("revive", id + "-revive"));
                });
            Chain(first, second);

            first.Complete(AdFormat.Rewarded, "");
            first.Complete(AdFormat.Rewarded, "revive", false);
            Assert.AreEqual(0, second.LoadCount("Rewarded:"));
            Assert.AreEqual(1, second.LoadCount("Rewarded:revive"));
            second.Complete(AdFormat.Rewarded, "revive");

            _manager.ShowRewarded("revive", _ => { });
            Assert.AreEqual("Rewarded:revive", second.LastShown);
            Assert.IsNull(first.LastShown);
        }

        [Test]
        public void Chain_ProviderWithOneId_IsRequestedOnce_AndReloadedAfterShow()
        {
            var house = new FakeProvider("house");
            SetIds("multi", ids =>
            {
                ids.rewarded = "r";
                ids.rewardedUnits.Add(new AdUnit("revive", "r-revive"));
            });
            Chain(house, _provider);

            Assert.AreEqual(1, house.Loads(AdFormat.Rewarded), "both placements share the single ad of this provider");
            house.CompleteLoad(AdFormat.Rewarded);
            Assert.IsTrue(_manager.IsRewardedReady);
            Assert.IsTrue(_manager.IsRewardedReadyFor("revive"));

            _manager.ShowRewarded("revive", _ => { });
            Assert.AreEqual(AdFormat.Rewarded, house.LastShown);
            house.FinishShow(AdShowStatus.Completed);
            Assert.AreEqual(2, house.Loads(AdFormat.Rewarded));

            house.CompleteLoad(AdFormat.Rewarded, false);
            CollectionAssert.AreEquivalent(new[] { "Rewarded:", "Rewarded:revive" },
                _provider.Loads.Where(l => l.StartsWith("Rewarded")));
        }

        [Test]
        public void OneIdProvider_IgnoresPlacements()
        {
            var fake = new FakeProvider();
            Create(fake);
            fake.CompleteLoad(AdFormat.Rewarded);
            Assert.IsTrue(_manager.IsRewardedReadyFor("anything"));
            _manager.ShowRewarded("anything", _ => { });
            Assert.AreEqual(AdFormat.Rewarded, fake.LastShown);
        }
    }
}
