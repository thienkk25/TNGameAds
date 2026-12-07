using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace TNGameAds
{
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

        static Dictionary<string, FieldInfo> _fields;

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
            ICollection<string> warnings = null)
        {
            if (values == null) return null;
            var prefix = keyPrefix ?? "";
            var members = new SortedDictionary<string, string>(StringComparer.Ordinal);
            TNGameAdsConfig probe = null;
            try
            {
                foreach (var pair in values)
                {
                    var key = pair.Key;
                    if (string.IsNullOrEmpty(key) || !key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    var name = key.Substring(prefix.Length);
                    if (!Fields.TryGetValue(Normalize(name), out var field))
                    {
                        // Without a prefix every parameter of the game is scanned, so unknown keys are normal.
                        // (Không có tiền tố thì mọi tham số của game đều được quét, key lạ là bình thường.)
                        if (prefix.Length > 0) warnings?.Add($"{key}: no TNGameAdsConfig field '{name}' — ignored");
                        continue;
                    }

                    if (LocalOnlyFields.Contains(field.Name))
                    {
                        warnings?.Add($"{key}: '{field.Name}' is read at startup only — set it in the config asset");
                        continue;
                    }

                    if (!TryConvert(field.FieldType, pair.Value, out var json, out var isRawJson, out var error))
                    {
                        warnings?.Add($"{key}: {error} — ignored");
                        continue;
                    }

                    if (isRawJson && !IsValidMember(field.Name, json, ref probe))
                    {
                        warnings?.Add($"{key}: invalid JSON for '{field.Name}' — ignored");
                        continue;
                    }

                    members[field.Name] = json;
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

            if (members.Count == 0) return null;
            var sb = new StringBuilder("{");
            foreach (var m in members)
            {
                if (sb.Length > 1) sb.Append(',');
                sb.Append(Quote(m.Key)).Append(':').Append(m.Value);
            }

            return sb.Append('}').ToString();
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
