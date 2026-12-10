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
        static readonly string[] Excluded = { "m_Script", "activeProvider", "fallbackProviders", "providers" };

        public override void OnInspectorGUI()
        {
            var config = (TNGameAdsConfig)target;
            serializedObject.Update();

            DrawSdkStatus();
            EditorGUILayout.Space();

            var activeProp = serializedObject.FindProperty("activeProvider");
            var active = AdNetworks.Normalize(activeProp.stringValue);
            var picked = NetworkPopup(new GUIContent("Active Provider (Nhà cung cấp)",
                    "Switch provider here — no gameplay code changes. (Đổi provider tại đây, không sửa code game.)"),
                active, AdNetworks.All);
            if (picked != active)
            {
                active = picked;
                activeProp.stringValue = picked;
                RemoveBackup(picked);
                EnsureProfile(picked);
            }

            DrawProviderWarnings(config, active);
            DrawActiveProfile(active);
            DrawBackups(active);
            DrawUnusedProfiles(active);

            EditorGUILayout.Space();
            DrawPropertiesExcluding(serializedObject, Excluded);

            serializedObject.ApplyModifiedProperties();
        }

        /// <summary>Networks to choose from; nothing to type. (Chọn mạng từ danh sách, không cần gõ tên.)</summary>
        static string NetworkPopup(GUIContent label, string current, IEnumerable<string> networks)
        {
            var ids = networks.ToList();
            if (!ids.Contains(current)) ids.Add(current);
            var names = ids.Select(id => new GUIContent(
                id.Length == 0 ? "(choose / chọn)" : AdNetworks.Exists(id) ? id : $"{id} (not found / không có)")).ToArray();
            return ids[EditorGUILayout.Popup(label, ids.IndexOf(current), names)];
        }

        // ------------------------------------------------------------------ backup networks (mạng dự phòng)

        void DrawBackups(string active)
        {
            if (active == AdsProviderIds.Mock || active.Length == 0) return; // mock has no backup (mock không có dự phòng)

            var backups = serializedObject.FindProperty("fallbackProviders");
            var networks = AdNetworks.All.Where(id => id != active && id != AdsProviderIds.Mock).ToList();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(new GUIContent("Backup networks (Mạng dự phòng)",
                "Tried in order when the active provider has no ad. (Thử lần lượt khi provider chính hết quảng cáo.)"),
                EditorStyles.boldLabel);

            var removed = -1;
            for (var i = 0; i < backups.arraySize; i++)
            {
                var item = backups.GetArrayElementAtIndex(i);
                var id = AdNetworks.Normalize(item.stringValue);
                using (new EditorGUILayout.HorizontalScope())
                {
                    var picked = NetworkPopup(new GUIContent($"Backup {i + 1} (Dự phòng {i + 1})"), id, networks);
                    if (picked != id)
                    {
                        // Already in the list: swap the two. (Đã có trong danh sách thì đổi chỗ.)
                        for (var j = 0; j < backups.arraySize; j++)
                            if (j != i && AdNetworks.Normalize(backups.GetArrayElementAtIndex(j).stringValue) == picked)
                                backups.GetArrayElementAtIndex(j).stringValue = id;
                        item.stringValue = id = picked;
                        EnsureProfile(id);
                    }

                    if (GUILayout.Button(new GUIContent("−", "Remove; its ids are kept. (Bỏ; ID của mạng vẫn được giữ.)"),
                            GUILayout.Width(24)))
                        removed = i;
                }

                if (AdNetworks.Exists(id)) DrawIds(id);
            }

            if (removed >= 0) backups.DeleteArrayElementAtIndex(removed);

            var next = networks.FirstOrDefault(id => !BackupIds().Contains(id));
            if (next != null && GUILayout.Button("+ Add backup network (Thêm mạng dự phòng)"))
            {
                backups.arraySize++;
                backups.GetArrayElementAtIndex(backups.arraySize - 1).stringValue = next;
                EnsureProfile(next);
            }
        }

        List<string> BackupIds()
        {
            var backups = serializedObject.FindProperty("fallbackProviders");
            var ids = new List<string>();
            for (var i = 0; i < backups.arraySize; i++)
                ids.Add(AdNetworks.Normalize(backups.GetArrayElementAtIndex(i).stringValue));
            return ids;
        }

        void RemoveBackup(string id)
        {
            var index = BackupIds().IndexOf(id);
            if (index >= 0) serializedObject.FindProperty("fallbackProviders").DeleteArrayElementAtIndex(index);
        }

        // ------------------------------------------------------------------ profiles (ID của từng mạng)

        SerializedProperty FindProfile(string providerId)
        {
            var providers = serializedObject.FindProperty("providers");
            for (var i = 0; i < providers.arraySize; i++)
            {
                var p = providers.GetArrayElementAtIndex(i);
                if (SameId(p.FindPropertyRelative("providerId").stringValue, providerId)) return p;
            }

            return null;
        }

        void EnsureProfile(string providerId)
        {
            if (!AdNetworks.Exists(providerId) || providerId == AdsProviderIds.Mock || FindProfile(providerId) != null) return;

            var providers = serializedObject.FindProperty("providers");
            providers.arraySize++;
            var created = providers.GetArrayElementAtIndex(providers.arraySize - 1);
            // A new element is a copy of the last one: don't keep its ids. (Phần tử mới là bản sao, phải xoá ID cũ.)
            Clear(created.FindPropertyRelative("android"));
            Clear(created.FindPropertyRelative("ios"));
            created.FindPropertyRelative("providerId").stringValue = providerId;
        }

        static void Clear(SerializedProperty ids)
        {
            var child = ids.Copy();
            var end = ids.GetEndProperty();
            for (var enter = true; child.Next(enter) && !SerializedProperty.EqualContents(child, end); enter = false)
            {
                if (child.propertyType == SerializedPropertyType.String) child.stringValue = "";
                else if (child.isArray) child.ClearArray();
            }
        }

        /// <summary>Ids the game can never use, e.g. a mistyped name. (ID không bao giờ được dùng, ví dụ gõ sai tên.)</summary>
        void DrawUnusedProfiles(string active)
        {
            var providers = serializedObject.FindProperty("providers");
            var backups = BackupIds();
            var seen = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < providers.arraySize; i++)
            {
                var id = providers.GetArrayElementAtIndex(i).FindPropertyRelative("providerId").stringValue;
                var duplicate = !seen.Add(id);
                if (!duplicate && (AdNetworks.Exists(id) || SameId(id, active) || backups.Contains(AdNetworks.Normalize(id))))
                    continue;

                EditorGUILayout.Space();
                EditorGUILayout.HelpBox(duplicate
                        ? $"Ids of '{id}' are saved twice — only the first set is used. (ID của '{id}' bị lưu hai lần, chỉ bộ đầu được dùng.)"
                        : $"Ids are saved for '{id}', but there is no ad network with that name — they are never used. " +
                          $"(Có ID lưu cho '{id}' nhưng không có mạng quảng cáo nào tên đó, nên không bao giờ được dùng.)",
                    MessageType.Warning);
                if (GUILayout.Button($"Remove '{id}' (Xoá)"))
                {
                    providers.DeleteArrayElementAtIndex(i);
                    return;
                }
            }
        }

        static bool SameId(string a, string b) => string.Equals(a, b, System.StringComparison.OrdinalIgnoreCase);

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

            if (!AdNetworks.Exists(providerId))
                EditorGUILayout.HelpBox($"There is no ad network named '{providerId}' — ads will be disabled. " +
                                        "(Không có mạng quảng cáo nào tên này, quảng cáo sẽ không chạy.)", MessageType.Error);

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
            {
                EditorGUILayout.HelpBox("AdMob: set your App ID (ca-app-pub-XXXX~YYYY) in the Google Mobile Ads settings, not here. " +
                                        "(AdMob: điền App ID trong Google Mobile Ads Settings, không phải ở đây.)", MessageType.Info);
                if (sdk.Installed && GUILayout.Button("Open Google Mobile Ads settings (Mở chỗ điền App ID)"))
                    EditorApplication.ExecuteMenuItem("Assets/Google Mobile Ads/Settings...");
            }
        }

        void DrawActiveProfile(string providerId)
        {
            if (providerId == AdsProviderIds.Mock || string.IsNullOrEmpty(providerId)) return;

            if (FindProfile(providerId) == null)
            {
                if (AdNetworks.Exists(providerId) && GUILayout.Button($"Add profile for '{providerId}' (Thêm profile)"))
                    EnsureProfile(providerId);
                return;
            }

            var providerIdCapitalize = string.IsNullOrEmpty(providerId) ? "" : char.ToUpper(providerId[0]) + providerId.Substring(1);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"{providerIdCapitalize} ad unit ids (ID quảng cáo)", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Add as many ids per format as you have, and name the placement that uses each, e.g. revive for " +
                                    "TNAds.ShowRewarded(\"revive\"). Empty placement = backup when the first id has no ad. " +
                                    "(Mỗi loại thêm bao nhiêu ID cũng được, rồi gõ tên vị trí dùng ID đó. Để trống = dự phòng khi " +
                                    "ID đầu không có quảng cáo.)", MessageType.None);
            DrawIds(providerId);
        }

        void DrawIds(string providerId)
        {
            var profile = FindProfile(providerId);
            if (profile == null) return;
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(profile.FindPropertyRelative("android"), new GUIContent("Android"), true);
            EditorGUILayout.PropertyField(profile.FindPropertyRelative("ios"), new GUIContent("iOS"), true);
            EditorGUI.indentLevel--;
        }
    }
}
