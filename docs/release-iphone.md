# Release the iPhone app

What App Store Connect asks for, with the answers, and the steps. Nothing here has been sent to Apple yet.

| Field | Value |
|---|---|
| Identifier | `vn.veasy.lazycontrol` (proposal, cannot change after the first upload) |
| Name | Lazy Control |
| Category | Utilities |
| Price | Free, no ads, no purchases |
| Devices | iPhone, iOS 17 or later. iPad can be added later, but not taken away again |
| Website and marketing | `https://lazycontrol.veasy.vn/` |
| Privacy policy | `https://lazycontrol.veasy.vn/privacy/`, Vietnamese `https://lazycontrol.veasy.vn/vi/privacy/` |
| Support | `https://lazycontrol.veasy.vn/support/`, Vietnamese `https://lazycontrol.veasy.vn/vi/support/` |
| Copyright | 2026-2027 Edward Nguyen and hlgaukll |

A search of the store in the United States found no app called exactly "Lazy Control". Only App Store Connect can tell whether the name is free.

## English

**Subtitle:** Trackpad for your computers

**Keywords:** `trackpad,mouse,keyboard,remote,mac,ubuntu,linux,wifi,clipboard,shortcuts,media`

**Description:**

> Use your iPhone as a trackpad and keyboard for your Mac and Ubuntu computers.
>
> You need the free Lazy Control app on the computer: a Mac with Apple silicon and macOS 14 or later, or a PC with an Intel or AMD processor and Ubuntu 24.04 or later, with GNOME on Wayland. Without it you can look around in an example.
>
> • Move, click, drag and scroll. Two to five fingers go back and forward, zoom, change desktops and show all windows.
> • Write a line and send it, or type directly.
> • Use shortcuts, arrows and media keys.
> • Send copied text to the computer with a button, and receive text copied there while the app is open.
>
> Your iPhone and the computer pair when you see the same six digits on both. After that the iPhone may do nothing until you allow it on the computer.
>
> There is no account and no server of ours between your devices, and the app collects no data. Both devices have to be in the same network or in your own private network, such as Tailscale.
>
> Lazy Control is open source. It is new and has had no professional security audit.

## Tiếng Việt

**Phụ đề:** Bàn di chuột cho máy tính

**Từ khoá:** `bàn di chuột,chuột,bàn phím,điều khiển,mac,ubuntu,linux,wifi,clipboard,phím tắt`

**Mô tả:**

> Dùng iPhone làm bàn di chuột và bàn phím cho máy Mac và máy Ubuntu.
>
> Máy tính cần cài app Lazy Control, miễn phí: máy Mac chip Apple với macOS 14 trở lên, hoặc máy chip Intel hay AMD chạy Ubuntu 24.04 trở lên, dùng GNOME trên Wayland. Chưa cài thì bạn vẫn xem thử được trong app.
>
> • Di chuột, bấm, kéo và cuộn. Dùng hai tới năm ngón để lùi, tiến, phóng to, thu nhỏ, đổi màn hình làm việc và xem mọi cửa sổ.
> • Gõ cả dòng rồi gửi, hoặc gõ trực tiếp.
> • Có phím tắt, phím mũi tên và phím nghe nhạc.
> • Bấm nút để gửi chữ đã sao chép sang máy tính, và nhận chữ sao chép ở máy tính khi app đang mở.
>
> iPhone và máy tính ghép với nhau khi bạn thấy cùng sáu chữ số trên cả hai máy. Ghép xong, iPhone chưa làm được gì cho tới khi bạn bật quyền trên máy tính.
>
> Không cần tài khoản, chúng tôi không có máy chủ nào ở giữa các máy của bạn, app không thu thập dữ liệu. Hai máy phải ở cùng một mạng, hoặc trong mạng riêng của bạn như Tailscale.
>
> Lazy Control là mã nguồn mở. App còn mới và chưa được chuyên gia kiểm định bảo mật.

## Notes for App Review

> Lazy Control turns the iPhone into a trackpad and keyboard for the user's own Mac or Ubuntu computer in the same local network, or in a private network of the user such as Tailscale. It does not show the screen of the computer, run software from it or sell anything. There is no account.
>
> Without a computer: open the app and tap "Look around without a computer". Every page works there and nothing is sent.
>
> With a Mac (Apple silicon, macOS 14 or later): download the notarized app from https://lazycontrol.veasy.vn/download/ and open it. On its Settings page, click Open next to "Let the app control the computer". The app explains the permission first and then opens System Settings.
>
> - macOS 27.3 or later: under Privacy & Security, System & App Protection Override, add Lazy Control and choose "Override System Protections", press OK on each item, and Allow. "Choose Apps" is not enough. macOS has no smaller permission for an app that moves the pointer and types.
> - Earlier versions: turn on Lazy Control under Accessibility (macOS 27.0 to 27.2: Device Control and Data Access).
>
> If the Mac app still says Off, quit it and open it again. This permission is only for the Mac app. The iPhone app itself needs only the permission for the local network. Input Monitoring on the Mac is not needed for control from the iPhone.
>
> Then choose Add a device on the Mac. On the iPhone tap "Enter address", type the address shown on the Mac, compare the six digits and confirm on both. Then allow the iPhone to control the Mac in the Mac app. Both devices have to be in the same network.
>
> The attached video shows this from start to end.
>
> The local network permission is for the connection to the computer. The computer answers only addresses of private networks. While the app is open it also receives text copied on paired computers.

The video has to be made on a real iPhone and a real Mac. The download has to work before the app is submitted.

## App Review Guidelines

| Guideline | State |
|---|---|
| 2.1 complete app, reviewer can try it | The example in the app, the Mac app from the website and a video. Apple wants to approve a demo mode beforehand when it replaces a login; this app has no login, but the notes say so openly |
| 2.3.3 screenshots show the app in use | Real pages with sample names |
| 2.3.10 no other mobile platforms | None named in the texts. The page with the licences in the app names the Android app in the notice of this project |
| 4.2.7 remote desktop clients | Our reading: that rule is for apps that mirror a screen, and this one shows none. It also works over a private network such as Tailscale, which that rule would not allow. Apple decides |
| 5.1.1 privacy policy in the store and in the app | Settings, Privacy. The page has to be online first |

## Privacy label

**Data Not Collected.** Input and copied text go from the iPhone to the user's own computer, and nobody else gets them. There is no analytics, no advertising and no crash service. The journal stays on the iPhone unless the user shares it.

`PrivacyInfo.xcprivacy` names two kinds of system calls: the settings of the app (`CA92.1`) and the size of its own files (`C617.1`).

## Encryption

The app uses TLS 1.2 or later from the libraries rustls and aws-lc, so standard algorithms that are not those of iOS. In App Store Connect answer that it uses encryption, that the algorithms are standard, and that they are in addition to those of the system. Apple then asks for a French declaration only when the app is offered in France.

The plan is to leave France out at first. `ITSAppUsesNonExemptEncryption` is not set, so App Store Connect asks at each upload. This is not legal advice: whoever submits the app answers for it, also towards the rules of the United States.

## Screenshots

Needed: one to ten for an iPhone with Dynamic Island, medium display (1206 × 2622 for an iPhone 17), without transparency. From April 2027 Apple also wants pictures for iPhone Duo from apps built with the SDK of iOS 27.1 or later.

With the app in the simulator of an iPhone 17:

```sh
xcrun simctl status_bar booted override --time 9:41 --batteryLevel 100
xcrun simctl launch --terminate-running-process booted vn.veasy.lazycontrol -demo pad -language en
xcrun simctl io booted screenshot pad.png
sips -s format jpeg -s formatOptions 95 pad.png --out pad.jpg
```

Pages: `pad`, `type`, `keys`, `computers`, `compare`. Languages: `en`, `vi`.

## Steps of the owner of the Apple Developer account

1. Put the website online, so that the addresses above work.
2. Release the notarized Mac app, see [Release the Mac app](release-mac.md), and the package for Ubuntu. Both have to be on the download page, because the texts promise them. Otherwise take Ubuntu out of the texts and keywords.
3. Register the identifier `vn.veasy.lazycontrol`, without extra capabilities.
4. Create the app in App Store Connect with the name, both languages and the identifier. This shows whether the name is free.
5. Build the library and the project, both of which are not in the repository:

   ```sh
   rustup target add aarch64-apple-ios
   CARGO_TARGET_DIR="$PWD/target/m2-ios" ./apple-bindings.sh aarch64-apple-ios
   cd ios && xcodegen generate && open LazyControlPhone.xcodeproj
   ```

   Choose the team under Signing & Capabilities (again after each `xcodegen generate`), then Product, Archive, Distribute App. Raise `CURRENT_PROJECT_VERSION` in `ios/project.yml` for every further upload.
6. Try the upload through TestFlight on a real iPhone: pair, control, type, send copied text, close and open again.
7. Record the video for App Review.
8. Fill in the texts, screenshots, privacy label, encryption and countries from this page. Leave France out.
9. Submit.

A trial build (`test.lazycontrol.phone`) is another app for iOS. It stays next to the release until you delete it, and the release has to be paired anew.
