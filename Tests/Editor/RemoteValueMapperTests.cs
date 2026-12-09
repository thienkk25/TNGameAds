using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace TNGameAds.Tests
{
    /// <summary>Key/value remote parameters → config JSON (Firebase Remote Config). (Tham số key/giá trị → JSON cấu hình.)</summary>
    public sealed class RemoteValueMapperTests
    {
        const string Prefix = "tnads_";
        TNGameAdsConfig _config;

        [SetUp]
        public void SetUp() => _config = ScriptableObject.CreateInstance<TNGameAdsConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        static string Map(Dictionary<string, string> values, List<string> warnings = null) =>
            RemoteValueMapper.ToJson(values, Prefix, warnings);

        void Apply(Dictionary<string, string> values)
        {
            var json = Map(values);
            Assert.IsNotNull(json);
            Assert.IsTrue(_config.TryApplyJson(json, out var error), error);
        }

        [Test]
        public void SnakeAndCamelCaseKeys_MapToFields()
        {
            Apply(new Dictionary<string, string>
            {
                { "tnads_interstitial_cooldown", "45" },
                { "tnads_firstInterstitialDelay", "12.5" },
                { "TNADS_INTERSTITIAL_EVERY_NTH_REQUEST", "3" },
            });

            Assert.AreEqual(45f, _config.interstitialCooldown);
            Assert.AreEqual(12.5f, _config.firstInterstitialDelay);
            Assert.AreEqual(3, _config.interstitialEveryNthRequest);
        }

        [Test]
        public void Types_BoolStringEnumAndList()
        {
            Apply(new Dictionary<string, string>
            {
                { "tnads_enable_banner", "false" },
                { "tnads_test_mode", "0" },
                { "tnads_active_provider", "levelplay" },
                { "tnads_banner_position", "top" },
                { "tnads_fallback_providers", "admob, mock" },
            });

            Assert.IsFalse(_config.enableBanner);
            Assert.IsFalse(_config.testMode);
            Assert.AreEqual("levelplay", _config.activeProvider);
            Assert.AreEqual(BannerPosition.Top, _config.bannerPosition);
            CollectionAssert.AreEqual(new[] { "admob", "mock" }, _config.fallbackProviders);
        }

        [Test]
        public void JsonValues_ForListsAndNestedObjects()
        {
            Apply(new Dictionary<string, string>
            {
                { "tnads_fallback_providers", "[\"admob\"]" },
                { "tnads_privacy", "{\"childDirected\":true}" },
                { "tnads_providers", "[{\"providerId\":\"admob\",\"android\":{\"rewarded\":\"r-1\"}}]" },
            });

            CollectionAssert.AreEqual(new[] { "admob" }, _config.fallbackProviders);
            Assert.IsTrue(_config.privacy.childDirected);
            Assert.AreEqual("r-1", _config.FindProfile("admob").android.rewarded);
        }

        [Test]
        public void StringValues_AreEscaped()
        {
            Apply(new Dictionary<string, string> { { "tnads_active_provider", "my \"house\"\\ads" } });
            Assert.AreEqual("my \"house\"\\ads", _config.activeProvider);
        }

        [Test]
        public void InvalidValues_AreSkippedWithWarnings_OthersStillApply()
        {
            var warnings = new List<string>();
            var json = Map(new Dictionary<string, string>
            {
                { "tnads_interstitial_cooldown", "soon" },
                { "tnads_interstitial_every_nth_request", "2.5" },
                { "tnads_enable_banner", "maybe" },
                { "tnads_banner_position", "left" },
                { "tnads_privacy", "{broken" },
                { "tnads_unknown_field", "1" },
                { "tnads_wait_for_remote_settings", "true" },
                { "tnads_enable_rewarded", "false" },
            }, warnings);

            Assert.AreEqual(7, warnings.Count, string.Join("\n", warnings));
            Assert.AreEqual("{\"enableRewarded\":false}", json);
        }

        [Test]
        public void KeysWithoutPrefix_AreIgnored_Silently()
        {
            var warnings = new List<string>();
            var json = Map(new Dictionary<string, string>
            {
                { "game_difficulty", "hard" },
                { "interstitialCooldown", "1" },
            }, warnings);

            Assert.IsNull(json);
            Assert.IsEmpty(warnings);
        }

        [Test]
        public void EmptyPrefix_MatchesFieldNames_AndIgnoresUnknownKeysSilently()
        {
            var warnings = new List<string>();
            var json = RemoteValueMapper.ToJson(new Dictionary<string, string>
            {
                { "interstitial_cooldown", "10" },
                { "game_difficulty", "hard" },
            }, "", warnings);

            Assert.AreEqual("{\"interstitialCooldown\":10}", json);
            Assert.IsEmpty(warnings);
        }

        [Test]
        public void Numbers_UseInvariantCulture()
        {
            var culture = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("vi-VN");
                Apply(new Dictionary<string, string> { { "tnads_interstitial_cooldown", "0.25" } });
                Assert.AreEqual(0.25f, _config.interstitialCooldown);
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = culture;
            }
        }

        // ---- the game's own parameter names (tên tham số riêng của game)

        static readonly RemoteKeyMapping[] GameKeys =
        {
            new RemoteKeyMapping("inter_capping_time", "interstitialCooldown"),
            new RemoteKeyMapping("show_banner", "enable_banner"),
            new RemoteKeyMapping("ads_network", "activeProvider"),
            new RemoteKeyMapping("admob_rewarded_android", "admob.android.rewarded"),
            new RemoteKeyMapping("admob_inter_ios", "admob.ios.interstitial"),
            new RemoteKeyMapping("levelplay_key", "levelplay.current.appKey"),
        };

        void ApplyPatch(RemoteSettingsPatch patch)
        {
            Assert.IsFalse(patch.IsEmpty);
            Assert.IsTrue(patch.TryApply(_config, out var error), error);
        }

        [Test]
        public void Mappings_GameKeys_SetFieldsAndAdUnitIds()
        {
            var warnings = new List<string>();
            var patch = RemoteValueMapper.Map(new Dictionary<string, string>
            {
                { "inter_capping_time", "45" },
                { "SHOW_BANNER", "false" },
                { "ads_network", "levelplay" },
                { "admob_rewarded_android", " ca-app-pub-1/111 " },
                { "admob_inter_ios", "ca-app-pub-1/222" },
                { "levelplay_key", "abc123" },
                { "game_difficulty", "hard" },
            }, null, GameKeys, warnings);

            Assert.IsEmpty(warnings, string.Join("\n", warnings));
            ApplyPatch(patch);
            Assert.AreEqual(45f, _config.interstitialCooldown);
            Assert.IsFalse(_config.enableBanner);
            Assert.AreEqual("levelplay", _config.activeProvider);
            Assert.AreEqual("ca-app-pub-1/111", _config.FindProfile("admob").android.rewarded);
            Assert.AreEqual("ca-app-pub-1/222", _config.FindProfile("admob").ios.interstitial);
            Assert.AreEqual("abc123", _config.FindProfile("levelplay").Current.appKey);
        }

        [Test]
        public void Mappings_AdUnitIds_KeepTheOtherIds()
        {
            _config.GetProfile("admob").android.banner = "keep-me";
            ApplyPatch(RemoteValueMapper.Map(new Dictionary<string, string> { { "admob_rewarded_android", "new" } },
                null, GameKeys));
            Assert.AreEqual("new", _config.FindProfile("admob").android.rewarded);
            Assert.AreEqual("keep-me", _config.FindProfile("admob").android.banner);
        }

        [Test]
        public void Mappings_WinOverPrefix_AndPrefixStillWorks()
        {
            var patch = RemoteValueMapper.Map(new Dictionary<string, string>
            {
                { "inter_capping_time", "45" },
                { "tnads_first_interstitial_delay", "9" },
            }, Prefix, GameKeys);
            ApplyPatch(patch);
            Assert.AreEqual(45f, _config.interstitialCooldown);
            Assert.AreEqual(9f, _config.firstInterstitialDelay);
        }

        [Test]
        public void Mappings_InvalidTargets_AreSkippedWithWarnings()
        {
            var warnings = new List<string>();
            var patch = RemoteValueMapper.Map(new Dictionary<string, string>
            {
                { "a", "1" }, { "b", "x" }, { "c", "x" }, { "d", "x" }, { "e", "true" },
            }, null, new[]
            {
                new RemoteKeyMapping("a", "noSuchField"),
                new RemoteKeyMapping("b", "admob.mac.rewarded"),
                new RemoteKeyMapping("c", "admob.android.video"),
                new RemoteKeyMapping("d", "admob.rewarded"),
                new RemoteKeyMapping("e", "waitForRemoteSettings"),
            }, warnings);

            Assert.AreEqual(5, warnings.Count, string.Join("\n", warnings));
            Assert.IsTrue(patch.IsEmpty);
        }

        [Test]
        public void RemotableFields_ExcludeStartupOnlyFields()
        {
            CollectionAssert.Contains(RemoteValueMapper.RemotableFields, "interstitialCooldown");
            CollectionAssert.DoesNotContain(RemoteValueMapper.RemotableFields, "waitForRemoteSettings");
            CollectionAssert.DoesNotContain(RemoteValueMapper.RemotableFields, "firebaseRemoteConfig");
        }

        [Test]
        public void ResolveField_ReturnsConfigFieldName()
        {
            Assert.AreEqual("interstitialCooldown", RemoteValueMapper.ResolveField("tnads_interstitial_cooldown", Prefix));
            Assert.IsNull(RemoteValueMapper.ResolveField("tnads_nope", Prefix));
            Assert.IsNull(RemoteValueMapper.ResolveField("other_interstitial_cooldown", Prefix));
        }
    }
}
