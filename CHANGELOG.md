# Changelog (Nhật ký thay đổi)

All notable changes to this package are documented here. Format: [Keep a Changelog](https://keepachangelog.com), versioning: [SemVer](https://semver.org).
(Mọi thay đổi đáng chú ý của package được ghi tại đây.)

## [1.4.0] - 2026-12-10

### Added (Thêm mới)
- **Any number of ad unit ids per format**: `AdUnitIds.rewardedUnits` / `interstitialUnits` / `bannerUnits` / `nativeUnits` (`AdUnit`: placement, id, load mode), with an **Add id** button in the Inspector. An id can belong to a placement, or back up another id when it has no ad. Existing configs keep working. (Mỗi loại quảng cáo thêm được bao nhiêu ID tuỳ ý: theo vị trí, hoặc dự phòng cho nhau. Cấu hình cũ vẫn dùng được.)
- `TNAds.Load(format, placement)`, `IsRewardedReadyFor(placement)`, `IsInterstitialReadyFor(placement)`. (API theo vị trí.)
- Remote key mapping targets with a placement: `admob.android.rewarded.revive`. (Ánh xạ ID của từng vị trí.)
- **Fallback per placement** (`AdUnit.fallback` / `fallbackPlacement`, column *If no ad*): the default id, nothing, or another placement. (Chọn ID dự phòng cho từng vị trí: ID mặc định, không có, hoặc vị trí khác.)
- Load mode for banner and native: config `bannerLoadMode` / `nativeLoadMode` (default `OnDemand`) and per id; `Preload` loads them hidden so they show at once. `TNAds.Load` works for them too. (Chế độ tải cho banner và native.)
- For adapters: `IPreloadProvider`, `IMultiAdUnitProvider`, `AdSlotInfo`, `AdUnitWaterfall`. (Cho người viết adapter.)

### Changed (Thay đổi)
- Inspector: the free-text **All Provider Profiles** and **Fallback Providers** lists are replaced by **Backup networks**, picked from the networks found in the project; saved ids of an unknown network are pointed out and can be removed. (Thay hai danh sách gõ tay bằng **Mạng dự phòng** chọn từ các mạng có thật; ID của mạng không tồn tại được cảnh báo và xoá được.)
- Inspector: each provider shows only the fields it uses (no App Key for AdMob, no Native for LevelPlay), and a button opens the Google Mobile Ads settings for the AdMob App ID. (Mỗi provider chỉ hiện ô nó dùng; có nút mở chỗ điền App ID của AdMob.)
- `AdEventInfo.Placement` of load events is the placement when its own id is loading (previously always null). (Sự kiện tải có tên vị trí khi tải ID riêng.)
- LevelPlay ad objects are created on the first load. (Đối tượng LevelPlay chỉ tạo khi tải lần đầu.)

### Fixed (Sửa lỗi)
- AdMob native revenue reported the placement of the last full-screen ad. (Doanh thu native của AdMob ghi nhầm vị trí.)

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
