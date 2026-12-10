using UnityEngine;
using UnityEngine.Events;

namespace TNGameAds
{
    /// <summary>
    /// Call <see cref="Show"/> from a UnityEvent (e.g. a "Next level" button). <see cref="onClosed"/> always
    /// fires, whether an ad was shown or not. (Gọi Show từ UnityEvent; onClosed luôn được gọi.)
    /// </summary>
    [AddComponentMenu("TNGameAds/Interstitial Trigger")]
    public sealed class TNInterstitialTrigger : MonoBehaviour
    {
        public string placement = "interstitial";
        [Tooltip("Load the ad when this object appears, so it is ready by the time Show is called (needed when " +
                 "Interstitial Load Mode is OnDemand). (Tải quảng cáo khi object xuất hiện — cần khi đặt OnDemand.)")]
        public bool loadOnEnable = true;
        [Tooltip("Continue your flow here (load next level...). (Tiếp tục luồng game ở đây.)")]
        public UnityEvent onClosed = new UnityEvent();

        void OnEnable()
        {
            if (loadOnEnable) Load();
        }

        /// <summary>Loads the ad now, e.g. from a UnityEvent. (Tải quảng cáo ngay.)</summary>
        public void Load() => TNAds.Load(AdFormat.Interstitial, placement);

        public void Show() => TNAds.ShowInterstitial(placement, _ => onClosed.Invoke());
    }
}
