using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace TNGameAds
{
    /// <summary>
    /// B. Shows a custom native ad in YOUR own UI: drag your Texts / RawImages / Buttons into the fields.
    /// For TextMeshPro use the string events (e.g. onHeadline → TMP_Text.text).
    /// Loads on enable, records the impression when shown, handles clicks, Ad-Free and cleanup.
    /// (Hiện quảng cáo gốc trong giao diện của bạn: kéo Text / RawImage / Button vào các ô.
    /// Dùng TextMeshPro thì nối các sự kiện chuỗi. Tự tải, tự ghi lượt hiển thị, xử lý bấm, Ad-Free và dọn dẹp.)
    /// </summary>
    [AddComponentMenu("TNGameAds/Native Ad View")]
    public sealed class TNNativeAdView : MonoBehaviour
    {
        [Serializable] public sealed class StringEvent : UnityEvent<string> { }

        public string placement = "native";
        [Tooltip("Load when this object is enabled. (Tự tải khi object bật.)")]
        public bool loadOnEnable = true;
        [Tooltip("Load a new ad every N seconds, and retry after no fill. 0 = off. (Làm mới sau N giây, 0 = tắt.)")]
        [Min(0)] public float refreshSeconds;
        [Tooltip("Shown only while an ad is loaded (must be a CHILD, not this object). " +
                 "(Chỉ hiện khi có quảng cáo — phải là object con.)")]
        public GameObject contentRoot;

        [Header("Texts (Chữ)")]
        public Text headlineText;
        public Text bodyText;
        public Text callToActionText;
        public Text advertiserText;

        [Header("Images (Ảnh)")]
        public RawImage iconImage;
        public RawImage mainImage;

        [Header("Click (Bấm)")]
        [Tooltip("Buttons that open the ad, e.g. the CTA button and the whole card. (Các nút mở quảng cáo.)")]
        public Button[] clickTargets = new Button[0];

        [Header("TextMeshPro / custom (TMP / tuỳ chỉnh)")]
        public StringEvent onHeadline = new StringEvent();
        public StringEvent onBody = new StringEvent();
        public StringEvent onCallToAction = new StringEvent();
        public StringEvent onAdvertiser = new StringEvent();

        [Header("Events (Sự kiện)")]
        public UnityEvent onAdLoaded = new UnityEvent();
        [Tooltip("No ad to show (no fill, Ad-Free, disabled...). (Không có quảng cáo.)")]
        public UnityEvent onNoAd = new UnityEvent();

        int _request;
        bool _waitingForInit;
        Coroutine _refresh;
        Texture2D _iconTexture, _mainTexture;

        /// <summary>The ad on screen, or null. (Quảng cáo đang hiện.)</summary>
        public TNNativeAd CurrentAd { get; private set; }
        /// <summary>Result of the last load. (Kết quả lần tải gần nhất.)</summary>
        public NativeAdResult LastResult { get; private set; }

        void Awake()
        {
            foreach (var button in clickTargets)
                if (button != null)
                    button.onClick.AddListener(Click);
            SetContentVisible(false);
        }

        void OnEnable()
        {
            TNAds.OnAdFreeChanged += OnAdFreeChanged;
            if (loadOnEnable) Load();
        }

        void OnDisable()
        {
            TNAds.OnAdFreeChanged -= OnAdFreeChanged;
            StopWaitingForInit();
            Clear();
        }

        void OnDestroy()
        {
            foreach (var button in clickTargets)
                if (button != null)
                    button.onClick.RemoveListener(Click);
            Clear();
        }

        void OnValidate()
        {
            if (contentRoot == gameObject)
            {
                Debug.LogWarning("[TNGameAds] TNNativeAdView.contentRoot must be a child object, not the view itself. " +
                                 "(contentRoot phải là object con.)", this);
                contentRoot = null;
            }
        }

        // ------------------------------------------------------------------ public

        /// <summary>Loads (or reloads) an ad. The current ad stays until the new one arrives. (Tải quảng cáo mới.)</summary>
        public void Load()
        {
            if (!isActiveAndEnabled) return;
            var id = ++_request;
            TNAds.LoadNativeAd(placement, result => OnLoaded(id, result));
        }

        /// <summary>Opens the ad (wire it to your own button if you don't use clickTargets). (Mở quảng cáo.)</summary>
        public void Click() => CurrentAd?.PerformClick();

        /// <summary>Removes the ad from the view and releases it. (Gỡ quảng cáo và giải phóng.)</summary>
        public void Clear()
        {
            _request++;
            StopAllCoroutines();
            _refresh = null;
            ReleaseAd();
            SetContentVisible(false);
        }

        // ------------------------------------------------------------------ internals

        void OnLoaded(int id, NativeAdResult result)
        {
            if (id != _request || !isActiveAndEnabled)
            {
                result.Ad?.Dispose(); // stale (cũ, không dùng nữa)
                return;
            }

            LastResult = result;
            if (result.IsLoaded)
            {
                Bind(result.Ad);
                Raise(onAdLoaded);
                ScheduleRefresh();
                return;
            }

            if (result.Status == AdShowStatus.NotInitialized && TNAds.State != AdsInitState.Failed)
            {
                WaitForInit();
                return;
            }

            if (CurrentAd == null)
            {
                SetContentVisible(false);
                Raise(onNoAd);
            }

            if (result.Status == AdShowStatus.NotReady) ScheduleRefresh();
        }

        void Bind(TNNativeAd ad)
        {
            ReleaseAd();
            CurrentAd = ad;
            var data = ad.Data;

            SetText(headlineText, onHeadline, data.headline);
            SetText(bodyText, onBody, data.body);
            SetText(callToActionText, onCallToAction, data.callToAction);
            SetText(advertiserText, onAdvertiser, data.advertiser);
            LoadImage(iconImage, data.iconUrl, ad, true);
            LoadImage(mainImage, data.imageUrl, ad, false);

            SetContentVisible(true);
            ad.RecordImpression();
        }

        void ReleaseAd()
        {
            CurrentAd?.Dispose();
            CurrentAd = null;
            if (iconImage != null && iconImage.texture == _iconTexture) iconImage.texture = null;
            if (mainImage != null && mainImage.texture == _mainTexture) mainImage.texture = null;
            DestroyTexture(ref _iconTexture);
            DestroyTexture(ref _mainTexture);
        }

        static void SetText(Text text, StringEvent evt, string value)
        {
            value = value ?? string.Empty;
            if (text != null)
            {
                text.text = value;
                text.gameObject.SetActive(value.Length > 0);
            }

            try
            {
                evt?.Invoke(value);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }
        }

        void LoadImage(RawImage target, string url, TNNativeAd ad, bool isIcon)
        {
            if (target == null) return;
            target.enabled = false;
            if (string.IsNullOrEmpty(url)) return;
            StartCoroutine(DownloadImage(target, url, ad, isIcon));
        }

        IEnumerator DownloadImage(RawImage target, string url, TNNativeAd ad, bool isIcon)
        {
            using (var request = UnityWebRequestTexture.GetTexture(url))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    TNAdsLog.Warn($"Native image failed ({url}): {request.error}");
                    yield break;
                }

                var texture = DownloadHandlerTexture.GetContent(request);
                if (ad != CurrentAd || target == null)
                {
                    Destroy(texture);
                    yield break;
                }

                if (isIcon)
                {
                    DestroyTexture(ref _iconTexture);
                    _iconTexture = texture;
                }
                else
                {
                    DestroyTexture(ref _mainTexture);
                    _mainTexture = texture;
                }

                target.texture = texture;
                target.enabled = true;
            }
        }

        void ScheduleRefresh()
        {
            if (refreshSeconds <= 0f) return;
            if (_refresh != null) StopCoroutine(_refresh);
            _refresh = StartCoroutine(RefreshAfter(refreshSeconds));
        }

        IEnumerator RefreshAfter(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            _refresh = null;
            Load();
        }

        void WaitForInit()
        {
            if (_waitingForInit) return;
            _waitingForInit = true;
            TNAds.OnInitialized += OnTNAdsInitialized;
        }

        void StopWaitingForInit()
        {
            if (!_waitingForInit) return;
            _waitingForInit = false;
            TNAds.OnInitialized -= OnTNAdsInitialized;
        }

        void OnTNAdsInitialized(bool ok)
        {
            StopWaitingForInit();
            if (ok) Load();
        }

        void OnAdFreeChanged(bool adFree)
        {
            if (adFree)
            {
                Clear();
                Raise(onNoAd);
            }
            else if (loadOnEnable)
            {
                Load();
            }
        }

        void SetContentVisible(bool visible)
        {
            if (contentRoot != null && contentRoot != gameObject && contentRoot.activeSelf != visible)
                contentRoot.SetActive(visible);
        }

        static void DestroyTexture(ref Texture2D texture)
        {
            if (texture != null) Destroy(texture);
            texture = null;
        }

        static void Raise(UnityEvent evt)
        {
            try
            {
                evt?.Invoke();
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }
        }
    }
}
