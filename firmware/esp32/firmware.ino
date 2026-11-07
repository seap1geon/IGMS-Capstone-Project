#include <WiFi.h>
#include <WiFiClientSecure.h>
#include <PubSubClient.h>
#include <ArduinoJson.h>
#include <time.h>
#include <Wire.h>
#include <Adafruit_SHT31.h>
#include <Preferences.h>

// ================= THÔNG TIN CẤU HÌNH & BÍ MẬT (SECRETS) =================
// Tự động nạp "secrets.h" nếu có; nếu không có sẽ nạp "secrets.example.h"; 
// nếu copy ra file độc lập sẽ dùng cấu hình dự phòng dưới đây để không bị lỗi compile.
#if __has_include("secrets.h")
  #include "secrets.h"
#elif __has_include("secrets.example.h")
  #include "secrets.example.h"
#else
  #define SECRET_WIFI_SSID     "YOUR_WIFI_SSID"
  #define SECRET_WIFI_PASSWORD "YOUR_WIFI_PASSWORD"
  #define SECRET_MQTT_SERVER   "sfeae4cc.ala.asia-southeast1.emqxsl.com"
  #define SECRET_MQTT_PORT     8883
  #define SECRET_MQTT_USER     "esp32-zone-a-01"
  #define SECRET_MQTT_PASSWORD "hardwarepass"
  #define SECRET_DEVICE_ID     "ESP32_ZONE_A_01"
  #define SECRET_GARDEN_ID     1
#endif

const char* WIFI_SSID     = SECRET_WIFI_SSID;     
const char* WIFI_PASSWORD = SECRET_WIFI_PASSWORD; 
const char* MQTT_SERVER   = SECRET_MQTT_SERVER;
const int   MQTT_PORT     = SECRET_MQTT_PORT;
const char* MQTT_USER     = SECRET_MQTT_USER;
const char* MQTT_PASSWORD = SECRET_MQTT_PASSWORD;
const char* DEVICE_ID     = SECRET_DEVICE_ID;
const int   GARDEN_ID     = SECRET_GARDEN_ID;

// ================= CHỨNG CHỈ ROOT CA (DigiCert Global Root G2) =================
// File emqxsl-ca.crt dùng để xác thực máy chủ EMQX Cloud qua cổng TLS 8883
const char* ROOT_CA = \
"-----BEGIN CERTIFICATE-----\n" \
"MIIDjjCCAnagAwIBAgIQAzrx5qcRqaC7KGSxHQn65TANBgkqhkiG9w0BAQsFADBh\n" \
"MQswCQYDVQQGEwJVUzEVMBMGA1UEChMMRGlnaUNlcnQgSW5jMRkwFwYDVQQLExB3\n" \
"d3cuZGlnaWNlcnQuY29tMSAwHgYDVQQDExdEaWdpQ2VydCBHbG9iYWwgUm9vdCBH\n" \
"MjAeFw0xMzA4MDExMjAwMDBaFw0zODAxMTUxMjAwMDBaMGExCzAJBgNVBAYTAlVT\n" \
"MRUwEwYDVQQKEwxEaWdpQ2VydCBJbmMxGTAXBgNVBAsTEHd3dy5kaWdpY2VydC5j\n" \
"b20xIDAeBgNVBAMTF0RpZ2lDZXJ0IEdsb2JhbCBSb290IEcyMIIBIjANBgkqhkiG\n" \
"9w0BAQEFAAOCAQ8AMIIBCgKCAQEAuzfNNNx7a8myaJCtSnX/RrohCgiN9RlUyfuI\n" \
"2/Ou8jqJkTx65qsGGmvPrC3oXgkkRLpimn7Wo6h+4FR1IAWsULecYxpsMNzaHxmx\n" \
"1x7e/dfgy5SDN67sH0NO3Xss0r0upS/kqbitOtSZpLYl6ZtrAGCSYP9PIUkY92eQ\n" \
"q2EGnI/yuum06ZIya7XzV+hdG82MHauVBJVJ8zUtluNJbd134/tJS7SsVQepj5Wz\n" \
"tCO7TG1F8PapspUwtP1MVYwnSlcUfIKdzXOS0xZKBgyMUNGPHgm+F6HmIcr9g+UQ\n" \
"vIOlCsRnKPZzFBQ9RnbDhxSJITRNrw9FDKZJobq7nMWxM4MphQIDAQABo0IwQDAP\n" \
"BgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBhjAdBgNVHQ4EFgQUTiJUIBiV\n" \
"5uNu5g/6+rkS7QYXjzkwDQYJKoZIhvcNAQELBQADggEBAGBnKJRvDkhj6zHd6mcY\n" \
"1Yl9PMWLSn/pvtsrF9+wX3N3KjITOYFnQoQj8kVnNeyIv/iPsGEMNKSuIEyExtv4\n" \
"NeF22d+mQrvHRAiGfzZ0JFrabA0UWTW98kndth/Jsw1HKj2ZL7tcu7XUIOGZX1NG\n" \
"Fdtom/DzMNU+MeKNhJ7jitralj41E6Vf8PlwUHBHQRFXGU7Aj64GxJUTFy8bJZ91\n" \
"8rGOmaFvE7FBcf6IKshPECBV1/MUReXgRPTqh5Uykw7+U0b6LJ3/iyK5S9kJRaTe\n" \
"pLiaWN0bfVKfjllDiIGknibVb63dDcY3fe0Dkhvld1927jyNxF1WW6LZZm6zNTfl\n" \
"MrY=\n" \
"-----END CERTIFICATE-----\n";

// ================= TOPICS MQTT (Mục 6 tài liệu bàn giao) =================
String telemetryTopic = "igms/telemetry/" + String(GARDEN_ID) + "/" + String(DEVICE_ID);
String commandTopic   = "igms/actuator/"  + String(GARDEN_ID) + "/" + String(DEVICE_ID) + "/command";
String configTopic    = "igms/actuator/"  + String(GARDEN_ID) + "/" + String(DEVICE_ID) + "/config";
String ackTopic       = "igms/actuator/"  + String(GARDEN_ID) + "/" + String(DEVICE_ID) + "/ack";

#define PIN_SOIL_ANALOG 34
#define PIN_RELAY_VALVE 26 // Kênh 1 Relay điều khiển Van 12V

// ================= CẤU HÌNH TỰ ĐỘNG HÓA TƯỚI (LƯU FLASH NVS) =================
Preferences preferences;

float autoSoilDryThreshold  = 50.0;     // Độ ẩm đất < ngưỡng này -> Kích hoạt tự động tưới bù ẩm
float autoSoilWetThreshold  = 75.0;     // Độ ẩm đất >= ngưỡng này -> Tự động dừng tưới
unsigned long autoPumpTimeMs = 15000;   // Thời gian tưới mỗi chu kỳ tự động (15 giây)
unsigned long autoCooldownMs = 60000;   // Thời gian nghỉ giữa 2 lần tưới tự động (1 phút)

// GHI CHÚ BÀN GIAO MỤC 1: Lần kiểm tra đầu chỉ gửi dữ liệu telemetry.
// Tạm thời đặt isAutoMode = false để van luôn OFF an toàn trong quá trình đo đạc telemetry lên Cloud.
bool isAutoMode = false;                
bool isValveOpen = false;               // Trạng thái van
unsigned long lastAutoIrrigateTime = 0; 
unsigned long valveOpenTime = 0;        
unsigned long valveDurationMs = 0;      
String currentCommandId = "";

// Khởi tạo cảm biến SHT3x
Adafruit_SHT31 sht31 = Adafruit_SHT31();

// Client mạng bảo mật TLS cho ESP32
WiFiClientSecure espClient;
PubSubClient client(espClient);

unsigned long lastTelemetryTime = 0;
const long telemetryInterval = 5000;

// Hàm lấy chuỗi thời gian UTC ISO-8601 chuẩn quốc tế (Mục 7)
String getIsoUtcTime() {
  time_t now;
  time(&now);
  struct tm timeinfo;
  if (!gmtime_r(&now, &timeinfo) || now < 1700000000) {
    return "2026-11-04T00:00:00Z";
  }
  char buf[30];
  strftime(buf, sizeof(buf), "%Y-%m-%dT%H:%M:%SZ", &timeinfo);
  return String(buf);
}

// Gửi ACK phản hồi trạng thái van về Backend
void sendCommandAck(const char* cmdId, int relayId, const char* status) {
  StaticJsonDocument<200> ackDoc;
  ackDoc["command_id"] = cmdId;
  ackDoc["status"] = status;
  ackDoc["relay_id"] = relayId;
  ackDoc["executed_at"] = getIsoUtcTime();

  char ackBuffer[256];
  serializeJson(ackDoc, ackBuffer);
  client.publish(ackTopic.c_str(), ackBuffer);
}

// Xử lý gói tin MQTT nhận từ Cloud
void mqttCallback(char* topic, byte* payload, unsigned int length) {
  String message = "";
  for (int i = 0; i < length; i++) {
    message += (char)payload[i];
  }
  Serial.println("\n[MQTT] 📥 Nhận tin từ topic [" + String(topic) + "]: " + message);

  // 1. Cấu hình ngưỡng từ xa
  if (String(topic) == configTopic) {
    StaticJsonDocument<384> cfgDoc;
    DeserializationError cfgErr = deserializeJson(cfgDoc, message);
    if (!cfgErr) {
      if (cfgDoc.containsKey("dry_threshold")) autoSoilDryThreshold = cfgDoc["dry_threshold"];
      if (cfgDoc.containsKey("wet_threshold")) autoSoilWetThreshold = cfgDoc["wet_threshold"];
      if (cfgDoc.containsKey("pump_time_sec")) autoPumpTimeMs = (unsigned long)cfgDoc["pump_time_sec"] * 1000UL;
      if (cfgDoc.containsKey("cooldown_sec"))  autoCooldownMs = (unsigned long)cfgDoc["cooldown_sec"] * 1000UL;
      if (cfgDoc.containsKey("is_auto"))       isAutoMode = cfgDoc["is_auto"];

      preferences.begin("irrigation", false);
      preferences.putFloat("dry_th", autoSoilDryThreshold);
      preferences.putFloat("wet_th", autoSoilWetThreshold);
      preferences.putULong("pump_time", autoPumpTimeMs);
      preferences.putULong("cooldown", autoCooldownMs);
      preferences.putBool("is_auto", isAutoMode);
      preferences.end();

      Serial.println("📥 [CONFIG] Đã cập nhật tham số và lưu Flash NVS!");
      sendCommandAck("CONFIG_APPLIED", 1, "SUCCESS");
    }
    return;
  }

  // 2. Lệnh điều khiển thủ công
  if (String(topic) == commandTopic) {
    StaticJsonDocument<256> doc;
    DeserializationError error = deserializeJson(doc, message);
    if (!error) {
      const char* commandId = doc["command_id"];
      int relayId = doc["relay_id"] | 1;
      const char* action = doc["action"];
      int durationSec = doc["duration_sec"] | 10;

      if (relayId == 1) {
        if (String(action) == "ON") {
          digitalWrite(PIN_RELAY_VALVE, LOW); // Mở van
          isValveOpen = true;
          valveOpenTime = millis();
          valveDurationMs = durationSec * 1000UL;
          currentCommandId = commandId;
          Serial.printf(">>> 💧 [THỦ CÔNG] ĐÃ MỞ VAN (%d giây) <<<\n", durationSec);
        } else {
          digitalWrite(PIN_RELAY_VALVE, HIGH); // Đóng van
          isValveOpen = false;
          Serial.println(">>> 🛑 [THỦ CÔNG] ĐÃ ĐÓNG VAN <<<");
        }
      }
      sendCommandAck(commandId, relayId, "SUCCESS");
    }
  }
}

// Đồng bộ thời gian thực NTP (bắt buộc trước khi bắt tay TLS)
void syncNtpTime() {
  Serial.print("[NTP] Đang đồng bộ thời gian thực UTC");
  configTime(0, 0, "pool.ntp.org", "time.nist.gov");
  time_t now = time(nullptr);
  int retry = 0;
  while (now < 1700000000 && retry < 40) {
    delay(500);
    Serial.print(".");
    now = time(nullptr);
    retry++;
  }
  Serial.println();

  if (now >= 1700000000) {
    struct tm timeinfo;
    gmtime_r(&now, &timeinfo);
    Serial.printf("[NTP]  Đồng bộ giờ UTC thành công: %04d-%02d-%02d %02d:%02d:%02d UTC\n",
                  timeinfo.tm_year + 1900, timeinfo.tm_mon + 1, timeinfo.tm_mday,
                  timeinfo.tm_hour, timeinfo.tm_min, timeinfo.tm_sec);
  } else {
    Serial.println("[NTP] ⚠️ Chưa đồng bộ được giờ NTP! Bắt tay TLS 8883 có thể gặp lỗi.");
  }
}

void setupWifi() {
  Serial.println("\n-------------------------------------------------------");
  Serial.print("[WiFi] Đang kết nối mạng WiFi: ");
  Serial.println(WIFI_SSID);

  WiFi.disconnect(true); // Xóa cấu hình cũ tránh kẹt bộ đệm
  delay(500);
  WiFi.mode(WIFI_STA);
  WiFi.begin(WIFI_SSID, WIFI_PASSWORD);

  int attempts = 0;
  while (WiFi.status() != WL_CONNECTED) {
    delay(500);
    Serial.print(".");
    attempts++;

    // Cứ sau 20 lần thử (10 giây) nếu chưa vào được thì in chẩn đoán lỗi
    if (attempts % 20 == 0) {
      Serial.println();
      wl_status_t status = WiFi.status();
      Serial.printf("[WiFi] ⚠️ Chưa kết nối được sau %d giây (Mã trạng thái: %d)\n", attempts / 2, status);
      if (status == WL_NO_SSID_AVAIL) {
        Serial.println("   -> [LỖI] Không tìm thấy tên WiFi! Kiểm tra xem mạng có phát băng tần 2.4GHz không.");
      } else if (status == WL_CONNECT_FAILED) {
        Serial.println("   -> [LỖI] Kết nối thất bại! Hãy kiểm tra lại mật khẩu WiFi.");
      } else if (status == WL_DISCONNECTED) {
        Serial.println("   -> [ĐANG THỬ LẠI] Đang dò sóng và yêu cầu cấp IP từ Router...");
      }
      WiFi.begin(WIFI_SSID, WIFI_PASSWORD); // Thử gửi lại yêu cầu kết nối
    }
  }

  Serial.println();
  Serial.print("[WiFi]  ĐÃ KẾT NỐI WIFI THÀNH CÔNG! IP ESP32: ");
  Serial.println(WiFi.localIP());
  Serial.printf("[WiFi] Cường độ tín hiệu RSSI: %d dBm\n", WiFi.RSSI());
  Serial.println("-------------------------------------------------------\n");

  // 1. Đồng bộ giờ qua NTP (Mục 5 tài liệu)
  syncNtpTime();

  // 2. Nạp chứng chỉ Root CA DigiCert vào client TLS
  espClient.setCACert(ROOT_CA);
  Serial.println("[TLS] 🔒 Đã nạp Root CA DigiCert Global Root G2 cho kết nối TLS cổng 8883.");
}

void reconnectMqtt() {
  while (!client.connected()) {
    Serial.println("[MQTT-TLS] Đang kết nối tới EMQX Cloud (" + String(MQTT_SERVER) + ":" + String(MQTT_PORT) + ")...");
    String clientId = "ESP32Client-" + String(DEVICE_ID) + "-" + String(random(1000, 9999));

    // Đăng nhập bằng tài khoản bảo mật cấp riêng cho phần cứng
    if (client.connect(clientId.c_str(), MQTT_USER, MQTT_PASSWORD)) {
      Serial.println("[MQTT-TLS]  KẾT NỐI BROKER EMQX CLOUD THÀNH CÔNG!");
      Serial.println("[MQTT-TLS] Client ID: " + clientId);
      Serial.println("[MQTT-TLS] Tài khoản: " + String(MQTT_USER));

      // Đăng ký lại các topic sau khi kết nối
      client.subscribe(commandTopic.c_str());
      client.subscribe(configTopic.c_str());
      Serial.println("[MQTT-TLS] 📡 Đã subscribe topic lệnh: " + commandTopic);
      Serial.println("[MQTT-TLS] 📡 Đã subscribe topic cấu hình: " + configTopic);
    } else {
      Serial.printf("[MQTT-TLS] ❌ Lỗi kết nối! PubSubClient state = %d. Thử lại sau 5s...\n", client.state());
      if (client.state() == -2) Serial.println("   -> Gợi ý: Không kết nối được server (kiểm tra mạng / TLS handshake).");
      else if (client.state() == 4) Serial.println("   -> Gợi ý: Sai Username hoặc Password MQTT.");
      else if (client.state() == 5) Serial.println("   -> Gợi ý: Không được cấp quyền truy cập (Unauthorized).");
      delay(5000);
    }
  }
}

void setup() {
  Serial.begin(115200);

  pinMode(PIN_SOIL_ANALOG, INPUT);
  pinMode(PIN_RELAY_VALVE, OUTPUT);
  digitalWrite(PIN_RELAY_VALVE, HIGH); // Mặc định luôn KHÓA van (An toàn tuyệt đối)

  Wire.begin(21, 22);
  if (!sht31.begin(0x44)) {
    Serial.println("\n[CẢNH BÁO] Không tìm thấy cảm biến SHT3x tại địa chỉ 0x44! Kiểm tra chân D21, D22.");
  } else {
    Serial.println("\n[OK] Cảm biến SHT3x đã kết nối thành công!");
  }

  // Đọc cấu hình từ Flash NVS
  preferences.begin("irrigation", false);
  autoSoilDryThreshold = preferences.getFloat("dry_th", 50.0);
  autoSoilWetThreshold = preferences.getFloat("wet_th", 75.0);
  autoPumpTimeMs       = preferences.getULong("pump_time", 15000);
  autoCooldownMs       = preferences.getULong("cooldown", 60000);
  preferences.end();

  Serial.println("\n=======================================================");
  Serial.println("🚀 IGMS SÂM NGỌC LINH - CHẾ ĐỘ KIỂM THỬ CLOUD TELEMETRY");
  Serial.println("🌐 Broker: EMQX Cloud (TLS 8883)");
  Serial.println("📍 Thiết bị: " + String(DEVICE_ID) + " | Lô A1 (Vườn 1)");
  Serial.println("=======================================================\n");

  setupWifi();
  client.setServer(MQTT_SERVER, MQTT_PORT);
  client.setBufferSize(512); // Tăng kích thước bộ đệm gói tin cho TLS
  client.setCallback(mqttCallback);
}

void loop() {
  if (!client.connected()) {
    reconnectMqtt();
  }
  client.loop();

  unsigned long now = millis();

  // Đọc cảm biến độ ẩm đất thật
  int rawSoil = analogRead(PIN_SOIL_ANALOG);
  float soilMoisture = map(rawSoil, 3500, 1200, 0, 100);
  soilMoisture = constrain(soilMoisture, 0.0, 100.0);

  // ================= 1. GỬI TELEMETRY ĐỊNH KỲ 5 GIÂY LÊN CLOUD =================
  if (now - lastTelemetryTime > telemetryInterval) {
    lastTelemetryTime = now;

    // Đọc cảm biến SHT3x thật
    float temp = sht31.readTemperature();
    float humidity = sht31.readHumidity();

    if (isnan(temp) || isnan(humidity)) {
      temp = 22.5;     // Giá trị mẫu dự phòng khi chưa cắm cảm biến
      humidity = 82.0;
    }

    // Giá trị ánh sáng / pin mẫu (theo mục 7 tài liệu bàn giao)
    float lux = 1800.0 + random(0, 500);
    int battery = 96;
    int rssi = WiFi.RSSI();

    // Chuẩn hóa JSON theo đúng bảng hợp đồng dữ liệu Mục 7
    StaticJsonDocument<350> jsonDoc;
    jsonDoc["device_id"]     = DEVICE_ID;
    jsonDoc["garden_id"]     = GARDEN_ID;
    jsonDoc["timestamp"]     = getIsoUtcTime();
    jsonDoc["soil_moisture"] = round(soilMoisture * 10) / 10.0;
    jsonDoc["air_temp"]      = round(temp * 10) / 10.0;
    jsonDoc["air_humidity"]  = round(humidity * 10) / 10.0;
    jsonDoc["light_lux"]     = round(lux);
    jsonDoc["battery_pct"]   = battery;
    jsonDoc["rssi_dbm"]      = rssi;
    jsonDoc["data_source"]   = "Device";
    jsonDoc["pump_status"]   = isValveOpen ? "ON" : "OFF";

    char buffer[400];
    serializeJson(jsonDoc, buffer);
    // Gửi telemetry không retained (theo yêu cầu mục 7)
    client.publish(telemetryTopic.c_str(), buffer, false);

    Serial.printf("[EMQX-CLOUD] Đất: %.1f%% | Nhiệt: %.1f°C | Ẩm: %.1f%% | Van: %s | RSSI: %d dBm | Time: %s\n",
                  soilMoisture, temp, humidity, (isValveOpen ? "ON" : "OFF"), rssi, getIsoUtcTime().c_str());
  }
}
