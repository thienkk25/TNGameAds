using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using UnityEditor;

namespace TNGameAds.Editor
{
    /// <summary>
    /// Ad networks this project can use: the built-in ones plus every <see cref="IAdsProvider"/> class found in the
    /// project, so nobody has to type a name. (Các mạng quảng cáo dùng được: có sẵn và provider tự viết trong project —
    /// không cần gõ tên.)
    /// </summary>
    static class AdNetworks
    {
        static List<string> _custom;

        /// <summary>Every network id, lower case. (Tất cả mã mạng, chữ thường.)</summary>
        public static IEnumerable<string> All =>
            new[] { AdsProviderIds.AdMob, AdsProviderIds.LevelPlay, AdsProviderIds.Mock }
                .Concat(AdsProviderRegistry.RegisteredIds.Select(Normalize))
                .Concat(_custom ??= FindCustom())
                .Distinct();

        public static bool Exists(string id) => All.Contains(Normalize(id));

        public static string Normalize(string id) => (id ?? "").Trim().ToLowerInvariant();

        static List<string> FindCustom()
        {
            var ids = new List<string>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<IAdsProvider>())
            {
                if (!type.IsClass || type.IsAbstract || type.ContainsGenericParameters ||
                    typeof(UnityEngine.Object).IsAssignableFrom(type) ||
                    type.Assembly.GetName().Name.StartsWith("TNGameAds", StringComparison.Ordinal)) continue;
                try
                {
                    // Reads Id without running the constructor, which may start the SDK.
                    // (Đọc Id mà không chạy constructor, vì constructor có thể khởi động SDK.)
                    var id = Normalize(((IAdsProvider)FormatterServices.GetUninitializedObject(type)).Id);
                    if (id.Length > 0) ids.Add(id);
                }
                catch (Exception)
                {
                    // Its Id needs the constructor: listed only in Play mode, once registered.
                    // (Id cần constructor: chỉ hiện khi Play, sau khi đã đăng ký.)
                }
            }

            return ids;
        }
    }
}
