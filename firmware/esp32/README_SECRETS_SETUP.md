# Hướng Dẫn Cấu Hình Thiết Bị ESP32 Cho Thành Viên Trong Nhóm (IGMS)

Tài liệu này hướng dẫn cách cấu hình thông tin Wi-Fi và kết nối MQTT tới **EMQX Cloud (TLS cổng 8883)** mà **không làm lộ mật khẩu lên GitHub**.

---

## 1. Nguyên tắc bảo mật
- **Không bao giờ sửa trực tiếp mật khẩu vào `secrets.example.h`** vì file này sẽ bị đẩy lên Git.
- File chứa mật khẩu thực tế là **`secrets.h`** (đã được cấu hình trong `.gitignore` để không bao giờ bị Git theo dõi hay commit).

---

## 2. Các bước cấu hình khi kéo code về (Git Pull)

### Bước 1: Kéo code mới nhất
```bash
git checkout feature/hardware
git pull origin feature/hardware
```

### Bước 2: Tạo file `secrets.h` từ file mẫu
1. Mở thư mục `firmware/esp32/`.
2. Tạo một bản sao (Copy) của file `secrets.example.h` và đổi tên thành **`secrets.h`** nằm ngay trong thư mục `firmware/esp32/`.
3. Mở file `secrets.h` vừa tạo và điền thông tin thực tế:
   ```cpp
   // Điền Wi-Fi nhà bạn hoặc Hotspot 4G phát từ điện thoại
   #define SECRET_WIFI_SSID     "Tên_WiFi_Nhà_Bạn"
   #define SECRET_WIFI_PASSWORD "Mật_Khẩu_WiFi"

   // Máy chủ EMQX Cloud Serverless
   #define SECRET_MQTT_SERVER   "sfeae4cc.ala.asia-southeast1.emqxsl.com"
   #define SECRET_MQTT_PORT     8883

   // Tài khoản MQTT thiết bị thực địa Lô A1
   #define SECRET_MQTT_USER     "esp32-zone-a-01"
   #define SECRET_MQTT_PASSWORD "hardwarepass" // Lấy từ kênh trao đổi nội bộ của nhóm

   #define SECRET_DEVICE_ID     "ESP32_ZONE_A_01"
   #define SECRET_GARDEN_ID     1
   ```

### Bước 3: Nạp code vào ESP32 bằng Arduino IDE
1. Mở file `firmware/esp32/firmware.ino` bằng **Arduino IDE**.
2. Chọn Board: **ESP32 Dev Module** và chọn đúng cổng **Port COM**.
3. Bấm **Upload** (Nạp code).
4. Mở **Serial Monitor** (Baud rate: **115200**) để quan sát log kết nối Wi-Fi, đồng bộ giờ UTC qua NTP và truyền nhận dữ liệu qua EMQX Cloud.

---

## 3. Danh mục các thông số dùng chung của nhóm

> ⚠️ **LƯU Ý:** Bảng này chỉ lưu hành nội bộ nhóm, không đăng công khai ra ngoài.

| Thông số | Giá trị cấu hình | Mục đích |
| :--- | :--- | :--- |
| **Broker Host** | `sfeae4cc.ala.asia-southeast1.emqxsl.com` | Máy chủ EMQX Cloud (Singapore) |
| **Port TLS** | `8883` | Cổng mã hóa bảo mật SSL/TLS |
| **Root CA** | `emqxsl-ca.crt` (DigiCert Root G2) | Chứng chỉ gốc xác thực broker |
| **ESP32 User/Pass** | `esp32-zone-a-01` / `hardwarepass` | Tài khoản riêng cho node phần cứng |
| **WebAPI User/Pass** | `igms-api` / `igmsapipass` | Dành cho Backend API nhận telemetry |
| **WebAdmin User/Pass** | `igms-webadmin` / `igmswebadminpass` | Dành cho WebAdmin phát lệnh tưới |
| **Garden ID / Device ID** | `1` / `ESP32_ZONE_A_01` | Phân khu Lô A1 Vườn 1 |
