# 🌿 IGMS Firmware - ESP32 Field Node (Ngoc Linh Ginseng)

Firmware điều khiển Trạm IoT thực địa giám sát môi trường và tự động hóa tưới tiêu cho vùng trồng Sâm Ngọc Linh.

---

## 📌 1. Danh sách thiết bị & Sơ đồ nối dây (Pinout)

| Thiết bị | Chân thiết bị | Chân ESP32 (GPIO) | Ghi chú |
|---|---|---|---|
| **Cảm biến SHT3x** | VIN | 3V3 | Nguồn nuôi 3.3V |
| | GND | GND | Mass chung |
| | SCL | GPIO 22 (D22) | Đường Clock I2C |
| | SDA | GPIO 21 (D21) | Đường Data I2C |
| **Cảm biến Độ ẩm đất** | AOUT | GPIO 34 (D34) | Tín hiệu Analog ADC |
| | VCC | 3V3 | Nguồn nuôi |
| | GND | GND | Mass chung |
| **Module Rơ-le 5V** | VCC | VIN (5V) | Cần nguồn 5V cuộn hút |
| | GND | GND | Mass chung |
| | IN1 | GPIO 26 (D26) | Tín hiệu kích mức thấp (Active-LOW) |
| | Jumper Kênh 1 | LOW (L) | Bắt buộc cắm ở vị trí LOW |
| **Van điện từ 12V** | Dây (+) | Cọc NO (Relay 1) | Cọc COM nối vào Adapter 12V (+) |
| | Dây (-) | Adapter 12V (-) | Mass nguồn 12V |

---

## ⚡ 2. Thuật toán Tự động hóa tưới tại biên (Edge Auto-Irrigation)

* **Ngưỡng tưới:** Khi độ ẩm đất `< 50.0%` và đã hết thời gian nghỉ (Cooldown).
* **Ngưỡng ngắt:** Khi độ ẩm đất `>= 75.0%` hoặc hết thời gian tưới an toàn (15 giây).
* **Cơ chế an toàn (Failsafe):** Tự động khóa van sau 15 giây dù mất kết nối mạng.
* **Đồng bộ sự kiện:** Bắn mã lệnh `AUTO-{timestamp_hex}` về Backend qua MQTT để lưu lịch sử vào CSDL (`CommandSource = "Automatic"`).
* **Hiển thị thời gian thực:** Gửi trạng thái `pump_status` ("ĐANG TƯỚI" / "TẮT") trong gói tin Telemetry mỗi 5 giây qua SignalR.

---

## 🚀 3. Hướng dẫn cấu hình trước khi nạp vào ESP32

Trước khi bấm nạp code vào ESP32, mở file `firmware.ino` và chỉnh sửa 3 dòng đầu tiên:
```cpp
const char* WIFI_SSID     = "YOUR_WIFI_SSID";     // Điền tên WiFi của bạn
const char* WIFI_PASSWORD = "YOUR_WIFI_PASSWORD"; // Điền mật khẩu WiFi
const char* MQTT_SERVER   = "192.168.1.X";        // Điền IP máy tính chạy EMQX Broker (hoặc IP Server)
```
Sau đó bấm **Upload** trên Arduino IDE.
