using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TNGameAds.Editor
{
    /// <summary>Friendly inspector for TNGameAdsConfig. (Inspector thân thiện cho file cấu hình.)</summary>
    [CustomEditor(typeof(TNGameAdsConfig))]
    public sealed class TNGameAdsConfigEditor : UnityEditor.Editor
    {
        static readonly string[] Excluded = { "m_Script", "activeProvider", "providers" };

        public override void OnInspectorGUI()
        {
            var config = (TNGameAdsConfig)target;
            serializedObject.Update();

            DrawSdkStatus();
            EditorGUILayout.Space();

            // Provider dropdown (Chọn provider)
            var ids = KnownProviderIds().ToList();
            var current = config.activeProvider ?? "";
            if (!ids.Contains(current)) ids.Add(current);
            var index = ids.IndexOf(current);
            var activeProp = serializedObject.FindProperty("activeProvider");
            var newIndex = EditorGUILayout.Popup(new GUIContent("Active Provider (Nhà cung cấp)",
                "Switch provider here — no gameplay code changes. (Đổi provider tại đây, không sửa code game.)"),
                index, ids.ToArray());
            if (newIndex != index) activeProp.stringValue = ids[newIndex];

            DrawProviderWarnings(config, activeProp.stringValue);
            DrawActiveProfile(activeProp.stringValue);

            EditorGUILayout.Space();
            DrawPropertiesExcluding(serializedObject, Excluded);

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("providers"),
                new GUIContent("All Provider Profiles (Tất cả profile)"), true);

            serializedObject.ApplyModifiedProperties();
        }

        static IEnumerable<string> KnownProviderIds()
        {
            var ids = new List<string> { AdsProviderIds.AdMob, AdsProviderIds.LevelPlay, AdsProviderIds.Mock };
            foreach (var id in AdsProviderRegistry.RegisteredIds)
                if (!ids.Contains(id)) ids.Add(id);
            return ids;
        }

        static void DrawSdkStatus()
        {
            EditorGUILayout.LabelField("SDK status (Trạng thái SDK)", EditorStyles.boldLabel);
            foreach (var sdk in TNGameAdsSdkDetector.All)
            {
                var defineOn = TNGameAdsSdkDetector.IsDefineSet(sdk.Define);
                var part = sdk.ProviderId == null ? "integration" : "adapter";
                var msg = sdk.Installed
                    ? $"{sdk.DisplayName}: installed (đã cài) — {part} {(defineOn ? "ON" : "waiting for recompile")}"
                    : $"{sdk.DisplayName}: not installed (chưa cài). {sdk.Note}";
                EditorGUILayout.HelpBox(msg, sdk.Installed ? MessageType.None : MessageType.Info);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Re-check SDKs (Kiểm tra lại)")) TNGameAdsSdkDetector.Refresh(true);
                TNGameAdsSdkDetector.AutoManageDefines = GUILayout.Toggle(TNGameAdsSdkDetector.AutoManageDefines,
                    "Auto defines (Tự động)", GUILayout.Width(160));
            }
        }

        static void DrawProviderWarnings(TNGameAdsConfig config, string providerId)
        {
            if (config.testMode)
                EditorGUILayout.HelpBox("Test Mode is ON — turn it OFF before publishing. (Đang bật chế độ test — TẮT trước khi phát hành.)",
                    MessageType.Warning);

            if (config.useMockInEditor)
                EditorGUILayout.HelpBox("In the Editor the Mock provider is used; real ads run on device. " +
                                        "(Trong Editor dùng quảng cáo giả; quảng cáo thật chạy trên thiết bị.)", MessageType.None);

            var sdk = TNGameAdsSdkDetector.All.FirstOrDefault(s => s.ProviderId == providerId);
            if (sdk.ProviderId != null && !sdk.Installed)
                EditorGUILayout.HelpBox($"'{providerId}' is selected but {sdk.DisplayName} is not installed — ads will be disabled on device. " +
                                        "(Đã chọn provider nhưng chưa cài SDK.)", MessageType.Error);

            if (config.fallbackProviders != null && config.fallbackProviders.Count > 0)
            {
                EditorGUILayout.HelpBox("Fallback chain (Chuỗi dự phòng): " + string.Join(" > ", config.ResolveProviderChainForDevice()),
                    MessageType.None);
                foreach (var id in config.fallbackProviders)
                {
                    var fb = TNGameAdsSdkDetector.All.FirstOrDefault(x => x.ProviderId == id);
                    if (fb.ProviderId != null && !fb.Installed)
                        EditorGUILayout.HelpBox($"Fallback '{id}': {fb.DisplayName} is not installed — it will be skipped. " +
                                                "(Provider dự phòng chưa cài SDK, sẽ bị bỏ qua.)", MessageType.Warning);
                }
            }

            var firebase = config.firebaseRemoteConfig;
            if (firebase != null && firebase.enabled)
            {
                if (!TNGameAdsSdkDetector.FirebaseRemoteConfig.Installed)
                    EditorGUILayout.HelpBox("Firebase Remote Config is enabled but its SDK is not installed — it is ignored. " +
                                            "(Đã bật Firebase Remote Config nhưng chưa cài SDK — sẽ bị bỏ qua.)", MessageType.Warning);
                else if ((firebase.keyMappings == null || firebase.keyMappings.Count == 0) &&
                         string.IsNullOrEmpty(firebase.keyPrefix) && string.IsNullOrEmpty(firebase.jsonKey))
                    EditorGUILayout.HelpBox("Firebase: add your parameter names in Key Mappings (or set a Key Prefix) — " +
                                            "nothing is read now. (Thêm tên tham số vào Key Mappings hoặc đặt Key Prefix — " +
                                            "hiện chưa đọc tham số nào.)", MessageType.Warning);
                else if (!config.waitForRemoteSettings)
                    EditorGUILayout.HelpBox("Firebase: tick Wait For Remote Settings so provider / ad unit id changes apply at " +
                                            "startup; otherwise they apply at the next launch (from the cache). (Tick Wait For " +
                                            "Remote Settings để đổi provider / ID ngay khi mở app; nếu không sẽ áp dụng ở lần mở sau.)",
                        MessageType.Info);
            }

            if (providerId == AdsProviderIds.AdMob)
                EditorGUILayout.HelpBox("AdMob: also set your App ID in Assets > Google Mobile Ads > Settings. " +
                                        "(AdMob: nhớ điền App ID trong Google Mobile Ads Settings.)", MessageType.Info);
        }

        void DrawActiveProfile(string providerId)
        {
            if (providerId == AdsProviderIds.Mock || string.IsNullOrEmpty(providerId)) return;

            var providers = serializedObject.FindProperty("providers");
            SerializedProperty profile = null;
            for (var i = 0; i < providers.arraySize; i++)
            {
                var p = providers.GetArrayElementAtIndex(i);
                if (p.FindPropertyRelative("providerId").stringValue == providerId)
                {
                    profile = p;
                    break;
                }
            }

            if (profile == null)
            {
                if (GUILayout.Button($"Add profile for '{providerId}' (Thêm profile)"))
                {
                    providers.arraySize++;
                    var created = providers.GetArrayElementAtIndex(providers.arraySize - 1);
                    created.FindPropertyRelative("providerId").stringValue = providerId;
                }

                return;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"{providerId} ad unit ids (ID quảng cáo)", EditorStyles.boldLabel);
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(profile.FindPropertyRelative("android"), new GUIContent("Android"), true);
            EditorGUILayout.PropertyField(profile.FindPropertyRelative("ios"), new GUIContent("iOS"), true);
            EditorGUI.indentLevel--;
        }
    }
}
