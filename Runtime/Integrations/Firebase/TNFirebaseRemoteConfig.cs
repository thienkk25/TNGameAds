// Compiled only when the TNGAMEADS_FIREBASE_RC define is set (done automatically by the editor when the Firebase
// Remote Config SDK is detected). (Chỉ biên dịch khi có define TNGAMEADS_FIREBASE_RC — tự thêm khi phát hiện SDK.)
using System;
using System.Collections.Generic;
using Firebase;
using Firebase.Extensions;
using Firebase.RemoteConfig;
using UnityEngine;

namespace TNGameAds
{
    /// <summary>
    /// Feeds Firebase Remote Config into TNGameAds. Turn it on in the config (Firebase Remote Config › Enabled), then
    /// either map your game's own parameter names (Key Mappings) or add parameters such as
    /// <c>tnads_interstitial_cooldown</c> in the Firebase console. At startup it applies the
    /// values cached from the last launch, then fetches, activates and applies the new ones (with waitForRemoteSettings
    /// ads wait for them). Published changes apply live when listenForRealtimeUpdates is on.
    /// (Đưa Firebase Remote Config vào TNGameAds: bật trong cấu hình, thêm tham số như tnads_interstitial_cooldown trên
    /// Firebase console là xong. Khi mở app: áp dụng giá trị lần trước, rồi fetch + activate + áp dụng giá trị mới.)
    /// </summary>
    public static class TNFirebaseRemoteConfig
    {
        const string CacheKey = "TNGameAds.FirebaseRemoteConfig.Cache";

        [Serializable]
        sealed class CacheData
        {
            public List<string> keys = new List<string>();
            public List<string> values = new List<string>();
        }

        static FirebaseRemoteConfigOptions _options;
        static bool _fetching;
#if TNGAMEADS_FIREBASE_RC_REALTIME
        static bool _listening;
#endif
        static readonly List<Action<bool>> _callbacks = new List<Action<bool>>();

        /// <summary>
        /// Fired on the main thread after values are applied (startup, manual call or real-time update); the argument
        /// is the number of ads parameters found. (Gọi sau mỗi lần áp dụng; tham số là số tham số quảng cáo tìm thấy.)
        /// </summary>
        public static event Action<int> OnValuesApplied;

        /// <summary>A fetch started by <see cref="FetchAndApply"/> is running. (Đang fetch.)</summary>
        public static bool IsFetching => _fetching;

        /// <summary>
        /// Options in use: from Resources/TNGameAdsConfig, or defaults. (Thiết lập đang dùng.)
        /// </summary>
        public static FirebaseRemoteConfigOptions Options
        {
            get
            {
                if (_options != null) return _options;
                var config = TNGameAdsConfig.Load();
                _options = config != null && config.firebaseRemoteConfig != null
                    ? config.firebaseRemoteConfig
                    : new FirebaseRemoteConfigOptions();
                return _options;
            }
            set => _options = value;
        }

        // ------------------------------------------------------------------ startup (khởi động)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            StopListening();
            _options = null;
            _fetching = false;
            _callbacks.Clear();
            OnValuesApplied = null;
        }

        // Before TNAds.AutoInitialize (BeforeSceneLoad), so cached provider / ad unit ids apply at startup.
        // (Chạy trước khi quảng cáo tự khởi tạo, để provider / ID đã lưu được áp dụng ngay.)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void ApplyCachedOnStart()
        {
            var options = Options;
            if (!options.enabled || !options.cacheLastValues) return;
            var cached = LoadCache();
            if (cached.Count == 0) return;
            TNAdsLog.Info($"Firebase Remote Config: applying {cached.Count} value(s) cached from the last launch.");
            TNAds.ApplyRemoteValues(cached, options.keyMappings, PrefixOrNull(options), options.jsonKey);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void FetchOnStart()
        {
            var options = Options;
            if (options.enabled && options.fetchOnStart) FetchAndApply();
        }

        // ------------------------------------------------------------------ API

        /// <summary>
        /// Initializes Firebase, fetches (respecting minimumFetchIntervalSeconds), activates and applies the ads
        /// parameters. Runs at startup when fetchOnStart is on. On failure the last activated values are used, and ads
        /// waiting for remote settings start right away. <paramref name="onCompleted"/> gets true when the fetch succeeded.
        /// (Khởi tạo Firebase, fetch, activate rồi áp dụng. Lỗi thì dùng giá trị activate lần trước và cho quảng cáo khởi động luôn.)
        /// </summary>
        public static void FetchAndApply(Action<bool> onCompleted = null)
        {
            if (onCompleted != null) _callbacks.Add(onCompleted);
            if (_fetching) return;
            _fetching = true;

            FirebaseApp.CheckAndFixDependenciesAsync().ContinueWithOnMainThread(dependencies =>
            {
                if (dependencies.IsFaulted || dependencies.IsCanceled)
                {
                    Finish(false, "Firebase dependencies check failed: " + Describe(dependencies.Exception));
                    return;
                }

                if (dependencies.Result != DependencyStatus.Available)
                {
                    Finish(false, "Firebase is not available: " + dependencies.Result);
                    return;
                }

                FirebaseRemoteConfig rc;
                try
                {
                    rc = FirebaseRemoteConfig.DefaultInstance;
                }
                catch (Exception e)
                {
                    Finish(false, "Firebase Remote Config could not start (google-services.json / GoogleService-Info.plist " +
                                  "missing?): " + e.Message);
                    return;
                }

                rc.FetchAsync(FetchInterval).ContinueWithOnMainThread(fetch =>
                {
                    var fetched = !fetch.IsFaulted && !fetch.IsCanceled;
                    if (!fetched)
                        TNAdsLog.Warn("Firebase Remote Config: fetch failed (" + Describe(fetch.Exception) +
                                      ") — using the last activated values.");

                    rc.ActivateAsync().ContinueWithOnMainThread(_ =>
                    {
                        ApplyActivatedValues();
                        if (Options.listenForRealtimeUpdates) StartListening();
                        Finish(fetched, null);
                    });
                });
            });
        }

        /// <summary>
        /// Applies the ads parameters Firebase has activated right now. Call it after your own
        /// <c>FetchAndActivateAsync</c> when fetchOnStart is off. Parameters removed from the console go back to the
        /// local config at the next launch.
        /// (Áp dụng các tham số quảng cáo Firebase đang activate. Gọi sau FetchAndActivateAsync của game khi tắt fetchOnStart.)
        /// </summary>
        /// <returns>False if a value was invalid (the valid ones still apply). (False nếu có giá trị lỗi.)</returns>
        public static bool ApplyActivatedValues()
        {
            var options = Options;
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                var rc = FirebaseRemoteConfig.DefaultInstance;
                foreach (var key in rc.Keys)
                {
                    if (!IsAdsKey(key, options)) continue;
                    var value = rc.GetValue(key);
                    if (value.Source != ValueSource.RemoteValue) continue;
                    values[key] = value.StringValue;
                }
            }
            catch (Exception e)
            {
                TNAdsLog.Warn("Firebase Remote Config: cannot read values (" + e.Message + ").");
                TNAds.ProceedWithoutRemoteSettings();
                return false;
            }

            if (options.cacheLastValues) SaveCache(values);
            TNAdsLog.Info($"Firebase Remote Config: {values.Count} ads parameter(s) found.");
            var ok = TNAds.ApplyRemoteValues(values, options.keyMappings, PrefixOrNull(options), options.jsonKey);
            SafeInvoke(values.Count);
            return ok;
        }

        /// <summary>Forgets the values cached for the next launch. (Xoá giá trị đã lưu cho lần mở sau.)</summary>
        public static void ClearCache() => PlayerPrefs.DeleteKey(CacheKey);

        // ------------------------------------------------------------------ real-time (cập nhật tức thì)

        static void StartListening()
        {
#if TNGAMEADS_FIREBASE_RC_REALTIME
            if (_listening) return;
            try
            {
                FirebaseRemoteConfig.DefaultInstance.OnConfigUpdateListener += OnConfigUpdate;
                _listening = true;
            }
            catch (Exception e)
            {
                TNAdsLog.Warn("Firebase Remote Config: real-time updates unavailable (" + e.Message + ").");
            }
#endif
        }

        static void StopListening()
        {
#if TNGAMEADS_FIREBASE_RC_REALTIME
            if (!_listening) return;
            _listening = false;
            try
            {
                FirebaseRemoteConfig.DefaultInstance.OnConfigUpdateListener -= OnConfigUpdate;
            }
            catch (Exception)
            {
                // Firebase already shut down. (Firebase đã tắt.)
            }
#endif
        }

#if TNGAMEADS_FIREBASE_RC_REALTIME
        // May run on a background thread: only filter here, apply on the main thread. (Có thể chạy ngoài main thread.)
        static void OnConfigUpdate(object sender, ConfigUpdateEventArgs args)
        {
            if (args.Error != RemoteConfigError.None)
            {
                TNAdsLog.Warn("Firebase Remote Config: real-time update error " + args.Error + ".");
                return;
            }

            var options = Options;
            var relevant = false;
            if (args.UpdatedKeys != null)
            {
                foreach (var key in args.UpdatedKeys)
                {
                    if (!IsAdsKey(key, options)) continue;
                    relevant = true;
                    break;
                }
            }

            if (!relevant) return;
            FirebaseRemoteConfig.DefaultInstance.ActivateAsync()
                .ContinueWithOnMainThread(_ => ApplyActivatedValues());
        }
#endif

        // ------------------------------------------------------------------ helpers

        static TimeSpan FetchInterval
        {
            get
            {
                var options = Options;
                if (options.noFetchIntervalInDebugBuilds && (Application.isEditor || Debug.isDebugBuild))
                    return TimeSpan.Zero;
                return TimeSpan.FromSeconds(Math.Max(0, options.minimumFetchIntervalSeconds));
            }
        }

        static string PrefixOrNull(FirebaseRemoteConfigOptions options) =>
            string.IsNullOrEmpty(options.keyPrefix) ? null : options.keyPrefix;

        static bool IsAdsKey(string key, FirebaseRemoteConfigOptions options)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (options.keyMappings != null)
            {
                foreach (var m in options.keyMappings)
                {
                    if (m != null && !string.IsNullOrWhiteSpace(m.remoteKey) &&
                        string.Equals(key, m.remoteKey.Trim(), StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }

            if (!string.IsNullOrEmpty(options.jsonKey) && string.Equals(key, options.jsonKey, StringComparison.OrdinalIgnoreCase))
                return true;
            return !string.IsNullOrEmpty(options.keyPrefix) &&
                   key.StartsWith(options.keyPrefix, StringComparison.OrdinalIgnoreCase);
        }

        static void Finish(bool fetched, string error)
        {
            if (error != null)
            {
                TNAdsLog.Warn("Firebase Remote Config: " + error);
                TNAds.ProceedWithoutRemoteSettings();
            }

            _fetching = false;
            var callbacks = _callbacks.ToArray();
            _callbacks.Clear();
            foreach (var callback in callbacks)
            {
                try
                {
                    callback(fetched);
                }
                catch (Exception e)
                {
                    TNAdsLog.Exception(e);
                }
            }
        }

        static void SafeInvoke(int count)
        {
            try
            {
                OnValuesApplied?.Invoke(count);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }
        }

        static string Describe(AggregateException e) => e?.GetBaseException().Message ?? "canceled";

        static Dictionary<string, string> LoadCache()
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            var json = PlayerPrefs.GetString(CacheKey, "");
            if (string.IsNullOrEmpty(json)) return result;
            try
            {
                var data = JsonUtility.FromJson<CacheData>(json);
                if (data?.keys == null || data.values == null) return result;
                for (var i = 0; i < data.keys.Count && i < data.values.Count; i++) result[data.keys[i]] = data.values[i];
            }
            catch (Exception)
            {
                ClearCache();
            }

            return result;
        }

        static void SaveCache(Dictionary<string, string> values)
        {
            if (values.Count == 0)
            {
                ClearCache();
                return;
            }

            var data = new CacheData();
            foreach (var pair in values)
            {
                data.keys.Add(pair.Key);
                data.values.Add(pair.Value);
            }

            PlayerPrefs.SetString(CacheKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }
    }
}
