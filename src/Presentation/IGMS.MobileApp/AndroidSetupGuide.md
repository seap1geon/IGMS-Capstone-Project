# Hướng dẫn chạy IGMS Mobile App trên Android

Tài liệu này hướng dẫn cài môi trường, khởi động API và chạy `IGMS.MobileApp` trên Android Emulator. Các lệnh PowerShell dùng đường dẫn tương đối để phù hợp với các checkout khác nhau.

## 1. Yêu cầu

- Windows 10/11 và **.NET 10 SDK**. Kiểm tra bằng `dotnet --list-sdks`; cần thấy SDK `10.0.x`.
- **Visual Studio 2022** phiên bản có hỗ trợ .NET 10, cài workload **.NET Multi-platform App UI development** cùng Android SDK, Android SDK Platform-Tools và Android Emulator. Hoặc cài workload Android cho .NET CLI:

  ```powershell
  dotnet workload install maui-android
  dotnet workload list
  ```

  Chỉ mở PowerShell bằng quyền Administrator nếu vị trí Android SDK của bạn yêu cầu quyền đó. Cài workload MAUI không đồng nghĩa Android SDK/emulator đã được cài.
- Android Emulator (khuyến nghị) với Android API 36, hoặc điện thoại Android để thử trên thiết bị thật.
- Backend IGMS đang chạy tại `http://localhost:5033/`. Ứng dụng Android hiện đặt API base URL là `http://10.0.2.2:5033/`, địa chỉ truy cập máy host từ Android Emulator.

Ứng dụng target `net10.0-android36.0` (Android API 36 làm target build) và hỗ trợ Android API 21 trở lên. Cần .NET 10; .NET 8/9 không đủ.

## 2. Khởi động backend

Ứng dụng cần WebAPI để đăng nhập và tải dữ liệu. Nếu môi trường local chưa được thiết lập, làm theo [SetupGuide.md](../../../SetupGuide.md) để cài Docker, database và migrations. Sau đó, từ thư mục gốc của repository chạy:

```powershell
dotnet run --project .\src\Presentation\IGMS.WebApi\IGMS.WebApi.csproj --launch-profile http
```

Profile `http` lắng nghe tại `http://localhost:5033` và mở Swagger. Có thể xác nhận API hoạt động bằng cách mở `http://localhost:5033/swagger` trên máy tính.

> Android Emulator gọi `10.0.2.2` để tới `localhost` của máy tính. Không đổi URL thành `localhost` trong app Android; địa chỉ đó sẽ trỏ về chính emulator.

## 3. Tạo và khởi động Emulator

Trong Visual Studio mở **Tools → Android → Android Device Manager**, tạo thiết bị ảo (ví dụ Pixel) với system image Android API 36, rồi nhấn **Start**. Đợi emulator tới màn hình chính.

Có thể kiểm tra emulator đã được nhận bằng:

```powershell
adb devices
```

Nếu `adb` chưa nằm trong `PATH`, mở **Tools → Android → Android Adb Command Prompt** trong Visual Studio hoặc gọi `adb.exe` trong thư mục `platform-tools` của Android SDK.

## 4. Build và chạy

### Visual Studio

1. Mở `IGMS_Solution.sln`.
2. Chọn `IGMS.MobileApp` làm Startup Project.
3. Chọn emulator đang chạy làm debug target.
4. Nhấn **F5** để build, cài và chạy app.

### PowerShell

Từ thư mục gốc repository:

```powershell
dotnet build .\src\Presentation\IGMS.MobileApp\IGMS.MobileApp.csproj -f net10.0-android36.0
```

Để build và triển khai lên thiết bị/emulator đang kết nối:

```powershell
dotnet build .\src\Presentation\IGMS.MobileApp\IGMS.MobileApp.csproj -t:Run -f net10.0-android36.0
```

## 5. Thiết bị Android thật

Bật **Developer options** và **USB debugging** trên điện thoại, kết nối USB, mở khóa thiết bị và chấp nhận lời nhắc cho phép gỡ lỗi. Xác nhận `adb devices` hiển thị trạng thái `device`.

**Lưu ý:** cấu hình hiện tại của app Android dùng cố định `http://10.0.2.2:5033/`, địa chỉ chỉ dành cho emulator. Vì vậy kết nối ADB tới điện thoại chưa đủ để app truy cập API trên máy tính. Muốn chạy trên điện thoại thật, cần cấu hình API URL theo địa chỉ LAN của máy tính (ví dụ `http://192.168.x.x:5033/`), cho WebAPI lắng nghe trên giao diện mạng đó và cho phép cổng qua firewall. Đây chưa được cấu hình tự động trong app.

## 6. Android SDK components / licenses

Thông thường Visual Studio cài các SDK components cần thiết. Nếu build yêu cầu cài Android SDK Platform hoặc chấp nhận licenses, mở **Tools → Android → Android SDK Manager** trong Visual Studio, cài Android SDK Platform 36 và Build-Tools tương ứng, rồi chấp nhận licenses. Dùng đường dẫn SDK hiển thị trong Android SDK Manager; không giả định SDK nằm ở một thư mục cố định hoặc cần quyền Administrator.

## 7. Khắc phục lỗi thường gặp

| Lỗi | Cách xử lý |
|---|---|
| `NETSDK1147` hoặc thiếu `maui-android` | Cài workload bằng `dotnet workload install maui-android`, sau đó kiểm tra `dotnet workload list`. |
| Thiếu Android SDK/platform/build-tools hoặc chưa chấp nhận licenses | Mở Android SDK Manager trong Visual Studio, cài components được yêu cầu và chấp nhận licenses. |
| Emulator/điện thoại không xuất hiện | Khởi động emulator; với điện thoại, kiểm tra cáp, bật USB debugging và chấp nhận khóa RSA. Chạy `adb devices`; trạng thái `unauthorized` cần xác nhận trên điện thoại. |
| App không kết nối được API trên emulator | Đảm bảo WebAPI đang chạy bằng profile `http` ở cổng 5033 và truy cập được `http://localhost:5033/swagger` trên máy host. App Android dùng `10.0.2.2:5033`. |
| App trên điện thoại thật không kết nối được API | URL `10.0.2.2` hiện chỉ dùng được trong emulator. Cần cấu hình LAN URL và WebAPI/firewall như mục 5. |
| Cài đặt SDK bị lỗi quyền truy cập | Kiểm tra SDK location trong Android SDK Manager. Nếu SDK được cài trong thư mục chỉ quản trị viên mới ghi được, đổi SDK location sang thư mục người dùng có quyền ghi hoặc chạy thao tác cài đặt với quyền phù hợp. |
