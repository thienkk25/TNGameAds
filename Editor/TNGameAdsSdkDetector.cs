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
    /// TNGAMEADS_ADMOB, TNGAMEADS_LEVELPLAY. No manual setup needed.
    /// (Tự phát hiện SDK đã cài và bật/tắt define tương ứng cho adapter — không cần làm tay.)
    /// </summary>
    [InitializeOnLoad]
    public static class TNGameAdsSdkDetector
    {
        public const string AdMobDefine = "TNGAMEADS_ADMOB";
        public const string LevelPlayDefine = "TNGAMEADS_LEVELPLAY";
        const string AutoKey = "TNGameAds.AutoDefines";

        public struct SdkInfo
        {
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

        public static IEnumerable<SdkInfo> All
        {
            get
            {
                yield return AdMob;
                yield return LevelPlay;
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
        }
    }
}
