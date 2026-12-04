using System.IO;
using UnityEditor;
using UnityEngine;

namespace TNGameAds.Editor
{
    /// <summary>
    /// Project Settings > TNGameAds page + Tools menu. (Trang Project Settings > TNGameAds và menu Tools.)
    /// </summary>
    public static class TNGameAdsSettingsProvider
    {
        public const string SettingsPath = "Project/TNGameAds";
        public const string DefaultAssetPath = "Assets/Resources/" + TNGameAdsConfig.ResourcesName + ".asset";
        const string DocsUrl = "https://github.com/thienkk25/TNGameAds#readme";

        static UnityEditor.Editor _cachedEditor;

        [SettingsProvider]
        public static SettingsProvider Create()
        {
            return new SettingsProvider(SettingsPath, SettingsScope.Project)
            {
                label = "TNGameAds",
                keywords = new[] { "ads", "admob", "levelplay", "rewarded", "interstitial", "banner", "native", "quảng cáo" },
                guiHandler = _ =>
                {
                    var config = FindConfig();
                    if (config == null)
                    {
                        EditorGUILayout.HelpBox("No config yet. Create it to start. (Chưa có cấu hình — hãy tạo để bắt đầu.)",
                            MessageType.Info);
                        if (GUILayout.Button("Create TNGameAds Config (Tạo cấu hình)", GUILayout.Height(30)))
                            CreateConfig();
                        return;
                    }

                    if (AssetDatabase.GetAssetPath(config).IndexOf("/Resources/", System.StringComparison.Ordinal) < 0)
                        EditorGUILayout.HelpBox("The config must live in a Resources folder to auto-initialize. " +
                                                "(Cấu hình phải nằm trong thư mục Resources để tự khởi tạo.)", MessageType.Warning);

                    EditorGUILayout.ObjectField("Config asset", config, typeof(TNGameAdsConfig), false);
                    EditorGUILayout.Space();
                    UnityEditor.Editor.CreateCachedEditor(config, typeof(TNGameAdsConfigEditor), ref _cachedEditor);
                    _cachedEditor.OnInspectorGUI();
                }
            };
        }

        public static TNGameAdsConfig FindConfig()
        {
            var atDefault = AssetDatabase.LoadAssetAtPath<TNGameAdsConfig>(DefaultAssetPath);
            if (atDefault != null) return atDefault;
            var guids = AssetDatabase.FindAssets("t:" + nameof(TNGameAdsConfig));
            return guids.Length == 0
                ? null
                : AssetDatabase.LoadAssetAtPath<TNGameAdsConfig>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        public static TNGameAdsConfig CreateConfig()
        {
            var existing = FindConfig();
            if (existing != null) return existing;

            Directory.CreateDirectory(Path.GetDirectoryName(DefaultAssetPath) ?? "Assets/Resources");
            var config = ScriptableObject.CreateInstance<TNGameAdsConfig>();

            // Pick the first installed SDK as default provider. (Chọn SDK đã cài đầu tiên làm mặc định.)
            if (TNGameAdsSdkDetector.LevelPlay.Installed && !TNGameAdsSdkDetector.AdMob.Installed)
                config.activeProvider = AdsProviderIds.LevelPlay;

            AssetDatabase.CreateAsset(config, DefaultAssetPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[TNGameAds] Created {DefaultAssetPath}");
            return config;
        }

        [MenuItem("Tools/TNGameAds/Settings", false, 0)]
        static void OpenSettings() => SettingsService.OpenProjectSettings(SettingsPath);

        [MenuItem("Tools/TNGameAds/Create or Select Config", false, 1)]
        static void SelectConfig()
        {
            var config = CreateConfig();
            Selection.activeObject = config;
            EditorGUIUtility.PingObject(config);
        }

        [MenuItem("Tools/TNGameAds/Re-check SDKs", false, 20)]
        static void Recheck() => TNGameAdsSdkDetector.Refresh(true);

        [MenuItem("Tools/TNGameAds/Documentation", false, 40)]
        static void OpenDocs() => Application.OpenURL(DocsUrl);
    }
}
