using UnityEngine;

namespace TNGameAds
{
    /// <summary>
    /// "Remove Ads" helper: call <see cref="Grant"/> from your IAP success event. Optionally hides objects
    /// (like the Remove Ads button) when the player is Ad-Free. (Hỗ trợ nút "Xoá quảng cáo".)
    /// </summary>
    [AddComponentMenu("TNGameAds/Ad-Free Toggle")]
    public sealed class TNAdFreeToggle : MonoBehaviour
    {
        [Tooltip("Objects hidden once the player is Ad-Free (e.g. Remove Ads button). (Ẩn khi đã Ad-Free.)")]
        public GameObject[] hideWhenAdFree;

        void OnEnable()
        {
            TNAds.OnAdFreeChanged += Apply;
            Apply(TNAds.IsAdFree);
        }

        void OnDisable() => TNAds.OnAdFreeChanged -= Apply;

        /// <summary>Call after a successful purchase. (Gọi sau khi mua thành công.)</summary>
        public void Grant() => TNAds.SetAdFree(true);

        /// <summary>For testing / refunds. (Dùng để test hoặc hoàn tiền.)</summary>
        public void Revoke() => TNAds.SetAdFree(false);

        void Apply(bool adFree)
        {
            if (hideWhenAdFree == null) return;
            foreach (var go in hideWhenAdFree)
                if (go != null) go.SetActive(!adFree);
        }
    }
}
