# PHIẾU NGHIỆM THU TÍCH HỢP TÍNH NĂNG B3 & B4
**DỰ ÁN:** IGMS - HỆ THỐNG GIÁM SÁT VÀ CẢNH BÁO NÔNG NGHIỆP THÔNG MINH (SÂM NGỌC LINH)  
**TÍNH NĂNG NGHIỆM THU:**  
- **B3:** Phân quyền quản lý theo Lô đất & Cách ly Nông hộ  
- **B4:** Cảnh báo khí hậu Sâm Ngọc Linh theo Lô & Tự động hồi phục  

---

## I. THÔNG TIN CHUNG
- **Người thực hiện nghiệm thu:** Phạm Tuấn Dũng
- **Ngày thực hiện nghiệm thu:** 16/11/2026
- **Nhánh Git (Branch):** `feature/b3-b4-integration`
- **Mã commit kiểm tra:** `fb05109`
- **Môi trường triển khai kiểm thử:**
  - **Backend WebAPI:** `http://localhost:5033` (.NET 8 Core)
  - **Frontend WebAdmin:** `http://localhost:5197`
  - **Cơ sở dữ liệu:** SQL Server (Docker Container `igms-sqlserver`, DB `IGMS_Dev`)
  - **MQTT Broker:** EMQX Cloud Serverless TLS (`sfeae4cc.ala.asia-southeast1.emqxsl.com:8883`)
  - **Thiết bị phần cứng thực nghiệm:** Kit ESP32 thật (`ESP32_ZONE_A_01`), Cảm biến nhiệt ẩm không khí SHT31, Cảm biến độ ẩm đất điện dung analog, đồng bộ thời gian thực UTC qua giao thức NTP.
  - **Vùng trồng thử nghiệm:** Vườn Đỉnh Tu Mơ Rông (ID: 4), Lô A1 Thực Địa (ID: 5).

---

## II. BẢNG CHECKLIST KẾT QUẢ KIỂM THỬ (7/7 CA ĐẠT 100%)

| STT | Mã Ca | Tên Ca Kiểm Thử | Điều Kiện & Kịch Bản Kiểm Thử | Kết Quả Thực Tế Đạt Được | Đánh Giá |
|:---:|:---:|---|---|---|:---:|
| 1 | **B3-01** | Phân quyền Lô & Nông hộ | - FarmManager vào Quản lý Lô đất.<br>- Kiểm tra liên kết giữa Lô, Thiết bị và Nông hộ.<br>- Kiểm tra bộ lọc theo Nông hộ. | - Lô A1 (ID 5) gắn thiết bị `ESP32_ZONE_A_01` và phân công Farmer A (`12a3phamtuandung@gmail.com`).<br>- Lô B (ID 1002) phân công Farmer B (`farmerb@gmail.com`).<br>- Bộ lọc theo Nông hộ hiển thị chính xác các lô tương ứng. | **ĐẠT ✅** |
| 2 | **B3-02** | Đa phiên cách ly Nông hộ | - Đăng nhập song song 2 tài khoản Nông hộ.<br>- Farmer A xem Lô A1.<br>- Farmer B xem Lô B.<br>- Kiểm tra cách ly dữ liệu và telemetry. | - Farmer A: Thấy Lô 5, thiết bị `ESP32_ZONE_A_01` và số đo độ ẩm đất realtime (62%).<br>- Farmer B: Gọi `/api/farmer/dashboard` trả về `devices: []`, `soilMoisture: null`. Không thể xem dữ liệu Lô 5.<br>- Cách ly dữ liệu 100% giữa các nông hộ. | **ĐẠT ✅** |
| 3 | **B4-01** | Kích hoạt cảnh báo khí hậu theo Lô | - Cấu hình hồ sơ Lô 5: `HighTemperatureC = 28.0°C`, `SustainMinutes = 1`.<br>- Kit ESP32 gửi nhiệt độ thật $29.9^\circ\text{C}$ ($> 28.0^\circ\text{C}$).<br>- Duy trì liên tục trong $\ge 1$ phút. | - Sau đúng 1 phút vi phạm liên tục, hệ thống sinh Cảnh báo ID `10005` (`AirTemperatureHigh`, mức `Warning`).<br>- Thông báo đẩy đúng cho Farmer A và FarmManager.<br>- Farmer B không nhận thông báo.<br>- Không phát sinh bản ghi cảnh báo trùng lặp. | **ĐẠT ✅** |
| 4 | **B4-02** | Tự động hồi phục cảnh báo | - Đánh dấu Xác nhận cảnh báo (`IsAcknowledged = 1`).<br>- Đưa nhiệt độ môi trường về dải an toàn (cập nhật ngưỡng $32.0^\circ\text{C}$, $T_{\text{thực}} = 29.9^\circ\text{C} < 32.0^\circ\text{C}$).<br>- Duy trì an toàn $\ge 1$ phút (`RecoveryMinutes = 1`). | - Thao tác Acknowledge không ngắt đợt vi phạm khi nhiệt độ chưa an toàn.<br>- Sau 1 phút duy trì an toàn, `AlertService` tự động chốt `RecoveredAt = 2026-11-16 12:39:04 UTC`.<br>- Đợt cảnh báo được khép lại hoàn toàn tự động. | **ĐẠT ✅** |
| 5 | **B4-03** | Cờ chất lượng đo cảm biến SHT31 | - Mô phỏng lỗi cảm biến / ngắt kết nối SHT31.<br>- Gửi 14 bản tin với `air_temp_measured = false`, nhiệt độ $39.5^\circ\text{C} > 32.0^\circ\text{C}$ kéo dài 70s. | - DB `TelemetryLogs` lưu 14 bản ghi với cờ `AirTemperatureMeasured = 0`.<br>- Bảng `AlertLogs` không sinh thêm bất kỳ cảnh báo nào.<br>- Hệ thống loại trừ dữ liệu lỗi, không phát sinh báo động giả. | **ĐẠT ✅** |
| 6 | **B4-04** | Báo cáo khí hậu hàng ngày theo Lô | - Gọi API: `GET /api/parcels/5/climate/daily?date=2026-11-16`.<br>- Kiểm tra chu kỳ mẫu, giá trị trung bình và phân bổ 24 giờ. | - Dữ liệu trả về đúng cho thiết bị `ESP32_ZONE_A_01` (Profile ID: 1).<br>- Tổng số mẫu: 81 (81 mẫu hợp lệ).<br>- $T_{\text{avg}} = 29.9^\circ\text{C}$, Độ ẩm trung bình = $77.09\%$.<br>- Phân bổ theo từng giờ (hourly breakdown) chuẩn xác. | **ĐẠT ✅** |
| 7 | **GHÉP-01** | Điều chuyển Lô sang Nông hộ khác | - FarmManager chuyển quyền quản lý Lô 5 từ Farmer A sang Farmer B (`farmerb@gmail.com`).<br>- Gọi API `PUT /api/parcels/5/farmer-assignment` với `expectedAssignmentId = 1`.<br>- Kiểm tra Dashboard 2 bên. | - Bản ghi phân công chuyển thành công sang ID 3 cho Farmer B.<br>- Farmer B: Lập tức thấy Lô 5 và dữ liệu telemetry realtime của `ESP32_ZONE_A_01`.<br>- Farmer A: Lập tức bị thu hồi quyền, Dashboard trả về rỗng.<br>- Phân quyền có hiệu lực ngay lập tức. | **ĐẠT ✅** |

---

## III. BẰNG CHỨNG KỸ THUẬT & TRUY VẤN CƠ SỞ DỮ LIỆU

### 1. Truy vấn Lịch sử Phân công Lô đất (`ParcelAssignments`)
```sql
SELECT Id, ParcelId, FarmerId, StartedAt, EndedAt FROM ParcelAssignments WHERE ParcelId = 5;
```
*Kết quả:*
- `Id: 1` | `FarmerId: affb679b...` (Farmer A) | `EndedAt: 2026-11-16 12:43:48 UTC` (Đã đóng)
- `Id: 3` | `FarmerId: 8ba7f407...` (Farmer B) | `EndedAt: NULL` (Đang có hiệu lực)

### 2. Truy vấn Bản ghi Cảnh báo Khí hậu tự động đóng (`AlertLogs`)
```sql
SELECT Id, DeviceId, AlertType, TriggeredAt, RecoveredAt, IsAcknowledged, ClimateProfileId, Severity 
FROM AlertLogs WHERE Id = 10005;
```
*Kết quả:*
- `Id`: `10005`
- `DeviceId`: `ESP32_ZONE_A_01`
- `AlertType`: `AirTemperatureHigh`
- `TriggeredAt`: `2026-11-16 12:34:39.0000000 UTC`
- `RecoveredAt`: `2026-11-16 12:39:04.0000000 UTC` *(Tự động hồi phục sau 1 phút về dải an toàn)*
- `IsAcknowledged`: `1`
- `Severity`: `Warning`

### 3. Truy vấn Dữ liệu Cờ Đo Cảm biến SHT31 (`TelemetryLogs`)
```sql
SELECT COUNT(*) AS FaultyCount FROM TelemetryLogs WHERE AirTemp = 39.5 AND AirTemperatureMeasured = 0;
```
*Kết quả:*
- Đã nhận và lưu `15/15` mẫu đo lỗi với `AirTemperatureMeasured = 0` và `AirHumidityMeasured = 0`. Cửa sổ đo bị hủy, hoàn toàn không sinh cảnh báo rác.

---

## IV. KẾT LUẬN & KIẾN NGHỊ BÀN GIAO
- **Tính năng B3 (Phân quyền Lô & Cách ly Nông hộ):** Hoạt động ổn định, phân quyền chặt chẽ, an toàn dữ liệu đa phiên.
- **Tính năng B4 (Cảnh báo khí hậu Sâm Ngọc Linh theo Lô):** Hoạt động chuẩn xác với cơ chế duy trì (sustain), tự phục hồi (recovery), và lọc bỏ lỗi phần cứng (fault-tolerant).
- **Trạng thái phần cứng:** ESP32 thật nạp firmware mới chạy ổn định, đồng bộ NTP tốt, truyền dữ liệu bảo mật TLS lên EMQX Cloud liên tục mỗi 5s.

**KẾT LUẬN:** **ĐỦ ĐIỀU KIỆN NGHIỆM THU VÀ MERGE CODE VÀO NHÁNH CHÍNH (MAIN / DEVELOP).**

---
*Ngày 16 tháng 11 năm 2026*  
**Người nghiệm thu**  
*(Đã ký)*  
**Phạm Tuấn Dũng**
