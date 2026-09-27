# 📝 Kế Hoạch Triển Khai: Quản Lý Người Dùng (SystemAdmin)

Vì chúng ta chọn **Hướng 1 (Admin-Provisioning)**, hệ thống sẽ KHÔNG CÓ trang đăng ký công khai (Sign Up). Thay vào đó, SystemAdmin sẽ là người tạo tài khoản cho FarmManager và Farmer.

Dưới đây là các bước triển khai (Implementation Plan) cho module **User Management** trong project `IGMS.WebAdmin`.

---

## 🎯 Mục Tiêu
Tạo một trang quản lý dành riêng cho Role `SystemAdmin` để:
1. Xem danh sách tất cả nhân viên (Tên, Email, Role, Trạng thái, Vườn được giao).
2. Tạo tài khoản mới (cấp Role và phân công Garden).
3. Chỉnh sửa thông tin / Khóa tài khoản (Deactivate).

---

## 🛠 Các Bước Thực Hiện

### Bước 1: Tạo ViewModels
Tạo các lớp DTO/ViewModel để map dữ liệu giữa Controller và View:
- `UserListViewModel`: Hiển thị danh sách user (Id, FullName, Email, Role, IsActive, AssignedGardenId).
- `CreateUserViewModel`: Form tạo user (Email, FullName, Password, Role, AssignedGardenId).
- `EditUserViewModel`: Form sửa user (Không sửa email, chỉ sửa FullName, Role, IsActive, AssignedGardenId).

### Bước 2: Tạo UserController
Tạo `Controllers/UserController.cs` với thuộc tính `[Authorize(Roles = "SystemAdmin")]` để đảm bảo chỉ Admin mới vào được.
- `GET /User/Index`: Lấy danh sách user từ `UserManager` và đổ ra View.
- `GET & POST /User/Create`: Xử lý form tạo tài khoản mới.
- `GET & POST /User/Edit`: Xử lý form chỉnh sửa.
- `POST /User/ToggleStatus`: Nút bật/tắt kích hoạt tài khoản nhanh.

### Bước 3: Xây Dựng Giao Diện (Views)
- **`Views/User/Index.cshtml`**: Bảng (Table) hiển thị danh sách user, dùng Bootstrap 5. Có nút Thêm, Sửa, Khóa.
- **`Views/User/Create.cshtml`**: Form thêm mới user.
- **`Views/User/Edit.cshtml`**: Form cập nhật thông tin user.

### Bước 4: Tích Hợp Navigation
- Cập nhật file `_Layout.cshtml` (hoặc Sidebar của Admin template nếu có) để thêm Menu **"User Management"** dành riêng cho role SystemAdmin.

---
## ⏳ Tiến độ đề xuất
- Mình có thể bắt đầu ngay từ **Bước 1 & 2** (Tạo ViewModel và Controller) sử dụng trực tiếp các dịch vụ `UserManager<ApplicationUser>` và `RoleManager<ApplicationRole>` có sẵn của ASP.NET Core Identity.
