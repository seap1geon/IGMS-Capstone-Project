# Hướng dẫn chạy IGMS Mobile App trên Android

Tài liệu này mô tả cấu hình Android hiện tại của `IGMS.MobileApp`, cách khởi động WebAPI local, build và chạy ứng dụng trên emulator hoặc điện thoại Android.

## 1. Yêu cầu

- Windows 10/11, **.NET SDK 8.0.428** và workload MAUI Android. Tệp `global.json` trong thư mục MobileApp ghim SDK `8.0.428` với `rollForward: disable`; chạy các lệnh build Android từ thư mục này để dùng đúng SDK.
- **Visual Studio 2022** có workload **.NET Multi-platform App UI development**, Android SDK, Android SDK Platform-Tools và Android Emulator.
- Android Emulator hoặc điện thoại Android thật. Cấu hình debug hiện chọn **Pixel 7 – API 36 (Android 16)**. Tệp restore hiện phân giải target `net8.0-android34.0`; emulator API 36 có thể chạy ứng dụng có target thấp hơn.
- Android build cần `Platforms/Android/google-services.json` khớp với application id `com.igms.mobileapp` để tích hợp Firebase Cloud Messaging (FCM). Tệp cấu hình này hiện có trong repository.

Ứng dụng target `net8.0-android`, hỗ trợ Android API 21 trở lên. Manifest khai báo quyền Internet và quyền thông báo; Android 13 trở lên sẽ hỏi quyền thông báo khi ứng dụng đăng ký push.

## 2. Khởi động backend local

Ứng dụng cần WebAPI để đăng nhập và tải dữ liệu. Nếu môi trường local chưa được thiết lập, làm theo [SetupGuide.md](../../../SetupGuide.md) để cài Docker, database và migrations. Sau đó, từ thư mục gốc repository chạy:

```powershell
dotnet run --project .\src\Presentation\IGMS.WebApi\IGMS.WebApi.csproj --launch-profile http
```

Profile `http` lắng nghe tại `http://localhost:5033` và mở Swagger. Xác nhận API bằng cách mở `http://localhost:5033/swagger` trên máy tính.

## 3. Tạo và khởi động emulator

Trong Visual Studio mở **Tools → Android → Android Device Manager**. Có thể chọn Pixel 7 với system image API 36 (Android 16), như cấu hình debug hiện tại, rồi nhấn **Start**. Đợi emulator tới màn hình chính.

Kiểm tra emulator đã được nhận:

```powershell
adb devices
```

Nếu `adb` chưa có trong `PATH`, mở **Tools → Android → Android Adb Command Prompt** trong Visual Studio hoặc gọi `adb.exe` trong thư mục `platform-tools` của Android SDK.

## 4. Build và chạy

### Visual Studio

1. Mở `IGMS_Solution.sln`.
2. Chọn `IGMS.MobileApp` làm Startup Project.
3. Chọn emulator Android đang chạy làm debug target.
4. Nhấn **F5** để build, cài và chạy app.

### PowerShell

Từ thư mục gốc repository, chuyển vào thư mục MobileApp để áp dụng `global.json`:

```powershell
Set-Location .\src\Presentation\IGMS.MobileApp
dotnet --version  # Kết quả: 8.0.428
dotnet build .\IGMS.MobileApp.csproj -f net8.0-android
```

Để build và triển khai lên emulator/thiết bị đang kết nối:

```powershell
dotnet build .\IGMS.MobileApp.csproj -t:Run -f net8.0-android
```

Nếu báo thiếu workload Android, cài workload `maui-android` bằng `dotnet workload install maui-android`, rồi kiểm tra bằng `dotnet workload list`. Visual Studio có thể quản lý workload và các Android SDK components qua Visual Studio Installer và **Tools → Android → Android SDK Manager**.

## 5. Địa chỉ WebAPI

Địa chỉ mặc định phụ thuộc cấu hình build:

- **Debug:** Android Emulator dùng `http://10.0.2.2:5033/`; Windows/iOS dùng `http://localhost:5033/`.
- **Release:** dùng WebAPI cloud `https://igms-webapi.onrender.com/`.

Emulator dùng `10.0.2.2` để truy cập `localhost` của máy tính. Không dùng `localhost` làm địa chỉ máy chủ từ trong Android Emulator.

Có thể đổi máy chủ trong app tại **Farm Manager → Thêm → Máy chủ API và tài khoản**. Trang này có sẵn lựa chọn Cloud và Local, cho phép nhập địa chỉ tùy chỉnh, kiểm tra kết nối và lưu lựa chọn. Địa chỉ đã lưu được giữ trong cài đặt ứng dụng và áp dụng sau khi mở lại app.

Trên điện thoại thật, chọn **Máy chủ Local (dev)** rồi thay `localhost` bằng địa chỉ LAN của máy tính (ví dụ `http://192.168.1.10:5033/`). WebAPI cần lắng nghe trên giao diện mạng đó và firewall cho phép cổng 5033. Điện thoại và máy tính phải cùng mạng.

## 6. Firebase Cloud Messaging

Android app đăng ký FCM token cho tài khoản IGMS sau khi người dùng đăng nhập và cấp quyền thông báo. Để nhận push, cần có kết nối mạng, Firebase cấu hình đúng trong `Platforms/Android/google-services.json`, và thông báo được bật trên thiết bị. Trên Android 13 trở lên, chấp nhận lời nhắc quyền thông báo. Nếu từ chối quyền, đăng nhập và các chức năng API khác vẫn có thể hoạt động nhưng push không được đăng ký.

## 7. Khắc phục lỗi thường gặp

| Lỗi | Cách xử lý |
|---|---|
| SDK không phải `8.0.428` hoặc báo không tìm thấy SDK trong `global.json` | Chạy lệnh build từ thư mục `src/Presentation/IGMS.MobileApp`; cài .NET SDK 8.0.428 nếu máy chưa có. |
| `NETSDK1147` hoặc thiếu `maui-android` | Chạy `dotnet workload install maui-android`, sau đó kiểm tra `dotnet workload list`; hoặc cài workload MAUI trong Visual Studio Installer. |
| Thiếu Android SDK/platform/build-tools hoặc chưa chấp nhận licenses | Mở Android SDK Manager trong Visual Studio, cài Android SDK Platform/Build-Tools được build yêu cầu và chấp nhận licenses. Restore hiện dùng target Android API 34; emulator API 36 là phiên bản chạy app. |
| Emulator/điện thoại không xuất hiện | Khởi động emulator; với điện thoại, kiểm tra cáp, bật USB debugging và chấp nhận khóa RSA. Chạy `adb devices`; trạng thái `unauthorized` cần xác nhận trên điện thoại. |
| App không kết nối được WebAPI trong emulator | Khởi động WebAPI bằng profile `http`, xác nhận `http://localhost:5033/swagger` trên máy host, rồi kiểm tra app đang dùng `http://10.0.2.2:5033/`. |
| Điện thoại thật không kết nối được WebAPI local | Trong trang Máy chủ API, nhập IP LAN của máy tính cùng cổng 5033; xác nhận WebAPI lắng nghe trên mạng và firewall cho phép kết nối. |
| Không nhận push notification | Kiểm tra quyền thông báo của Android, bật Notifications trong ứng dụng, đăng nhập lại và xác nhận `google-services.json` có application id `com.igms.mobileapp`. |
| SDK báo lỗi quyền truy cập | Kiểm tra SDK location trong Android SDK Manager. Dùng thư mục SDK mà tài khoản hiện tại có quyền ghi. |
