using System;
using System.Collections.Generic;

namespace TNGameAds
{
    /// <summary>
    /// Maps provider ids to factories. Adapters register themselves at startup, so the core assembly
    /// never references any ad SDK. (Bảng đăng ký provider — adapter tự đăng ký, core không phụ thuộc SDK.)
    /// </summary>
    /// <example>
    /// <code>
    /// [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    /// static void Register() => AdsProviderRegistry.Register("mysdk", () => new MySdkProvider());
    /// </code>
    /// </example>
    public static class AdsProviderRegistry
    {
        static readonly Dictionary<string, Func<IAdsProvider>> Factories =
            new Dictionary<string, Func<IAdsProvider>>(StringComparer.OrdinalIgnoreCase)
            {
                { AdsProviderIds.Mock, () => new MockAdsProvider() }
            };

        /// <summary>Registers (or replaces) a provider factory. (Đăng ký hoặc thay thế provider.)</summary>
        public static void Register(string id, Func<IAdsProvider> factory)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("Provider id is empty", nameof(id));
            Factories[id.Trim()] = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        public static bool IsRegistered(string id) => !string.IsNullOrEmpty(id) && Factories.ContainsKey(id.Trim());

        public static IEnumerable<string> RegisteredIds => Factories.Keys;

        /// <summary>Creates a provider or returns null if the id is unknown. (Tạo provider theo id.)</summary>
        public static IAdsProvider Create(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return Factories.TryGetValue(id.Trim(), out var factory) ? factory() : null;
        }
    }
}
