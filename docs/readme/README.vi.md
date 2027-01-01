<h1 align="center">
  <img src="../../ubuntu/icon.png" alt="" width="64" valign="middle" /> Lazy Control
</h1>

<p align="center">
  <a href="https://github.com/trongnguyenbinh/lazy-control/actions/workflows/ci.yml"><img src="https://github.com/trongnguyenbinh/lazy-control/actions/workflows/ci.yml/badge.svg?branch=main" alt="CI" /></a>
  <a href="../../LICENSE"><img src="https://img.shields.io/badge/license-Apache--2.0-7a5cf0?style=flat" alt="Giấy phép: Apache-2.0" /></a>
  <img src="https://img.shields.io/badge/macOS%20%7C%20Windows%20%7C%20Ubuntu%20%7C%20iOS%20%7C%20Android-4493F8?style=flat" alt="Chạy trên macOS, Windows, Ubuntu, iOS và Android" />
  <img src="https://img.shields.io/badge/status-experimental-orange?style=flat" alt="Trạng thái: thử nghiệm" />
</p>

<p align="center">
  <a href="../../README.md">English</a> · <b>Tiếng Việt</b>
</p>

<h2 align="center">Một bộ chuột phím dùng chung cho Mac, Windows và Ubuntu, kèm điện thoại làm trackpad</h2>

<p align="center">
  Mọi thứ chạy trong mạng của bạn. Không cần tài khoản, không qua máy chủ nào.
</p>

<p align="center">
  <img src="../images/hero.webp" alt="Trang chính của app Mac với một máy Ubuntu và một iPhone đã kết nối, phía trước là app iPhone đang làm trackpad" width="960" />
</p>

<p align="center">
  <sub>Ảnh chụp thật từ app Mac và app iPhone trong máy ảo, tên máy là tên mẫu. App có tiếng Anh và tiếng Việt, theo ngôn ngữ của máy hoặc theo lựa chọn trong Cài đặt. Riêng app Android luôn theo ngôn ngữ của máy. Ảnh chụp bản tiếng Anh.</sub>
</p>

> [!WARNING]
> **Đây là bản thử nghiệm, chưa phát hành.** Chưa có app dựng sẵn để tải, cài đặt và gói tin có thể đổi bất cứ lúc nào, và chưa có đơn vị chuyên nghiệp nào soát bảo mật. Đừng dùng ở nơi mà một lỗi nhỏ cũng gây thiệt hại lớn.

> [!IMPORTANT]
> Có hai nhóm app: một nhóm cho **Mac, Ubuntu và iPhone**, một nhóm cho **Windows và Android**. Cả hai theo cùng một [giao thức](../../protocol/pc-link.md) (tiếng Anh) nhưng **chưa được thử nối với nhau**. [Những chỗ đã biết là khác nhau](../contract-differences.md) được ghi riêng (tiếng Anh).

## Tính năng

### Mac, Ubuntu và iPhone

<table>
<tr>
<td width="50%" valign="middle">

### Đẩy chuột qua mép màn hình

Đẩy con trỏ qua mép màn hình Mac là nó sang Ubuntu, bấm, cuộn và gõ phím đi theo luôn. Đẩy ngược lại thì về. Muốn lấy lại chuột phím ngay thì bấm `Ctrl+Option+Q` trên Mac (đổi được sang tổ hợp khác), hoặc `Ctrl+Alt+Q` trên Ubuntu, trừ khi GNOME đã đặt tổ hợp khác. Nút ở đầu cửa sổ cũng làm việc đó.

</td>
<td width="50%">
  <img src="../images/edge.webp" alt="Trang chính của app Mac lúc đang điều khiển Ubuntu, có nút đưa chuột phím về máy này" width="100%" />
</td>
</tr>
<tr>
<td width="50%" valign="middle">

### iPhone làm trackpad

Rê, bấm, kéo thả và cuộn trên cả hai máy. Dùng hai đến năm ngón để lùi, tiến, phóng to thu nhỏ, đổi desktop và xem mọi cửa sổ.

</td>
<td width="50%">
  <img src="../images/trackpad.webp" alt="Trang trackpad của app iPhone, nền sáng và nền tối" width="100%" />
</td>
</tr>
<tr>
<td width="50%" valign="middle">

### Gõ thẳng và phím tắt

Gõ xong một dòng rồi gửi, hoặc bật *Gõ thẳng* để từng phím đi ngay, kể cả sau Ctrl hay Cmd. Có thêm một trang riêng cho phím bổ trợ, mũi tên và phím chỉnh nhạc.

</td>
<td width="50%">
  <img src="../images/typing.webp" alt="App iPhone đang gõ thẳng sang Mac, và trang phím tắt cùng phím chỉnh nhạc" width="100%" />
</td>
</tr>
<tr>
<td width="50%" valign="middle">

### So 6 số, rồi cấp quyền cho từng máy

Hai máy ghép với nhau khi bạn thấy cùng một dãy 6 số trên cả hai. Ghép xong, máy kia vẫn chưa làm được gì trên máy tính của bạn cho tới khi bạn bật từng quyền ngay tại máy đó. Tắt quyền lúc nào cũng được, phím và chữ còn đang chờ sẽ bị bỏ.

</td>
<td width="50%">
  <img src="../images/pairing.webp" alt="App Mac hỏi hai máy có cùng hiện dãy số 482 915 không" width="100%" />
</td>
</tr>
<tr>
<td width="50%" valign="middle">

### Copy bên này, dán bên kia

Copy trên máy này rồi dán ở máy kia, hoặc gửi clipboard của iPhone sang. Mới chỉ có chữ. Trên máy tính, mỗi chiều có công tắc riêng cho từng máy, và nội dung mà trình quản lý mật khẩu đánh dấu riêng tư thì không gửi. iPhone không có cả hai thứ đó: nó nhận chữ copy từ mọi máy tính đã ghép, còn nút gửi thì gửi bất cứ thứ gì đang nằm trong clipboard.

</td>
<td width="50%">
  <img src="../images/clipboard.webp" alt="Quyền của một máy trong app Mac: điều khiển, nhận nội dung copy, gửi nội dung copy" width="100%" />
</td>
</tr>
<tr>
<td width="50%" valign="middle">

### Nhật ký không ghi nội dung riêng tư

Mỗi app giữ nhật ký 7 ngày để tìm lỗi, ví dụ lúc nào mất kết nối. Nhật ký không ghi phím, chữ, clipboard, tên app, tên máy hay địa chỉ, và app không gửi nó đi đâu.

</td>
<td width="50%">
  <img src="../images/journal.webp" alt="Trang Hoạt động của app Mac với bốn sự kiện, máy kia chỉ được gọi là Computer A" width="100%" />
</td>
</tr>
</table>

**Ba app này chưa có:** gửi file, copy ảnh, tự tìm máy trong mạng. Mới thử với một kiểu xếp màn hình. Gõ chữ có dấu vào terminal trên Ubuntu chưa được, vì app dán chữ bằng Ctrl+V.

### Windows và Android

<p align="center">
  <img src="../windows-android/images/dark.jpg" alt="Ảnh xem trước app Windows với thiết bị mẫu: danh sách thiết bị, chữ đã copy, khung gửi file và các lần gửi gần đây" width="800" /><br />
  <sub>Ảnh xem trước giao diện với thiết bị mẫu. Chấm rỗng trong menu là trang chưa dùng được.</sub>
</p>

Dưới đây là những gì mã nguồn được viết để làm. Trên thiết bị thật, đến giờ mới thử ghép một máy tính bảng Android với PC và gửi file hai chiều.

- **Đẩy chuột qua mép màn hình** sang một PC Windows khác hoặc thiết bị Android qua mạng, hoặc sang thiết bị Android, iPhone, iPad qua Bluetooth. Với Bluetooth, PC đóng vai chuột và bàn phím nên điện thoại không cần cài app.
- **Điện thoại, máy tính bảng Android làm trackpad và bàn phím** cho PC.
- **Gửi file và thư mục** giữa PC và thiết bị Android, hoặc bằng mã QR cho điện thoại chưa cài app. Cách dùng mã QR không mã hóa.
- **Dùng chung chữ và ảnh đã copy** theo chiều bạn chọn cho từng thiết bị, kèm danh sách những gì đã copy trong 8 giờ gần nhất.
- **Xem thông báo, nhạc đang phát, pin, âm lượng, khóa máy, cho máy ngủ** ở thiết bị khác, việc nào cũng phải được bạn cho phép trước.
- **Tự động hóa**, ví dụ khóa PC khi một thiết bị rời đi.

**Chưa dùng được:** terminal, xem màn hình PC khác, thư mục dùng chung và xem ảnh trong điện thoại. Mã nguồn đã có một phần nhưng app chưa chạy được. [Tài liệu của hai app](../windows-android/README.md) (tiếng Anh) mô tả từng tính năng và phần nào đã thử.

## Cách hoạt động

- Mỗi máy có khóa và chứng chỉ riêng. Lúc ghép, máy này lưu dấu vân tay chứng chỉ của máy kia, những lần sau chỉ nhận đúng máy đó, qua TLS.
- Máy đang cầm chuột gửi chuyển động và phím đi. Máy kia kiểm quyền điều khiển rồi mới thực hiện.
- Máy kia im một giây là việc điều khiển kết thúc: mọi phím được nhả, chuột trở về máy mình.
- App Mac, Ubuntu và iPhone dùng chung một lõi viết bằng Rust. App Windows (C#) và Android (Kotlin) có mã riêng. Tất cả được kiểm bằng cùng bộ gói tin mẫu trong `protocol`.

<details>
<summary><b>Các phần của mã nguồn</b></summary>

| Thư mục | Nội dung |
|---|---|
| `crates/link` | Gói tin, ghép máy, TLS, phiên kết nối |
| `crates/desk` | Màn hình, mép, phím, điều khiển |
| `crates/app` | Phần app Mac, Ubuntu và iPhone dùng chung, kèm cầu nối sang Swift |
| `macos`, `ios`, `apple/Shared` | App Mac và iPhone, viết bằng SwiftUI |
| `ubuntu` | App Ubuntu, viết bằng GTK 4 |
| `windows` | App Windows, viết bằng C# với .NET 10, WPF và WebView2 |
| `android` | App Android, viết bằng Kotlin với Jetpack Compose |
| [`protocol`](../../protocol/pc-link.md) | Giao thức giữa các máy, kèm bộ gói tin mẫu để kiểm |
| `trials` | Các chương trình nhỏ để thử một câu hỏi, không nằm trong app |

</details>

## Tự dựng app

App Mac, Ubuntu và iPhone cần bản Rust hỗ trợ edition 2024.

<details>
<summary><b>Mac</b></summary>

macOS 14 trở lên, chip Apple, có Xcode:

```sh
macos/build.sh
```

Lệnh in ra đường dẫn của app. App sẽ xin quyền điều khiển máy tính. Nếu không đặt `LAZY_SIGN` (tên chứng chỉ ký của bạn) thì app chỉ được ký cho riêng máy này, và macOS hỏi quyền lại sau mỗi lần dựng.

Bản dựng thường bỏ qua hai biến `LAZY_FOLDER` và `LAZY_LISTEN`, dùng để đổi nơi chứa dữ liệu và địa chỉ của app. Muốn thử với dữ liệu riêng thì dựng với `LAZY_TRIAL=1`. Trên Ubuntu cũng vậy.

</details>

<details>
<summary><b>Ubuntu</b></summary>

x86-64, GNOME chạy Wayland, GTK 4.12 và libadwaita 1.5 trở lên:

```sh
ubuntu/build.sh
```

Kết quả nằm ở `target/release/lazy-control`. Sau đó `ubuntu/pack.sh` tạo gói Debian và một file nén trong `target/package`. Gói Debian cài cho mọi người dùng trên máy, còn `install.sh` trong file nén chỉ cài cho tài khoản của bạn. GNOME chỉ nhận phím tắt đưa chuột phím về máy từ app đã cài.

</details>

<details>
<summary><b>iPhone</b></summary>

iOS 17 trở lên, có Xcode và [XcodeGen](https://github.com/yonaskolb/XcodeGen):

```sh
rustup target add aarch64-apple-ios-sim
CARGO_TARGET_DIR="$PWD/target/m2-ios" ./apple-bindings.sh aarch64-apple-ios-sim
cd ios && xcodegen generate
```

Mở `ios/LazyControlPhone.xcodeproj` rồi chạy trong máy ảo. Muốn chạy trên iPhone thật thì thêm target `aarch64-apple-ios` và ký bằng profile, chứng chỉ của bạn:

```sh
LAZY_PHONE_ID=your.bundle.id ios/sign.sh your.mobileprovision "Apple Development: you"
```

</details>

<details>
<summary><b>Windows</b></summary>

Windows 10 bản dựng 19041 trở lên hoặc Windows 11, có .NET 10 SDK và Microsoft Edge WebView2 Runtime:

```powershell
cd windows
dotnet run --project src\LazyControl.App
```

Đóng cửa sổ thì app vẫn chạy ở khay hệ thống. Muốn điều khiển qua Bluetooth thì máy phải có bộ Bluetooth đóng vai thiết bị ngoại vi được, app tự kiểm lúc mở. Trong `windows/installer` có sẵn script tạo bộ cài bằng Inno Setup nhưng chưa ai thử.

</details>

<details>
<summary><b>Android</b></summary>

Android 10 trở lên. Để dựng cần JDK 21 và Android SDK có platform 37.0, build tools 37.0.0, với `ANDROID_HOME` trỏ tới SDK:

```sh
cd android
./gradlew :app:assembleDebug
```

Kết quả nằm ở `android/app/build/outputs/apk/debug/app-debug.apk`, ký bằng khóa debug của máy bạn.

</details>

<details>
<summary><b>Chạy test</b></summary>

```sh
cargo test --workspace
macos/Checks/run.sh
ios/Checks/run.sh
(cd android && ./gradlew :core:build :app:testDebugUnitTest)
```

Trên Windows:

```powershell
dotnet test windows\tests\LazyControl.Tests
dotnet test windows\tests\LazyControl.App.Tests
dotnet test windows\tests\LazyControl.Trial.Tests
```

`crates/link/tests/samples.rs` đọc `protocol/pc-link-samples.json`. Muốn dùng file khác thì đặt `PC_LINK_SAMPLES`.

</details>

## Giới hạn đã biết

**Cho điều khiển là cho làm mọi thứ.** Máy có quyền điều khiển làm được hết những gì người ngồi trước máy làm được. Chỉ cấp cho máy của chính bạn, và tắt ngay khi mất máy.

<details>
<summary><b>Toàn bộ giới hạn đã biết</b></summary>

- **Cho điều khiển là cho làm mọi thứ.** Máy có quyền điều khiển làm được hết những gì người ngồi trước máy làm được: mở terminal, đọc file, đổi cả cài đặt của app này. Chỉ cấp cho máy của chính bạn, và tắt ngay khi mất máy.
- **Không chặn được chương trình khác chạy cùng tài khoản.** Khóa của máy tính và danh sách máy đã ghép là file chỉ tài khoản của bạn đọc được. Một chương trình độc chạy dưới tài khoản đó vẫn đọc hoặc sửa được, rồi mượn luôn quyền mà app này đang có. iPhone cất khóa trong Keychain, app Mac thì chưa.
- **App nghe trên mọi mạng mà máy đang nối**, ở cổng 48610, và chỉ trả lời địa chỉ mạng riêng. Người lạ trong cùng mạng không kết nối được nếu chưa ghép, nhưng thấy được là máy đang chạy Lazy Control và nhận ra đúng máy đó ở mạng khác.
- **Người lạ trong cùng mạng có thể quấy rầy:** chiếm hết chỗ chờ kết nối, hoặc phá việc ghép máy lúc trang ghép đang mở. Làm vậy cũng không vào được máy.
- **iPhone nhận chữ copy từ mọi máy tính đã ghép** khi app đang mở. Chưa có công tắc để tắt.
- **App Windows phát tên máy và một mã nhận dạng cố định** ra mạng nội bộ vài giây một lần khi công tắc mạng đang bật, để thiết bị khác tìm thấy. App Android cũng vậy khi đang chạy. App Mac, Ubuntu và iPhone không phát gì.
- **Windows không cho thêm quyền lúc đang bị điều khiển.** Khi có thiết bị điều khiển PC và trong một phút sau đó, app Windows không ghép máy mới và không bật thêm quyền. Thiết bị đang điều khiển vẫn mở được chương trình khác, nên cách này không chặn được hết.

</details>

## Bảo mật

Nếu thấy lỗi bảo mật, xin đừng mở issue công khai. Cách báo nằm trong [SECURITY.md](../../SECURITY.md) (tiếng Anh).

## Góp sức

Xem [CONTRIBUTING.md](../../CONTRIBUTING.md) (tiếng Anh). Issue viết bằng tiếng Việt cũng được.

## Ghi công

- [@hlgaukll](https://github.com/hlgaukll) thiết kế `pc-link`, [giao thức](../../protocol/pc-link.md) để các máy nói chuyện với nhau, và viết app cho Windows và Android, được đưa vào repo này tháng 12/2026.
- Bố cục logo và màu của các app còn lại theo hai app đó.
- Biểu tượng trong app Windows và Android lấy từ [Lucide](https://github.com/lucide-icons/lucide), theo [giấy phép](../../windows/installer/licenses/Lucide-LICENSE.txt) ISC và MIT.
- Code tạo mã QR của app Windows dựa trên [QR Code generator library](https://www.nayuki.io/page/qr-code-generator-library) của Project Nayuki, theo [giấy phép](../../windows/installer/licenses/QR-Code-generator-LICENSE.txt) MIT.

## Người làm

<table>
<tr>
<td align="center" width="50%">
  <a href="https://github.com/trongnguyenbinh"><img src="../images/avatar-trongnguyenbinh.png" alt="Edward Nguyen" width="96" /></a><br />
  <a href="https://github.com/trongnguyenbinh"><b>Edward Nguyen</b></a><br />
  <sub>Mac, Ubuntu, iPhone, lõi</sub>
</td>
<td align="center" width="50%">
  <a href="https://github.com/hlgaukll"><img src="../images/avatar-hlgaukll.png" alt="hlgaukll" width="96" /></a><br />
  <a href="https://github.com/hlgaukll"><b>@hlgaukll</b></a><br />
  <sub>Giao thức, logo, app Windows và Android</sub>
</td>
</tr>
</table>

## Giấy phép

[Apache License, phiên bản 2.0](../../LICENSE), kèm [NOTICE](../../NOTICE). Không kèm bảo hành nào.

Tới tháng 1/2027, repo này được phát hành theo GNU General Public License, phiên bản 3. Những gì đã phát hành khi đó vẫn dùng được theo cả giấy phép đó.
