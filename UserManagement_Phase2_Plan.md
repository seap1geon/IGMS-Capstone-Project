# Kế hoạch cải thiện UI/UX & Hoàn thiện SystemAdmin

Dựa trên yêu cầu của bạn, dưới đây là chi tiết các hạng mục triển khai (Implementation Plan) để tối ưu hóa trải nghiệm người dùng (UX) và giao diện (UI) cho WebAdmin, đồng thời tích hợp thêm Đăng xuất & Dark Mode:

## 1. Nâng cấp UI/UX Quản lý người dùng (User Management)
Mục tiêu là đưa thiết kế về dạng hiện đại (Bento Box), đồng bộ với `site.css` của hệ thống.
*   **Danh sách User (`Index.cshtml`)**: 
    *   Chuyển đổi các bảng dữ liệu thành dạng `bento-card` có viền tròn mềm mại và đổ bóng hiện đại.
    *   Áp dụng class `table-modern` để tối ưu khoảng cách (padding), typography và hover effect cho từng dòng.
    *   Tối ưu các nút hành động (Actions) bằng cách sử dụng style gradient `btn-primary-igms`.
*   **Tạo mới/Chỉnh sửa (`Create.cshtml`, `Edit.cshtml`)**: 
    *   Sử dụng UI Bento Box với khoảng cách thoáng hơn, các input field hiện đại.
    *   Đảm bảo form layout hài hòa ở cả Desktop và Mobile.

## 2. Hoàn thiện Đăng xuất (Logout)
*   **Backend**: `AccountController` đã có action `Logout` dạng `[HttpPost]`.
*   **Frontend**: Cập nhật lại dropdown profile trong `_Topbar.cshtml`. Biến thẻ `<a>` ảo thành một form submit `POST` để thực thi an toàn luồng đăng xuất.

## 3. Chế độ Tối (Dark Mode)
*   **CSS (`site.css`)**: Bổ sung bộ thuộc tính `[data-theme="dark"]` với tone màu xanh trầm/đen (Slate 900 & Slate 800) chuyên biệt cho màn hình Dashboard giám sát nông nghiệp. Đảm bảo text và viền hiển thị rõ ràng trên nền tối.
*   **Javascript (`site.js`)**: Viết script lưu trữ trạng thái theme vào `localStorage` (giữ nguyên theme khi f5).
*   **UI (`_Topbar.cshtml`)**: Gắn nút chuyển đổi giao diện (Mặt trăng / Mặt trời) ngay cạnh chuông thông báo.

## 4. Các bước tiếp theo (Next Steps) để hoàn thiện SystemAdmin
Sau khi tối ưu UI và thêm Dark Mode, SystemAdmin sẽ cần hoàn thành những hạng mục quan trọng sau:
1.  **Dashboard tổng quan của SystemAdmin**: Thay vì hiển thị Dashboard trống, SystemAdmin cần xem được: Tổng số user hoạt động, Tổng số Vườn (Gardens), Các thiết bị đang lỗi kết nối...
2.  **Phân quyền chi tiết (Authorization Policies)**: Đảm bảo SystemAdmin không được chỉnh sửa dữ liệu nội bộ của 1 khu vườn (như Nhiệt độ ngưỡng, Kế hoạch tưới) mà phần đó thuộc về `FarmManager`.
3.  **Hệ thống Audit Log (Tùy chọn)**: Ghi log lại mọi hành động của Admin (ví dụ: "Admin A đã cấp tài khoản cho Farmer B").

---

## Walkthrough (Hướng dẫn Test)
*(Sẽ được cung cấp chi tiết sau khi thực thi code xong)*
