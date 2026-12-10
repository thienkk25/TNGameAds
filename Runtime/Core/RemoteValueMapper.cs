using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace TNGameAds
{
    /// <summary>
    /// One of YOUR remote parameters and what it controls. <see cref="target"/> is a TNGameAdsConfig field
    /// (<c>interstitialCooldown</c>) or an ad unit id <c>provider.platform.slot</c>
    /// (<c>admob.android.rewarded</c>, <c>levelplay.ios.appKey</c>, <c>admob.current.banner</c> — current = the platform
    /// the game runs on, handy with a Firebase platform condition). Add a placement for the id of that placement:
    /// <c>admob.android.rewarded.revive</c>.
    /// (Một tham số của game và thứ nó điều khiển: một trường cấu hình hoặc một ID quảng cáo provider.nền tảng.loại.)
    /// </summary>
    [Serializable]
    public sealed class RemoteKeyMapping
    {
        [Tooltip("Parameter name in your remote config, e.g. inter_capping_time. (Tên tham số của game.)")]
        public string remoteKey = "";

        [Tooltip("Config field (interstitialCooldown) or ad unit id provider.platform.slot (admob.android.rewarded). " +
                 "(Trường cấu hình hoặc ID quảng cáo.)")]
        public string target = "";

        public RemoteKeyMapping() { }

        public RemoteKeyMapping(string remoteKey, string target)
        {
            this.remoteKey = remoteKey;
            this.target = target;
        }
    }

    /// <summary>
    /// Settings to apply: a JSON for config fields plus ad unit id changes.
    /// (Thay đổi cần áp dụng: JSON cho các trường cấu hình và danh sách ID quảng cáo.)
    /// </summary>
    public sealed class RemoteSettingsPatch
    {
        public struct AdUnitIdChange
        {
            public string ProviderId, Platform, Slot, Value;
        }

        /// <summary>JSON in ApplyRemoteSettings format, or null. (JSON, hoặc null.)</summary>
        public string Json;
        public readonly List<AdUnitIdChange> AdUnitIds = new List<AdUnitIdChange>();

        public bool IsEmpty => string.IsNullOrEmpty(Json) && AdUnitIds.Count == 0;

        /// <summary>Applies the JSON first, then the ad unit ids. (Áp dụng JSON trước, rồi tới ID quảng cáo.)</summary>
        public bool TryApply(TNGameAdsConfig config, out string error)
        {
            error = null;
            if (!string.IsNullOrEmpty(Json) && !config.TryApplyJson(Json, out error)) return false;
            foreach (var id in AdUnitIds)
            {
                if (!config.TrySetAdUnitId(id.ProviderId, id.Platform, id.Slot, id.Value, out error)) return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Turns flat key/value remote parameters (Firebase Remote Config, Unity Remote Config, your own server...) into the
    /// JSON accepted by <see cref="TNAds.ApplyRemoteSettings(string)"/>. Keys are <c>prefix + field name</c>, in
    /// snake_case or camelCase: <c>tnads_interstitial_cooldown = "45"</c> → <c>{"interstitialCooldown":45}</c>.
    /// Values are converted with the field's type; lists and nested objects take JSON (a list of strings also takes
    /// <c>"admob,levelplay"</c>). Pure logic, no SDK needed.
    /// (Đổi các tham số dạng key/giá trị thành JSON cho ApplyRemoteSettings. Key = tiền tố + tên trường, viết
    /// snake_case hay camelCase đều được. Giá trị được đổi theo kiểu của trường; danh sách / object nhận JSON.)
    /// </summary>
    public static class RemoteValueMapper
    {
        // Read once at startup, so a remote value could never take effect. (Chỉ đọc lúc khởi động nên không đổi từ xa được.)
        static readonly HashSet<string> LocalOnlyFields = new HashSet<string>(StringComparer.Ordinal)
        {
            "autoInitialize", "waitForRemoteSettings", "remoteSettingsTimeout", "firebaseRemoteConfig"
        };

        static readonly string[] AdUnitSlots = { "appKey", "rewarded", "interstitial", "banner", "native" };
        static readonly string[] AdUnitPlatforms = { "current", "android", "ios" };

        static Dictionary<string, FieldInfo> _fields;
        static List<string> _remotableFields;

        /// <summary>Config fields a remote parameter may set, in declaration order. (Các trường đổi được từ xa.)</summary>
        public static IReadOnlyList<string> RemotableFields
        {
            get
            {
                if (_remotableFields != null) return _remotableFields;
                var list = new List<string>();
                foreach (var f in typeof(TNGameAdsConfig).GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (f.IsNotSerialized || f.IsInitOnly || LocalOnlyFields.Contains(f.Name)) continue;
                    list.Add(f.Name);
                }

                _remotableFields = list;
                return list;
            }
        }

        /// <summary>Ad unit id slots: appKey, rewarded, interstitial, banner, native. (Các loại ID.)</summary>
        public static IReadOnlyList<string> AdUnitIdSlots => AdUnitSlots;

        /// <summary>Platforms of an ad unit id target: current, android, ios. (Nền tảng của ID.)</summary>
        public static IReadOnlyList<string> AdUnitIdPlatforms => AdUnitPlatforms;

        static Dictionary<string, FieldInfo> Fields
        {
            get
            {
                if (_fields != null) return _fields;
                var fields = new Dictionary<string, FieldInfo>(StringComparer.Ordinal);
                foreach (var f in typeof(TNGameAdsConfig).GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (f.IsNotSerialized || f.IsInitOnly) continue;
                    fields[Normalize(f.Name)] = f;
                }

                _fields = fields;
                return fields;
            }
        }

        /// <summary>"interstitial_cooldown", "interstitialCooldown" and "Interstitial-Cooldown" all become "interstitialcooldown".</summary>
        public static string Normalize(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var sb = new StringBuilder(name.Length);
            foreach (var c in name)
            {
                if (c == '_' || c == '-' || char.IsWhiteSpace(c)) continue;
                sb.Append(char.ToLowerInvariant(c));
            }

            return sb.ToString();
        }

        /// <summary>
        /// The TNGameAdsConfig field a key maps to, or null (wrong prefix / unknown field).
        /// (Trường cấu hình ứng với key, hoặc null.)
        /// </summary>
        public static string ResolveField(string key, string keyPrefix)
        {
            var prefix = keyPrefix ?? "";
            if (string.IsNullOrEmpty(key) || !key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
            return Fields.TryGetValue(Normalize(key.Substring(prefix.Length)), out var f) ? f.Name : null;
        }

        /// <summary>
        /// Builds the JSON for the keys that start with <paramref name="keyPrefix"/>. Values that cannot be converted are
        /// skipped and described in <paramref name="warnings"/>; the others still apply.
        /// (Tạo JSON từ các key bắt đầu bằng tiền tố. Giá trị lỗi bị bỏ qua và ghi vào warnings, các giá trị khác vẫn áp dụng.)
        /// </summary>
        /// <returns>The JSON, or null when no key matched. (JSON, hoặc null nếu không có key nào khớp.)</returns>
        public static string ToJson(IEnumerable<KeyValuePair<string, string>> values, string keyPrefix,
            ICollection<string> warnings = null) =>
            Map(values, keyPrefix ?? "", null, warnings).Json;

        /// <summary>
        /// Like <see cref="ToJson"/>, plus your own parameter names in <paramref name="mappings"/>. A mapped key is never
        /// read through the prefix. <paramref name="keyPrefix"/> null = only mapped keys.
        /// (Giống ToJson, thêm tên tham số riêng của game. keyPrefix null = chỉ dùng các tham số đã ánh xạ.)
        /// </summary>
        public static RemoteSettingsPatch Map(IEnumerable<KeyValuePair<string, string>> values, string keyPrefix,
            IEnumerable<RemoteKeyMapping> mappings, ICollection<string> warnings = null)
        {
            var patch = new RemoteSettingsPatch();
            if (values == null) return patch;

            var targets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (mappings != null)
            {
                foreach (var m in mappings)
                {
                    if (m == null || string.IsNullOrWhiteSpace(m.remoteKey) || string.IsNullOrWhiteSpace(m.target)) continue;
                    targets[m.remoteKey.Trim()] = m.target.Trim();
                }
            }

            var members = new SortedDictionary<string, string>(StringComparer.Ordinal);
            TNGameAdsConfig probe = null;
            try
            {
                foreach (var pair in values)
                {
                    var key = pair.Key;
                    if (string.IsNullOrEmpty(key)) continue;

                    if (targets.TryGetValue(key, out var target))
                    {
                        if (target.IndexOf('.') >= 0) AddAdUnitId(patch, key, target, pair.Value, warnings);
                        else if (!Fields.TryGetValue(Normalize(target), out var mappedField))
                            warnings?.Add($"{key}: no TNGameAdsConfig field '{target}' — ignored");
                        else AddMember(members, key, mappedField, pair.Value, warnings, ref probe);
                        continue;
                    }

                    if (keyPrefix == null || !key.StartsWith(keyPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    var name = key.Substring(keyPrefix.Length);
                    if (!Fields.TryGetValue(Normalize(name), out var field))
                    {
                        // Without a prefix every parameter of the game is scanned, so unknown keys are normal.
                        // (Không có tiền tố thì mọi tham số của game đều được quét, key lạ là bình thường.)
                        if (keyPrefix.Length > 0) warnings?.Add($"{key}: no TNGameAdsConfig field '{name}' — ignored");
                        continue;
                    }

                    AddMember(members, key, field, pair.Value, warnings, ref probe);
                }
            }
            finally
            {
                if (probe != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(probe);
                    else UnityEngine.Object.DestroyImmediate(probe);
                }
            }

            if (members.Count == 0) return patch;
            var sb = new StringBuilder("{");
            foreach (var m in members)
            {
                if (sb.Length > 1) sb.Append(',');
                sb.Append(Quote(m.Key)).Append(':').Append(m.Value);
            }

            patch.Json = sb.Append('}').ToString();
            return patch;
        }

        static void AddMember(SortedDictionary<string, string> members, string key, FieldInfo field, string value,
            ICollection<string> warnings, ref TNGameAdsConfig probe)
        {
            if (LocalOnlyFields.Contains(field.Name))
            {
                warnings?.Add($"{key}: '{field.Name}' is read at startup only — set it in the config asset");
                return;
            }

            if (!TryConvert(field.FieldType, value, out var json, out var isRawJson, out var error))
            {
                warnings?.Add($"{key}: {error} — ignored");
                return;
            }

            if (isRawJson && !IsValidMember(field.Name, json, ref probe))
            {
                warnings?.Add($"{key}: invalid JSON for '{field.Name}' — ignored");
                return;
            }

            members[field.Name] = json;
        }

        // target "admob.android.rewarded" (provider.platform.slot) or "admob.android.rewarded.revive" (+ placement)
        static void AddAdUnitId(RemoteSettingsPatch patch, string key, string target, string value, ICollection<string> warnings)
        {
            var parts = target.Split('.');
            if (parts.Length < 3 || parts[0].Trim().Length == 0)
            {
                warnings?.Add($"{key}: target '{target}' must be provider.platform.slot, e.g. admob.android.rewarded (or admob.android.rewarded.placement) — ignored");
                return;
            }

            var platform = parts[1].Trim();
            var slot = parts[2].Trim();
            if (Array.FindIndex(AdUnitPlatforms, p => string.Equals(p, platform, StringComparison.OrdinalIgnoreCase)) < 0)
            {
                warnings?.Add($"{key}: platform '{platform}' must be current, android or ios — ignored");
                return;
            }

            if (Array.FindIndex(AdUnitSlots, s => string.Equals(s, slot, StringComparison.OrdinalIgnoreCase)) < 0)
            {
                warnings?.Add($"{key}: '{slot}' must be appKey, rewarded, interstitial, banner or native — ignored");
                return;
            }

            if (parts.Length > 3)
            {
                // The id of one placement: admob.android.rewarded.revive. (ID của một vị trí.)
                var placement = string.Join(".", parts, 3, parts.Length - 3).Trim();
                if (placement.Length == 0 || string.Equals(slot, "appKey", StringComparison.OrdinalIgnoreCase))
                {
                    warnings?.Add($"{key}: target '{target}' must end with a placement of an ad format — ignored");
                    return;
                }

                slot += "." + placement;
            }

            patch.AdUnitIds.Add(new RemoteSettingsPatch.AdUnitIdChange
            {
                ProviderId = parts[0].Trim(),
                Platform = platform,
                Slot = slot,
                Value = value ?? ""
            });
        }

        static bool TryConvert(Type type, string raw, out string json, out bool isRawJson, out string error)
        {
            json = null;
            error = null;
            isRawJson = false;
            var value = raw ?? "";
            var trimmed = value.Trim();

            if (type == typeof(string))
            {
                json = Quote(value);
                return true;
            }

            if (type == typeof(bool))
            {
                if (TryParseBool(trimmed, out var b))
                {
                    json = b ? "true" : "false";
                    return true;
                }

                error = $"'{raw}' is not a boolean";
                return false;
            }

            if (type == typeof(int))
            {
                if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) &&
                    Math.Floor(d) == d && d >= int.MinValue && d <= int.MaxValue)
                {
                    json = ((int)d).ToString(CultureInfo.InvariantCulture);
                    return true;
                }

                error = $"'{raw}' is not a whole number";
                return false;
            }

            if (type == typeof(float) || type == typeof(double))
            {
                if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) &&
                    !double.IsNaN(d) && !double.IsInfinity(d))
                {
                    json = d.ToString("R", CultureInfo.InvariantCulture);
                    return true;
                }

                error = $"'{raw}' is not a number";
                return false;
            }

            if (type.IsEnum)
            {
                if (TryParseEnum(type, trimmed, out var number))
                {
                    json = number.ToString(CultureInfo.InvariantCulture);
                    return true;
                }

                error = $"'{raw}' is not one of {string.Join(", ", Enum.GetNames(type))}";
                return false;
            }

            if (trimmed.StartsWith("{", StringComparison.Ordinal) || trimmed.StartsWith("[", StringComparison.Ordinal))
            {
                json = trimmed;
                isRawJson = true;
                return true;
            }

            if (type == typeof(List<string>))
            {
                // "admob, levelplay" → ["admob","levelplay"]
                var sb = new StringBuilder("[");
                foreach (var part in trimmed.Split(','))
                {
                    var item = part.Trim();
                    if (item.Length == 0) continue;
                    if (sb.Length > 1) sb.Append(',');
                    sb.Append(Quote(item));
                }

                json = sb.Append(']').ToString();
                return true;
            }

            error = $"'{type.Name}' expects JSON";
            return false;
        }

        static bool TryParseBool(string value, out bool result)
        {
            switch (value.ToLowerInvariant())
            {
                case "true":
                case "1":
                case "yes":
                case "on":
                    result = true;
                    return true;
                case "false":
                case "0":
                case "no":
                case "off":
                    result = false;
                    return true;
                default:
                    result = false;
                    return false;
            }
        }

        static bool TryParseEnum(Type type, string value, out long number)
        {
            number = 0;
            if (value.Length == 0) return false;
            if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
            {
                var boxed = Enum.ToObject(type, n);
                if (!Enum.IsDefined(type, boxed)) return false;
                number = n;
                return true;
            }

            foreach (var name in Enum.GetNames(type))
            {
                if (!string.Equals(name, value, StringComparison.OrdinalIgnoreCase)) continue;
                number = Convert.ToInt64(Enum.Parse(type, name), CultureInfo.InvariantCulture);
                return true;
            }

            return false;
        }

        static bool IsValidMember(string fieldName, string json, ref TNGameAdsConfig probe)
        {
            if (probe == null) probe = TNGameAdsConfig.CreateDefault();
            try
            {
                JsonUtility.FromJsonOverwrite("{" + Quote(fieldName) + ":" + json + "}", probe);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>JSON string literal. (Chuỗi JSON có escape.)</summary>
        public static string Quote(string value)
        {
            var sb = new StringBuilder(value.Length + 2).Append('"');
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }

            return sb.Append('"').ToString();
        }
    }
}
