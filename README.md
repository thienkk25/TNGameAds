# TNGameAds

[![CI](https://github.com/thienkk25/TNGameAds/actions/workflows/ci.yml/badge.svg)](https://github.com/thienkk25/TNGameAds/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/thienkk25/TNGameAds)](https://github.com/thienkk25/TNGameAds/releases)

**One ads API for every Unity game. (Một API quảng cáo cho mọi game Unity.)**

TNGameAds is a Unity package that puts all ads behind one small, provider-independent API. Gameplay, Shop, Level and Reward code never call an ad SDK directly — they call `TNAds`. Switching from AdMob to LevelPlay (or to your own adapter) is a dropdown change in a config asset, not a code change.
(TNGameAds là package Unity gom toàn bộ quảng cáo vào một API nhỏ, không phụ thuộc nhà cung cấp. Code Gameplay, Shop, Level, Reward không bao giờ gọi SDK quảng cáo trực tiếp — chỉ gọi `TNAds`. Đổi từ AdMob sang LevelPlay (hoặc adapter riêng) chỉ là đổi một dropdown trong file cấu hình, không sửa code.)

```csharp
// Watch video (xem video) → get 100 coins (nhận 100 xu)
TNAds.ShowRewarded("free_coins", result =>
{
    if (result.IsRewarded) coins += 100;
});
```

---

## Table of contents (Mục lục)

- [Architecture (Kiến trúc)](#architecture-kiến-trúc)
- [Features (Tính năng)](#features-tính-năng)
- [Requirements (Yêu cầu)](#requirements-yêu-cầu)
- [Installation (Cài đặt)](#installation-cài-đặt)
- [Setting up keys and ad unit ids (Cài đặt key và ID quảng cáo)](#setting-up-keys-and-ad-unit-ids-cài-đặt-key-và-id-quảng-cáo)
- [Quick start in 3 steps (Bắt đầu nhanh 3 bước)](#quick-start-in-3-steps-bắt-đầu-nhanh-3-bước)
- [Usage (Cách dùng)](#usage-cách-dùng)
  - [Rewarded — Watch video (Xem video nhận thưởng)](#rewarded--watch-video-xem-video-nhận-thưởng)
  - [Interstitial (Quảng cáo toàn màn hình)](#interstitial-quảng-cáo-toàn-màn-hình)
  - [Banner (Quảng cáo biểu ngữ)](#banner-quảng-cáo-biểu-ngữ)
  - [Native ads (Quảng cáo gốc)](#native-ads-quảng-cáo-gốc)
  - [Loading strategy — avoid wasted loads (Chiến lược tải — tránh tải thừa)](#loading-strategy--avoid-wasted-loads-chiến-lược-tải--tránh-tải-thừa)
  - [Ad-Free / Remove Ads (Không quảng cáo)](#ad-free--remove-ads-không-quảng-cáo)
  - [async / await](#async--await)
  - [No-code components (Component không cần code)](#no-code-components-component-không-cần-code)
  - [Events, analytics and revenue (Sự kiện, analytics và doanh thu)](#events-analytics-and-revenue-sự-kiện-analytics-và-doanh-thu)
  - [Privacy and consent (Quyền riêng tư và đồng ý)](#privacy-and-consent-quyền-riêng-tư-và-đồng-ý)
  - [Debugging (Gỡ lỗi)](#debugging-gỡ-lỗi)
- [Configuration reference (Bảng cấu hình)](#configuration-reference-bảng-cấu-hình)
- [Show results (Kết quả hiển thị)](#show-results-kết-quả-hiển-thị)
- [Switching provider (Đổi nhà cung cấp)](#switching-provider-đổi-nhà-cung-cấp)
- [Using your own server (Dùng server riêng)](#using-your-own-server-dùng-server-riêng) — SSV, remote settings, fallback chain, Firebase Remote Config
- [Writing your own provider adapter (Viết adapter riêng)](#writing-your-own-provider-adapter-viết-adapter-riêng)
- [Testing in the Editor (Test trong Editor)](#testing-in-the-editor-test-trong-editor)
- [API reference (Tham chiếu API)](#api-reference-tham-chiếu-api)
- [Release checklist (Checklist phát hành)](#release-checklist-checklist-phát-hành)
- [CI and releases (CI và phát hành)](#ci-and-releases-ci-và-phát-hành)
- [Troubleshooting / FAQ (Xử lý sự cố / Hỏi đáp)](#troubleshooting--faq-xử-lý-sự-cố--hỏi-đáp)
- [Package layout (Cấu trúc package)](#package-layout-cấu-trúc-package)
- [License (Giấy phép)](#license-giấy-phép)

---

## Architecture (Kiến trúc)

```
┌──────────────────────────────────────────────────────────────┐
│ Unity Game (Game Unity)                                      │
│ Gameplay · Shop · Level · Reward System                      │
└───────────────────────────────┬──────────────────────────────┘
                                │  TNAds.ShowRewarded / ShowInterstitial / ShowBanner / ShowNativeOverlay / LoadNativeAd / SetAdFree
┌───────────────────────────────▼──────────────────────────────┐
│ TNGameAds                                                    │
│ ┌────────────┐ ┌──────────────┐ ┌────────────┐ ┌───────────┐ │
│ │ Rewarded   │ │ Interstitial │ │ Banner     │ │ Ad-Free   │ │
│ │ Nhận thưởng│ │ Toàn màn hình│ │ Biểu ngữ   │ │ Không QC  │ │
│ └────────────┘ └──────────────┘ └────────────┘ └───────────┘ │
│ Native (Quảng cáo gốc): SDK overlay · your own UI            │
│ Preload + retry · Frequency cap · Pause game · Events · ILRD │
└───────────────────────────────┬──────────────────────────────┘
                                │  IAdsProvider (provider-independent interface)
┌───────────────────────────────▼──────────────────────────────┐
│ Ads Provider Adapter (Adapter nhà cung cấp)                  │
│   AdMob (Google Ads SDK)  ·  LevelPlay (Mediation SDK)  ·  Mock (Editor)  ·  Your own │
└───────────────────────────────┬──────────────────────────────┘
                                │
┌───────────────────────────────▼──────────────────────────────┐
│ Ad Networks (Mạng quảng cáo)                                 │
│ Google · Unity Ads · AppLovin · Meta · … supported networks  │
└──────────────────────────────────────────────────────────────┘
```

**The rule (Quy tắc):** game code depends only on `TNAds`. Only the adapter knows the SDK. Replace the provider and the display logic in every game stays the same.
(Code game chỉ phụ thuộc `TNAds`. Chỉ adapter biết đến SDK. Thay provider thì logic hiển thị quảng cáo trong từng game vẫn giữ nguyên.)

---

## Features (Tính năng)

- **One API for 4 ad types** — Rewarded, Interstitial, Banner, Ad-Free. (Một API cho 4 loại: video thưởng, toàn màn hình, biểu ngữ, không quảng cáo.)
- **Native ads, two ways** — an SDK template overlay (AdMob), or ad data for your own UI (your server / own provider). (Quảng cáo gốc theo 2 cách: overlay mẫu của SDK, hoặc dữ liệu để tự dựng giao diện.)
- **Swap provider from config** — AdMob, LevelPlay, Mock, or your own adapter. (Đổi provider trong cấu hình.)
- **Zero-code start** — put the config in `Resources`, ads initialize themselves before the first scene. (Tự khởi tạo, không cần code.)
- **Preload or OnDemand per format** — instant ads where they matter, no wasted loads elsewhere; exponential retry. (Tải sẵn hoặc tải khi cần cho từng loại, tự tải lại khi lỗi.)
- **Interstitial frequency cap** — first-session delay, cooldown, "every Nth request", reset after rewarded. (Giới hạn tần suất.)
- **Ad-Free that just works** — persisted, hides the banner, blocks interstitials, keeps rewarded (optionally grants rewards instantly). (Không quảng cáo: tự lưu, ẩn banner, chặn interstitial.)
- **Safe callbacks** — always on the main thread, always exactly once, game exceptions never break the ads flow. (Callback luôn ở main thread, đúng 1 lần.)
- **Pause game during ads** — `Time.timeScale` and audio are paused and restored. (Tạm dừng game và âm thanh khi quảng cáo mở.)
- **Analytics + revenue (ILRD) events** — plug into Firebase / AppsFlyer / Adjust. (Sự kiện analytics và doanh thu từng lượt hiển thị.)
- **GDPR / UMP consent, CCPA, COPPA.** (Hỗ trợ quyền riêng tư.)
- **Works with your own server** — server-side reward verification (SSV), remote settings JSON, fallback chain to your own ads. (Hỗ trợ server riêng: xác thực phần thưởng, cấu hình từ server, chuỗi provider dự phòng.)
- **Firebase Remote Config built in** — change frequency, formats, provider and ids from the Firebase console, A/B test them, live updates, offline cache. (Tích hợp sẵn Firebase Remote Config: đổi tần suất, loại quảng cáo, provider, ID trên console, A/B test, cập nhật tức thì.)
- **Mock provider in the Editor** — test every flow without an SDK or internet. (Quảng cáo giả trong Editor.)
- **Auto SDK detection** — adapters compile only when their SDK is installed, no missing-reference errors. (Tự phát hiện SDK.)
- **No-code components** — Rewarded button, Banner spot, Interstitial trigger, Ad-Free toggle, Native overlay spot, Native ad view. (Component kéo-thả.)
- **Unit-tested core** (EditMode + PlayMode tests). (Lõi có unit test.)

---

## Requirements (Yêu cầu)

| | Version (Phiên bản) |
|---|---|
| Unity | 2021.3 LTS or newer (2021.3 LTS trở lên) — tested on Unity 6000.6 |
| Google Mobile Ads (AdMob) | v9 or newer — tested with 11.7.0 (tuỳ chọn / optional) |
| Unity LevelPlay | 9.x — tested with 9.7.1 (tuỳ chọn / optional) |
| Firebase Remote Config | Firebase Unity SDK with `FetchAsync(TimeSpan)` / `ActivateAsync` (7+); real-time updates need 11+ (tuỳ chọn / optional) |
| Platforms (Nền tảng) | Android, iOS (Editor uses the Mock provider) |

You only need the SDK of the provider you use. (Chỉ cần cài SDK của provider bạn dùng.)

---

## Installation (Cài đặt)

### 1. Add the package (Thêm package)

**Option A — Git URL (recommended / khuyến nghị):** `Window > Package Manager > + > Add package from git URL…`

```
https://github.com/thienkk25/TNGameAds.git
```

Pin a version with a tag (Cố định phiên bản bằng tag): `https://github.com/thienkk25/TNGameAds.git#v1.3.0`

**Option B — `Packages/manifest.json`:**

```json
{
  "dependencies": {
    "com.tn.gameads": "https://github.com/thienkk25/TNGameAds.git"
  }
}
```

**Option C — Local folder (Thư mục local):** clone the repo, then `Package Manager > + > Add package from disk…` and pick `package.json`.

### 2. Install the ad SDK you want (Cài SDK quảng cáo bạn muốn)

| Provider | How to install (Cách cài) |
|---|---|
| **AdMob** | Import the [Google Mobile Ads Unity plugin](https://github.com/googleads/googleads-mobile-unity/releases) (.unitypackage) or OpenUPM `com.google.ads.mobile`. Then set your **App ID** in `Assets > Google Mobile Ads > Settings`. (Nhập plugin rồi điền App ID trong Google Mobile Ads Settings.) |
| **LevelPlay** | `Package Manager > Unity Registry > Ads Mediation` (`com.unity.services.levelplay`, 9.x). Then use `Ads Mediation > Network Manager` to add networks (Google, Unity Ads, AppLovin, Meta, …). (Cài từ Unity Registry rồi thêm các mạng trong Network Manager.) |

TNGameAds detects installed SDKs and turns on the matching adapter automatically (`TNGAMEADS_ADMOB`, `TNGAMEADS_LEVELPLAY` scripting defines). Nothing to do by hand.
(TNGameAds tự phát hiện SDK đã cài và bật adapter tương ứng. Không cần làm tay.)

### 3. Create the config (Tạo cấu hình)

`Tools > TNGameAds > Settings` → **Create TNGameAds Config (Tạo cấu hình)**. This creates `Assets/Resources/TNGameAdsConfig.asset`.
(Menu `Tools > TNGameAds > Settings` → bấm tạo cấu hình.)

### 4. Set up your keys (Cài đặt key) → see the next section (xem phần tiếp theo)

---

## Setting up keys and ad unit ids (Cài đặt key và ID quảng cáo)

Every provider needs an **app key / App ID** plus **ad unit ids** (Rewarded, Interstitial, Banner, Native) — one or [several per format](#several-ids-of-one-format-nhiều-id-cho-một-loại) — **separately for Android and iOS**. You get them from the provider's dashboard and paste them into Unity.
(Mỗi provider cần **App Key / App ID** và **ID quảng cáo** (Rewarded, Interstitial, Banner, Native) — mỗi loại một hoặc nhiều ID — **riêng cho Android và iOS**. Lấy trên dashboard của provider rồi dán vào Unity.)

> These ids are not secrets — they ship inside your app, so committing the config asset is fine.
> (Các ID này không phải bí mật — chúng nằm sẵn trong app, commit file cấu hình là bình thường.)

### Where each key goes (Key nào điền ở đâu)

| Key | Get it from (Lấy ở đâu) | Put it in (Điền vào đâu) |
|---|---|---|
| AdMob **App ID** `ca-app-pub-XXXX~YYYY` | AdMob console → Apps → App settings | `Assets > Google Mobile Ads > Settings…` → **Android / iOS** (required / bắt buộc) |
| AdMob **ad unit ids** `ca-app-pub-XXXX/ZZZZ` | AdMob console → Apps → Ad units | `Tools > TNGameAds > Settings` → **admob** → Android / iOS → Rewarded, Interstitial, Banner |
| LevelPlay **App Key** e.g. `1a2b3c4d5` | LevelPlay dashboard → Apps | `Tools > TNGameAds > Settings` → **levelplay** → Android / iOS → **App Key** |
| LevelPlay **ad unit ids** | LevelPlay dashboard → Ad units | `Tools > TNGameAds > Settings` → **levelplay** → Android / iOS → Rewarded, Interstitial, Banner |
| AdMob App ID **when AdMob is a network inside LevelPlay** | AdMob console | `Ads Mediation > Developer Settings > Mediated Network Settings` → **AdMob Integration** |

### AdMob — step by step (Từng bước)

1. **Create the apps (Tạo app)** — in the [AdMob console](https://apps.admob.com) → **Apps → Add app**. Create **one app for Android and one for iOS**. Each has its own **App ID** like `ca-app-pub-1234567890123456~1234567890`.
   (Tạo **một app Android và một app iOS**. Mỗi app có **App ID** riêng.)
2. **Create the ad units (Tạo ad unit)** — open each app → **Ad units → Add ad unit** → create **Rewarded**, **Interstitial** and **Banner**. Copy each **ad unit id** like `ca-app-pub-1234567890123456/1234567890`.
   (Tạo 3 ad unit Rewarded, Interstitial, Banner cho mỗi app và copy ID.)
3. **Set the App ID in Unity (Điền App ID vào Unity)** — `Assets > Google Mobile Ads > Settings…` → **Android** and **iOS** App ID.
   ⚠️ Without it the app **crashes on launch**. (Thiếu App ID thì app **crash khi mở**.)
4. **Set the ad unit ids in TNGameAds (Điền ID vào TNGameAds)** — `Tools > TNGameAds > Settings` → **Active Provider = `admob`** → in **admob ad unit ids** fill **Android** and **iOS**:

   ```
   admob
   ├── Android
   │   ├── Rewarded      ca-app-pub-1234567890123456/1111111111
   │   ├── Interstitial  ca-app-pub-1234567890123456/2222222222
   │   └── Banner        ca-app-pub-1234567890123456/3333333333
   └── iOS
       ├── Rewarded      ca-app-pub-1234567890123456/4444444444
       ├── Interstitial  ca-app-pub-1234567890123456/5555555555
       └── Banner        ca-app-pub-1234567890123456/6666666666
   ```

5. **Test safely (Test an toàn)** — keep **Test Mode** on: TNGameAds then uses Google's official test ad units and **ignores your real ids**, so you can't get your account flagged for invalid clicks. To test your real ids on your phone, turn Test Mode off and add your device to **Test Device Ids** — the id is printed in Logcat / Xcode console on first ad request (look for `setTestDeviceIds` / `testDeviceIdentifiers`).
   (Giữ **Test Mode** bật: TNGameAds dùng ID test của Google và **bỏ qua ID thật**, tránh bị khoá tài khoản vì click không hợp lệ. Muốn test ID thật trên máy mình: tắt Test Mode và thêm máy vào **Test Device Ids** — ID máy được in trong Logcat / Xcode console khi tải quảng cáo lần đầu.)
6. **app-ads.txt** — publish it on your developer website as shown in AdMob → Apps → app-ads.txt. (Đăng file app-ads.txt lên website nhà phát triển.)

### LevelPlay — step by step (Từng bước)

1. **Create the apps (Tạo app)** — in the [LevelPlay dashboard](https://platform.ironsrc.com) → **Apps → Add app**. Create **one app for Android and one for iOS**. Copy each **App Key**.
   (Tạo **một app Android và một app iOS**, copy **App Key** của từng app.)
2. **Create the ad units (Tạo ad unit)** — for each app → **Ad units** → create **Rewarded**, **Interstitial** and **Banner** and copy their **ad unit ids**. (You can also manage them in Unity: `Ads Mediation > Apps and Ad Units`.)
   (Tạo 3 ad unit và copy ID. Có thể quản lý ngay trong Unity: `Ads Mediation > Apps and Ad Units`.)
3. **Add ad networks (Thêm mạng quảng cáo)** — dashboard → **Setup → SDK Networks** (Google, Unity Ads, AppLovin, Meta, …), then in Unity `Ads Mediation > Network Manager` → **Install** the matching adapters.
   (Bật mạng trên dashboard, rồi cài adapter tương ứng trong `Ads Mediation > Network Manager`.)
4. **If Google AdMob is one of the networks (Nếu dùng AdMob làm mạng trong LevelPlay)** — `Ads Mediation > Developer Settings > Mediated Network Settings` → tick **Enable Admob** and fill **Admob Android App Id / Admob iOS App Id**. Do **not** pick `admob` as the TNGameAds provider in this case.
   (Tick **Enable Admob** và điền App ID AdMob. Trường hợp này **không** chọn provider `admob` trong TNGameAds.)
5. **Set the keys in TNGameAds (Điền key vào TNGameAds)** — `Tools > TNGameAds > Settings` → **Active Provider = `levelplay`** → in **levelplay ad unit ids** fill **Android** and **iOS**:

   ```
   levelplay
   ├── Android
   │   ├── App Key       1a2b3c4d5           (required / bắt buộc)
   │   ├── Rewarded      abcd1234efgh5678
   │   ├── Interstitial  ijkl9012mnop3456
   │   └── Banner        qrst7890uvwx1234
   └── iOS
       ├── App Key       6f7g8h9i0
       ├── Rewarded      ...
       ├── Interstitial  ...
       └── Banner        ...
   ```

6. **Test (Kiểm tra)** — with **Test Mode** on, TNGameAds enables the LevelPlay Test Suite and validates the integration (see the log). Call `TNAds.OpenDebugger()` from a debug button to open the Test Suite on device. Register your device as a test device in the dashboard to get test ads.
   (Bật **Test Mode** thì TNGameAds bật Test Suite và kiểm tra tích hợp. Gọi `TNAds.OpenDebugger()` để mở Test Suite trên máy. Đăng ký máy test trên dashboard để nhận quảng cáo test.)

### Several ids of one format (Nhiều ID cho một loại)

Three rewarded ids, two native ids? Press **+ Add … id** under the format — as many times as you need — and fill in the **placement** that uses the id.
(Có 3 ID rewarded, 2 ID native? Bấm **+ Add … id** dưới loại đó — bao nhiêu lần cũng được — rồi điền **vị trí** dùng ID.)

```
Android
├── Full-screen (Toàn màn hình)                 If no ad    Load mode
│   ├── Rewarded       ca-app-pub-xxx/111                   Preload           (default id / ID mặc định)
│   │   ├── revive     ca-app-pub-xxx/222       shop        As default
│   │   ├── shop       ca-app-pub-xxx/333       Default     On Demand
│   │   └── vip        ca-app-pub-xxx/888       None        On Demand
│   └── Interstitial   ca-app-pub-xxx/444                   Preload
└── On screen (Trên màn hình)
    ├── Banner         ca-app-pub-xxx/555                   On Demand
    └── Native         ca-app-pub-xxx/666                   On Demand
        └── end_game   ca-app-pub-xxx/777       Default     Preload
```

The placement is the name you already pass when showing the ad (Vị trí chính là tên bạn truyền khi hiện quảng cáo):

```csharp
TNAds.ShowRewarded("revive", GiveLife);   // …/222, no ad → shop …/333, no ad → …/111 (hết thì dùng lần lượt)
TNAds.ShowRewarded("vip", GiveGems);      // only …/888 (chỉ dùng …/888)
TNAds.ShowRewarded("daily", GiveCoins);   // no id of its own: …/111 (không có ID riêng: dùng …/111)
TNAds.ShowNativeOverlay(options, "end_game");   // …/777

reviveButton.interactable = TNAds.IsRewardedReadyFor("revive");
TNAds.Load(AdFormat.Rewarded, "shop");          // for On Demand ids (cho ID đặt On Demand)
```

- **If no ad** — what a placement uses when its own ids have no ad: `Default` (the format's default id), `None`, or **another placement**, whose own fallback comes next. For rewarded / interstitial an On Demand fallback is loaded only after the first one fails; banner and native try the ids one by one. (**If no ad / Dự phòng** — vị trí dùng gì khi ID riêng hết quảng cáo: `Default` (ID mặc định), `None` (không dùng gì), hoặc **một vị trí khác**, rồi tới dự phòng của vị trí đó. Với rewarded / interstitial, ID dự phòng On Demand chỉ tải sau khi ID đầu lỗi; banner và native thử lần lượt từng ID.)
- **Placement left empty, or the same placement twice = backup**: the ids are tried in order, and the next one is requested only when the previous has no ad. (**Để trống vị trí, hoặc nhiều ID cùng vị trí = dự phòng**: thử lần lượt, ID sau chỉ được tải khi ID trước không có quảng cáo.)
- **Load mode per id**: `As default` follows the default id's row (= the format's Load Mode); `On Demand` loads only when asked — use it for rarely shown placements so you don't preload every id. With `Preload`, each placement that has its own id keeps one ad loaded. (**Chế độ tải từng ID**: `On Demand` cho vị trí ít hiện để không phải tải sẵn mọi ID. Ở chế độ Preload, mỗi vị trí có ID riêng sẽ giữ sẵn một quảng cáo.)
- **Banner and native** are `On Demand` by default: loaded when shown. `Preload` loads them hidden at start so they show at once — `TNAds.Load(AdFormat.Native, "end_game")` does it when you choose. Keep banners On Demand unless the first second matters: a hidden banner may still refresh itself, and on LevelPlay it is only reused at the same **Banner Position**. One of each is on screen at a time; showing another placement switches to its id. (**Banner và native** mặc định `On Demand`: tải khi hiện. `Preload` tải sẵn và giữ ẩn từ đầu để hiện ngay; `TNAds.Load(AdFormat.Native, "end_game")` để tải sẵn đúng lúc bạn muốn. Banner nên để On Demand: banner ẩn vẫn có thể tự làm mới, và với LevelPlay chỉ dùng lại được khi hiện đúng **Banner Position**. Mỗi lúc chỉ có một banner và một native; hiện ở vị trí khác thì chuyển sang ID của vị trí đó.)
- With **Test Mode** on, AdMob uses Google's test id for all of them; the Editor's Mock provider ignores ids. (Bật Test Mode thì AdMob dùng ID test cho tất cả; Mock trong Editor không dùng ID.)

### Checklist (Kiểm tra lại)

- [ ] Both **Android and iOS** are filled — the build target decides which set is used. (Điền đủ cả Android và iOS — build target quyết định bộ ID nào được dùng.)
- [ ] The **SDK status** box in `Tools > TNGameAds > Settings` shows your SDK as installed. (Ô SDK status báo đã cài.)
- [ ] Each provider shows only the fields it uses: AdMob has no **App Key** (its App ID goes in the Google Mobile Ads settings), LevelPlay has no **Native**. (Mỗi provider chỉ hiện ô nó dùng: AdMob không có App Key, LevelPlay không có Native.)
- [ ] An empty id turns that format off and logs `... ad unit id is empty` — not an error, just a reminder. (ID trống thì loại đó tắt và có log nhắc.)
- [ ] Press Play: the Editor uses the **Mock** provider; real ids are only used **on device**. (Trong Editor dùng Mock, ID thật chỉ chạy **trên thiết bị**.)
- [ ] **Test Mode OFF** for the store build. (Tắt Test Mode khi build lên store.)

You can also set the keys from code (for Remote Config / per-flavor builds) — see [Configuration reference](#configuration-reference-bảng-cấu-hình).
(Có thể đặt key bằng code — xem phần Bảng cấu hình.)

---

## Quick start in 3 steps (Bắt đầu nhanh 3 bước)

1. **Pick the provider (Chọn provider):** in `Tools > TNGameAds > Settings`, set **Active Provider** to `admob` or `levelplay`.
2. **Fill the ad unit ids (Điền ID quảng cáo)** for Android and iOS (LevelPlay also needs the **App Key**; AdMob needs the App ID in Google Mobile Ads Settings) — step by step in [Setting up keys](#setting-up-keys-and-ad-unit-ids-cài-đặt-key-và-id-quảng-cáo). Leave **Test Mode** on while developing.
   (Điền ID cho Android và iOS — LevelPlay cần thêm App Key, AdMob cần App ID trong Google Mobile Ads Settings — xem hướng dẫn từng bước ở phần Cài đặt key. Giữ Test Mode khi đang phát triển.)
3. **Call `TNAds` from your game (Gọi `TNAds` trong game):**

```csharp
using TNGameAds;

public class LevelEndUI : MonoBehaviour
{
    // Button "Watch video x2 coins" (Nút "Xem video nhân đôi xu")
    public void OnWatchVideoClicked()
    {
        TNAds.ShowRewarded("double_coins", result =>
        {
            if (result.IsRewarded) Wallet.Add(reward * 2);
        });
    }

    // Button "Next level" (Nút "Màn tiếp theo")
    public void OnNextClicked()
    {
        TNAds.ShowInterstitial("level_complete", _ => LevelLoader.LoadNext());
    }
}
```

That's it. No `Initialize` call is needed — ads start before the first scene loads.
(Xong! Không cần gọi `Initialize` — quảng cáo tự khởi động trước khi load scene đầu tiên.)

> Want to try it now? Import the **Quick Start** sample from Package Manager, add `QuickStartDemo` to any GameObject and press Play.
> (Muốn thử ngay? Import sample **Quick Start** trong Package Manager, gắn `QuickStartDemo` vào GameObject bất kỳ rồi bấm Play.)

---

## Usage (Cách dùng)

### Rewarded — Watch video (Xem video nhận thưởng)

```csharp
// Full form: inspect the result (Dạng đầy đủ: xem kết quả)
TNAds.ShowRewarded("revive", result =>
{
    if (result.IsRewarded)
        player.Revive();                     // Watched to the end (Xem hết)
    else if (result.Status == AdShowStatus.NotReady)
        Toast.Show("No video right now, try again later (Chưa có video, thử lại sau)");
    else
        gameOverPanel.Show();                // Closed early / failed (Đóng sớm / lỗi)
});

// Short form: only care about the reward (Dạng ngắn: chỉ quan tâm phần thưởng)
TNAds.ShowRewarded("free_gems", onRewarded: () => gems += 10);
```

Enable / disable the "Watch video (Xem video)" button when availability changes:
(Bật / tắt nút "Xem video" khi trạng thái sẵn sàng thay đổi:)

```csharp
void OnEnable()
{
    TNAds.OnRewardedAvailabilityChanged += SetButton;
    SetButton(TNAds.IsRewardedReady);
}
void OnDisable() => TNAds.OnRewardedAvailabilityChanged -= SetButton;
void SetButton(bool ready) => watchVideoButton.interactable = ready;
```

> ✅ Give the reward **only** when `result.IsRewarded` is true. The callback runs after the ad is closed, so it is safe to update UI and resume gameplay there.
> (Chỉ trao thưởng khi `result.IsRewarded` = true. Callback chạy sau khi quảng cáo đóng, nên cập nhật UI và tiếp tục game ở đó là an toàn.)

### Interstitial (Quảng cáo toàn màn hình)

```csharp
public void OnLevelComplete()
{
    // onClosed is ALWAYS called — ad shown, blocked by cooldown, Ad-Free or not loaded.
    // Put your next step inside it so the game never gets stuck.
    // (onClosed LUÔN được gọi — dù có quảng cáo, bị giãn cách, Ad-Free hay chưa tải.
    //  Đặt bước tiếp theo bên trong để game không bao giờ bị kẹt.)
    TNAds.ShowInterstitial("level_complete", result => LoadNextLevel());
}
```

TNGameAds decides whether to show based on the config: **first-session delay**, **cooldown**, **every Nth request**, **Ad-Free**. Your game just asks at natural breaks.
(TNGameAds tự quyết định có hiện hay không dựa trên cấu hình: trễ đầu phiên, thời gian giãn cách, mỗi lần thứ N, Ad-Free. Game chỉ cần gọi ở các điểm nghỉ tự nhiên.)

```csharp
if (TNAds.CanShowInterstitial) { /* loaded and not in cooldown (đã tải và không bị giãn cách) */ }
```

### Banner (Quảng cáo biểu ngữ)

```csharp
TNAds.ShowBanner();                        // position from config (vị trí theo cấu hình)
TNAds.ShowBanner(BannerPosition.Top);      // or explicit (hoặc chỉ định)
TNAds.HideBanner();
```

- Safe to call **before** initialization — the banner appears when the SDK is ready. (Gọi trước khi khởi tạo vẫn an toàn.)
- Ignored while Ad-Free. (Bị bỏ qua khi đã Ad-Free.)
- Or tick **Show Banner On Start** in the config. (Hoặc tick Show Banner On Start trong cấu hình.)

### Native ads (Quảng cáo gốc)

Native ads match the look of your game. TNGameAds supports two kinds — pick what fits.
(Quảng cáo gốc hoà vào giao diện game. TNGameAds hỗ trợ 2 kiểu — chọn kiểu phù hợp.)

| | **A. Native overlay** (Overlay) | **B. Custom native** (Tự thiết kế) |
|---|---|---|
| Who draws it (Ai vẽ) | The SDK, from a template (Small / Medium) (SDK vẽ theo mẫu) | **Your** Canvas UI (UI của bạn) |
| Providers | AdMob, Mock | Your own provider / server, Mock (provider riêng / server riêng) |
| Revenue (Doanh thu) | AdMob ads | Your own campaigns, cross-promo, direct deals (quảng cáo riêng, quảng bá chéo) |
| API | `TNAds.ShowNativeOverlay` / `TNNativeAdSpot` | `TNAds.LoadNativeAd` / `TNNativeAdView` |

> LevelPlay has no native ads in its Unity SDK; with LevelPlay, A and B do nothing (B returns `Disabled`). Combine providers with the [fallback chain](#4-fallback-chain-chuỗi-provider-dự-phòng) if you need both.
> (LevelPlay không có quảng cáo gốc trong SDK Unity; với LevelPlay, A và B không làm gì. Kết hợp provider bằng chuỗi dự phòng nếu cần.)

**Ad unit id:** fill **Native** in the provider profile (AdMob: a *Native advanced* ad unit). Test Mode uses Google's test native unit.
(Điền ID **Native** trong profile của provider — AdMob: ad unit *Native advanced*. Test Mode dùng ID test của Google.)

#### A. Native overlay (Quảng cáo gốc overlay)

```csharp
// Bottom of the screen, medium template (Cuối màn hình, mẫu vừa)
TNAds.ShowNativeOverlay();

// Small template at the top, with your colors (Mẫu nhỏ ở trên, màu của bạn)
TNAds.ShowNativeOverlay(new NativeOverlayOptions
{
    template = NativeTemplate.Small,
    position = NativeOverlayPosition.Top,
    backgroundColor = new Color(0.12f, 0.12f, 0.18f),
    primaryTextColor = Color.white,
    callToActionBackground = new Color(1f, 0.6f, 0f),
}, "main_menu");

TNAds.HideNativeOverlay();
```

Without code: add **Native Overlay Spot** (`TNNativeAdSpot`) to an empty `RectTransform` in your Canvas — the ad is placed over that rect, follows it when it moves, and hides when the object is disabled.
(Không cần code: thêm **Native Overlay Spot** vào một `RectTransform` trống trong Canvas — quảng cáo nằm đúng vùng đó, đi theo khi rect di chuyển và ẩn khi tắt object.)

- Like the banner: safe before init, ignored while Ad-Free, retried with backoff on no fill. (Giống banner: gọi trước init vẫn an toàn, bỏ qua khi Ad-Free, tự tải lại khi lỗi.)
- Call `ShowNativeOverlay` again to move it; changing the style reloads the ad. (Gọi lại để di chuyển; đổi kiểu sẽ tải lại quảng cáo.)
- ⚠️ The overlay is a native view **on top of** Unity — your Canvas can't cover it. Hide it before opening popups. (Overlay nằm **trên** Unity — Canvas không che được nó. Ẩn nó trước khi mở popup.)

#### B. Custom native — your own UI (Quảng cáo gốc tự thiết kế)

No code (Không cần code): build your ad card in the Canvas, add **Native Ad View** (`TNNativeAdView`) and drag in:
(Dựng thẻ quảng cáo trong Canvas, thêm **Native Ad View** rồi kéo vào:)

| Field | Meaning (Ý nghĩa) |
|---|---|
| `contentRoot` | Child object shown only while an ad is loaded. (Object con chỉ hiện khi có quảng cáo.) |
| `headlineText`, `bodyText`, `callToActionText`, `advertiserText` | UI `Text`. For **TextMeshPro**, use `onHeadline` / `onBody` / `onCallToAction` / `onAdvertiser` → `TMP_Text.text`. (Dùng TMP thì nối các sự kiện chuỗi.) |
| `iconImage`, `mainImage` | `RawImage`, downloaded from the ad's URLs. (Ảnh tải từ URL của quảng cáo.) |
| `clickTargets` | Buttons that open the ad (CTA button, whole card). (Các nút mở quảng cáo.) |
| `refreshSeconds` | Load a new ad every N seconds and retry after no fill. 0 = off. (Làm mới sau N giây.) |
| `onAdLoaded`, `onNoAd` | UnityEvents, e.g. hide the slot when there's no ad. (Ví dụ ẩn ô khi không có quảng cáo.) |

It loads on enable, records the impression when shown, opens the click URL, and clears itself when Ad-Free or disabled.
(Tự tải khi bật, ghi lượt hiển thị khi hiện, mở link khi bấm, tự gỡ khi Ad-Free hoặc tắt object.)

In code (Bằng code):

```csharp
TNNativeAd _ad;

void ShowShopCard()
{
    TNAds.LoadNativeAd("shop_card", result =>
    {
        if (!result.IsLoaded) { card.SetActive(false); return; }  // NotReady, BlockedByAdFree, Disabled...
        _ad = result.Ad;
        title.text = _ad.Data.headline;
        body.text  = _ad.Data.body;
        cta.text   = _ad.Data.callToAction;
        card.SetActive(true);
        _ad.RecordImpression();                       // it is on screen (đang hiển thị)
    });
}

public void OnCardClicked() => _ad?.PerformClick();  // pings click URLs + opens clickUrl (gọi tracking + mở link)
void OnDestroy() => _ad?.Dispose();                   // always release (luôn giải phóng)
```

**Serving native ads from your own server (Quảng cáo gốc từ server riêng)** — implement `ICustomNativeAdProvider` in your provider and fill a `NativeAdData` from your API. TNGameAds pings `impressionTrackingUrls` / `clickTrackingUrls` and opens `clickUrl` for you.
(Implement `ICustomNativeAdProvider` trong provider của bạn và điền `NativeAdData` từ API. TNGameAds tự gọi URL tracking và mở `clickUrl`.)

```csharp
public sealed class HouseAdsProvider : IAdsProvider, ICustomNativeAdProvider
{
    AdsProviderContext _ctx;
    // ... IAdsProvider members (see "Writing your own provider adapter") ...

    public void LoadNativeAd(string placement, Action<NativeAdData, string> onCompleted)
    {
        var url = "https://ads.example.com/native?placement=" + placement + "&user=" + _ctx.UserId;
        var request = UnityWebRequest.Get(url);
        request.SendWebRequest().completed += _ =>
        {
            if (request.result == UnityWebRequest.Result.Success && request.downloadHandler.text.Length > 2)
                // Server JSON uses the NativeAdData field names (JSON dùng tên trường của NativeAdData):
                // {"id":"c1","headline":"…","body":"…","callToAction":"Play","iconUrl":"…","imageUrl":"…",
                //  "clickUrl":"https://…","impressionTrackingUrls":["…"],"clickTrackingUrls":["…"]}
                onCompleted(JsonUtility.FromJson<NativeAdData>(request.downloadHandler.text), null);
            else
                onCompleted(null, request.error ?? "no fill");
            request.Dispose();
        };
    }

    public void OnNativeImpression(NativeAdData ad) { /* optional extra logging (ghi log thêm, tuỳ chọn) */ }
    public void OnNativeClick(NativeAdData ad) { }
    public void DestroyNativeAd(NativeAdData ad) { }
}
```

With a fallback chain (`house > admob`), `LoadNativeAd` tries each provider that implements `ICustomNativeAdProvider`, and the overlay tries each one that implements `INativeOverlayProvider`. `result.Ad.ProviderId` tells which one served.
(Với chuỗi dự phòng, `LoadNativeAd` thử lần lượt provider có `ICustomNativeAdProvider`, overlay thử provider có `INativeOverlayProvider`. `result.Ad.ProviderId` cho biết provider nào phục vụ.)

> ℹ️ AdMob's Unity plugin only offers native **templates** (A), not raw assets — so B with AdMob ads isn't possible. Check your network's policy (e.g. the "Ad" label) when you draw your own native UI.
> (Plugin Unity của AdMob chỉ có native dạng **mẫu** (A), không trả dữ liệu thô — nên B không dùng được với quảng cáo AdMob. Khi tự vẽ UI, hãy tuân thủ chính sách của mạng quảng cáo, ví dụ nhãn "Ad".)

### Loading strategy — avoid wasted loads (Chiến lược tải — tránh tải thừa)

Each full-screen format has a **Load Mode** in the config (`Loading` section):
(Mỗi loại quảng cáo toàn màn hình có **Load Mode** trong cấu hình, mục `Loading`:)

| Mode | When it loads (Khi nào tải) | Good for (Phù hợp) |
|---|---|---|
| **Preload** (default) | At startup and again after every show. Always instant. (Khi khởi động và sau mỗi lần hiện. Luôn hiện ngay.) | Ads shown often: interstitial every level, a rewarded button always on screen. (Quảng cáo hiện thường xuyên.) |
| **OnDemand** | Only when you call `TNAds.Load(...)` or show it; never reloaded by itself. (Chỉ khi gọi `TNAds.Load` hoặc khi hiện; không tự tải lại.) | Ads shown rarely: revive, shop bonus, a placement only after level 10. (Quảng cáo ít khi hiện.) |

Banner and native ads already load only when you show them. (Banner và native vốn chỉ tải khi bạn hiện chúng.)

With **OnDemand**, load a little before you need the ad — when the screen that may show it opens:
(Với **OnDemand**, hãy tải trước một chút — lúc mở màn hình có thể hiện quảng cáo:)

```csharp
void OnShopOpened()  => TNAds.Load(AdFormat.Rewarded);       // usually ready by the time the player taps (thường kịp sẵn sàng khi người chơi bấm)
void OnLevelStarted() => TNAds.Load(AdFormat.Interstitial);  // ready at the level end (sẵn sàng khi hết màn)
```

If the ad is not loaded when you show it (Nếu lúc hiện mà quảng cáo chưa tải xong):
- **Rewarded** waits up to **Rewarded On Demand Wait** (5 s) and shows the ad as soon as it arrives; otherwise the result is `NotReady`. Show a spinner meanwhile — `TNAds.IsWaitingToShow` is true. (Video thưởng chờ tối đa 5 giây rồi hiện ngay khi tải xong; quá thời gian thì trả `NotReady`. Hiện spinner trong lúc chờ.)
- **Interstitial** answers `NotReady` at once by default (**Interstitial On Demand Wait** = 0) so the game flow never waits; the load started for the next time. (Interstitial mặc định trả `NotReady` ngay để game không phải chờ; quảng cáo được tải cho lần sau.)
- A failed OnDemand load retries at most 3 times, then stops until the next `Load` / show — a placement nobody uses stops requesting. (Tải lỗi chỉ thử lại tối đa 3 lần rồi dừng tới lần `Load` / hiện tiếp theo.)
- Frequency cap and Ad-Free are checked **before** loading, so a blocked interstitial is never loaded. (Giới hạn tần suất và Ad-Free được kiểm tra **trước** khi tải.)

The **Rewarded Button** and **Interstitial Trigger** components call `TNAds.Load` when they appear (`Load On Enable`, on by default), so with OnDemand they need no code.
(Component **Rewarded Button** và **Interstitial Trigger** tự gọi `TNAds.Load` khi xuất hiện, nên dùng OnDemand không cần viết code.)

Load modes can be changed remotely too, e.g. Firebase parameter `tnads_rewarded_load_mode` = `OnDemand`. (Có thể đổi từ xa, ví dụ tham số Firebase `tnads_rewarded_load_mode` = `OnDemand`.)

> Trade-off (Đánh đổi): OnDemand saves requests and bandwidth and raises your show rate, but a player can occasionally get no ad when the network is slow. Keep **Preload** for the placements that earn most. (OnDemand tiết kiệm lượt tải, nhưng mạng chậm thì đôi khi không kịp có quảng cáo. Giữ **Preload** cho vị trí mang lại nhiều doanh thu nhất.)

### Ad-Free / Remove Ads (Không quảng cáo)

```csharp
// In your IAP success callback (Trong callback mua IAP thành công)
void OnPurchaseCompleted(Product product)
{
    if (product.definition.id == "remove_ads")
        TNAds.SetAdFree(true);   // saved, banner destroyed, interstitials stop (tự lưu, huỷ banner, dừng interstitial)
}

// Restore purchases / refunds (Khôi phục giao dịch / hoàn tiền)
TNAds.SetAdFree(hasRemoveAdsReceipt);

// Show / hide the "Remove Ads" button (Ẩn/hiện nút "Xoá quảng cáo")
removeAdsButton.SetActive(!TNAds.IsAdFree);
TNAds.OnAdFreeChanged += adFree => removeAdsButton.SetActive(!adFree);
```

| | Ad-Free = false | Ad-Free = true |
|---|---|---|
| Interstitial | Shown (Hiện) | Blocked → `BlockedByAdFree` (Bị chặn) |
| Banner | Shown when requested (Hiện khi yêu cầu) | Destroyed (Huỷ) |
| Native (overlay / custom) | Shown when requested (Hiện khi yêu cầu) | Destroyed / `BlockedByAdFree` (Huỷ / bị chặn) |
| Rewarded | Shown (Hiện) | Still shown — the player chooses to watch. With **Ad Free Grants Rewards Instantly**, the reward is given without an ad. (Vẫn hiện vì người chơi tự chọn xem. Bật tuỳ chọn để nhận thưởng ngay không cần xem.) |

Use your own save system / cloud save (Dùng hệ thống save riêng):

```csharp
public class CloudAdFreeStorage : IAdFreeStorage
{
    public bool Load() => SaveGame.Data.removeAds;
    public void Save(bool value) { SaveGame.Data.removeAds = value; SaveGame.Flush(); }
}

// Before ads start, e.g. in your bootstrap (Gọi trước khi quảng cáo khởi động)
TNAds.SetAdFreeStorage(new CloudAdFreeStorage());
```

### async / await

```csharp
async void OnReviveClicked()
{
    var result = await TNAds.ShowRewardedAsync("revive");
    if (result.IsRewarded) player.Revive();
}

async Task FinishLevelAsync()
{
    await TNAds.ShowInterstitialAsync("level_complete");
    LoadNextLevel();
}
```

### No-code components (Component không cần code)

Add them from `Add Component > TNGameAds`. (Thêm từ `Add Component > TNGameAds`.)

| Component | What it does (Chức năng) |
|---|---|
| **Rewarded Button** (`TNRewardedButton`) | Put it on a UI `Button`. Shows a rewarded ad on click, disables itself while no ad is ready, fires `onRewarded` / `onNotRewarded` UnityEvents. (Gắn vào Button "Xem video": tự khoá khi chưa có quảng cáo, gọi sự kiện khi có/không có thưởng.) |
| **Banner Spot** (`TNBannerSpot`) | Shows the banner while the GameObject is active, hides it when disabled. (Hiện banner khi object bật, ẩn khi tắt.) |
| **Interstitial Trigger** (`TNInterstitialTrigger`) | Call `Show()` from any UnityEvent; `onClosed` always fires. (Gọi `Show()` từ UnityEvent; `onClosed` luôn được gọi.) |
| **Ad-Free Toggle** (`TNAdFreeToggle`) | `Grant()` from your IAP event, hides objects (like the Remove Ads button) once Ad-Free. (Gọi `Grant()` khi mua xong, tự ẩn nút Xoá quảng cáo.) |
| **Native Overlay Spot** (`TNNativeAdSpot`) | Native overlay placed over this RectTransform while active. (Native overlay đặt đúng vùng RectTransform khi object bật.) |
| **Native Ad View** (`TNNativeAdView`) | Fills your own UI with a custom native ad. (Đổ quảng cáo gốc vào UI của bạn.) |

### Events, analytics and revenue (Sự kiện, analytics và doanh thu)

```csharp
// Every lifecycle event (Mọi sự kiện vòng đời)
TNAds.OnAdEvent += e =>
{
    // e.Type: LoadRequested, Loaded, LoadFailed, ShowRequested, Opened, Clicked, Closed, Rewarded, ShowFailed, Blocked
    Analytics.Log("ad_" + e.Type.ToString().ToLower(), "format", e.Format.ToString(), "placement", e.Placement);
};

// Impression-level revenue (Doanh thu từng lượt hiển thị — ILRD)
TNAds.OnAdRevenuePaid += r =>
{
    // r.Value is already in currency units, not micros (r.Value đã theo đơn vị tiền, không phải micros)
    Firebase.Analytics.FirebaseAnalytics.LogEvent("ad_impression",
        new Parameter("ad_platform", r.Provider),
        new Parameter("ad_source", r.AdNetwork),
        new Parameter("ad_format", r.Format.ToString()),
        new Parameter("ad_unit_name", r.AdUnitId),
        new Parameter("value", r.Value),
        new Parameter("currency", r.Currency));
};

// Full-screen ad opened / closed — e.g. pause your own audio manager
// (Quảng cáo toàn màn hình mở/đóng — ví dụ tạm dừng audio manager riêng)
TNAds.OnFullscreenAdStateChanged += open => MyAudio.SetMuted(open);
```

Custom pause logic (Tuỳ chỉnh cách tạm dừng game):

```csharp
public class MyPauser : IGamePauser
{
    public void Pause()  => GameManager.Pause();
    public void Resume() => GameManager.Resume();
}
TNAds.SetGamePauser(new MyPauser()); // before ads start (trước khi quảng cáo khởi động)
```

### Privacy and consent (Quyền riêng tư và đồng ý)

- **AdMob:** with **Request Consent On Start** enabled, TNGameAds runs the Google UMP flow (GDPR / US states) before initializing the SDK. Show a "Privacy settings" button when required:
  (AdMob: bật Request Consent On Start thì TNGameAds tự chạy luồng UMP trước khi khởi tạo SDK. Hiện nút "Cài đặt quyền riêng tư" khi cần:)

```csharp
privacyButton.SetActive(TNAds.IsPrivacyOptionsRequired);
privacyButton.onClick.AddListener(() => TNAds.ShowPrivacyOptions());
```

- **LevelPlay / your own consent UI (UI đồng ý của bạn):**

```csharp
TNAds.SetConsent(userAccepted);   // GDPR
TNAds.SetDoNotSell(true);         // CCPA "Do not sell my data" (Không bán dữ liệu)
```

- **Children's games (Game cho trẻ em):** tick **Child Directed** (COPPA) and/or **Under Age Of Consent** in the config.

### Debugging (Gỡ lỗi)

```csharp
TNAds.OpenDebugger(); // AdMob Ad Inspector / LevelPlay Test Suite
```

- **Verbose Logging** prints every step with the `[TNGameAds]` prefix. (In log từng bước.)
- **Test Mode:** AdMob uses Google's official test ad units; LevelPlay enables the Test Suite and integration validation. (AdMob dùng ID test chính thức của Google; LevelPlay bật Test Suite.)
- Add your device to **Test Device Ids** to get test ads with your real ids. (Thêm thiết bị để nhận quảng cáo test với ID thật.)

---

## Configuration reference (Bảng cấu hình)

`Tools > TNGameAds > Settings` (or select `Assets/Resources/TNGameAdsConfig.asset`).

| Field | Default | Description (Mô tả) |
|---|---|---|
| **Active Provider** | `admob` | `admob`, `levelplay`, `mock` or your own id. (Provider đang dùng.) |
| Backup networks (`fallbackProviders`) | – | Picked from a list; tried in order when the active provider has no ad. Each shows its own ids. See [Fallback chain](#4-fallback-chain-chuỗi-provider-dự-phòng). (Mạng dự phòng, chọn từ danh sách; ID của mạng nằm ngay bên dưới.) |
| Use Mock In Editor | ✔ | Use simulated ads in the Editor. (Dùng quảng cáo giả trong Editor.) |
| Test Mode | ✔ | Test ads. **Turn off before release.** (Quảng cáo test — **tắt trước khi phát hành**.) |
| Test Device Ids | – | Devices that always get test ads (AdMob). (Thiết bị luôn nhận quảng cáo test.) |
| Provider ad unit ids | – | Per provider, per platform: App Key, Rewarded, Interstitial, Banner, Native; **+ Add … id** adds [more ids](#several-ids-of-one-format-nhiều-id-cho-một-loại). (ID theo provider và nền tảng; bấm **+ Add … id** để thêm ID.) |
| Auto Initialize | ✔ | Start before the first scene. (Tự khởi tạo trước scene đầu.) |
| Wait For Remote Settings | ✘ | Auto-initialize waits for `TNAds.ApplyRemoteSettings(json)`. (Chờ cấu hình từ server.) |
| Remote Settings Timeout | 5 s | Then start with the local config. (Hết thời gian thì dùng cấu hình local.) |
| Firebase Remote Config › … | Enabled ✘ | Remote settings from Firebase. See [Firebase Remote Config](#5-firebase-remote-config). (Cấu hình từ Firebase.) |
| Show Banner On Start | ✘ | Show the banner as soon as ready. (Tự hiện banner khi sẵn sàng.) |
| Enable Rewarded / Interstitial / Banner / Native | ✔ | Turn a format on/off. (Bật/tắt từng loại.) |
| Banner Position | Bottom | Default banner position. (Vị trí banner mặc định.) |
| Adaptive Banner | ✔ | Full-width adaptive banner. (Banner co giãn toàn chiều ngang.) |
| Interstitial Cooldown | 30 s | Minimum time between interstitials. (Thời gian tối thiểu giữa 2 interstitial.) |
| First Interstitial Delay | 30 s | No interstitial early in a session. (Không hiện trong N giây đầu phiên.) |
| Interstitial Every Nth Request | 1 | Show on every Nth eligible request. (Chỉ hiện mỗi lần thứ N.) |
| Rewarded Resets Interstitial Cooldown | ✔ | After a rewarded video, wait a full cooldown. (Sau video thưởng sẽ chờ đủ giãn cách.) |
| Ad Free Grants Rewards Instantly | ✘ | Ad-Free players skip rewarded videos and still get the reward. (Người chơi Ad-Free nhận thưởng ngay.) |
| Pause Game During Ads | ✔ | `timeScale = 0` + mute while a full-screen ad is open. (Tạm dừng game + tắt tiếng.) |
| Banner / Native Load Mode | OnDemand | `OnDemand`: loaded when shown. `Preload`: loaded hidden at start. (Tải khi hiện hoặc tải sẵn rồi giữ ẩn.) |
| Rewarded / Interstitial Load Mode | Preload | `Preload` or `OnDemand`. See [Loading strategy](#loading-strategy--avoid-wasted-loads-chiến-lược-tải--tránh-tải-thừa). (Tải sẵn hoặc tải khi cần.) |
| Rewarded On Demand Wait | 5 s | OnDemand: how long a show waits for the load. (Thời gian chờ tải khi hiện.) |
| Interstitial On Demand Wait | 0 s | Same for interstitials; 0 = never make the game wait. (0 = không bắt game chờ.) |
| Max Retry Delay | 64 s | Max exponential backoff when loading fails (2, 4, 8 … s). (Thời gian chờ tối đa khi tải lại.) |
| Privacy › Request Consent On Start | ✔ | AdMob UMP consent form. (Form đồng ý UMP của AdMob.) |
| Privacy › Child Directed | ✘ | COPPA / Families. (Dành cho trẻ em.) |
| Privacy › Under Age Of Consent | ✘ | EEA users under age of consent. (Dưới tuổi đồng ý.) |
| Verbose Logging | ✔ | Detailed logs. (Log chi tiết.) |

You can also build the config in code (Có thể tạo cấu hình bằng code):

```csharp
var config = TNGameAdsConfig.CreateDefault();
config.activeProvider = AdsProviderIds.LevelPlay;
config.autoInitialize = false;
var ids = config.GetProfile(AdsProviderIds.LevelPlay).android;
ids.appKey = "your_app_key";
ids.rewarded = "your_rewarded_ad_unit";
ids.rewardedUnits.Add(new AdUnit("revive", "your_revive_ad_unit", AdUnitLoadMode.OnDemand)); // more ids (thêm ID)
TNAds.Initialize(config, ok => Debug.Log("Ads ready: " + ok));
```

---

## Show results (Kết quả hiển thị)

Every show callback receives an `AdResult` exactly once, on the main thread.
(Mọi callback hiển thị nhận một `AdResult` đúng một lần, trên main thread.)

| `AdShowStatus` | Meaning (Ý nghĩa) |
|---|---|
| `Rewarded` | Rewarded ad watched to the end → give the reward. (Xem hết → trao thưởng.) `result.IsRewarded == true` |
| `Completed` | Interstitial shown and closed. (Interstitial đã hiện và đóng.) |
| `Cancelled` | Rewarded ad closed early → no reward. (Đóng sớm → không thưởng.) |
| `NotReady` | No ad loaded yet; a load has been started. (Chưa tải xong, đang tải.) |
| `Failed` | The SDK could not show the ad. (SDK hiển thị lỗi.) |
| `NotInitialized` | SDK not ready yet. (SDK chưa sẵn sàng.) |
| `BlockedByAdFree` | Player is Ad-Free (interstitials). (Người chơi đã Ad-Free.) |
| `BlockedByFrequencyCap` | Cooldown / first delay / every-Nth rule. (Đang bị giới hạn tần suất.) |
| `Disabled` | Format turned off in config. (Loại quảng cáo đang tắt.) |
| `Busy` | Another full-screen ad is showing. (Đang có quảng cáo khác.) |

`result.WasShown` is true for `Rewarded`, `Completed` and `Cancelled`. (`WasShown` = true khi quảng cáo thực sự hiển thị.)
`result.Reward` holds the SDK reward (`Type`, `Amount`) when `IsRewarded`. (`result.Reward` chứa phần thưởng SDK khi được thưởng.)

---

## Switching provider (Đổi nhà cung cấp)

1. Install the other SDK (Cài SDK còn lại) — e.g. LevelPlay.
2. `Tools > TNGameAds > Settings` → **Active Provider** = `levelplay`.
3. Fill its ids (Điền ID của nó). The AdMob ids stay saved. (ID AdMob vẫn được giữ.)
4. Build. **No game code changes.** (Build. **Không sửa code game.**)

You can also pick the provider from your server or Firebase Remote Config — see [Remote settings](#3-remote-settings-cấu-hình-từ-server).
(Cũng có thể chọn provider từ server hoặc Firebase Remote Config — xem phần Cấu hình từ server.)

---

## Using your own server (Dùng server riêng)

If your game has its own backend, TNGameAds plugs into it in these ways. All of them are optional and work with any provider.
(Nếu game có backend riêng, TNGameAds kết nối với nó theo các cách sau. Tất cả đều tuỳ chọn và dùng được với mọi provider.)

| Need (Nhu cầu) | Use (Dùng) |
|---|---|
| Server decides if the reward is real (anti-cheat) (Server xác nhận phần thưởng — chống hack) | [Server-side verification](#1-server-side-reward-verification-ssv-xác-thực-phần-thưởng-phía-server) — `TNAds.SetUserId`, `customData` |
| Reward amount / type set on the ad dashboard (Phần thưởng cấu hình trên dashboard) | [`AdResult.Reward`](#2-reward-from-the-sdk-phần-thưởng-từ-sdk) |
| Change provider, ids, frequency from the server (Đổi provider, ID, tần suất từ server) | [Remote settings](#3-remote-settings-cấu-hình-từ-server) — `TNAds.ApplyRemoteSettings(json)` |
| No backend: change settings from the Firebase console, A/B tests (Không có backend: đổi cấu hình trên Firebase console, A/B test) | [Firebase Remote Config](#5-firebase-remote-config) — parameters `tnads_*` |
| Your own ads first, ad networks as backup (Quảng cáo riêng trước, mạng quảng cáo dự phòng) | [Fallback chain](#4-fallback-chain-chuỗi-provider-dự-phòng) — `fallbackProviders` |
| Ad-Free saved on the server (Lưu Ad-Free trên server) | [`IAdFreeStorage` / `SetAdFree`](#ad-free--remove-ads-không-quảng-cáo) |
| Revenue / events to your server (Gửi doanh thu / sự kiện về server) | [`OnAdRevenuePaid` / `OnAdEvent`](#events-analytics-and-revenue-sự-kiện-analytics-và-doanh-thu) |

### 1. Server-side reward verification, SSV (Xác thực phần thưởng phía server)

With SSV the **ad network calls your server** when a reward is earned, with a signature you can verify. Your server — not the client — gives the reward, so hacked clients can't fake it.
(Với SSV, **mạng quảng cáo gọi về server của bạn** khi người chơi được thưởng, kèm chữ ký để kiểm tra. Server — không phải client — trao thưởng, nên client bị hack không giả mạo được.)

**Client (Unity):**

```csharp
// 1. As soon as you know the player (after login) — before or after ads init.
//    (Ngay khi biết người chơi — sau khi đăng nhập, trước hay sau khi khởi tạo quảng cáo đều được.)
TNAds.SetUserId(player.Id);

// 2. Ask your server for a transaction id, pass it as customData.
//    (Xin server một mã giao dịch, truyền vào customData.)
string txn = await MyApi.CreateRewardTransaction("revive");

TNAds.ShowRewarded("revive", async result =>
{
    if (!result.IsRewarded) return;
    // 3. Don't grant locally — ask the server, which waits for the SSV callback.
    //    (Không tự trao thưởng — hỏi server, server chờ callback SSV.)
    bool granted = await MyApi.ClaimReward(txn);
    if (granted) player.Revive();
}, customData: txn);
```

**Server (your backend / backend của bạn):**

| | AdMob | LevelPlay |
|---|---|---|
| Where to set the callback URL (Điền callback URL ở đâu) | AdMob console → Apps → Ad units → your **rewarded** ad unit → **Server-side verification** | LevelPlay dashboard → your app → **Rewarded / Server-to-server callbacks** |
| What your server receives (Server nhận được gì) | `user_id` (= `SetUserId`), `custom_data` (= `customData`), `reward_amount`, `reward_item`, `transaction_id`, `signature`, `key_id` | The user id (= `SetUserId`), reward, event id, timestamp, signature — see the LevelPlay S2S docs for exact names (xem tài liệu LevelPlay S2S để biết tên tham số) |
| How to verify (Cách kiểm tra) | Verify the ECDSA `signature` with Google's public keys from `https://www.gstatic.com/admob/reward/verifier-keys.json` | Check the signature with your LevelPlay private key as described in the LevelPlay docs |
| Per-show custom data (Dữ liệu riêng mỗi lần) | ✅ `customData` | ❌ not supported — only the user id is sent (không hỗ trợ — chỉ gửi user id) |

> Always make the server reply idempotent per `transaction_id` / event id so retries never give the reward twice.
> (Luôn xử lý idempotent theo `transaction_id` / event id để gọi lại không bị trao thưởng 2 lần.)

### 2. Reward from the SDK (Phần thưởng từ SDK)

`AdResult.Reward` carries the amount and type configured on the ad unit in the AdMob / LevelPlay dashboard. It is empty (`Reward.IsEmpty`) when the SDK gives none — use your own value then.
(`AdResult.Reward` chứa số lượng và loại phần thưởng cấu hình trên ad unit ở dashboard AdMob / LevelPlay. Rỗng khi SDK không trả về — khi đó dùng giá trị của bạn.)

```csharp
TNAds.ShowRewarded("free_gems", result =>
{
    if (!result.IsRewarded) return;
    var amount = result.Reward.IsEmpty ? 10 : (int)result.Reward.Amount;   // e.g. "gems", 10
    gems += amount;
});
```

### 3. Remote settings (Cấu hình từ server)

Send JSON with **the same field names as `TNGameAdsConfig`**. Only the fields present change; the asset on disk is never modified.
(Gửi JSON **cùng tên trường với `TNGameAdsConfig`**. Chỉ các trường có trong JSON bị thay đổi; file asset không bao giờ bị sửa.)

```json
{
  "activeProvider": "levelplay",
  "fallbackProviders": ["admob"],
  "interstitialCooldown": 45,
  "firstInterstitialDelay": 60,
  "interstitialEveryNthRequest": 2,
  "enableBanner": false,
  "providers": [
    { "providerId": "levelplay",
      "android": { "appKey": "1a2b3c4d5", "rewarded": "abcd1234", "interstitial": "efgh5678", "banner": "ijkl9012" },
      "ios":     { "appKey": "6f7g8h9i0", "rewarded": "mnop3456", "interstitial": "qrst7890", "banner": "uvwx1234" } },
    { "providerId": "admob",
      "android": { "rewarded": "ca-app-pub-xxx/111", "interstitial": "ca-app-pub-xxx/222", "banner": "ca-app-pub-xxx/333" },
      "ios":     { "rewarded": "ca-app-pub-xxx/444", "interstitial": "ca-app-pub-xxx/555", "banner": "ca-app-pub-xxx/666" } }
  ]
}
```

**To change provider / ids, apply before ads start (Muốn đổi provider / ID, áp dụng trước khi quảng cáo khởi động):** tick **Wait For Remote Settings** in the config (timeout default 5 s). Auto-initialize then waits for your JSON; if the server is slow or down, ads start with the local config after the timeout.
(Tick **Wait For Remote Settings** trong cấu hình — mặc định chờ 5 giây. Quảng cáo sẽ chờ JSON của bạn; nếu server chậm hoặc lỗi thì hết thời gian sẽ chạy bằng cấu hình local.)

```csharp
using UnityEngine.Networking;

IEnumerator Start()
{
    using var req = UnityWebRequest.Get("https://api.mygame.com/ads-config");
    yield return req.SendWebRequest();
    if (req.result == UnityWebRequest.Result.Success)
        TNAds.ApplyRemoteSettings(req.downloadHandler.text);   // ads start right after (quảng cáo khởi động ngay sau đó)
}

// Using Firebase Remote Config? It is built in — see section 5. (Dùng Firebase Remote Config? Đã có sẵn — xem mục 5.)
```

| Field group (Nhóm trường) | Before init (Trước khởi tạo) | After init (Sau khởi tạo) |
|---|---|---|
| `activeProvider`, `fallbackProviders`, `providers`, `testMode`, `privacy` | ✅ applied | ⚠️ next launch (lần mở app sau) — a warning is logged |
| Interstitial frequency, `enableRewarded/Interstitial/Banner`, `adFreeGrantsRewardsInstantly`, `pauseGameDuringAds`, `verboseLogging` | ✅ applied | ✅ applied immediately (áp dụng ngay) |

Notes (Lưu ý):
- Lists (`providers`, `fallbackProviders`, `testDeviceIds`) are **replaced as a whole** — send every profile you need, with both `android` and `ios`. (Danh sách bị **thay cả cụm** — gửi đủ mọi profile, cả `android` và `ios`.)
- `ApplyRemoteSettings` returns `false` for invalid JSON and keeps the current settings. (JSON lỗi thì trả `false` và giữ nguyên cấu hình.)
- The applied config is available as `TNAds.Config`. (Cấu hình đang dùng: `TNAds.Config`.)

### 4. Fallback chain (Chuỗi provider dự phòng)

In **Backup networks** press **+ Add backup network**, pick one and fill its ids. TNGameAds loads from the active provider first; when it has no ad, it tries the next one, and shows from the first provider that is ready. Banners fall back the same way.
(Ở **Backup networks** bấm **+ Add backup network**, chọn mạng rồi điền ID. TNGameAds tải từ provider chính trước; không có quảng cáo thì thử provider tiếp theo, và hiện từ provider đầu tiên sẵn sàng. Banner cũng dự phòng như vậy.)

Typical use — your own ad server first, then AdMob (Ví dụ thường gặp — server quảng cáo riêng trước, AdMob sau):

```csharp
// 1. Your own provider that talks to your server (see "Writing your own provider adapter")
//    (Provider riêng gọi server của bạn — xem phần "Viết adapter riêng")
public sealed class HouseAdsProvider : IAdsProvider, IAdFormatSupport
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Register() => AdsProviderRegistry.Register("house", () => new HouseAdsProvider());

    public string Id => "house";
    public bool Supports(AdFormat format) => format != AdFormat.Banner;   // no house banners (không có banner riêng)
    // ... Initialize / Load (download a creative from your server) / Show (your own full-screen UI) ...
}
```

```
2. Config (Cấu hình):
   Active Provider  = house
   Backup networks  = admob          → chain: house > admob
```

How it behaves (Cách hoạt động):
- Init succeeds when **at least one** provider is ready; it waits up to `CompositeAdsProvider.InitGraceSeconds` (3 s) for the others. (Khởi tạo thành công khi **ít nhất một** provider sẵn sàng; chờ các provider khác tối đa 3 giây.)
- Providers whose SDK isn't installed are skipped with a warning. Providers that implement `IAdFormatSupport` and return `false` (e.g. empty ad unit id) are skipped for that format. (Provider chưa cài SDK bị bỏ qua; provider báo không hỗ trợ loại quảng cáo đó cũng bị bỏ qua.)
- When every provider fails, TNGameAds retries the **whole chain** with backoff. (Tất cả đều lỗi thì thử lại **cả chuỗi**.)
- `TNAds.ProviderId` becomes e.g. `house>admob`; `AdRevenue.Provider` tells which one actually served. (`AdRevenue.Provider` cho biết provider nào thực sự hiển thị.)
- In the Editor with **Use Mock In Editor**, only the mock is used. (Trong Editor chỉ dùng Mock.)

> ⚠️ Using **AdMob and LevelPlay together** in one app is possible, but LevelPlay can already mediate Google ads itself. If you do combine them, keep the Google Mobile Ads SDK versions compatible with LevelPlay's Google adapter.
> (Dùng **AdMob và LevelPlay cùng lúc** được, nhưng LevelPlay đã có thể tự mediate quảng cáo Google. Nếu kết hợp, hãy giữ phiên bản Google Mobile Ads tương thích với adapter Google của LevelPlay.)

### 5. Firebase Remote Config

Control ads from the Firebase console, no backend of your own needed: frequency, formats, provider, ad unit ids, plus Firebase conditions and A/B tests.
(Điều khiển quảng cáo từ Firebase console, không cần backend riêng: tần suất, loại quảng cáo, provider, ID quảng cáo, cùng với điều kiện và A/B test của Firebase.)

**Setup (Cài đặt)**

1. Install the Firebase Unity SDK package **FirebaseRemoteConfig** and add `google-services.json` / `GoogleService-Info.plist` ([Firebase setup](https://firebase.google.com/docs/unity/setup)). TNGameAds detects it and compiles its bridge (define `TNGAMEADS_FIREBASE_RC`); **SDK status** shows *Firebase Remote Config: installed*.
   (Cài gói **FirebaseRemoteConfig** của Firebase Unity SDK và thêm file cấu hình Firebase. TNGameAds tự phát hiện và biên dịch cầu nối.)
2. In the config tick **Firebase Remote Config › Enabled** and **Wait For Remote Settings** (recommended, so provider / id changes apply at startup).
   (Trong cấu hình tick **Firebase Remote Config › Enabled** và **Wait For Remote Settings** — nên bật, để đổi provider / ID ngay khi mở app.)
3. Tell TNGameAds which parameters to read — **your own names** (A) or the `tnads_` convention (B), or both. No code needed.
   (Cho TNGameAds biết đọc tham số nào — **tên của game bạn** (A) hoặc quy ước `tnads_` (B), hoặc cả hai. Không cần viết code.)

#### A. Your own parameter names (Dùng tên tham số của game)

Your game already has its own Remote Config parameters? Keep them. In **Firebase Remote Config › Key Mappings** add one row per parameter: type its name, pick what it controls from the dropdown — a config field or an ad unit id.
(Game đã có tham số Remote Config riêng? Giữ nguyên. Trong **Firebase Remote Config › Key Mappings**, mỗi tham số một dòng: gõ tên, chọn nó điều khiển gì trong danh sách — trường cấu hình hoặc ID quảng cáo.)

| Your parameter (Tham số của game) | Target (Điều khiển) | Value in Firebase (Giá trị) |
|---|---|---|
| `inter_capping_time` | `interstitialCooldown` | `45` |
| `show_banner` | `enableBanner` | `false` |
| `ads_network` | `activeProvider` | `levelplay` |
| `admob_rewarded_android` | `admob.android.rewarded` | `ca-app-pub-xxx/111` |
| `admob_rewarded_ios` | `admob.ios.rewarded` | `ca-app-pub-xxx/444` |
| `rewarded_id` (with a Firebase platform condition) | `admob.current.rewarded` | Android / iOS value per condition (giá trị theo điều kiện nền tảng) |

- Ad unit id targets are `provider.platform.slot`: platform `android`, `ios` or `current` (the platform the game runs on); slot `appKey`, `rewarded`, `interstitial`, `banner`, `native`. Only that one id changes — the others stay. Add a placement for [its own id](#several-ids-of-one-format-nhiều-id-cho-một-loại): `admob.android.rewarded.revive`. (ID quảng cáo có dạng `provider.nền tảng.loại`, thêm tên vị trí cho ID riêng của vị trí; chỉ ID đó đổi, các ID khác giữ nguyên.)
- Parameters you don't map are never touched. Set **Key Prefix** and **Json Key** empty if you only want your own names. (Tham số không ánh xạ thì không bị đụng tới. Để trống Key Prefix và Json Key nếu chỉ muốn dùng tên của game.)
- In code (Trong code): `TNAds.ApplyRemoteValues(values, new[] { new RemoteKeyMapping("inter_capping_time", "interstitialCooldown") })`.

#### B. The `tnads_` convention (Quy ước `tnads_`)

Name parameters `tnads_` + the field name (change it in **Key Prefix**) and they work without any mapping:
(Đặt tên tham số `tnads_` + tên trường — đổi được trong **Key Prefix** — là chạy, không cần ánh xạ:)

| Parameter (Tham số) | Type | Example (Ví dụ) |
|---|---|---|
| `tnads_interstitial_cooldown` | Number | `45` |
| `tnads_first_interstitial_delay` | Number | `60` |
| `tnads_interstitial_every_nth_request` | Number | `2` |
| `tnads_enable_banner` | Boolean | `false` |
| `tnads_banner_position` | String | `top` |
| `tnads_ad_free_grants_rewards_instantly` | Boolean | `true` |
| `tnads_active_provider` | String | `levelplay` |
| `tnads_fallback_providers` | String | `admob,levelplay` |
| `tnads_config` | JSON | A whole JSON as in [Remote settings](#3-remote-settings-cấu-hình-từ-server), e.g. `providers` with every ad unit id. (Cả JSON như mục 3, ví dụ `providers` với mọi ID.) |

Rules for A and B (Quy tắc chung):
- **Every field** of `TNGameAdsConfig` works, in snake_case or camelCase (`tnads_interstitial_cooldown` = `tnads_interstitialCooldown`). (Mọi trường của cấu hình đều dùng được, viết snake_case hay camelCase.)
- Values are converted to the field's type: numbers use `.` as decimal point, booleans `true/false/1/0`, enums by name (`top`) or number. Lists and objects (`providers`, `privacy`, `testDeviceIds`) take JSON; lists of text also take `a,b,c`. (Giá trị được đổi theo kiểu của trường; danh sách / object nhận JSON.)
- Order: `tnads_config` JSON, then fields, then ad unit ids; a mapped name wins over the prefix. An invalid value is skipped with a warning; the others still apply. (Thứ tự: JSON `tnads_config`, rồi các trường, rồi ID quảng cáo; tên đã ánh xạ được ưu tiên hơn tiền tố. Giá trị lỗi bị bỏ qua kèm cảnh báo, các giá trị khác vẫn áp dụng.)
- Only values published on Firebase are used. Delete a parameter in the console and the field goes back to the local config at the next launch. (Chỉ dùng giá trị publish trên Firebase. Xoá tham số thì lần mở sau trường đó quay về cấu hình local.)
- `autoInitialize`, `waitForRemoteSettings`, `remoteSettingsTimeout` and `firebaseRemoteConfig` are read at startup only and cannot be changed remotely. (Các trường này chỉ đọc lúc khởi động, không đổi từ xa được.)

**What happens at startup (Thứ tự khi mở app)**

1. The values cached from the last launch are applied before ads start — this also works offline. (Áp dụng giá trị lưu từ lần trước, trước khi quảng cáo khởi động — kể cả khi không có mạng.)
2. Firebase starts, fetches (at most every `minimumFetchIntervalSeconds`; always in the Editor and development builds), activates and applies. With **Wait For Remote Settings**, ads start right after this step; if Firebase fails they start at once with the cached / local values instead of waiting for the timeout. (Firebase fetch, activate rồi áp dụng. Bật Wait For Remote Settings thì quảng cáo khởi động ngay sau bước này; Firebase lỗi thì khởi động luôn bằng giá trị đã lưu / local.)
3. While the game runs, changes you publish apply live (Firebase Unity SDK 11+): frequency, formats, banner at once; provider / ad unit ids at the next launch. (Khi game đang chạy, thay đổi publish được áp dụng ngay — SDK 11+; riêng provider / ID áp dụng ở lần mở sau.)

**A/B tests (Thử nghiệm A/B):** the parameters are normal Remote Config parameters, so Firebase A/B Testing and conditions (country, app version, user property…) work as is — e.g. compare `tnads_interstitial_cooldown` 30 vs 60. Send [ad revenue to Firebase Analytics](#events-analytics-and-revenue-sự-kiện-analytics-và-doanh-thu) so the experiment can measure it.
(Các tham số là tham số Remote Config bình thường nên dùng được A/B Testing và điều kiện của Firebase. Gửi doanh thu quảng cáo lên Firebase Analytics để A/B test đo được.)

**Your game already uses Remote Config? (Game đã tự dùng Remote Config?)** With **Fetch On Start**, TNGameAds calls fetch + activate, which also activates your own parameters (same as `FetchAndActivateAsync`). To keep full control, turn **Fetch On Start** (and **Listen For Realtime Updates**) off and apply after your own activate:
(Khi bật Fetch On Start, TNGameAds tự fetch + activate — cũng activate luôn tham số của game. Muốn tự quản lý thì tắt Fetch On Start, rồi gọi sau khi game tự activate:)

```csharp
using Firebase.RemoteConfig;
using TNGameAds;

await FirebaseRemoteConfig.DefaultInstance.FetchAndActivateAsync();
TNFirebaseRemoteConfig.ApplyActivatedValues();   // ads start now if waiting (quảng cáo khởi động ngay nếu đang chờ)
```

| Option (`Firebase Remote Config ›`) | Default | Description (Mô tả) |
|---|---|---|
| Enabled | ✘ | Use Firebase Remote Config. (Dùng Firebase Remote Config.) |
| Key Mappings | – | Your own parameter names → config field / ad unit id. (Tên tham số của game → trường cấu hình / ID quảng cáo.) |
| Key Prefix | `tnads_` | Prefix of per-field parameters; empty = none. (Tiền tố tham số từng trường; để trống = không dùng.) |
| Json Key | `tnads_config` | Parameter holding a whole JSON; empty = none. (Tham số chứa cả JSON; để trống = không dùng.) |
| Fetch On Start | ✔ | Fetch + activate at startup. (Tự fetch + activate khi mở app.) |
| Minimum Fetch Interval Seconds | 3600 | Firebase fetch cache. (Thời gian cache giữa 2 lần fetch.) |
| No Fetch Interval In Debug Builds | ✔ | Always fetch in the Editor / development builds. (Luôn fetch mới trong Editor / bản development.) |
| Listen For Realtime Updates | ✔ | Apply published changes live (SDK 11+). (Áp dụng thay đổi ngay khi publish.) |
| Cache Last Values | ✔ | Apply the last values at the next launch, offline too. (Áp dụng giá trị lần trước ở lần mở sau.) |

Other key/value services (Unity Remote Config, PlayFab Title Data, your own server…) use the same mapping without Firebase:
(Dịch vụ key/giá trị khác dùng cùng cách đặt tên, không cần Firebase:)

```csharp
TNAds.ApplyRemoteValues(values /* IDictionary<string, string> */, keyPrefix: "tnads_", jsonKey: "tnads_config");
TNAds.ProceedWithoutRemoteSettings();   // your source failed: start now instead of waiting (nguồn lỗi: khởi động luôn)
```

---


## Writing your own provider adapter (Viết adapter riêng)

Support any SDK (AppLovin MAX, Unity Ads, Yandex, …) by implementing `IAdsProvider` and registering it. Gameplay code doesn't change.
(Hỗ trợ SDK bất kỳ bằng cách implement `IAdsProvider` và đăng ký. Code gameplay không đổi.)

```csharp
using System;
using TNGameAds;
using UnityEngine;

public sealed class MyMaxProvider : IAdsProvider
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Register() => AdsProviderRegistry.Register("max", () => new MyMaxProvider());

    AdsProviderContext _ctx;
    public string Id => "max";

    public void Initialize(AdsProviderContext ctx, Action<bool, string> onCompleted)
    {
        _ctx = ctx;
        // ctx.Ids.appKey / rewarded / interstitial / banner come from the config profile "max"
        // (ID lấy từ profile "max" trong cấu hình)
        MySdk.Init(ctx.Ids.appKey, ok => ctx.Post(() => onCompleted(ok, ok ? null : "init failed")));
    }

    public void Load(AdFormat format) =>
        MySdk.Load(_ctx.Ids.Get(format),
            onLoaded: () => _ctx.Post(() => _ctx.Listener.OnAdLoaded(format)),
            onFailed: err => _ctx.Post(() => _ctx.Listener.OnAdLoadFailed(format, err)));

    public bool IsReady(AdFormat format) => MySdk.IsReady(_ctx.Ids.Get(format));

    public void Show(AdFormat format, string placement, Action<AdShowStatus, string> onFinished) =>
        // Completed = watched / closed (rewarded: reward earned), Cancelled = closed early, Failed = error
        MySdk.Show(_ctx.Ids.Get(format), (closed, earned) =>
            _ctx.Post(() => onFinished(format == AdFormat.Rewarded && !earned ? AdShowStatus.Cancelled : AdShowStatus.Completed, null)));

    public void ShowBanner(BannerPosition position, string placement) { /* ... */ }
    public void HideBanner() { /* ... */ }
    public void DestroyBanner() { /* ... */ }
    public void SetPrivacy(AdsPrivacy privacy) { /* ... */ }
    public void OpenDebugger() { /* ... */ }
}
```

Then pick `max` as **Active Provider** (or as a **backup network**) and fill its ids. The Inspector finds your class by itself; an adapter whose `Id` is set in its constructor is listed only in Play mode. (Rồi chọn `max` làm Active Provider hoặc mạng dự phòng và điền ID. Inspector tự tìm class của bạn; nếu `Id` được gán trong constructor thì chỉ hiện khi Play.)

Rules for adapters (Quy tắc cho adapter):

1. Send every callback through `ctx.Post(...)` (main thread). (Mọi callback qua `ctx.Post`.)
2. Call the `Show` callback exactly once. (Callback `Show` chỉ gọi một lần.)
3. Don't retry loads yourself — report `OnAdLoadFailed`, TNGameAds retries with backoff. (Không tự retry.)
4. Report `OnAdRevenuePaid` with the value in currency units. (Báo doanh thu theo đơn vị tiền.)
5. Optionally report the SDK reward with `ctx.Listener.OnAdRewarded(...)` before finishing. (Tuỳ chọn: báo phần thưởng SDK.)
6. Optional interfaces (Interface tuỳ chọn): `IMultiAdUnitProvider` (several ad unit ids per format / nhiều ID cho một loại), `IPreloadProvider` (preload banner / native / tải sẵn banner, native), `IServerSideVerificationProvider` (SSV), `IAdFormatSupport` (skip formats in a fallback chain / bỏ qua loại không hỗ trợ), `IPrivacyOptionsProvider`, `INativeOverlayProvider`, `ICustomNativeAdProvider` (native ads / quảng cáo gốc), `IDisposable`.
7. `ctx.UserId` holds the id from `TNAds.SetUserId` at init time. (`ctx.UserId` là ID người chơi lúc khởi tạo.)

Put your adapter in its own assembly with a `defineConstraints` entry so it compiles only when the SDK is present — see `Runtime/Providers/AdMob/TNGameAds.AdMob.asmdef`.
(Đặt adapter trong assembly riêng có `defineConstraints` để chỉ biên dịch khi có SDK.)

You can also pass an instance directly (Hoặc truyền instance trực tiếp): `TNAds.Initialize(config, new MyMaxProvider());`

---

## Testing in the Editor (Test trong Editor)

With **Use Mock In Editor** on, Play mode uses the Mock provider (Bật Use Mock In Editor thì Play mode dùng provider giả):

- Rewarded: a countdown, then **Claim reward (Nhận thưởng)** or **Close early (Đóng sớm)**.
- Interstitial: a full-screen panel with **Close (Đóng)**.
- Banner: a bar at the top/bottom.
- Native: a colored card for the overlay; `LoadNativeAd` returns `MockAdsProvider.SampleNativeAd` (edit it to preview your layout). (Native: thẻ màu cho overlay; `LoadNativeAd` trả về `SampleNativeAd` — sửa để xem thử layout.)

Simulate no-fill or slow loading (Giả lập không có quảng cáo hoặc tải chậm):

```csharp
MockAdsProvider.FillRate = 0.5f;     // 50% of loads fail (50% lần tải thất bại)
MockAdsProvider.LoadSeconds = 3f;
MockAdsProvider.RewardedSeconds = 5f;
```

Run the package tests (Chạy test của package): add `"testables": ["com.tn.gameads"]` to `Packages/manifest.json`, then `Window > General > Test Runner`.

---

## API reference (Tham chiếu API)

### `TNAds` (static)

| Member | Description (Mô tả) |
|---|---|
| `Initialize(Action<bool> onCompleted = null)` | Manual init with `Resources/TNGameAdsConfig`. Not needed with Auto Initialize. (Khởi tạo thủ công.) |
| `Initialize(TNGameAdsConfig, Action<bool>)` / `Initialize(config, IAdsProvider, Action<bool>)` | Init with a config / custom provider. (Với cấu hình / provider riêng.) |
| `State`, `IsInitialized`, `ProviderId`, `Config` | Status. (Trạng thái.) |
| `ShowRewarded(string placement, Action<AdResult>, string customData = null)` | Rewarded ad; `customData` goes to your SSV callback. (Video thưởng; `customData` gửi kèm callback SSV.) |
| `ShowRewarded(string placement, Action onRewarded, Action<AdResult> onNotRewarded = null, string customData = null)` | Short form. (Dạng ngắn.) |
| `ShowRewardedAsync(string placement, string customData = null)` | `Task<AdResult>` |
| `IsRewardedReady`, `IsRewardedReadyFor(string placement)` | A rewarded ad can be shown now / at this placement. (Có thể hiện video thưởng / ở vị trí này.) |
| `ShowInterstitial(string placement = null, Action<AdResult> onClosed = null)` | Interstitial; `onClosed` always called. (Luôn gọi `onClosed`.) |
| `ShowInterstitialAsync(string placement)` | `Task<AdResult>` |
| `IsInterstitialReady`, `IsInterstitialReadyFor(string placement)`, `CanShowInterstitial` | Loaded / loaded for this placement / loaded and not capped. (Đã tải / đã tải cho vị trí này / đã tải và không bị giới hạn.) |
| `ShowBanner(BannerPosition? position = null, string placement = null)`, `HideBanner()`, `IsBannerRequested` | Banner. |
| `ShowNativeOverlay(NativeOverlayOptions options = null, string placement = null)`, `HideNativeOverlay()`, `IsNativeOverlayRequested` | A. Native overlay. (Quảng cáo gốc overlay.) |
| `LoadNativeAd(string placement, Action<NativeAdResult>)`, `LoadNativeAdAsync(string placement)` | B. Custom native → `TNNativeAd` (`Data`, `RecordImpression()`, `PerformClick()`, `Dispose()`). (Quảng cáo gốc tự thiết kế.) |
| `IsAdFree`, `SetAdFree(bool)`, `SetAdFreeStorage(IAdFreeStorage)` | Ad-Free. |
| `SetConsent(bool)`, `SetDoNotSell(bool)` | Privacy. (Quyền riêng tư.) |
| `IsPrivacyOptionsRequired`, `ShowPrivacyOptions(Action<string>)` | AdMob UMP privacy form. |
| `SetUserId(string)`, `UserId` | Player id for SSV / server callbacks. (ID người chơi cho SSV.) |
| `ApplyRemoteSettings(string json)` | Settings from your server. (Cấu hình từ server.) |
| `ApplyRemoteValues(IDictionary<string,string>, string keyPrefix, string jsonKey = null)`, `ApplyRemoteValues(values, IEnumerable<RemoteKeyMapping>, keyPrefix, jsonKey)` | Key/value parameters: `tnads_*` names or your own names mapped to fields / ad unit ids. (Tham số dạng key/giá trị: tên `tnads_*` hoặc tên riêng của game.) |
| `IsWaitingForRemoteSettings`, `ProceedWithoutRemoteSettings()` | Waiting for remote settings / start now with the local config. (Đang chờ cấu hình / khởi động luôn bằng cấu hình local.) |
| `SetGamePauser(IGamePauser)` | Custom pause. (Tạm dừng tuỳ chỉnh.) |
| `OpenDebugger()` | SDK debugger. |
| `Load(AdFormat)`, `Load(AdFormat, string placement)`, `IsWaitingToShow` | Load now (OnDemand) / a show waits for its load. (Tải ngay / đang chờ tải để hiện.) |
| `IsShowingFullscreenAd` | A full-screen ad is open. (Đang mở quảng cáo toàn màn hình.) |
| Events: `OnInitialized`, `OnRewardedAvailabilityChanged`, `OnAdEvent`, `OnAdRevenuePaid`, `OnAdFreeChanged`, `OnFullscreenAdStateChanged` | See above. (Xem phần trên.) |

### Extension points (Điểm mở rộng)

| Type | Purpose (Mục đích) |
|---|---|
| `IAdsProvider` | Adapter for an ad SDK. (Adapter cho SDK.) |
| `AdsProviderRegistry` | Register adapters by id. (Đăng ký adapter.) |
| `IAdFreeStorage` | Where Ad-Free is saved. (Nơi lưu Ad-Free.) |
| `IGamePauser` | How the game pauses during ads. (Cách tạm dừng game.) |
| `IPrivacyOptionsProvider` | Provider privacy form. (Form quyền riêng tư.) |
| `IServerSideVerificationProvider` | Receives user id + custom data for SSV. (Nhận user id và custom data cho SSV.) |
| `IMultiAdUnitProvider` | Several ad unit ids per format. (Nhiều ID cho mỗi loại.) |
| `IPreloadProvider` | Preload banners / native overlays hidden. (Tải sẵn banner / native.) |
| `IAdFormatSupport` | Tells the fallback chain which formats a provider can serve. (Báo loại quảng cáo provider phục vụ được.) |
| `INativeOverlayProvider` | Native overlay drawn by the SDK. (Native overlay do SDK vẽ.) |
| `ICustomNativeAdProvider` | Native ad data for your own UI, e.g. from your server. (Dữ liệu quảng cáo gốc, ví dụ từ server riêng.) |
| `TNNativeAd.UrlPinger`, `TNNativeAd.UrlOpener` | Replace how tracking URLs are sent / click URLs opened. (Thay cách gửi tracking / mở link.) |
| `CompositeAdsProvider` | Fallback chain over several providers. (Chuỗi provider dự phòng.) |
| `TNFirebaseRemoteConfig` | Firebase bridge: `FetchAndApply(Action<bool>)`, `ApplyActivatedValues()`, `OnValuesApplied`, `ClearCache()`. (Cầu nối Firebase.) |
| `RemoteValueMapper` | Key/value parameters → config JSON, for any remote config service. (Đổi tham số key/giá trị thành JSON cấu hình.) |
| `AdsManager` | The core logic, usable without the static facade (e.g. in tests or DI). (Lõi logic, dùng được không qua lớp tĩnh.) |

---

## Release checklist (Checklist phát hành)

- [ ] **Test Mode OFF** in the config. (Tắt Test Mode.) — a warning is logged if it is on in a release build.
- [ ] Real ad unit ids for **Android and iOS**. (ID thật cho cả Android và iOS.)
- [ ] AdMob: App ID in `Google Mobile Ads > Settings`; `app-ads.txt` on your website. (App ID và app-ads.txt.)
- [ ] LevelPlay: App Key + ad units created in the LevelPlay dashboard; networks added in Network Manager. (Tạo App Key, ad unit và thêm network.)
- [ ] Android: `Assets > External Dependency Manager > Android Resolver > Force Resolve`. iOS: open the `.xcworkspace` (CocoaPods). (Resolve dependency.)
- [ ] iOS: SKAdNetwork ids and ATT (App Tracking Transparency) prompt if you use IDFA. (SKAdNetwork và ATT.)
- [ ] Privacy: consent flow tested from an EEA region / with debug geography. (Kiểm tra luồng đồng ý.)
- [ ] "Remove Ads" restore purchase calls `TNAds.SetAdFree(true)`. (Khôi phục giao dịch gọi SetAdFree.)

---

## CI and releases (CI và phát hành)

The repository has two GitHub Actions workflows (Repo có 2 workflow GitHub Actions):

| Workflow | When (Khi nào) | What it does (Làm gì) |
|---|---|---|
| **CI** (`.github/workflows/ci.yml`) | Push to `main`, pull requests, manual (thủ công) | 1. Validates the package: `package.json`, CHANGELOG entry, every `.meta` file, JSON / asmdef. (Kiểm tra package.) 2. Runs EditMode + PlayMode tests on **Unity 2021.3** and **Unity 6** (no ad SDKs). (Chạy test trên Unity 2021.3 và Unity 6, không có SDK quảng cáo.) |
| **Release** (`.github/workflows/release.yml`) | Push a tag `vX.Y.Z` (đẩy tag) | Checks the tag matches `package.json`, then creates the GitHub Release with the notes from `CHANGELOG.md`. (Kiểm tra tag khớp version rồi tạo GitHub Release từ CHANGELOG.) |

**Unity license for the tests (License Unity để chạy test)** — in `Settings > Secrets and variables > Actions`, add:
(Trong `Settings > Secrets and variables > Actions`, thêm:)

| Secret | Value (Giá trị) |
|---|---|
| `UNITY_LICENSE` | Content of your license file after activating in Unity Hub — macOS: `/Library/Application Support/Unity/Unity_lic.ulf`, Windows: `C:\ProgramData\Unity\Unity_lic.ulf`. (Nội dung file license sau khi kích hoạt trong Unity Hub.) |
| `UNITY_EMAIL`, `UNITY_PASSWORD` | Your Unity account. (Tài khoản Unity.) |
| `UNITY_SERIAL` | Only for Plus / Pro serials, instead of `UNITY_LICENSE`. (Chỉ cho serial Plus / Pro.) |

Without these secrets the Unity test job is skipped with a warning; package validation still runs. See [game-ci activation](https://game.ci/docs/github/activation).
(Không có secrets thì job test Unity được bỏ qua kèm cảnh báo; phần kiểm tra package vẫn chạy.)

**Releasing a new version (Phát hành phiên bản mới):**

1. Bump `version` in `package.json` and add a `## [x.y.z]` section to `CHANGELOG.md`. (Tăng version và thêm mục CHANGELOG.)
2. Merge to `main`, then tag and push (Merge vào `main`, rồi tạo tag và đẩy lên):

```bash
git tag -a v1.2.0 -m "v1.2.0" && git push origin v1.2.0
```

To (re)create the release of an existing tag: `Actions > Release > Run workflow`, enter the tag. (Tạo lại release cho tag có sẵn: chạy tay workflow Release.)

Run the package checks locally (Chạy kiểm tra package trên máy): `python3 .github/scripts/validate_package.py`

---

## Troubleshooting / FAQ (Xử lý sự cố / Hỏi đáp)

**"Ads provider 'admob' is not available" (Provider không khả dụng)**
The SDK is not installed or the adapter has not compiled yet. Open `Tools > TNGameAds > Settings`, check **SDK status**, press **Re-check SDKs**.
(SDK chưa cài hoặc adapter chưa biên dịch. Mở Settings, xem SDK status, bấm Re-check SDKs.)

**Compile errors after removing an SDK (Lỗi biên dịch sau khi gỡ SDK)**
TNGameAds removes the define automatically. If errors remain, remove `TNGAMEADS_ADMOB` / `TNGAMEADS_LEVELPLAY` / `TNGAMEADS_FIREBASE_RC` from `Project Settings > Player > Scripting Define Symbols`.
(TNGameAds tự xoá define. Nếu vẫn lỗi, xoá define thủ công trong Player Settings.)

**Firebase Remote Config values are not applied (Giá trị Firebase không được áp dụng)**
Check that **SDK status** shows Firebase Remote Config installed, **Enabled** is ticked, the parameters are listed in **Key Mappings** (or start with `tnads_`) and are **published**, and read the `[TNGameAds] Firebase Remote Config` / `Remote value` logs (unknown field, wrong type…). Changing provider / ids needs **Wait For Remote Settings**, otherwise it applies at the next launch.
(Kiểm tra SDK status, đã tick Enabled, tham số có trong Key Mappings (hoặc bắt đầu bằng `tnads_`) và đã **Publish**, rồi đọc log. Đổi provider / ID cần bật Wait For Remote Settings, nếu không sẽ áp dụng ở lần mở sau.)

**Rewarded is never ready (Video thưởng không bao giờ sẵn sàng)**
Check the ids for the current platform, Test Mode, internet, and the `[TNGameAds] LoadFailed` logs. New AdMob / LevelPlay ad units may need a few hours to fill.
(Kiểm tra ID theo nền tảng, Test Mode, mạng và log LoadFailed. Ad unit mới có thể cần vài giờ mới có quảng cáo.)

**Interstitial returns `BlockedByFrequencyCap` (Interstitial bị giới hạn)**
Working as intended: cooldown / first delay / every-Nth. Lower them in the config while testing.
(Đúng thiết kế. Giảm các giá trị này trong cấu hình khi test.)

**My game logic stopped after an interstitial (Game bị dừng sau interstitial)**
Put the next step inside the `onClosed` callback — it is always called. (Đặt bước tiếp theo trong `onClosed` — luôn được gọi.)

**Time.timeScale stays at 0 (timeScale bị kẹt ở 0)**
TNGameAds restores the previous value when the ad closes. If your game changes `timeScale` itself, turn off **Pause Game During Ads** and use `OnFullscreenAdStateChanged` or `SetGamePauser`.
(TNGameAds khôi phục giá trị cũ khi quảng cáo đóng. Nếu game tự đổi timeScale, tắt Pause Game During Ads và dùng sự kiện hoặc `SetGamePauser`.)

**LevelPlay placements (Placement của LevelPlay)**
TNGameAds placements are analytics labels. To also send them to LevelPlay, create the same placement names in the dashboard and set `LevelPlayAdsProvider.PassPlacementToSdk = true`.
(Placement của TNGameAds dùng cho analytics. Muốn gửi sang LevelPlay, tạo placement trùng tên trên dashboard và bật `PassPlacementToSdk`.)

**The native overlay covers my popup (Native overlay che popup)**
It is a native view above Unity. Call `TNAds.HideNativeOverlay()` (or disable the `TNNativeAdSpot`) while the popup is open.
(Overlay là view native nằm trên Unity. Ẩn nó khi mở popup.)

**`LoadNativeAd` returns `Disabled` (Trả về Disabled)**
The provider has no custom native ads (AdMob, LevelPlay), or **Enable Native** is off. Use your own provider for B. (Provider không hỗ trợ hoặc đã tắt Enable Native.)

**Enter Play Mode Options with domain reload off (Tắt Domain Reload)**
Supported — static state is reset on every Play. (Được hỗ trợ.)

---

## Package layout (Cấu trúc package)

```
com.tn.gameads/
├── package.json
├── Runtime/                         TNGameAds.asmdef  (no SDK references / không phụ thuộc SDK)
│   ├── TNAds.cs                     static facade used by games (lớp tĩnh cho game)
│   ├── Core/                        IAdsProvider, AdResult, NativeAds, enums, registry
│   ├── Config/                      TNGameAdsConfig (ScriptableObject)
│   ├── Services/                    AdFreeService, InterstitialPolicy
│   ├── Internal/                    AdsManager (core logic), runner, logger
│   ├── Components/                  Rewarded Button, Banner Spot, Interstitial Trigger, Ad-Free Toggle,
│   │                                Native Overlay Spot, Native Ad View
│   └── Providers/
│       ├── Composite/               fallback chain (chuỗi dự phòng)
│       ├── Mock/                    Editor simulation (giả lập)
│       ├── AdMob/                   TNGameAds.AdMob.asmdef      (define TNGAMEADS_ADMOB)
│       └── LevelPlay/               TNGameAds.LevelPlay.asmdef  (define TNGAMEADS_LEVELPLAY)
│   └── Integrations/
│       └── Firebase/                TNGameAds.Firebase.asmdef   (define TNGAMEADS_FIREBASE_RC)
├── Editor/                          Project Settings page, inspector, SDK auto-detection
├── Tests/                           EditMode + PlayMode tests
├── Samples~/QuickStart/             QuickStartDemo
└── .github/                         CI + release workflows, package validator (ignored by Unity / Unity bỏ qua)
```

---

## License (Giấy phép)

[MIT](LICENSE) © 2026 Thiện Nguyễn
