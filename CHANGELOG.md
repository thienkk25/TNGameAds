# Changelog (Nhật ký thay đổi)

All notable changes to this package are documented here. Format: [Keep a Changelog](https://keepachangelog.com), versioning: [SemVer](https://semver.org).
(Mọi thay đổi đáng chú ý của package được ghi tại đây.)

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
