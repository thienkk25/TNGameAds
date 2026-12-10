using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace TNGameAds
{
    /// <summary>
    /// No-code "Watch video (Xem video)" button. Add it to a UI Button, set the placement and hook
    /// <see cref="onRewarded"/> in the Inspector. (Nút "Xem video" không cần code.)
    /// </summary>
    [RequireComponent(typeof(Button))]
    [AddComponentMenu("TNGameAds/Rewarded Button")]
    public sealed class TNRewardedButton : MonoBehaviour
    {
        [Tooltip("Placement name: analytics, LevelPlay placements and the ad unit ids of this placement. (Tên vị trí quảng cáo; cũng để chọn ID riêng của vị trí.)")]
        public string placement = "rewarded_button";

        [Tooltip("Make the button non-interactable while no ad is ready. (Khoá nút khi chưa có quảng cáo.)")]
        public bool disableWhenNotReady = true;

        [Tooltip("Load the ad when this button appears (needed when Rewarded Load Mode is OnDemand). " +
                 "(Tải quảng cáo khi nút xuất hiện — cần khi đặt OnDemand.)")]
        public bool loadOnEnable = true;
        [Tooltip("Optional object shown while the ad is loading (spinner). (Hiển thị khi đang tải.)")]
        public GameObject loadingIndicator;

        [Tooltip("Called when the player earned the reward. (Gọi khi người chơi được thưởng.)")]
        public UnityEvent onRewarded = new UnityEvent();

        [Tooltip("Called when no reward was earned (closed early, not ready, failed). (Gọi khi không có thưởng.)")]
        public UnityEvent onNotRewarded = new UnityEvent();

        Button _button;
        bool _busy;

        void Awake()
        {
            _button = GetComponent<Button>();
            _button.onClick.AddListener(OnClick);
        }

        void OnEnable()
        {
            TNAds.OnRewardedAvailabilityChanged += OnAvailabilityChanged;
            if (loadOnEnable) TNAds.Load(AdFormat.Rewarded, placement);
            Refresh();
        }

        void OnDisable()
        {
            TNAds.OnRewardedAvailabilityChanged -= OnAvailabilityChanged;
        }

        void OnDestroy()
        {
            if (_button != null) _button.onClick.RemoveListener(OnClick);
        }

        void OnAvailabilityChanged(bool _) => Refresh();

        void Refresh()
        {
            var ready = TNAds.IsRewardedReadyFor(placement);
            if (_button != null && disableWhenNotReady) _button.interactable = ready && !_busy;
            if (loadingIndicator != null) loadingIndicator.SetActive(!ready);
        }

        void OnClick()
        {
            if (_busy) return;
            _busy = true;
            Refresh();
            TNAds.ShowRewarded(placement, result =>
            {
                _busy = false;
                if (this != null) Refresh();
                if (result.IsRewarded) onRewarded.Invoke();
                else onNotRewarded.Invoke();
            });
        }
    }
}
