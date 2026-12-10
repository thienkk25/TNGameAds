using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TNGameAds.Editor
{
    /// <summary>
    /// Ad unit ids of one platform: grouped full-screen / on screen, each format takes as many ids as you have.
    /// (ID quảng cáo của một nền tảng: chia nhóm toàn màn hình / trên màn hình, mỗi loại thêm bao nhiêu ID tuỳ ý.)
    /// </summary>
    [CustomPropertyDrawer(typeof(AdUnitIds))]
    public sealed class AdUnitIdsDrawer : PropertyDrawer
    {
        const float ButtonWidth = 24f;
        const float ModeWidth = 90f;
        const float FallbackWidth = 80f;
        const float Gap = 4f;
        const float GroupSpace = 6f; // above each group (phía trên mỗi nhóm)

        static readonly GUIContent RemoveButton = new GUIContent("−", "Remove this id. (Xoá ID này.)");

        static readonly GUIContent FallbackTitle = new GUIContent("If no ad",
            "What a placement uses when its own ids have no ad. (Dự phòng: vị trí dùng gì khi ID riêng hết quảng cáo.)");
        static readonly GUIContent ModeTitle = new GUIContent("Load mode", "When ads are loaded. (Khi nào tải quảng cáo.)");

        const string DefaultModeTooltip = "When to load the default id. Same setting as " +
            "Load Mode below: shared by Android, iOS and every provider. (Khi nào tải ID mặc định. Chính là mục Load Mode " +
            "bên dưới: dùng chung cho Android, iOS và mọi provider.)";

        /// <summary>One ad format; LoadMode: its field in the config. (Một loại quảng cáo.)</summary>
        sealed class Format
        {
            public string Field, Units, Label, LoadMode;
        }

        /// <summary>Formats that behave the same. (Nhóm các loại hoạt động giống nhau.)</summary>
        sealed class Group
        {
            public string Title, Note;
            public Format[] Formats;
        }

        static readonly Group[] Groups =
        {
            new Group
            {
                Title = "Full-screen (Toàn màn hình)",
                Formats = new[]
                {
                    new Format { Field = "rewarded", Units = "rewardedUnits", Label = "Rewarded", LoadMode = "rewardedLoadMode" },
                    new Format { Field = "interstitial", Units = "interstitialUnits", Label = "Interstitial", LoadMode = "interstitialLoadMode" }
                }
            },
            new Group
            {
                Title = "On screen (Trên màn hình)",
                Note = "one of each at a time (mỗi lúc một cái)",
                Formats = new[]
                {
                    new Format { Field = "banner", Units = "bannerUnits", Label = "Banner", LoadMode = "bannerLoadMode" },
                    new Format { Field = "native", Units = "nativeUnits", Label = "Native", LoadMode = "nativeLoadMode" }
                }
            }
        };

        static float Line => EditorGUIUtility.singleLineHeight;
        static float Step => Line + EditorGUIUtility.standardVerticalSpacing;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            if (!property.isExpanded) return Line;
            var provider = ProviderOf(property);
            var rows = Shows(provider, "appKey") ? 2 : 1; // foldout + app key (tiêu đề + app key)
            foreach (var group in Groups)
            {
                rows++; // title (tiêu đề nhóm)
                // default id + extra ids + add button (ID mặc định + các ID thêm + nút thêm)
                foreach (var f in group.Formats)
                    if (Shows(provider, f.Field)) rows += 2 + property.FindPropertyRelative(f.Units).arraySize;
            }

            return rows * Step + Groups.Length * GroupSpace;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var row = new Rect(position.x, position.y, position.width, Line);
            property.isExpanded = EditorGUI.Foldout(row, property.isExpanded, label, true);
            if (!property.isExpanded) return;

            EditorGUI.indentLevel++;
            var provider = ProviderOf(property);
            if (Shows(provider, "appKey"))
            {
                row.y += Step;
                EditorGUI.PropertyField(row, property.FindPropertyRelative("appKey"));
            }

            foreach (var group in Groups)
            {
                row.y += Step + GroupSpace;
                DrawTitle(row, group);
                EditorGUI.indentLevel++;
                foreach (var f in group.Formats)
                    if (Shows(provider, f.Field)) DrawFormat(ref row, property, f);
                EditorGUI.indentLevel--;
            }

            EditorGUI.indentLevel--;
        }

        /// <summary>
        /// Whether a provider uses this field: AdMob has no app key (its App ID is in the Google Mobile Ads settings),
        /// LevelPlay has no native ads. Unknown providers show everything.
        /// (Provider có dùng ô này không: AdMob không có app key, LevelPlay không có native; provider lạ thì hiện hết.)
        /// </summary>
        internal static bool Shows(string providerId, string field)
        {
            if (Same(providerId, AdsProviderIds.AdMob)) return field != "appKey";
            if (Same(providerId, AdsProviderIds.LevelPlay)) return field != "native";
            return true;
        }

        /// <summary>Id of the profile these ids belong to, or null. (Provider chứa bộ ID này, hoặc null.)</summary>
        static string ProviderOf(SerializedProperty ids)
        {
            var dot = ids.propertyPath.LastIndexOf('.');
            if (dot < 0) return null;
            return ids.serializedObject.FindProperty(ids.propertyPath.Substring(0, dot) + ".providerId")?.stringValue.Trim();
        }

        /// <summary>Title of a group. (Tên nhóm.)</summary>
        static void DrawTitle(Rect row, Group group)
        {
            var area = EditorGUI.IndentedRect(row);
            EditorGUI.DrawRect(new Rect(area.x, area.y - 3f, area.width, 1f), new Color(0.5f, 0.5f, 0.5f, 0.4f));
            var title = new GUIContent(group.Title);
            var width = EditorStyles.boldLabel.CalcSize(title).x;
            GUI.Label(new Rect(area.x, area.y, width, Line), title, EditorStyles.boldLabel);
            if (group.Note != null)
                GUI.Label(new Rect(area.x + width + Gap, area.y, IdEnd(row) - area.x - width - Gap, Line), group.Note,
                    EditorStyles.miniLabel);
            GUI.Label(FallbackRect(row), FallbackTitle, EditorStyles.miniLabel);
            GUI.Label(ModeRect(row), ModeTitle, EditorStyles.miniLabel);
        }

        static void DrawFormat(ref Rect row, SerializedProperty property, Format f)
        {
            var units = property.FindPropertyRelative(f.Units);
            var mode = property.serializedObject.FindProperty(f.LoadMode); // null outside the config asset (null nếu không nằm trong config)
            var idX = IdStart(row);
            var idEnd = IdEnd(row);
            row.y += Step;
            var count = units.arraySize > 0 ? $": {units.arraySize + 1} IDs" : "";
            // No fallback for the default id: use that space too. (ID mặc định không có dự phòng nên dùng luôn chỗ đó.)
            EditorGUI.PropertyField(new Rect(row.x, row.y, FallbackRect(row).xMax - row.x, Line), property.FindPropertyRelative(f.Field),
                new GUIContent(f.Label + count, "Default id: used by every placement without an id of its own. " +
                                        "(ID mặc định: dùng cho mọi vị trí không có ID riêng.)"));
            if (mode != null) ModeField(ModeRect(row), mode, DefaultModeTooltip);

            var removed = -1;
            for (var i = 0; i < units.arraySize; i++)
            {
                row.y += Step;
                if (DrawUnit(row, units, i)) removed = i;
            }

            row.y += Step;
            var add = GUI.Button(new Rect(idX, row.y, idEnd - idX, Line), $"+ Add {f.Label} id (Thêm ID)", EditorStyles.miniButton);

            if (removed >= 0) units.DeleteArrayElementAtIndex(removed);
            else if (add) Add(units);
        }

        static void Add(SerializedProperty units)
        {
            // A new element copies the previous one, so clear it. (Phần tử mới chép phần tử trước nên phải xoá trắng.)
            units.arraySize++;
            var unit = units.GetArrayElementAtIndex(units.arraySize - 1);
            unit.FindPropertyRelative("placement").stringValue = "";
            unit.FindPropertyRelative("id").stringValue = "";
            unit.FindPropertyRelative("loadMode").enumValueIndex = 0;
            unit.FindPropertyRelative("fallback").enumValueIndex = 0;
            unit.FindPropertyRelative("fallbackPlacement").stringValue = "";
        }

        /// <summary>placement | id | fallback | load mode | −. Returns true to remove it. (Trả true khi bấm xoá.)</summary>
        static bool DrawUnit(Rect row, SerializedProperty units, int index)
        {
            var unit = units.GetArrayElementAtIndex(index);
            var area = EditorGUI.IndentedRect(row);
            var indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;

            // The id column lines up with the default id above. (Cột ID thẳng hàng với ID mặc định ở trên.)
            var idX = IdStart(row);
            var idEnd = IdEnd(row);
            var mode = unit.FindPropertyRelative("loadMode");
            var indented = area.x + 14f;

            var placement = unit.FindPropertyRelative("placement");
            var id = unit.FindPropertyRelative("id");
            Field(new Rect(indented, row.y, idX - Gap - indented, Line), placement, "placement");
            Field(new Rect(idX, row.y, idEnd - idX, Line), id, "ad unit id");
            FallbackField(FallbackRect(row), units, unit);
            ModeField(ModeRect(row), mode, mode.tooltip);
            var remove = GUI.Button(new Rect(area.xMax - ButtonWidth, row.y, ButtonWidth, Line), RemoveButton);

            EditorGUI.indentLevel = indent;
            return remove;
        }

        static float IdStart(Rect row) => row.x + EditorGUIUtility.labelWidth + 2f;

        static float IdEnd(Rect row) => FallbackRect(row).x - Gap;

        static Rect FallbackRect(Rect row) =>
            new Rect(ModeRect(row).x - Gap - FallbackWidth, row.y, FallbackWidth, Line);

        static Rect ModeRect(Rect row) => new Rect(row.xMax - ButtonWidth - Gap - ModeWidth, row.y, ModeWidth, Line);

        /// <summary>Default / None / one of the other placements. (Mặc định / Không / một vị trí khác.)</summary>
        static void FallbackField(Rect rect, SerializedProperty units, SerializedProperty unit)
        {
            var own = unit.FindPropertyRelative("placement").stringValue.Trim();
            if (own.Length == 0)
            {
                // Already a backup of the default id. (Đã là ID dự phòng của ID mặc định.)
                GUI.Label(rect, "backup", EditorStyles.centeredGreyMiniLabel);
                return;
            }

            var mode = unit.FindPropertyRelative("fallback");
            var other = unit.FindPropertyRelative("fallbackPlacement");
            var values = new List<string> { null, null }; // Default, None
            var labels = new List<string> { "Default", "None" };
            for (var i = 0; i < units.arraySize; i++)
            {
                var name = units.GetArrayElementAtIndex(i).FindPropertyRelative("placement").stringValue.Trim();
                if (name.Length > 0 && !Same(name, own) && !values.Exists(v => Same(v, name))) AddOption(name, name);
            }

            var index = Mathf.Clamp(mode.enumValueIndex, 0, 1);
            if (mode.enumValueIndex == (int)AdFallbackMode.Placement)
            {
                var current = other.stringValue.Trim();
                index = values.FindIndex(2, v => Same(v, current));
                if (index < 0)
                {
                    index = values.Count;
                    AddOption(current, $"{current} (missing)"); // renamed or removed (đã đổi tên hoặc xoá)
                }
            }

            EditorGUI.BeginProperty(rect, GUIContent.none, mode);
            EditorGUI.BeginChangeCheck();
            index = EditorGUI.Popup(rect, index, labels.ToArray());
            if (EditorGUI.EndChangeCheck())
            {
                mode.enumValueIndex = Mathf.Min(index, (int)AdFallbackMode.Placement);
                other.stringValue = values[index] ?? "";
            }

            EditorGUI.EndProperty();
            GUI.Label(rect, new GUIContent("", mode.tooltip));

            void AddOption(string value, string label)
            {
                values.Add(value);
                labels.Add(label.Replace('/', '∕')); // "/" would open a submenu (dấu "/" sẽ tạo menu con)
            }
        }

        static bool Same(string a, string b) => string.Equals(a, b, System.StringComparison.OrdinalIgnoreCase);

        static void ModeField(Rect rect, SerializedProperty property, string tooltip)
        {
            var indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            // Not PropertyField: it would also draw the [Header] of the config field. (PropertyField sẽ vẽ cả [Header].)
            EditorGUI.BeginProperty(rect, GUIContent.none, property);
            EditorGUI.BeginChangeCheck();
            var value = EditorGUI.Popup(rect, property.enumValueIndex, property.enumDisplayNames);
            if (EditorGUI.EndChangeCheck()) property.enumValueIndex = value;
            EditorGUI.EndProperty();
            GUI.Label(rect, new GUIContent("", tooltip));
            EditorGUI.indentLevel = indent;
        }

        static void Field(Rect rect, SerializedProperty property, string placeholder)
        {
            EditorGUI.PropertyField(rect, property, GUIContent.none);
            // GUI.Label, not EditorGUI.LabelField: it must not take a control id, or the fields below get mixed up.
            // (Không dùng EditorGUI.LabelField vì nó chiếm control id, làm lẫn các ô phía dưới.)
            if (string.IsNullOrEmpty(property.stringValue))
                GUI.Label(rect, placeholder, EditorStyles.centeredGreyMiniLabel);
            GUI.Label(rect, new GUIContent("", property.tooltip));
        }
    }
}
