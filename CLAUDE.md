# IGMS – Hướng dẫn cho Claude

Dự án IGMS: hệ thống IoT quản lý vườn sâm Ngọc Linh.
- `src/Presentation/IGMS.WebApi`: .NET 8 API, JWT.
- `src/Presentation/IGMS.WebAdmin`: ASP.NET Core MVC, cookie auth. Layout `_LayoutAdmin`, `_LayoutManager`, `_LayoutFarmer`.
- `src/Presentation/IGMS.MobileApp`: .NET MAUI.
- Vai trò: SystemAdmin, FarmManager, Farmer.
- Giao tiếp với chủ dự án bằng tiếng Việt. Không sửa tài liệu trong `Tai_Lieu/` trừ khi được yêu cầu.
- File mã nguồn dùng CRLF. Giữ nguyên kiểu xuống dòng và BOM của file khi sửa.

## Quy tắc giao diện WebAdmin (bắt buộc cho mọi trang mới hoặc trang được sửa)

Mục tiêu: mọi trang trông như cùng một phần mềm quản lý nông nghiệp hiện đại (tham khảo cách trình bày của Farmbrite, AgriWebb): gọn, phẳng, nhiều khoảng trắng, số liệu dễ đọc, không mỗi trang một kiểu.

### 1. Màu và chữ
- Font: Inter (đã có trong layout).
- Màu chính `--igms-primary` (#059669), đậm `--igms-primary-dark` (#047857).
- Chữ chính #0f172a, chữ phụ #64748b (`var(--bs-secondary-color)`), viền #e2e8f0 (`var(--bs-border-color)`), nền trang #f6f8fa.
- Màu trạng thái dùng thống nhất:
  - Xanh lá #059669: tốt, đã xử lý.
  - Hổ phách #d97706: cảnh báo.
  - Đỏ #dc2626: nguy cấp, chưa xử lý.
  - Xanh dương #0284c7: thông tin, thiết bị.
  - Xám #64748b: chưa có dữ liệu.
- Cỡ chữ:

| Thành phần | Cỡ chữ |
|---|---|
| Tiêu đề trang (chỉ ở topbar của layout) | 20px / 700 |
| Tiêu đề khối | 15–16px / 700 |
| Nội dung | 14px |
| Chữ phụ | 12–13px |
| Nhãn KPI và tiêu đề cột bảng | 11px, IN HOA, letter-spacing .05em, 600–700 |
| Số KPI | 24–28px / 700, `font-variant-numeric: tabular-nums` |

- Không dùng emoji trong giao diện. Icon dùng Bootstrap Icons, cỡ 16px trong nút và 18–20px trong ô icon.

### 2. Khoảng cách, bo góc, đổ bóng
- Thang khoảng cách: 4 / 8 / 12 / 16 / 24px.
  - Khoảng cách giữa các khối trong trang: 16px.
  - Padding trong card: 14–20px.
- Bo góc:
  - Card, khối: 12px.
  - Nút, ô nhập, segmented: 8–10px.
  - Chip, badge: 999px.
  - Ô icon: 8–10px.
- Card: nền trắng, viền 1px #e2e8f0, bóng rất nhẹ (`0 1px 2px rgba(15,23,42,.04)`) hoặc không bóng. Không dùng nền gradient to, không bóng đậm, không viền màu dày.

### 3. Bố cục trang chi tiết (vườn, lô, thiết bị...)
Thứ tự chuẩn từ trên xuống:
1. **Topbar của layout**: tiêu đề ngắn theo loại trang, ví dụ "Khí hậu & phân tích lô". Không lặp tên đối tượng trong `ViewData["Title"]` (tránh "Khí hậu lô lô 1").
2. **Thanh tiêu đề đối tượng (page header)**: một card **nằm ngang một hàng**, cao khoảng 64–72px:
   - Trái: nút quay lại 34px, ô icon 40px, breadcrumb 12px, rồi tên đối tượng 18px kèm chip trạng thái và chip thiết bị.
   - Phải: dải thông số nhỏ (nhãn 11px in hoa, giá trị 14px đậm) ngăn bởi viền trái, sau đó nút hành động.
   - Không căn giữa, không xếp dọc, không icon to.
3. **Tabs gạch chân** (nếu trang có nhiều phần): chữ 14px/600, tab đang chọn màu primary với gạch 2px. Số đếm đặt trong chip nhỏ; chip đỏ cho việc cần xử lý.
4. **Toolbar của tab**:
   - Trái: kỳ báo cáo hoặc bộ lọc.
   - Phải: segmented chọn thời gian (24 giờ / 7 ngày / 30 ngày / Tùy chọn), "Xuất CSV" (viền xanh), "In".
5. **Hàng KPI**, rồi **biểu đồ hoặc bảng**.

> Lưu ý kỹ thuật: Bootstrap `.card` mặc định là `display:flex; flex-direction:column`. Khi dùng `.card` làm thanh ngang (page header, toolbar) **phải** đặt `flex-direction: row`, nếu không mọi thứ bị xếp dọc và căn giữa.

### 4. Thẻ KPI
- Lưới:
  - 4 cột từ 1400px trở lên.
  - 2 cột từ 576px đến dưới 1400px.
  - 1 cột trên điện thoại.
  - Dùng `grid-template-columns: repeat(n, minmax(0, 1fr))`, gap 12px.
- Cấu trúc cố định:
  1. Nhãn in hoa, cắt bằng dấu "..." nếu dài, kèm ô icon 30px nền nhạt bên phải.
  2. Số lớn + đơn vị nhỏ + chip trạng thái căn phải.
  3. Một dòng mô tả 12px.
  4. Chân thẻ (viền trên nét đứt): thanh tiến độ 6px và một dòng meta 11.5px. Dòng meta được xuống dòng, không bao giờ tràn.
- Mọi phần tử con có `min-width: 0`. Chữ dài dùng `text-overflow: ellipsis` (nhãn) hoặc `flex-wrap` (meta). Thẻ không được làm vỡ lưới.
- Nền thẻ trắng. Màu trạng thái chỉ thể hiện ở ô icon, chip và thanh tiến độ, không tô cả thẻ.

### 5. Biểu đồ (Chart.js)
- Đặt trong card. Header gồm tiêu đề 15px và mô tả 12.5px; chú giải dạng chip có chấm màu ở bên phải, bấm để bật/tắt.
- Màu series cố định:

| Series | Màu | Kiểu |
|---|---|---|
| Độ ẩm đất | #10b981 | có vùng tô nhạt |
| Nhiệt độ | #f59e0b | trục phải |
| Ẩm không khí | #38bdf8 | nét đứt |
| Tưới (phút) | #3b82f6 | cột |

- Dải tối ưu độ ẩm đất 60–75% tô xanh nhạt và có nhãn.
- Cao 300–340px trên desktop, 260–280px trên mobile.
- Khoảng không có dữ liệu để trống (null), không nối liền.
- Không có dữ liệu thì hiện empty state (icon tròn + 1 dòng tiêu đề + 1 dòng giải thích), không để khung trắng.

### 6. Danh sách và bảng
- Danh sách cảnh báo hoặc sự cố dùng dạng bảng nhẹ:
  - Hàng tiêu đề 11px in hoa, nền #f8fafc.
  - Mỗi hàng gồm: ô icon theo mức độ, tiêu đề + mã thiết bị (monospace) + chip mức độ, một dòng mô tả cắt bằng "...", thời điểm, chip trạng thái, nút thao tác căn phải.
- Bộ lọc trạng thái dùng segmented có số đếm. Ô tìm kiếm có icon, rộng khoảng 280px. Nút "Làm mới" căn phải.
- Chân danh sách: "Hiển thị a–b trên N ..." và phân trang.

### 7. Nút và chip
- Nút cao 34px, chữ 13px/600, icon 16px.
  - Hành động chính: nền primary.
  - Hành động phụ: viền xám.
  - Xuất file: viền xanh nhạt.
- Mỗi khối chỉ có một nút chính.
- Chip trạng thái: nền nhạt + chữ đậm cùng tông (xanh / hổ phách / đỏ / xanh dương / xám). Không dùng badge Bootstrap đặc màu cho trạng thái.

### 8. Chế độ tối và in
- Mọi CSS mới phải có quy tắc `[data-theme="dark"]` cho nền (`--igms-night-surface`), viền (`--igms-night-line`) và chữ.
- Khi in: ẩn toolbar và nút (thêm `d-print-none`), hiện tiêu đề in (phạm vi + kỳ báo cáo), card không có bóng.

### 9. Tái sử dụng, không viết lại
- Khối phân tích (4 KPI + biểu đồ) của FarmManager: partial `Views/FarmManager/_AnalyticsPanel.cshtml` + `wwwroot/js/manager-analytics.js` + `wwwroot/css/manager-analytics.css`. Trang nào cần báo cáo vi khí hậu thì dùng lại partial này.
- Style chung đặt trong file CSS dùng chung, không nhân bản `<style>` giống nhau ở nhiều view.
- Trang của vai trò Farmer (`Views/Farmer/*`, `farmer-*.js`) không sửa khi làm việc cho FarmManager, trừ khi được yêu cầu.

### 10. Quy trình khi làm giao diện mới hoặc sửa lớn
1. Chụp ảnh giao diện hiện tại (trước khi sửa).
2. Làm ảnh mockup theo các quy tắc trên và gửi chủ dự án duyệt.
3. Chỉ sửa code sau khi mockup được duyệt.
4. Chụp lại sau khi sửa để so sánh.
