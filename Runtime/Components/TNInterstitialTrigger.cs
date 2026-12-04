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
        [Tooltip("Continue your flow here (load next level...). (Tiếp tục luồng game ở đây.)")]
        public UnityEvent onClosed = new UnityEvent();

        public void Show() => TNAds.ShowInterstitial(placement, _ => onClosed.Invoke());
    }
}
