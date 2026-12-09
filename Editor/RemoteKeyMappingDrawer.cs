using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TNGameAds.Editor
{
    /// <summary>
    /// One row per mapping: your parameter name → a dropdown of config fields and ad unit ids.
    /// (Mỗi dòng: tên tham số của game → chọn trường cấu hình hoặc ID quảng cáo.)
    /// </summary>
    [CustomPropertyDrawer(typeof(RemoteKeyMapping))]
    public sealed class RemoteKeyMappingDrawer : PropertyDrawer
    {
        const float ArrowWidth = 18f;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            EditorGUIUtility.singleLineHeight;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var key = property.FindPropertyRelative("remoteKey");
            var target = property.FindPropertyRelative("target");
            EditorGUI.BeginProperty(position, label, property);
            var indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;

            var keyWidth = (position.width - ArrowWidth) * 0.45f;
            var keyRect = new Rect(position.x, position.y, keyWidth, position.height);
            var arrowRect = new Rect(keyRect.xMax, position.y, ArrowWidth, position.height);
            var targetRect = new Rect(arrowRect.xMax, position.y, position.xMax - arrowRect.xMax, position.height);

            key.stringValue = EditorGUI.TextField(keyRect, key.stringValue);
            if (string.IsNullOrEmpty(key.stringValue))
                EditorGUI.LabelField(keyRect, "  your_firebase_key", EditorStyles.centeredGreyMiniLabel);
            EditorGUI.LabelField(arrowRect, "→", EditorStyles.centeredGreyMiniLabel);

            BuildOptions(property.serializedObject.targetObject as TNGameAdsConfig, target.stringValue,
                out var values, out var labels);
            var index = Mathf.Max(0, values.IndexOf(target.stringValue));
            var newIndex = EditorGUI.Popup(targetRect, index, labels.ToArray());
            if (newIndex != index) target.stringValue = values[newIndex];

            EditorGUI.indentLevel = indent;
            EditorGUI.EndProperty();
        }

        static void BuildOptions(TNGameAdsConfig config, string current, out List<string> values, out List<string> labels)
        {
            values = new List<string> { "" };
            labels = new List<string> { "Choose… (Chọn…)" };

            foreach (var field in RemoteValueMapper.RemotableFields)
            {
                values.Add(field);
                // The button shows only the last segment, so it must be unambiguous. (Nút chỉ hiện phần cuối, nên phải rõ nghĩa.)
                labels.Add($"Config field (Trường cấu hình)/{field}");
            }

            var providers = new List<string> { AdsProviderIds.AdMob, AdsProviderIds.LevelPlay };
            if (config != null && config.providers != null)
            {
                foreach (var p in config.providers)
                {
                    if (p == null || string.IsNullOrWhiteSpace(p.providerId)) continue;
                    var id = p.providerId.Trim().ToLowerInvariant();
                    if (!providers.Contains(id)) providers.Add(id);
                }
            }

            foreach (var provider in providers)
            foreach (var platform in RemoteValueMapper.AdUnitIdPlatforms)
            foreach (var slot in RemoteValueMapper.AdUnitIdSlots)
            {
                values.Add($"{provider}.{platform}.{slot}");
                var platformLabel = platform == "current" ? "current (nền tảng đang chạy)" : platform;
                labels.Add($"Ad unit id (ID quảng cáo)/{provider}/{platformLabel}/{provider}.{platform}.{slot}");
            }

            // Keep a value typed elsewhere (custom provider...). (Giữ giá trị không có trong danh sách.)
            if (!string.IsNullOrEmpty(current) && !values.Contains(current))
            {
                values.Add(current);
                labels.Add(current);
            }
        }
    }
}
