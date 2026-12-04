# TNGameAds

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
  - [Ad-Free / Remove Ads (Không quảng cáo)](#ad-free--remove-ads-không-quảng-cáo)
  - [async / await](#async--await)
  - [No-code components (Component không cần code)](#no-code-components-component-không-cần-code)
  - [Events, analytics and revenue (Sự kiện, analytics và doanh thu)](#events-analytics-and-revenue-sự-kiện-analytics-và-doanh-thu)
  - [Privacy and consent (Quyền riêng tư và đồng ý)](#privacy-and-consent-quyền-riêng-tư-và-đồng-ý)
  - [Debugging (Gỡ lỗi)](#debugging-gỡ-lỗi)
- [Configuration reference (Bảng cấu hình)](#configuration-reference-bảng-cấu-hình)
- [Show results (Kết quả hiển thị)](#show-results-kết-quả-hiển-thị)
- [Switching provider (Đổi nhà cung cấp)](#switching-provider-đổi-nhà-cung-cấp)
- [Writing your own provider adapter (Viết adapter riêng)](#writing-your-own-provider-adapter-viết-adapter-riêng)
- [Testing in the Editor (Test trong Editor)](#testing-in-the-editor-test-trong-editor)
- [API reference (Tham chiếu API)](#api-reference-tham-chiếu-api)
- [Release checklist (Checklist phát hành)](#release-checklist-checklist-phát-hành)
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
                                │  TNAds.ShowRewarded / ShowInterstitial / ShowBanner / SetAdFree
┌───────────────────────────────▼──────────────────────────────┐
│ TNGameAds                                                    │
│ ┌────────────┐ ┌──────────────┐ ┌────────────┐ ┌───────────┐ │
│ │ Rewarded   │ │ Interstitial │ │ Banner     │ │ Ad-Free   │ │
│ │ Nhận thưởng│ │ Toàn màn hình│ │ Biểu ngữ   │ │ Không QC  │ │
│ └────────────┘ └──────────────┘ └────────────┘ └───────────┘ │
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
- **Swap provider from config** — AdMob, LevelPlay, Mock, or your own adapter. (Đổi provider trong cấu hình.)
- **Zero-code start** — put the config in `Resources`, ads initialize themselves before the first scene. (Tự khởi tạo, không cần code.)
- **Auto preload + exponential retry** — ads are always loading in the background. (Tự tải trước và tự tải lại khi lỗi.)
- **Interstitial frequency cap** — first-session delay, cooldown, "every Nth request", reset after rewarded. (Giới hạn tần suất.)
- **Ad-Free that just works** — persisted, hides the banner, blocks interstitials, keeps rewarded (optionally grants rewards instantly). (Không quảng cáo: tự lưu, ẩn banner, chặn interstitial.)
- **Safe callbacks** — always on the main thread, always exactly once, game exceptions never break the ads flow. (Callback luôn ở main thread, đúng 1 lần.)
- **Pause game during ads** — `Time.timeScale` and audio are paused and restored. (Tạm dừng game và âm thanh khi quảng cáo mở.)
- **Analytics + revenue (ILRD) events** — plug into Firebase / AppsFlyer / Adjust. (Sự kiện analytics và doanh thu từng lượt hiển thị.)
- **GDPR / UMP consent, CCPA, COPPA.** (Hỗ trợ quyền riêng tư.)
- **Mock provider in the Editor** — test every flow without an SDK or internet. (Quảng cáo giả trong Editor.)
- **Auto SDK detection** — adapters compile only when their SDK is installed, no missing-reference errors. (Tự phát hiện SDK.)
- **No-code components** — Rewarded button, Banner spot, Interstitial trigger, Ad-Free toggle. (Component kéo-thả.)
- **Unit-tested core** (EditMode + PlayMode tests). (Lõi có unit test.)

---

## Requirements (Yêu cầu)

| | Version (Phiên bản) |
|---|---|
| Unity | 2021.3 LTS or newer (2021.3 LTS trở lên) — tested on Unity 6000.6 |
| Google Mobile Ads (AdMob) | v9 or newer — tested with 11.7.0 (tuỳ chọn / optional) |
| Unity LevelPlay | 9.x — tested with 9.7.1 (tuỳ chọn / optional) |
| Platforms (Nền tảng) | Android, iOS (Editor uses the Mock provider) |

You only need the SDK of the provider you use. (Chỉ cần cài SDK của provider bạn dùng.)

---

## Installation (Cài đặt)

### 1. Add the package (Thêm package)

**Option A — Git URL (recommended / khuyến nghị):** `Window > Package Manager > + > Add package from git URL…`

```
https://github.com/thienkk25/TNGameAds.git
```

Pin a version with a tag (Cố định phiên bản bằng tag): `https://github.com/thienkk25/TNGameAds.git#v1.0.0`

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

Every provider needs an **app key / App ID** plus one **ad unit id per format** (Rewarded, Interstitial, Banner), **separately for Android and iOS**. You get them from the provider's dashboard and paste them into Unity.
(Mỗi provider cần **App Key / App ID** và **một ID cho mỗi loại quảng cáo** (Rewarded, Interstitial, Banner), **riêng cho Android và iOS**. Lấy trên dashboard của provider rồi dán vào Unity.)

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
   │   ├── App Key       (optional, not used by the AdMob adapter / tuỳ chọn, adapter AdMob không dùng)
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

### Checklist (Kiểm tra lại)

- [ ] Both **Android and iOS** are filled — the build target decides which set is used. (Điền đủ cả Android và iOS — build target quyết định bộ ID nào được dùng.)
- [ ] The **SDK status** box in `Tools > TNGameAds > Settings` shows your SDK as installed. (Ô SDK status báo đã cài.)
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
| Use Mock In Editor | ✔ | Use simulated ads in the Editor. (Dùng quảng cáo giả trong Editor.) |
| Test Mode | ✔ | Test ads. **Turn off before release.** (Quảng cáo test — **tắt trước khi phát hành**.) |
| Test Device Ids | – | Devices that always get test ads (AdMob). (Thiết bị luôn nhận quảng cáo test.) |
| Provider ad unit ids | – | Per provider, per platform: App Key, Rewarded, Interstitial, Banner. (ID theo provider và nền tảng.) |
| Auto Initialize | ✔ | Start before the first scene. (Tự khởi tạo trước scene đầu.) |
| Show Banner On Start | ✘ | Show the banner as soon as ready. (Tự hiện banner khi sẵn sàng.) |
| Enable Rewarded / Interstitial / Banner | ✔ | Turn a format on/off. (Bật/tắt từng loại.) |
| Banner Position | Bottom | Default banner position. (Vị trí banner mặc định.) |
| Adaptive Banner | ✔ | Full-width adaptive banner. (Banner co giãn toàn chiều ngang.) |
| Interstitial Cooldown | 30 s | Minimum time between interstitials. (Thời gian tối thiểu giữa 2 interstitial.) |
| First Interstitial Delay | 30 s | No interstitial early in a session. (Không hiện trong N giây đầu phiên.) |
| Interstitial Every Nth Request | 1 | Show on every Nth eligible request. (Chỉ hiện mỗi lần thứ N.) |
| Rewarded Resets Interstitial Cooldown | ✔ | After a rewarded video, wait a full cooldown. (Sau video thưởng sẽ chờ đủ giãn cách.) |
| Ad Free Grants Rewards Instantly | ✘ | Ad-Free players skip rewarded videos and still get the reward. (Người chơi Ad-Free nhận thưởng ngay.) |
| Pause Game During Ads | ✔ | `timeScale = 0` + mute while a full-screen ad is open. (Tạm dừng game + tắt tiếng.) |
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

---

## Switching provider (Đổi nhà cung cấp)

1. Install the other SDK (Cài SDK còn lại) — e.g. LevelPlay.
2. `Tools > TNGameAds > Settings` → **Active Provider** = `levelplay`.
3. Fill its ids (Điền ID của nó). The AdMob ids stay saved in their own profile. (ID AdMob vẫn được giữ trong profile riêng.)
4. Build. **No game code changes.** (Build. **Không sửa code game.**)

You can even pick the provider at runtime, e.g. from Remote Config (Có thể chọn provider lúc chạy, ví dụ từ Remote Config):

```csharp
var config = TNGameAdsConfig.Load();
config.autoInitialize = false;            // set in the asset (đặt trong file cấu hình)
config.activeProvider = RemoteConfig.GetString("ads_provider", "admob");
TNAds.Initialize(config);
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

Then set **Active Provider** to `max` and fill the `max` profile. (Rồi chọn Active Provider = `max` và điền profile `max`.)

Rules for adapters (Quy tắc cho adapter):

1. Send every callback through `ctx.Post(...)` (main thread). (Mọi callback qua `ctx.Post`.)
2. Call the `Show` callback exactly once. (Callback `Show` chỉ gọi một lần.)
3. Don't retry loads yourself — report `OnAdLoadFailed`, TNGameAds retries with backoff. (Không tự retry.)
4. Report `OnAdRevenuePaid` with the value in currency units. (Báo doanh thu theo đơn vị tiền.)
5. Optionally implement `IPrivacyOptionsProvider` and `IDisposable`. (Tuỳ chọn.)

Put your adapter in its own assembly with a `defineConstraints` entry so it compiles only when the SDK is present — see `Runtime/Providers/AdMob/TNGameAds.AdMob.asmdef`.
(Đặt adapter trong assembly riêng có `defineConstraints` để chỉ biên dịch khi có SDK.)

You can also pass an instance directly (Hoặc truyền instance trực tiếp): `TNAds.Initialize(config, new MyMaxProvider());`

---

## Testing in the Editor (Test trong Editor)

With **Use Mock In Editor** on, Play mode uses the Mock provider (Bật Use Mock In Editor thì Play mode dùng provider giả):

- Rewarded: a countdown, then **Claim reward (Nhận thưởng)** or **Close early (Đóng sớm)**.
- Interstitial: a full-screen panel with **Close (Đóng)**.
- Banner: a bar at the top/bottom.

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
| `ShowRewarded(string placement, Action<AdResult>)` | Rewarded ad. (Video thưởng.) |
| `ShowRewarded(string placement, Action onRewarded, Action<AdResult> onNotRewarded = null)` | Short form. (Dạng ngắn.) |
| `ShowRewardedAsync(string placement)` | `Task<AdResult>` |
| `IsRewardedReady` | A rewarded ad can be shown now. (Có thể hiện video thưởng.) |
| `ShowInterstitial(string placement = null, Action<AdResult> onClosed = null)` | Interstitial; `onClosed` always called. (Luôn gọi `onClosed`.) |
| `ShowInterstitialAsync(string placement)` | `Task<AdResult>` |
| `IsInterstitialReady`, `CanShowInterstitial` | Loaded / loaded and not capped. (Đã tải / đã tải và không bị giới hạn.) |
| `ShowBanner(BannerPosition? position = null, string placement = null)`, `HideBanner()`, `IsBannerRequested` | Banner. |
| `IsAdFree`, `SetAdFree(bool)`, `SetAdFreeStorage(IAdFreeStorage)` | Ad-Free. |
| `SetConsent(bool)`, `SetDoNotSell(bool)` | Privacy. (Quyền riêng tư.) |
| `IsPrivacyOptionsRequired`, `ShowPrivacyOptions(Action<string>)` | AdMob UMP privacy form. |
| `SetGamePauser(IGamePauser)` | Custom pause. (Tạm dừng tuỳ chỉnh.) |
| `OpenDebugger()` | SDK debugger. |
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

## Troubleshooting / FAQ (Xử lý sự cố / Hỏi đáp)

**"Ads provider 'admob' is not available" (Provider không khả dụng)**
The SDK is not installed or the adapter has not compiled yet. Open `Tools > TNGameAds > Settings`, check **SDK status**, press **Re-check SDKs**.
(SDK chưa cài hoặc adapter chưa biên dịch. Mở Settings, xem SDK status, bấm Re-check SDKs.)

**Compile errors after removing an SDK (Lỗi biên dịch sau khi gỡ SDK)**
TNGameAds removes the define automatically. If errors remain, remove `TNGAMEADS_ADMOB` / `TNGAMEADS_LEVELPLAY` from `Project Settings > Player > Scripting Define Symbols`.
(TNGameAds tự xoá define. Nếu vẫn lỗi, xoá define thủ công trong Player Settings.)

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

**Enter Play Mode Options with domain reload off (Tắt Domain Reload)**
Supported — static state is reset on every Play. (Được hỗ trợ.)

---

## Package layout (Cấu trúc package)

```
com.tn.gameads/
├── package.json
├── Runtime/                         TNGameAds.asmdef  (no SDK references / không phụ thuộc SDK)
│   ├── TNAds.cs                     static facade used by games (lớp tĩnh cho game)
│   ├── Core/                        IAdsProvider, AdResult, enums, registry
│   ├── Config/                      TNGameAdsConfig (ScriptableObject)
│   ├── Services/                    AdFreeService, InterstitialPolicy
│   ├── Internal/                    AdsManager (core logic), runner, logger
│   ├── Components/                  Rewarded Button, Banner Spot, Interstitial Trigger, Ad-Free Toggle
│   └── Providers/
│       ├── Mock/                    Editor simulation (giả lập)
│       ├── AdMob/                   TNGameAds.AdMob.asmdef      (define TNGAMEADS_ADMOB)
│       └── LevelPlay/               TNGameAds.LevelPlay.asmdef  (define TNGAMEADS_LEVELPLAY)
├── Editor/                          Project Settings page, inspector, SDK auto-detection
├── Tests/                           EditMode + PlayMode tests
└── Samples~/QuickStart/             QuickStartDemo
```

---

## License (Giấy phép)

[MIT](LICENSE) © 2026 Thiện Nguyễn
