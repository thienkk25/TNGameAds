using UnityEngine;

namespace TNGameAds
{
    /// <summary>
    /// A. Shows the native overlay (SDK template) over this RectTransform while the object is active.
    /// Put an empty RectTransform in your Canvas where the ad should be. The overlay is drawn ON TOP of the Canvas.
    /// (Hiện native overlay đúng vị trí RectTransform này khi object bật. Overlay luôn nằm trên Canvas.)
    /// </summary>
    [AddComponentMenu("TNGameAds/Native Overlay Spot")]
    [RequireComponent(typeof(RectTransform))]
    public sealed class TNNativeAdSpot : MonoBehaviour
    {
        public string placement = "native";

        [Tooltip("Template and colors. Position is always taken from this RectTransform. " +
                 "(Mẫu và màu sắc. Vị trí luôn lấy theo RectTransform này.)")]
        public NativeOverlayOptions style = new NativeOverlayOptions();

        [Tooltip("Move the ad when this rect moves (scroll, animation, rotation). (Di chuyển quảng cáo theo rect.)")]
        public bool followRect = true;

        [Tooltip("Hide the ad when this object is disabled / destroyed. (Ẩn quảng cáo khi tắt object.)")]
        public bool hideOnDisable = true;

        readonly Vector3[] _corners = new Vector3[4];
        RectTransform _rect;
        Rect _lastRect;

        /// <summary>The last screen rect sent to the overlay, in pixels (origin bottom-left). (Vùng màn hình đã gửi.)</summary>
        public Rect ScreenRect => _lastRect;

        void OnEnable()
        {
            _rect = (RectTransform)transform;
            Show();
        }

        void LateUpdate()
        {
            if (!followRect) return;
            var r = ComputeScreenRect();
            if (Moved(r, _lastRect)) Show(r);
        }

        void OnDisable()
        {
            if (hideOnDisable) TNAds.HideNativeOverlay();
        }

        /// <summary>Re-sends the position and style (call after changing <see cref="style"/>). (Gửi lại vị trí và kiểu.)</summary>
        public void Show() => Show(ComputeScreenRect());

        void Show(Rect screenRect)
        {
            _lastRect = screenRect;
            var options = (style ?? new NativeOverlayOptions()).Clone();
            options.position = NativeOverlayPosition.Custom;
            options.screenRect = screenRect;
            TNAds.ShowNativeOverlay(options, placement);
        }

        Rect ComputeScreenRect()
        {
            if (_rect == null) _rect = (RectTransform)transform;
            var canvas = GetComponentInParent<Canvas>();
            Camera cam = null;
            if (canvas != null)
            {
                canvas = canvas.rootCanvas;
                if (canvas.renderMode != RenderMode.ScreenSpaceOverlay) cam = canvas.worldCamera;
            }

            _rect.GetWorldCorners(_corners);
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            foreach (var corner in _corners)
            {
                var p = RectTransformUtility.WorldToScreenPoint(cam, corner);
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }

            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        static bool Moved(Rect a, Rect b) =>
            Mathf.Abs(a.xMin - b.xMin) > 0.5f || Mathf.Abs(a.yMin - b.yMin) > 0.5f ||
            Mathf.Abs(a.width - b.width) > 0.5f || Mathf.Abs(a.height - b.height) > 0.5f;
    }
}
