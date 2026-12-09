# Changelog (Nhật ký thay đổi)

All notable changes to this package are documented here. Format: [Keep a Changelog](https://keepachangelog.com), versioning: [SemVer](https://semver.org).
(Mọi thay đổi đáng chú ý của package được ghi tại đây.)

## [1.3.0] - 2026-12-09

### Added (Thêm mới)
- Firebase Remote Config with **your own parameter names**: config `firebaseRemoteConfig.keyMappings` (`RemoteKeyMapping` remote key → config field or ad unit id `provider.platform.slot`, platform `android` / `ios` / `current`), with a dropdown in the Inspector. The `tnads_` prefix stays optional. (Dùng tên tham số Remote Config của game thay vì bắt buộc `tnads_`.)
- `TNAds.ApplyRemoteValues(values, mappings, keyPrefix, jsonKey)`, `RemoteValueMapper.Map` / `RemotableFields`, `RemoteSettingsPatch`, `TNGameAdsConfig.TrySetAdUnitId`. (API cho ánh xạ tên tham số.)

## [1.2.0] - 2026-12-07

### Added (Thêm mới)
- Firebase Remote Config bridge `TNFirebaseRemoteConfig` (optional assembly `TNGameAds.Firebase`, define `TNGAMEADS_FIREBASE_RC`, compiled only when the Firebase Remote Config SDK is detected): parameters `tnads_<field>` + whole-JSON `tnads_config`, fetch + activate at startup, offline cache of the last values, real-time updates (Firebase Unity SDK 11+, define `TNGAMEADS_FIREBASE_RC_REALTIME`). (Cầu nối Firebase Remote Config.)
- Config section `firebaseRemoteConfig` (`FirebaseRemoteConfigOptions`). (Mục cấu hình Firebase.)
- `TNAds.ApplyRemoteValues(values, keyPrefix, jsonKey)` and `RemoteValueMapper` for any key/value remote config service. (Áp dụng tham số dạng key/giá trị.)
- `TNAds.IsWaitingForRemoteSettings`, `TNAds.ProceedWithoutRemoteSettings()`. (Khởi động luôn khi nguồn cấu hình lỗi.)
- Editor: SDK status and inspector hints for Firebase Remote Config. (Trạng thái SDK và gợi ý trong Inspector.)
- Load modes per format: config `rewardedLoadMode` / `interstitialLoadMode` (`AdLoadMode.Preload` default, or `OnDemand`), `rewardedOnDemandWait` / `interstitialOnDemandWait`; `TNAds.Load(AdFormat)`, `TNAds.IsWaitingToShow`. OnDemand ads load only when asked, are not reloaded after a show and stop retrying after 3 failures. (Chế độ tải cho từng loại, tránh tải thừa.)
- `Load On Enable` on `TNRewardedButton` and `TNInterstitialTrigger`, `TNInterstitialTrigger.Load()`. (Component tự tải khi xuất hiện.)

### Changed (Thay đổi)
- Several `ApplyRemoteSettings` calls before init are now all applied in order (previously only the last one). (Nhiều lần gọi trước khi khởi tạo đều được áp dụng theo thứ tự.)

## [1.1.0] - 2026-12-04

### Added (Thêm mới)
- Server-side reward verification (SSV): `TNAds.SetUserId`, `customData` on `ShowRewarded`, AdMob `ServerSideVerificationOptions`, LevelPlay user id / dynamic user id. (Xác thực phần thưởng phía server.)
- `AdResult.Reward` (`AdReward` type + amount) reported by AdMob, LevelPlay and Mock. (Thông tin phần thưởng từ SDK.)
- `TNAds.ApplyRemoteSettings(json)` + config `waitForRemoteSettings` / `remoteSettingsTimeout`; runtime config copy so the asset is never modified. (Cấu hình từ server.)
- Fallback chain: config `fallbackProviders`, `CompositeAdsProvider` (load / show / banner waterfall). (Chuỗi provider dự phòng.)
- Optional adapter interfaces `IServerSideVerificationProvider`, `IAdFormatSupport`; listener `OnAdRewarded`. (Interface tuỳ chọn cho adapter.)
- README section "Using your own server". (Mục README "Dùng server riêng".)
- Native ads (Quảng cáo gốc):
  - A. Native overlay: `TNAds.ShowNativeOverlay` / `HideNativeOverlay`, `NativeOverlayOptions` (template, position, colors), AdMob `NativeOverlayAd`, `TNNativeAdSpot` component. (Overlay mẫu của SDK.)
  - B. Custom native: `TNAds.LoadNativeAd` / `LoadNativeAdAsync` → `TNNativeAd` (impression / click tracking, click URL), `ICustomNativeAdProvider` for your own server, `TNNativeAdView` component. (Dữ liệu để tự dựng UI.)
  - Config `enableNative` + `native` ad unit id; Mock overlay + `MockAdsProvider.SampleNativeAd`; native in the fallback chain. (Cấu hình, Mock, chuỗi dự phòng.)

### Changed (Thay đổi)
- Package now depends on the built-in `unitywebrequest` / `unitywebrequesttexture` modules (native tracking and images). (Phụ thuộc module built-in cho native.)
- `TNAds.Initialize` now works on a runtime copy of the config; read the live settings from `TNAds.Config`. (Khởi tạo dùng bản sao cấu hình.)
- Adapters that implement `IAdsProviderListener` must add `OnAdRewarded` (only relevant if you implemented the listener yourself). (Ai tự implement listener cần thêm `OnAdRewarded`.)

## [1.0.0] - 2026-12-04

### Added (Thêm mới)
- `TNAds` static API: Rewarded, Interstitial, Banner, Ad-Free, async/await variants. (API tĩnh `TNAds`.)
- Provider-independent `IAdsProvider` interface + `AdsProviderRegistry`. (Interface adapter độc lập nhà cung cấp.)
- Adapters: AdMob (Google Mobile Ads v9+, UMP consent) and Unity LevelPlay 9.x. (Adapter AdMob và LevelPlay.)
- Mock provider with on-screen simulation for the Editor. (Provider giả lập cho Editor.)
- `TNGameAdsConfig` ScriptableObject with per-provider, per-platform ad unit ids. (File cấu hình.)
- Auto-initialize from `Resources/TNGameAdsConfig`. (Tự khởi tạo.)
- Preload + exponential retry, interstitial frequency cap (first delay, cooldown, every Nth). (Tải trước, tự tải lại, giới hạn tần suất.)
- Ad-Free service with pluggable storage. (Dịch vụ Không quảng cáo.)
- Pause game during full-screen ads, analytics events, impression-level revenue. (Tạm dừng game, sự kiện, doanh thu.)
- Components: Rewarded Button, Banner Spot, Interstitial Trigger, Ad-Free Toggle. (Component kéo-thả.)
- Editor: Project Settings page, custom inspector, automatic SDK detection and scripting defines. (Công cụ Editor.)
- EditMode + PlayMode tests, Quick Start sample. (Test và sample.)
