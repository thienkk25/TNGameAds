using UnityEngine;

namespace TNGameAds
{
    /// <summary>Prefixed logger. Info logs follow the config's verboseLogging. (Logger có tiền tố.)</summary>
    public static class TNAdsLog
    {
        const string Prefix = "[TNGameAds] ";

        public static bool Verbose { get; set; } = true;

        public static void Info(string message)
        {
            if (Verbose) Debug.Log(Prefix + message);
        }

        public static void Warn(string message) => Debug.LogWarning(Prefix + message);

        public static void Error(string message) => Debug.LogError(Prefix + message);

        public static void Exception(System.Exception e) => Debug.LogException(e);
    }
}
