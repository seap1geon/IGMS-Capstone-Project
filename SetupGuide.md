# Hướng Dẫn Cài Đặt Dự Án IGMS (Setup Guide)
Tài liệu này hướng dẫn chi tiết các bước để các thành viên trong nhóm clone project về và chạy được toàn bộ hệ thống (Backend, Database, MQTT Broker) trên máy cá nhân.
---
## 🛠 1. Yêu Cầu Cài Đặt (Prerequisites)
Trước khi bắt đầu, máy tính của bạn bắt buộc phải cài đặt các phần mềm sau:
1. **.NET 8 SDK**: [Tải về tại đây](https://dotnet.microsoft.com/en-us/download/dotnet/8.0).
2. **Docker Desktop**: [Tải về tại đây](https://www.docker.com/products/docker-desktop/). 
   > **Lưu ý quan trọng**: Phải bật Docker Desktop và đợi icon xanh (Running) trước khi chạy lệnh liên quan đến database/MQTT.
3. **Entity Framework Core CLI**: Công cụ để chạy database migration.
   Mở terminal (PowerShell/CMD) và chạy lệnh:
   ```bash
   dotnet tool install --global dotnet-ef --version 8.0.8
   ```
   *(Nếu báo đã cài đặt thì bỏ qua bước này)*.
4. **IDE**: Khuyên dùng **Visual Studio 2022** hoặc **Visual Studio Code** (cài extension C# Dev Kit).
---
## 🚀 2. Khởi Động Cơ Sở Hạ Tầng (Docker)
Hệ thống sử dụng **SQL Server 2022** và **EMQX** (MQTT Broker). Tất cả đã được cấu hình sẵn trong file `docker-compose.yml`.
1. Mở **PowerShell** tại thư mục gốc của project (thư mục chứa file `docker-compose.yml`).
2. Chạy lệnh để pull image và start containers:
   ```bash
   docker compose up -d
   ```
3. Đợi khoảng 15-30 giây để SQL Server khởi động hoàn tất.
> **Kiểm tra trạng thái**: 
> - Dashboard MQTT (EMQX): Truy cập http://localhost:18083 (Tài khoản: `admin` / `public`)
> - Cổng SQL Server đang chạy trên máy tính bạn là `14333` (để tránh xung đột với SQL Server Windows nếu có). Mật khẩu `sa` là: `YourStrong!Passw0rd123`.
---
## 🗄 3. Tạo Cơ Sở Dữ Liệu (Database Migration)
Bởi vì thư mục `Migrations` đã được commit lên Git (đã có sẵn `InitialCreate`), bạn **KHÔNG CẦN** chạy lệnh `migrations add` nữa. Bạn chỉ cần apply nó vào database nội bộ của bạn.
Mở PowerShell tại **thư mục gốc** của project và chạy lệnh:
```bash
dotnet build IGMS_Solution.sln
dotnet ef database update --project src/Infrastructure/IGMS.Persistence --startup-project src/Presentation/IGMS.WebApi
```
> **Kết quả mong muốn**: Báo `Done.` màu xanh. Lúc này toàn bộ 7 bảng dữ liệu đã được tự động tạo trong SQL Server của bạn.
---
## ▶️ 4. Chạy Thử Hệ Thống (Run & Test)
Bạn có thể mở các cửa sổ Terminal (PowerShell) để chạy song song các project khác nhau.
**Cửa sổ 1 - Khởi chạy Backend WebAPI:**
```bash
cd src/Presentation/IGMS.WebApi
dotnet run
```
👉 Truy cập Swagger UI để test API tại: http://localhost:5033/swagger

**Cửa sổ 2 - Khởi chạy WebAdmin (Giao diện quản lý):**
```bash
cd src/Presentation/IGMS.WebAdmin
dotnet run
```
👉 Truy cập UI Admin tại: http://localhost:5197 (Hệ thống sẽ tự động chuyển hướng đến trang Login).

**Cửa sổ 3 - Khởi chạy Simulator (Phát dữ liệu ảo):**
```bash
cd tools/IGMS.HardwareSimulator
dotnet run
```
👉 Console sẽ hiển thị tiến trình: Simulator tự động gửi dữ liệu cảm biến (Nhiệt độ, Độ ẩm đất, Lux...) 5 giây/lần lên MQTT Broker. Backend sẽ bắt lấy dữ liệu này và tự động lưu vào SQL Server!
---
## ⚠️ Khắc Phục Lỗi Thường Gặp (Troubleshooting)
1. **Lỗi `Login failed for user 'sa'` khi chạy database update:**
   - Nguyên nhân: Docker container SQL Server khởi động chưa xong hoặc password cấu hình sai.
   - Khắc phục: Đợi thêm 30s. Nếu vẫn lỗi, chạy `docker compose down -v` sau đó `docker compose up -d` lại để reset container sạch sẽ.
2. **Lỗi đụng port (Port already in use):**
   - Nếu lỗi port `14333` hoặc `1883`, hãy kiểm tra xem bạn có đang chạy ứng dụng nào khác chiếm dụng port này không bằng lệnh `netstat -ano | findstr :14333`.
3. **Lỗi `dotnet ef` is not recognized:**
   - Khắc phục: Chạy lại lệnh cài EF Tools ở bước 1, sau đó **tắt hoàn toàn Terminal / VS Code và mở lại** để máy nhận diện biến môi trường (PATH) mới.