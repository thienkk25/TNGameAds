using UnityEngine;

namespace TNGameAds
{
    /// <summary>
    /// Shows the banner while this object is active (e.g. put it in the main menu or gameplay scene).
    /// (Hiện banner khi object này bật — ví dụ đặt trong scene menu hoặc gameplay.)
    /// </summary>
    [AddComponentMenu("TNGameAds/Banner Spot")]
    public sealed class TNBannerSpot : MonoBehaviour
    {
        public BannerPosition position = BannerPosition.Bottom;
        public string placement = "banner";
        [Tooltip("Hide the banner when this object is disabled / destroyed. (Ẩn banner khi tắt object.)")]
        public bool hideOnDisable = true;

        void OnEnable() => TNAds.ShowBanner(position, placement);

        void OnDisable()
        {
            if (hideOnDisable) TNAds.HideBanner();
        }
    }
}
