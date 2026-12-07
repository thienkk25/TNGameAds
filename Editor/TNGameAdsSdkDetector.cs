using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Compilation;
using UnityEngine;

namespace TNGameAds.Editor
{
    /// <summary>
    /// Detects installed ad SDKs and toggles the scripting defines that compile each adapter:
    /// TNGAMEADS_ADMOB, TNGAMEADS_LEVELPLAY, TNGAMEADS_FIREBASE_RC (+ _REALTIME). No manual setup needed.
    /// (Tự phát hiện SDK đã cài và bật/tắt define tương ứng cho adapter — không cần làm tay.)
    /// </summary>
    [InitializeOnLoad]
    public static class TNGameAdsSdkDetector
    {
        public const string AdMobDefine = "TNGAMEADS_ADMOB";
        public const string LevelPlayDefine = "TNGAMEADS_LEVELPLAY";
        public const string FirebaseRemoteConfigDefine = "TNGAMEADS_FIREBASE_RC";
        public const string FirebaseRealtimeDefine = "TNGAMEADS_FIREBASE_RC_REALTIME";
        const string AutoKey = "TNGameAds.AutoDefines";

        public struct SdkInfo
        {
            /// <summary>Ads provider id, or null for an integration such as Firebase. (Null nếu không phải provider.)</summary>
            public string ProviderId;
            public string DisplayName;
            public string Define;
            public bool Installed;
            public string Note;
        }

        /// <summary>Turn automatic define management on/off (per machine). (Bật/tắt tự quản lý define.)</summary>
        public static bool AutoManageDefines
        {
            get => EditorPrefs.GetBool(AutoKey, true);
            set => EditorPrefs.SetBool(AutoKey, value);
        }

        static TNGameAdsSdkDetector()
        {
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompiled;
            EditorApplication.delayCall += () =>
            {
                if (AutoManageDefines) Refresh(false);
            };
        }

        public static SdkInfo AdMob => new SdkInfo
        {
            ProviderId = AdsProviderIds.AdMob,
            DisplayName = "Google Mobile Ads (AdMob)",
            Define = AdMobDefine,
            Installed = FindType("GoogleMobileAds.Api.MobileAds") != null &&
                        FindType("GoogleMobileAds.Ump.Api.ConsentInformation") != null,
            Note = "Install: https://github.com/googleads/googleads-mobile-unity/releases or OpenUPM com.google.ads.mobile"
        };

        public static SdkInfo LevelPlay
        {
            get
            {
                var core = FindType("Unity.Services.LevelPlay.LevelPlay") != null;
                var v9 = FindType("Unity.Services.LevelPlay.LevelPlayBannerAd+Config+Builder") != null;
                return new SdkInfo
                {
                    ProviderId = AdsProviderIds.LevelPlay,
                    DisplayName = "Unity LevelPlay 9.x",
                    Define = LevelPlayDefine,
                    Installed = core && v9,
                    Note = core && !v9
                        ? "LevelPlay found but older than 9.0 — please upgrade. (Phiên bản cũ, hãy nâng lên 9.x.)"
                        : "Install: Package Manager > Unity Registry > Ads Mediation (com.unity.services.levelplay)"
                };
            }
        }

        /// <summary>
        /// Firebase Remote Config (optional, remote ads settings). Requires the exact API the bridge uses, so an
        /// unsupported version is reported instead of breaking the build.
        /// (Firebase Remote Config — tuỳ chọn. Chỉ bật khi đúng API cần dùng, phiên bản không hỗ trợ sẽ được báo thay vì lỗi build.)
        /// </summary>
        public static SdkInfo FirebaseRemoteConfig
        {
            get
            {
                var rc = FindType("Firebase.RemoteConfig.FirebaseRemoteConfig");
                var supported = rc != null && FindType("Firebase.Extensions.TaskExtension") != null &&
                                FindType("Firebase.FirebaseApp") != null && HasRemoteConfigApi(rc);
                return new SdkInfo
                {
                    ProviderId = null,
                    DisplayName = "Firebase Remote Config",
                    Define = FirebaseRemoteConfigDefine,
                    Installed = supported,
                    Note = rc != null && !supported
                        ? "Firebase found but this version is not supported — please upgrade the Firebase Unity SDK. " +
                          "(Phiên bản Firebase không hỗ trợ, hãy nâng cấp.)"
                        : "Optional, for remote ads settings (Tuỳ chọn, cấu hình từ xa). Install: " +
                          "https://firebase.google.com/docs/unity/setup (FirebaseRemoteConfig)"
                };
            }
        }

        /// <summary>Firebase Unity SDK 11+ real-time updates are available. (Có cập nhật tức thì — SDK 11+.)</summary>
        public static bool FirebaseRealtimeAvailable
        {
            get
            {
                var rc = FindType("Firebase.RemoteConfig.FirebaseRemoteConfig");
                var args = FindType("Firebase.RemoteConfig.ConfigUpdateEventArgs");
                var error = FindType("Firebase.RemoteConfig.RemoteConfigError");
                return rc != null && args != null && error != null && error.IsEnum && Enum.IsDefined(error, "None") &&
                       rc.GetEvent("OnConfigUpdateListener") != null &&
                       args.GetProperty("UpdatedKeys") != null && args.GetProperty("Error") != null;
            }
        }

        static bool HasRemoteConfigApi(Type rc)
        {
            var valueType = FindType("Firebase.RemoteConfig.ConfigValue");
            return rc.GetProperty("DefaultInstance") != null &&
                   rc.GetProperty("Keys") != null &&
                   rc.GetMethod("FetchAsync", new[] { typeof(TimeSpan) }) != null &&
                   rc.GetMethod("ActivateAsync", Type.EmptyTypes) != null &&
                   rc.GetMethod("GetValue", new[] { typeof(string) }) != null &&
                   valueType != null && valueType.GetProperty("Source") != null && valueType.GetProperty("StringValue") != null &&
                   FindType("Firebase.RemoteConfig.ValueSource") != null;
        }

        public static IEnumerable<SdkInfo> All
        {
            get
            {
                yield return AdMob;
                yield return LevelPlay;
                yield return FirebaseRemoteConfig;
            }
        }

        static Type FindType(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.IsDynamic) continue;
                var t = asm.GetType(fullName, false);
                if (t != null) return t;
            }

            return null;
        }

        static IEnumerable<NamedBuildTarget> Targets
        {
            get
            {
                yield return NamedBuildTarget.Android;
                yield return NamedBuildTarget.iOS;
                yield return NamedBuildTarget.Standalone;
                var current = NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup);
                if (current != NamedBuildTarget.Android && current != NamedBuildTarget.iOS &&
                    current != NamedBuildTarget.Standalone && current != NamedBuildTarget.Unknown)
                    yield return current;
            }
        }

        /// <summary>Syncs defines with installed SDKs. (Đồng bộ define với SDK đã cài.)</summary>
        public static void Refresh(bool log)
        {
            var changed = false;
            foreach (var sdk in All) changed |= SetDefine(sdk.Define, sdk.Installed);
            changed |= SetDefine(FirebaseRealtimeDefine, FirebaseRemoteConfig.Installed && FirebaseRealtimeAvailable);
            if (log || changed)
            {
                var status = string.Join(", ", All.Select(s => $"{s.DisplayName}: {(s.Installed ? "OK" : "not installed")}"));
                Debug.Log($"[TNGameAds] SDK check — {status}{(changed ? " (defines updated, recompiling)" : "")}");
            }
        }

        public static bool IsDefineSet(string define) =>
            GetDefines(NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup)).Contains(define);

        static List<string> GetDefines(NamedBuildTarget target) =>
            PlayerSettings.GetScriptingDefineSymbols(target)
                .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(d => d.Trim())
                .ToList();

        /// <summary>Adds / removes a define on Android, iOS, Standalone and the active target. (Thêm / xoá define.)</summary>
        public static bool SetDefine(string define, bool enabled)
        {
            var changed = false;
            foreach (var target in Targets)
            {
                var defines = GetDefines(target);
                var has = defines.Contains(define);
                if (has == enabled) continue;
                if (enabled) defines.Add(define);
                else defines.RemoveAll(d => d == define);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", defines));
                changed = true;
            }

            return changed;
        }

        // If an SDK is removed while its define is still set, the adapter stops compiling and the editor cannot
        // reload. Catch that case and remove the define. (SDK bị gỡ mà define còn: tự xoá define để hết lỗi.)
        static void OnAssemblyCompiled(string assemblyPath, CompilerMessage[] messages)
        {
            if (!AutoManageDefines) return;
            var hasMissingRef = messages.Any(m => m.type == CompilerMessageType.Error &&
                                                  (m.message.Contains("CS0246") || m.message.Contains("CS0234")));
            if (!hasMissingRef) return;

            if (assemblyPath.EndsWith("TNGameAds.AdMob.dll", StringComparison.OrdinalIgnoreCase) &&
                messages.Any(m => m.message.Contains("GoogleMobileAds")))
            {
                Debug.LogWarning("[TNGameAds] Google Mobile Ads SDK not found — removing " + AdMobDefine);
                EditorApplication.delayCall += () => SetDefine(AdMobDefine, false);
            }
            else if (assemblyPath.EndsWith("TNGameAds.LevelPlay.dll", StringComparison.OrdinalIgnoreCase) &&
                     messages.Any(m => m.message.Contains("LevelPlay")))
            {
                Debug.LogWarning("[TNGameAds] LevelPlay 9.x SDK not found — removing " + LevelPlayDefine);
                EditorApplication.delayCall += () => SetDefine(LevelPlayDefine, false);
            }
            else if (assemblyPath.EndsWith("TNGameAds.Firebase.dll", StringComparison.OrdinalIgnoreCase) &&
                     messages.Any(m => m.message.Contains("Firebase") || m.message.Contains("ConfigUpdate")))
            {
                Debug.LogWarning("[TNGameAds] Firebase Remote Config SDK not found — removing " + FirebaseRemoteConfigDefine);
                EditorApplication.delayCall += () =>
                {
                    SetDefine(FirebaseRemoteConfigDefine, false);
                    SetDefine(FirebaseRealtimeDefine, false);
                };
            }
        }
    }
}
