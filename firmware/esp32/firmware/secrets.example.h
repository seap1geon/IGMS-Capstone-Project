#ifndef SECRETS_H
#define SECRETS_H

// =========================================================================
// HƯỚNG DẪN CẤU HÌNH BẢO MẬT (DÀNH CHO THÀNH VIÊN TRONG TEAM)
// 1. Sao chép (Copy) file này và đổi tên thành "secrets.h" trong cùng thư mục.
// 2. Điền thông tin WiFi của bạn và mật khẩu MQTT được cấp trong nội bộ nhóm.
// 3. File "secrets.h" đã được chặn bởi .gitignore nên sẽ KHÔNG BAO GIỜ bị lộ lên Git.
// =========================================================================

// 1. Cấu hình WiFi (Điền mạng WiFi nhà bạn hoặc Hotspot 4G phát từ điện thoại)
#define SECRET_WIFI_SSID     "YOUR_WIFI_SSID"
#define SECRET_WIFI_PASSWORD "YOUR_WIFI_PASSWORD"

// 2. Máy chủ EMQX Cloud Serverless (Mục 3 tài liệu bàn giao)
#define SECRET_MQTT_SERVER   "sfeae4cc.ala.asia-southeast1.emqxsl.com"
#define SECRET_MQTT_PORT     8883

// 3. Tài khoản MQTT thiết bị phần cứng Lô A1
#define SECRET_MQTT_USER     "esp32-zone-a-01"
#define SECRET_MQTT_PASSWORD "YOUR_MQTT_PASSWORD" // Lấy từ kênh trao đổi nội bộ của nhóm

#define SECRET_DEVICE_ID     "ESP32_ZONE_A_01"
#define SECRET_GARDEN_ID     1

#endif // SECRETS_H
