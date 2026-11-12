# Hướng Dẫn Chạy IGMS Mobile App Trên Android

Tài liệu này hướng dẫn cài đặt môi trường, build và chạy ứng dụng `IGMS.MobileApp` trên Android emulator hoặc điện thoại Android.

---

## 🛠 1. Yêu Cầu Cài Đặt (Prerequisites)

Máy Windows cần có các thành phần sau:

1. **.NET 10 SDK**. Kiểm tra bằng PowerShell:

   ```powershell
   dotnet --list-sdks
   ```

   Kết quả cần có một dòng bắt đầu bằng `10.0`, ví dụ `10.0.402`.

2. **Visual Studio 2022** với workload **.NET Multi-platform App UI development**. Workload này cài .NET MAUI, Android SDK, Android emulator và Android Device Manager.

3. **.NET MAUI Android workload**. Mở PowerShell với quyền Administrator và chạy:

   ```powershell
   dotnet workload install maui-android
   ```

   Kiểm tra lại:

   ```powershell
   dotnet workload list
   ```

   Kết quả cần có `maui-android`.

4. Một **Android emulator** hoặc điện thoại Android có bật **Developer options** và **USB debugging**.

> Ứng dụng hiện target `net10.0-android`, do đó .NET 8 hoặc .NET 9 không thể build ứng dụng này.

---

## 📱 2. Tạo và Khởi Động Android Emulator

1. Mở Visual Studio 2022.
2. Chọn **Tools** → **Android** → **Android Device Manager**.
3. Chọn **New** để tạo thiết bị ảo.
4. Chọn một thiết bị, ví dụ Pixel, và Android API 36 nếu được yêu cầu.
5. Nhấn **Create**, sau đó nhấn nút **Start** để mở emulator.

Đợi emulator khởi động hoàn tất đến màn hình Android Home trước khi chạy ứng dụng.

---

## ⚙️ 3. Cài Android SDK Dependencies Lần Đầu

Thực hiện bước này khi máy báo thiếu Android SDK components hoặc yêu cầu chấp nhận Android SDK licenses.

1. Mở **PowerShell as Administrator**.
2. Chạy:

   ```powershell
   cd C:\Users\ADMIN\Desktop\IGMS-Capstone-Project\src\Presentation\IGMS.MobileApp

   dotnet build -t:InstallAndroidDependencies -f net10.0-android `
     "-p:AndroidSdkDirectory=C:\Program Files (x86)\Android\android-sdk" `
     -p:AcceptAndroidSDKLicenses=true
   ```

Lệnh này cài Android SDK Platform cần thiết và chấp nhận Android SDK license agreements cho máy hiện tại.

> Cần chạy PowerShell bằng quyền Administrator vì Android SDK được cài trong `C:\Program Files (x86)`, nơi Windows không cho tài khoản thông thường ghi file.

---

## ▶️ 4. Chạy Ứng Dụng Bằng Visual Studio

Đây là cách được khuyến nghị.

1. Mở `IGMS_Solution.sln` trong Visual Studio.
2. Trong Solution Explorer, nhấp phải `IGMS.MobileApp` → **Set as Startup Project**.
3. Ở thanh công cụ phía trên, chọn Android emulator hoặc điện thoại Android đã kết nối trong danh sách debug target.
4. Nhấn **F5** hoặc nút Start.

Visual Studio sẽ build, cài file APK và mở ứng dụng trên thiết bị đã chọn.

---

## 💻 5. Chạy Ứng Dụng Bằng PowerShell

Đảm bảo Android emulator đã chạy hoặc điện thoại đã được kết nối trước.

Mở PowerShell tại thư mục mobile app:

```powershell
cd C:\Users\ADMIN\Desktop\IGMS-Capstone-Project\src\Presentation\IGMS.MobileApp
```

Build riêng Android:

```powershell
dotnet build .\IGMS.MobileApp.csproj -f net10.0-android
```

Build, cài và chạy trên Android device/emulator đang kết nối:

```powershell
dotnet build .\IGMS.MobileApp.csproj -t:Run -f net10.0-android
```

---

## 📲 6. Chạy Trên Điện Thoại Android Thật

1. Vào **Settings** → **About phone** → nhấn **Build number** 7 lần để bật Developer options.
2. Vào **Settings** → **Developer options** → bật **USB debugging**.
3. Kết nối điện thoại với máy tính qua USB và chọn **Allow** khi điện thoại hỏi quyền USB debugging.
4. Kiểm tra thiết bị đã được nhận:

   ```powershell
   & "C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe" devices
   ```

   Thiết bị phải có trạng thái `device`, không phải `unauthorized`.
5. Chạy lại lệnh ở phần 5 hoặc chọn thiết bị trong Visual Studio rồi nhấn F5.

---

## ⚠️ Khắc Phục Lỗi Thường Gặp (Troubleshooting)

### Lỗi `NETSDK1147` và yêu cầu `maui-android`

Mở PowerShell as Administrator và chạy:

```powershell
dotnet workload install maui-android
```

### Lỗi Android SDK licenses were not accepted

Chạy lại lệnh ở phần 3 và giữ tham số:

```powershell
-p:AcceptAndroidSDKLicenses=true
```

### Lỗi `UnauthorizedAccessException` tại `C:\Program Files (x86)\Android\android-sdk`

PowerShell chưa được mở bằng quyền Administrator. Đóng terminal, mở **PowerShell as Administrator**, rồi chạy lại lệnh cài Android dependencies ở phần 3.

### Lỗi `android-36` đã tồn tại sau khi cài đặt bị gián đoạn

Mở PowerShell as Administrator, xóa riêng thư mục cài đặt dở dang rồi chạy lại phần 3:

```powershell
Remove-Item -LiteralPath "C:\Program Files (x86)\Android\android-sdk\platforms\android-36" -Recurse -Force
```

### Emulator hoặc điện thoại không xuất hiện

Kiểm tra thiết bị bằng:

```powershell
& "C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe" devices
```

- Nếu không có thiết bị: khởi động emulator hoặc kiểm tra cáp USB.
- Nếu trạng thái là `unauthorized`: mở khóa điện thoại và chấp nhận hộp thoại USB debugging.
- Nếu `adb.exe` không tồn tại: cài Android dependencies lại theo phần 3.
