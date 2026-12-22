#include <WiFi.h>
#include <WiFiClientSecure.h>
#include <PubSubClient.h>
#include <ArduinoJson.h>
#include <time.h>
#include <Wire.h>
#include <Adafruit_SHT31.h>
#include <BH1750.h>
#include <Preferences.h>
#include <ArduinoOTA.h>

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
  #define SECRET_MQTT_PASSWORD "YOUR_MQTT_PASSWORD"
  #define SECRET_DEVICE_ID     "ESP32_ZONE_A_01"
  #define SECRET_GARDEN_ID     4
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

// ================= CHÂN ĐIỀU KHIỂN PHẦN CỨNG =================
#define PIN_SOIL_ANALOG 34 // Cảm biến độ ẩm đất (ADC1)
#define PIN_RELAY_VALVE 26 // Kênh 1 Relay: Van điện từ 12V (IN1)
#define PIN_RELAY_PUMP  27 // Kênh 2 Relay: Động cơ bơm 12V (IN2)
#define PIN_RELAY_LED   25 // Kênh 3 Relay: Đèn LED bù sáng / quang hợp 5V (IN3)
#define PIN_BUZZER      18 // Còi cảnh báo SFM-27 (DC 3-24V)
#define PIN_SW_MANUAL   32 // Công tắc LA38 Nấc TRÁI (MANUAL) - Tiếp điểm 13-14
#define PIN_SW_AUTO     33 // Công tắc LA38 Nấc PHẢI (AUTO) - Tiếp điểm 23-24

// ================= MỨC KÍCH HOẠT RELAY (ACTIVE-HIGH) =================
#define RELAY_ON  HIGH
#define RELAY_OFF LOW

// ================= CẤU HÌNH TỰ ĐỘNG HÓA TƯỚI (LƯU FLASH NVS) =================
Preferences preferences;

float autoSoilDryThreshold  = 50.0;     // Độ ẩm đất < ngưỡng này -> Kích hoạt tự động tưới bù ẩm
float autoSoilWetThreshold  = 75.0;     // Độ ẩm đất >= ngưỡng này -> Tự động dừng tưới
unsigned long autoPumpTimeMs = 15000;   // Thời gian tưới mỗi chu kỳ tự động (15 giây)
unsigned long autoCooldownMs = 60000;   // Thời gian nghỉ giữa 2 lần tưới tự động (1 phút)

bool isAutoMode = true;                 
bool isValveOpen = false;               // Trạng thái van/bơm (true = ĐANG MỞ, false = ĐÃ KHÓA)
unsigned long lastAutoIrrigateTime = 0; // Mốc millis khi chu kỳ tưới gần nhất KẾT THÚC (để tính nghỉ ngấm)
bool hasCompletedAutoCycle = false;     // Đã từng kết thúc ít nhất 1 chu kỳ tưới từ lúc khởi động
unsigned long valveOpenTime = 0;        // Mốc millis khi van bắt đầu mở
unsigned long valveDurationMs = 0;      // Thời lượng van được phép mở (ms)
String currentCommandId = "";           // CommandId của lệnh đang thực thi

// ================= CẤU HÌNH TỰ ĐỘNG HÓA CHIẾU SÁNG (LƯU FLASH NVS) =================
float autoLightLowThreshold  = 200.0;   // Cường độ sáng (Lux) < ngưỡng này -> Tự động BẬT đèn bù sáng
float autoLightHighThreshold = 500.0;   // Cường độ sáng (Lux) >= ngưỡng này -> Tự động TẮT đèn (đủ sáng)
bool  isAutoLightMode        = true;    // Kích hoạt tự động hóa đèn theo cảm biến ánh sáng
bool  isLedLightOn           = false;   // Trạng thái đèn LED hiện tại (true = ĐANG SÁNG, false = TẮT)
unsigned long ledOpenTime    = 0;       // Mốc millis khi đèn bật bằng lệnh từ xa có hẹn giờ
unsigned long ledDurationMs  = 0;       // Thời lượng đèn sáng (ms)
String currentLedCommandId   = "";      // CommandId của lệnh đèn đang thực thi

// ================= BỘ ĐỆM CHỐNG LỆNH TRÙNG LẶP (IDEMPOTENCY) =================
#define MAX_HANDLED_COMMANDS 10
String handledCommandHistory[MAX_HANDLED_COMMANDS];
int handledCmdHead = 0;

bool isCommandDuplicate(const char* cmdId) {
  if (!cmdId || strlen(cmdId) == 0) return false;
  for (int i = 0; i < MAX_HANDLED_COMMANDS; i++) {
    if (handledCommandHistory[i].length() > 0 && handledCommandHistory[i] == cmdId) {
      return true;
    }
  }
  return false;
}

void saveHandledCommand(const char* cmdId) {
  if (!cmdId || strlen(cmdId) == 0) return;
  handledCommandHistory[handledCmdHead] = String(cmdId);
  handledCmdHead = (handledCmdHead + 1) % MAX_HANDLED_COMMANDS;
}

// ================= CẢM BIẾN & KẾT NỐI =================
Adafruit_SHT31 sht31 = Adafruit_SHT31();
BH1750 lightMeter;
bool isBh1750Ready = false;

WiFiClientSecure espClient;
PubSubClient client(espClient);

unsigned long lastTelemetryTime = 0;
const long telemetryInterval = 5000;

unsigned long lastMqttRetryTime = 0;
const unsigned long MQTT_RETRY_INTERVAL_MS = 5000;
unsigned long lastWifiRetryTime = 0;
const unsigned long WIFI_RETRY_INTERVAL_MS = 5000;

// ================= TIỆN ÍCH CÒI CẢNH BÁO (SFM-27) =================
void beepBuzzer(unsigned int durationMs, unsigned int count = 1) {
  for (unsigned int i = 0; i < count; i++) {
    digitalWrite(PIN_BUZZER, HIGH);
    delay(durationMs);
    digitalWrite(PIN_BUZZER, LOW);
    if (i + 1 < count) delay(80);
  }
}

// ================= ĐỌC TRẠNG THÁI CÔNG TẮC XOAY 3 VỊ TRÍ (LA38) =================
// Chuẩn IEC tiếp điểm thường mở (NO):
// - Gạt TRÁI (MANUAL): Ốc 13-14 đóng xuống GND -> PIN_SW_MANUAL (D32) = LOW
// - Gạt GIỮA (OFF)   : Cả 2 cặp đều hở         -> D32 = HIGH, D33 = HIGH (PULLUP)
// - Gạt PHẢI (AUTO)  : Ốc 23-24 đóng xuống GND -> PIN_SW_AUTO (D33) = LOW
String readStationSwitchMode() {
  int swManual = digitalRead(PIN_SW_MANUAL);
  int swAuto   = digitalRead(PIN_SW_AUTO);

  if (swManual == LOW && swAuto == HIGH) {
    return "MANUAL";
  } else if (swManual == HIGH && swAuto == LOW) {
    return "AUTO";
  } else {
    return "OFF"; // Vị trí chính giữa: Khóa cưỡng bức
  }
}

// Lấy chuỗi thời gian UTC ISO-8601 chuẩn quốc tế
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

// ================= BỘ LỌC ĐỌC ĐỘ ẨM ĐẤT CHỐNG NHIỄU ADC =================
// Lấy trung bình 16 mẫu ADC kết hợp delay 2ms để triệt tiêu nhiễu tần số cao
float readFilteredSoilMoisture() {
  long sum = 0;
  const int NUM_SAMPLES = 16;
  for (int i = 0; i < NUM_SAMPLES; i++) {
    sum += analogRead(PIN_SOIL_ANALOG);
    delay(2);
  }
  int rawSoil = (int)(sum / NUM_SAMPLES);
  // Cân chỉnh theo thực tế: 3500 (khô ngoài không khí = 0%), 1200 (ngập trong nước = 100%)
  float moisture = (float)map(rawSoil, 3500, 1200, 0, 100);
  return constrain(moisture, 0.0f, 100.0f);
}

// ================= GỬI DỮ LIỆU TELEMETRY LÊN CLOUD =================
// forceImmediate = true: Gửi tức thời khi có sự kiện (lệnh từ xa, bật/tắt bơm, đổi nấc công tắc)
// forceImmediate = false: Gửi định kỳ (telemetryInterval = 5000ms)
void sendTelemetryData(bool forceImmediate = false) {
  unsigned long now = millis();
  if (!forceImmediate && (now - lastTelemetryTime < telemetryInterval)) {
    return;
  }
  lastTelemetryTime = now;

  String currentMode = readStationSwitchMode();
  float soilMoisture = readFilteredSoilMoisture();

  // Đọc cảm biến nhiệt độ & độ ẩm không khí SHT31
  float temp = sht31.readTemperature();
  float humidity = sht31.readHumidity();
  const bool temperatureMeasured = isfinite(temp) && temp >= -80.0 && temp <= 80.0;
  const bool humidityMeasured = isfinite(humidity) && humidity >= 0.0 && humidity <= 100.0;
  if (!temperatureMeasured) temp = 22.5;
  if (!humidityMeasured) humidity = 82.0;

  // Đọc cảm biến ánh sáng BH1750
  float currentLux = 0.0;
  if (isBh1750Ready) {
    currentLux = lightMeter.readLightLevel();
    if (!isfinite(currentLux) || currentLux < 0.0) currentLux = 0.0;
  } else {
    currentLux = 1800.0;
  }

  int battery = 98;
  int rssi = WiFi.RSSI();

  StaticJsonDocument<512> jsonDoc;
  jsonDoc["device_id"]             = DEVICE_ID;
  jsonDoc["garden_id"]             = GARDEN_ID;
  jsonDoc["timestamp"]             = getIsoUtcTime();
  jsonDoc["soil_moisture"]         = round(soilMoisture * 10) / 10.0;
  jsonDoc["air_temp"]              = round(temp * 10) / 10.0;
  jsonDoc["air_humidity"]          = round(humidity * 10) / 10.0;
  jsonDoc["air_temp_measured"]     = temperatureMeasured;
  jsonDoc["air_humidity_measured"] = humidityMeasured;
  jsonDoc["light_lux"]             = round(currentLux * 10) / 10.0;
  jsonDoc["battery_pct"]           = battery;
  jsonDoc["rssi_dbm"]              = rssi;
  jsonDoc["data_source"]           = "Device";
  jsonDoc["pump_status"]           = (isValveOpen || digitalRead(PIN_RELAY_VALVE) == RELAY_ON) ? "ON" : "OFF";
  if (isValveOpen && valveDurationMs > 0) {
    unsigned long elapsed = (now >= valveOpenTime) ? (now - valveOpenTime) : 0;
    if (elapsed < valveDurationMs) {
      unsigned long remSec = (valveDurationMs - elapsed + 999UL) / 1000UL;
      if (remSec > 0) {
        jsonDoc["duration_sec"] = remSec;
      }
    }
  }
  jsonDoc["light_status"]          = (isLedLightOn || digitalRead(PIN_RELAY_LED) == RELAY_ON) ? "ON" : "OFF";
  jsonDoc["switch_mode"]           = currentMode;

  char buffer[512];
  serializeJson(jsonDoc, buffer);
  if (client.connected()) {
    client.publish(telemetryTopic.c_str(), buffer, false);
  }

  if (forceImmediate) {
    Serial.printf("⚡ [TELEMETRY TỨC THÌ] Bơm: %s | Đèn: %s | Chế độ: %s | Đất: %.1f%%\n",
                  (isValveOpen ? "BẬT" : "TẮT"), (isLedLightOn ? "BẬT" : "TẮT"), currentMode.c_str(), soilMoisture);
  } else {
    Serial.printf("[DỮ LIỆU ĐO] Đất: %.1f%% | Nhiệt: %.1f°C | Ẩm: %.1f%% | Sáng: %.1f Lux | Chế độ: %s (D32=%d, D33=%d) | Bơm: %s | Đèn: %s | WiFi: %d dBm\n",
                  soilMoisture, temp, humidity, currentLux, currentMode.c_str(), digitalRead(PIN_SW_MANUAL), digitalRead(PIN_SW_AUTO), (isValveOpen ? "BẬT" : "TẮT"), (isLedLightOn ? "BẬT" : "TẮT"), rssi);
  }
}

// ================= TỰ ĐỘNG NGẮT VAN & ĐÈN ĐÚNG THỜI LƯỢNG (FAIL-SAFE TIMER) =================
void checkActuatorSafetyTimers() {
  String currentMode = readStationSwitchMode();
  // Ở chế độ MANUAL tại chỗ do người trực xoay giữ, không áp dụng timer ngắt tự động Cloud
  if (currentMode == "MANUAL") return;

  unsigned long now = millis();

  // 1. Timer an toàn cho Van & Bơm
  if (isValveOpen && valveDurationMs > 0) {
    if (now - valveOpenTime >= valveDurationMs) {
      // ĐÓNG CẢ VAN VÀ BƠM NGAY LẬP TỨC
      digitalWrite(PIN_RELAY_VALVE, RELAY_OFF);
      digitalWrite(PIN_RELAY_PUMP, RELAY_OFF);
      isValveOpen = false;
      lastAutoIrrigateTime = now;       // Bắt đầu đếm thời gian nghỉ ngấm tính từ lúc TẮT bơm
      hasCompletedAutoCycle = true;

      unsigned long ranSec = (now - valveOpenTime) / 1000UL;
      Serial.println("\n-------------------------------------------------------------");
      Serial.printf(">>> ⏰ [TỰ ĐỘNG NGẮT] Đã tưới xong %lu giây. ĐÃ KHÓA VAN & BƠM AN TOÀN! <<<\n", ranSec);
      Serial.println("-------------------------------------------------------------\n");

      if (client.connected() && currentCommandId.length() > 0) {
        sendCommandAck(currentCommandId.c_str(), 1, "COMPLETED");
        currentCommandId = "";
      }
      valveDurationMs = 0;
      sendTelemetryData(true); // Gửi telemetry ngay lập tức khi ngắt van/bơm
    }
  }

  // 2. Timer an toàn cho Đèn LED (nếu bật từ xa có thời lượng)
  if (isLedLightOn && ledDurationMs > 0) {
    if (now - ledOpenTime >= ledDurationMs) {
      digitalWrite(PIN_RELAY_LED, RELAY_OFF);
      isLedLightOn = false;

      unsigned long ranSec = (now - ledOpenTime) / 1000UL;
      Serial.println("\n-------------------------------------------------------------");
      Serial.printf(">>> ⏰ [TỰ ĐỘNG TẮT ĐÈN] Đã bật đèn xong %lu giây. ĐÃ TẮT ĐÈN LED! <<<\n", ranSec);
      Serial.println("-------------------------------------------------------------\n");

      if (client.connected() && currentLedCommandId.length() > 0) {
        sendCommandAck(currentLedCommandId.c_str(), 3, "COMPLETED");
        currentLedCommandId = "";
      }
      ledDurationMs = 0;
      sendTelemetryData(true); // Gửi telemetry ngay lập tức khi ngắt đèn LED
    }
  }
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
    StaticJsonDocument<512> cfgDoc;
    DeserializationError cfgErr = deserializeJson(cfgDoc, message);
    if (!cfgErr) {
      // Cấu hình tưới
      if (cfgDoc.containsKey("dry_threshold")) autoSoilDryThreshold = cfgDoc["dry_threshold"];
      if (cfgDoc.containsKey("wet_threshold")) autoSoilWetThreshold = cfgDoc["wet_threshold"];
      if (cfgDoc.containsKey("pump_time_sec")) autoPumpTimeMs = (unsigned long)cfgDoc["pump_time_sec"] * 1000UL;
      if (cfgDoc.containsKey("cooldown_sec"))  autoCooldownMs = (unsigned long)cfgDoc["cooldown_sec"] * 1000UL;
      if (cfgDoc.containsKey("is_auto"))       isAutoMode = cfgDoc["is_auto"];

      // Cấu hình ngưỡng ánh sáng & tự động bật đèn LED bù sáng
      if (cfgDoc.containsKey("light_threshold_low"))  autoLightLowThreshold = cfgDoc["light_threshold_low"];
      else if (cfgDoc.containsKey("light_threshold")) autoLightLowThreshold = cfgDoc["light_threshold"];
      if (cfgDoc.containsKey("light_threshold_high")) autoLightHighThreshold = cfgDoc["light_threshold_high"];
      if (cfgDoc.containsKey("is_auto_light"))        isAutoLightMode = cfgDoc["is_auto_light"];

      preferences.begin("irrigation", false);
      preferences.putFloat("dry_th", autoSoilDryThreshold);
      preferences.putFloat("wet_th", autoSoilWetThreshold);
      preferences.putULong("pump_time", autoPumpTimeMs);
      preferences.putULong("cooldown", autoCooldownMs);
      preferences.putBool("is_auto", isAutoMode);
      preferences.putFloat("light_low_th", autoLightLowThreshold);
      preferences.putFloat("light_high_th", autoLightHighThreshold);
      preferences.putBool("auto_light", isAutoLightMode);
      preferences.end();

      // Còi báo phản hồi: 2 tiếng bíp (120ms) xác nhận nhận và lưu cấu hình thành công vào Flash NVS
      beepBuzzer(120, 2);

      Serial.println("📥 [CONFIG] Đã cập nhật tham số Tưới & Chiếu Sáng và lưu Flash NVS!");
      Serial.printf("   + Đất: Khô < %.1f%% | Đủ ẩm >= %.1f%% | Cooldown: %lu s\n", autoSoilDryThreshold, autoSoilWetThreshold, autoCooldownMs / 1000UL);
      Serial.printf("   + Ánh sáng: Bật đèn khi < %.1f Lux | Tắt đèn khi >= %.1f Lux | Tự động: %s\n",
                    autoLightLowThreshold, autoLightHighThreshold, isAutoLightMode ? "BẬT" : "TẮT");
      sendCommandAck("CONFIG_APPLIED", 1, "SUCCESS");
      sendTelemetryData(true); // Gửi telemetry ngay để UI đồng bộ mode
    }
    return;
  }

  // 2. Lệnh điều khiển từ xa (Chỉ thực thi khi công tắc thực địa ở vị trí AUTO)
  if (String(topic) == commandTopic) {
    String currentMode = readStationSwitchMode();
    if (currentMode == "OFF") {
      Serial.println("\n-------------------------------------------------------------");
      Serial.println("🛑 [TỪ CHỐI LỆNH TỪ XA] Công tắc thực địa đang ở vị trí KHÓA BẢO TRÌ (OFF)!");
      Serial.println("👉 Hãy xoay công tắc LA38 sang vị trí AUTO (hoặc nối chân D33 với GND) để cho phép!");
      Serial.println("-------------------------------------------------------------\n");
      beepBuzzer(50, 3); // 3 tiếng bíp ngắn báo hiệu lệnh bị chặn bởi khóa an toàn
      return;
    }

    StaticJsonDocument<256> doc;
    DeserializationError error = deserializeJson(doc, message);
    if (!error) {
      const char* commandId = doc["command_id"];
      int relayId = doc["relay_id"] | 1;
      const char* action = doc["action"];
      int durationSec = doc["duration_sec"] | 10;

      // Kiểm tra lệnh trùng lặp
      if (isCommandDuplicate(commandId)) {
        Serial.printf("⚠️ [BỎ QUA LỆNH TRÙNG] CommandId: %s đã được thực thi trước đó.\n", commandId);
        sendCommandAck(commandId, relayId, "SUCCESS");
        return;
      }
      saveHandledCommand(commandId);

      // ================= PHÂN BIỆT RƠ-LE ĐIỀU KHIỂN =================
      if (relayId == 3) {
        // --- KÊNH 3: ĐÈN LED QUANG HỢP / BÙ SÁNG (D25) ---
        if (String(action) == "ON") {
          beepBuzzer(60, 1);
          digitalWrite(PIN_RELAY_LED, RELAY_ON);
          isLedLightOn = true;
          ledOpenTime = millis();
          ledDurationMs = (durationSec > 0) ? ((unsigned long)durationSec * 1000UL) : 0;
          currentLedCommandId = String(commandId);

          Serial.printf(">>> 💡 [TỪ XA ON] ĐÃ BẬT ĐÈN LED (D25) (%d giây | CMD: %s) <<<\n", durationSec, commandId);
          sendCommandAck(commandId, relayId, "SUCCESS");
          sendTelemetryData(true); // Gửi telemetry ngay lập tức phản ánh đèn BẬT
        } else {
          beepBuzzer(40, 2); // 2 tiếng bíp rất ngắn xác nhận ngắt đèn
          digitalWrite(PIN_RELAY_LED, RELAY_OFF);
          isLedLightOn = false;
          ledOpenTime = 0;
          ledDurationMs = 0;
          currentLedCommandId = "";

          Serial.printf(">>> 💡 [TỪ XA OFF] ĐÃ TẮT ĐÈN LED (D25) (CMD: %s) <<<\n", commandId);
          sendCommandAck(commandId, relayId, "SUCCESS");
          sendTelemetryData(true); // Gửi telemetry ngay lập tức phản ánh đèn TẮT
        }
      } else {
        // --- KÊNH 1 & 2: VAN ĐIỆN TỪ (D26) & BƠM (D27) ---
        if (String(action) == "ON") {
          if (isValveOpen) {
            Serial.println("⚠️ [LỆNH TRÙNG] Van đang MỞ. Giữ nguyên chu kỳ hiện tại!");
            sendCommandAck(commandId, relayId, "SUCCESS");
            return;
          }

          // Bật cả Van (Relay 1 - D26) và Bơm (Relay 2 - D27)
          beepBuzzer(100, 1); // Cảnh báo 1 tiếng bíp ngắn trước khi tưới
          digitalWrite(PIN_RELAY_VALVE, RELAY_ON);
          digitalWrite(PIN_RELAY_PUMP, RELAY_ON);
          isValveOpen = true;
          valveOpenTime = millis();
          valveDurationMs = (unsigned long)durationSec * 1000UL;
          currentCommandId = String(commandId);

          Serial.printf(">>> 💧 [TỪ XA ON] ĐÃ MỞ VAN (D26) & BƠM (D27) (%d giây | CMD: %s) <<<\n", durationSec, commandId);
          sendCommandAck(commandId, relayId, "SUCCESS");
          sendTelemetryData(true); // Gửi telemetry ngay lập tức phản ánh bơm/van BẬT
        } else {
          // Đóng cưỡng bức cả Van và Bơm
          beepBuzzer(40, 2); // 2 tiếng bíp rất ngắn xác nhận khóa van & bơm
          digitalWrite(PIN_RELAY_VALVE, RELAY_OFF);
          digitalWrite(PIN_RELAY_PUMP, RELAY_OFF);
          isValveOpen = false;
          valveOpenTime = 0;
          valveDurationMs = 0;
          lastAutoIrrigateTime = millis();
          hasCompletedAutoCycle = true;
          currentCommandId = "";

          Serial.printf(">>> 🛑 [TỪ XA OFF] ĐÃ KHÓA VAN & BƠM (CMD: %s) <<<\n", commandId);
          sendCommandAck(commandId, relayId, "SUCCESS");
          sendTelemetryData(true); // Gửi telemetry ngay lập tức phản ánh bơm/van TẮT
        }
      }
    }
  }
}

// Đồng bộ thời gian thực NTP
void syncNtpTime() {
  Serial.print("[NTP] Đang đồng bộ thời gian thực UTC");
  configTime(0, 0, "time.google.com", "time.cloudflare.com", "pool.ntp.org");
  time_t now = time(nullptr);
  int retry = 0;
  while (now < 1700000000 && retry < 30) {
    delay(300);
    Serial.print(".");
    now = time(nullptr);
    retry++;
  }
  Serial.println();

  if (now >= 1700000000) {
    struct tm timeinfo;
    gmtime_r(&now, &timeinfo);
    Serial.printf("[NTP] ✅ Đồng bộ giờ UTC thành công: %04d-%02d-%02d %02d:%02d:%02d UTC\n",
                  timeinfo.tm_year + 1900, timeinfo.tm_mon + 1, timeinfo.tm_mday,
                  timeinfo.tm_hour, timeinfo.tm_min, timeinfo.tm_sec);
  } else {
    Serial.println("[NTP] ⚠️ Chưa đồng bộ được giờ NTP. Backend sẽ tự động gán giờ nhận thực tế.");
  }
}

// ================= CẤU HÌNH NẠP FIRMWARE KHÔNG DÂY (ARDUINO OTA) =================
void setupOTA() {
  static bool otaInitialized = false;
  if (otaInitialized) return;

  ArduinoOTA.setHostname(DEVICE_ID);

  ArduinoOTA
    .onStart([]() {
      String type;
      if (ArduinoOTA.getCommand() == U_FLASH)
        type = "sketch";
      else // U_SPIFFS
        type = "filesystem";

      // AN TOÀN PHẦN CỨNG: CƯỠNG BỨC TẮT VAN, BƠM, ĐÈN TRƯỚC KHI BẮT ĐẦU NẠP
      digitalWrite(PIN_RELAY_VALVE, RELAY_OFF);
      digitalWrite(PIN_RELAY_PUMP, RELAY_OFF);
      digitalWrite(PIN_RELAY_LED, RELAY_OFF);
      digitalWrite(PIN_BUZZER, LOW);
      isValveOpen = false;
      isLedLightOn = false;

      Serial.println("\n-------------------------------------------------------------");
      Serial.println("⚡ [OTA] BẮT ĐẦU NẠP FIRMWARE QUA WI-FI (ARDUINO OTA)");
      Serial.println("🔒 [AN TOÀN] Đã cưỡng bức TẮT van, bơm, đèn trong suốt quá trình nạp!");
      Serial.println("-------------------------------------------------------------");
    })
    .onEnd([]() {
      Serial.println("\n✅ [OTA] NẠP FIRMWARE THÀNH CÔNG! ĐANG KHỞI ĐỘNG LẠI ESP32...");
    })
    .onProgress([](unsigned int progress, unsigned int total) {
      static unsigned int lastPct = 0;
      unsigned int pct = (progress / (total / 100));
      if (pct != lastPct && pct % 10 == 0) {
        Serial.printf("⚡ [OTA] Tiến trình nạp: %u%%\n", pct);
        lastPct = pct;
      }
    })
    .onError([](ota_error_t error) {
      Serial.printf("❌ [OTA] Lỗi [%u]: ", error);
      if (error == OTA_AUTH_ERROR) Serial.println("Xác thực thất bại");
      else if (error == OTA_BEGIN_ERROR) Serial.println("Khởi động nạp thất bại");
      else if (error == OTA_CONNECT_ERROR) Serial.println("Kết nối thất bại");
      else if (error == OTA_RECEIVE_ERROR) Serial.println("Nhận dữ liệu thất bại");
      else if (error == OTA_END_ERROR) Serial.println("Hoàn tất thất bại");
    });

  ArduinoOTA.begin();
  otaInitialized = true;
  Serial.printf("[OTA] ✅ Đã kích hoạt nạp Firmware không dây OTA (Host: %s, Port: 3232, IP: %s)\n",
                DEVICE_ID, WiFi.localIP().toString().c_str());
}

void setupWifi() {
  Serial.println("\n-------------------------------------------------------");
  Serial.print("[WiFi] Đang kết nối mạng WiFi: ");
  Serial.println(WIFI_SSID);

  WiFi.disconnect(true);
  delay(500);
  WiFi.mode(WIFI_STA);
  WiFi.begin(WIFI_SSID, WIFI_PASSWORD);

  int attempts = 0;
  while (WiFi.status() != WL_CONNECTED && attempts < 30) {
    delay(500);
    Serial.print(".");
    attempts++;
  }

  Serial.println();
  if (WiFi.status() == WL_CONNECTED) {
    Serial.print("[WiFi] ✅ ĐÃ KẾT NỐI WIFI THÀNH CÔNG! IP: ");
    Serial.println(WiFi.localIP());
    beepBuzzer(80, 1); // 1 tiếng bíp ngắn xác nhận WiFi thành công
    syncNtpTime();
    setupOTA();
  } else {
    Serial.println("[WiFi] ⚠️ Chưa kết nối được WiFi lúc khởi động. Sẽ tự động kết nối lại trong loop().");
  }
  Serial.println("-------------------------------------------------------\n");

  espClient.setCACert(ROOT_CA);
}

void handleNetworkConnection() {
  if (WiFi.status() != WL_CONNECTED) {
    unsigned long now = millis();
    if (now - lastWifiRetryTime >= WIFI_RETRY_INTERVAL_MS) {
      lastWifiRetryTime = now;
      Serial.println("[WiFi] ⚠️ Đang kết nối lại WiFi...");
      WiFi.reconnect();
      if (WiFi.status() == WL_CONNECTED) {
        setupOTA();
      }
    }
    return;
  }

  if (!client.connected()) {
    unsigned long now = millis();
    if (now - lastMqttRetryTime >= MQTT_RETRY_INTERVAL_MS) {
      lastMqttRetryTime = now;
      Serial.println("[MQTT-TLS] Đang kết nối lại tới EMQX Cloud...");
      String clientId = "ESP32Client-" + String(DEVICE_ID) + "-" + String(random(1000, 9999));

      if (client.connect(clientId.c_str(), MQTT_USER, MQTT_PASSWORD)) {
        Serial.println("[MQTT-TLS] ✅ KẾT NỐI LẠI EMQX CLOUD THÀNH CÔNG!");
        beepBuzzer(80, 2); // 2 tiếng bíp báo hiệu kết nối Broker sẵn sàng
        client.subscribe(commandTopic.c_str());
        client.subscribe(configTopic.c_str());
      } else {
        Serial.printf("[MQTT-TLS] ❌ Kết nối thất bại (state = %d)\n", client.state());
      }
    }
  }
}

void setup() {
  Serial.begin(115200);

  // 1. KHỞI TẠO RELAY (FAIL-SAFE TO OFF)
  pinMode(PIN_RELAY_VALVE, OUTPUT);
  digitalWrite(PIN_RELAY_VALVE, RELAY_OFF);

  pinMode(PIN_RELAY_PUMP, OUTPUT);
  digitalWrite(PIN_RELAY_PUMP, RELAY_OFF);

  pinMode(PIN_RELAY_LED, OUTPUT);
  digitalWrite(PIN_RELAY_LED, RELAY_OFF);

  // 2. KHỞI TẠO CÒI BÁO SFM-27
  pinMode(PIN_BUZZER, OUTPUT);
  digitalWrite(PIN_BUZZER, LOW);
  beepBuzzer(150, 1); // 1 tiếng bíp xác nhận khởi động phần cứng ESP32

  // 3. KHỞI TẠO CÔNG TẮC XOAY LA38
  pinMode(PIN_SW_MANUAL, INPUT_PULLUP);
  pinMode(PIN_SW_AUTO, INPUT_PULLUP);

  // 4. KHỞI TẠO CẢM BIẾN
  pinMode(PIN_SOIL_ANALOG, INPUT);

  Wire.begin(21, 22);

  if (!sht31.begin(0x44)) {
    Serial.println("[CẢNH BÁO] Không tìm thấy SHT3x tại địa chỉ 0x44! Kiểm tra chân D21, D22.");
  } else {
    Serial.println("[OK] Cảm biến SHT3x đã kết nối thành công!");
  }

  if (lightMeter.begin(BH1750::CONTINUOUS_HIGH_RES_MODE)) {
    isBh1750Ready = true;
    Serial.println("[OK] Cảm biến ánh sáng BH1750 đã kết nối thành công (0x23)!");
  } else {
    isBh1750Ready = false;
    Serial.println("[CẢNH BÁO] Không tìm thấy BH1750 tại địa chỉ 0x23! Sẽ dùng giá trị dự phòng.");
  }

  // Đọc cấu hình NVS Flash
  preferences.begin("irrigation", false);
  autoSoilDryThreshold   = preferences.getFloat("dry_th", 50.0);
  autoSoilWetThreshold   = preferences.getFloat("wet_th", 75.0);
  autoPumpTimeMs         = preferences.getULong("pump_time", 15000);
  autoCooldownMs         = preferences.getULong("cooldown", 60000);
  isAutoMode             = preferences.getBool("is_auto", true);
  autoLightLowThreshold  = preferences.getFloat("light_low_th", 200.0);
  autoLightHighThreshold = preferences.getFloat("light_high_th", 500.0);
  isAutoLightMode        = preferences.getBool("auto_light", true);
  preferences.end();

  Serial.println("\n=======================================================");
  Serial.println("🚀 IGMS TRẠM GIÁM SÁT SÂM NGỌC LINH - PHIÊN BẢN PHẦN CỨNG 2.0");
  Serial.println("📍 Thiết bị: " + String(DEVICE_ID) + " | Vườn " + String(GARDEN_ID));
  Serial.println("🎛️ Công tắc: LA38 3 vị trí (AUTO - OFF - MANUAL)");
  Serial.println("🔊 Còi báo : SFM-27 (D18) | Ánh sáng: BH1750 (0x23)");
  Serial.println("💡 Rơ-le   : Van D26 (R1) | Bơm D27 (R2) | Đèn LED D25 (R3)");
  Serial.println("📶 Nạp OTA : ArduinoOTA qua Wi-Fi (Port 3232)");
  Serial.println("=======================================================\n");

  setupWifi();
  client.setServer(MQTT_SERVER, MQTT_PORT);
  client.setBufferSize(512);
  client.setCallback(mqttCallback);
}

void loop() {
  // 0. Xử lý nạp Firmware không dây qua Wi-Fi (ArduinoOTA)
  ArduinoOTA.handle();

  // 1. Kiểm tra timer tự ngắt an toàn cho Van/Bơm và Đèn LED
  checkActuatorSafetyTimers();

  // 2. Quản lý mạng phi chặn
  handleNetworkConnection();
  if (client.connected()) {
    client.loop();
  }

  unsigned long now = millis();

  // =========================================================================
  // 3. XỬ LÝ TRẠNG THÁI CÔNG TẮC LA38 (ƯU TIÊN TUYỆT ĐỐI TẠI THỰC ĐỊA)
  // =========================================================================
  String currentMode = readStationSwitchMode();
  static String lastMode = readStationSwitchMode();
  if (currentMode != lastMode) {
    Serial.printf("\n🎛️ [CÔNG TẮC LA38] Chuyển vị trí: %s -> %s | Logic chân (D32=%d, D33=%d)\n",
                  lastMode.c_str(), currentMode.c_str(), digitalRead(PIN_SW_MANUAL), digitalRead(PIN_SW_AUTO));
    beepBuzzer(100, 1); // 1 tiếng bíp rõ (100ms) phản hồi xúc giác khi chuyển nấc công tắc
    lastMode = currentMode;
    sendTelemetryData(true); // Gửi telemetry ngay lập tức khi đổi nấc công tắc
  }

  // Đọc cảm biến độ ẩm đất qua bộ lọc ADC chống nhiễu
  float soilMoisture = readFilteredSoilMoisture();

  // Đọc cảm biến ánh sáng BH1750
  float currentLux = 0.0;
  if (isBh1750Ready) {
    currentLux = lightMeter.readLightLevel();
    if (!isfinite(currentLux) || currentLux < 0.0) currentLux = 0.0;
  } else {
    currentLux = 1800.0;
  }

  if (currentMode == "OFF") {
    // VỊ TRÍ OFF (GIỮA): KHÓA AN TOÀN TUYỆT ĐỐI (Ngắt Van, Bơm và Đèn LED)
    bool stateChanged = false;
    if (isValveOpen || digitalRead(PIN_RELAY_VALVE) == RELAY_ON || digitalRead(PIN_RELAY_PUMP) == RELAY_ON) {
      digitalWrite(PIN_RELAY_VALVE, RELAY_OFF);
      digitalWrite(PIN_RELAY_PUMP, RELAY_OFF);
      isValveOpen = false;
      stateChanged = true;
      Serial.println("🔒 [AN TOÀN - OFF] Khóa cưỡng bức Van & Bơm!");
    }
    if (isLedLightOn || digitalRead(PIN_RELAY_LED) == RELAY_ON) {
      digitalWrite(PIN_RELAY_LED, RELAY_OFF);
      isLedLightOn = false;
      ledDurationMs = 0;
      stateChanged = true;
      Serial.println("🔒 [AN TOÀN - OFF] Tắt cưỡng bức Đèn LED!");
    }
    if (stateChanged) {
      sendTelemetryData(true);
    }
  } 
  else if (currentMode == "MANUAL") {
    // VỊ TRÍ MANUAL (TRÁI): BẬT THỦ CÔNG TẠI CHỖ (Không cần Internet)
    bool stateChanged = false;
    if (!isValveOpen) {
      digitalWrite(PIN_RELAY_VALVE, RELAY_ON);
      digitalWrite(PIN_RELAY_PUMP, RELAY_ON);
      isValveOpen = true;
      stateChanged = true;
      Serial.println("🛠️ [THỦ CÔNG - MANUAL] Đã kích hoạt mở Van & Bơm tại trạm!");
    }
    if (!isLedLightOn) {
      digitalWrite(PIN_RELAY_LED, RELAY_ON);
      isLedLightOn = true;
      stateChanged = true;
      Serial.println("🛠️ [THỦ CÔNG - MANUAL] Đã kích hoạt bật Đèn LED tại trạm!");
    }
    if (stateChanged) {
      sendTelemetryData(true);
    }
  } 
  else if (currentMode == "AUTO") {
    // VỊ TRÍ AUTO (PHẢI): VẬN HÀNH TỰ ĐỘNG THEO CẢM BIẾN TẠI BIÊN & LỆNH CLOUD
    
    // --- 3.1 TỰ ĐỘNG HÓA TƯỚI NƯỚC (THEO ĐỘ ẨM ĐẤT) ---
    if (isAutoMode) {
      if (!isValveOpen) {
        if (soilMoisture < autoSoilDryThreshold) {
          if (!hasCompletedAutoCycle || (now - lastAutoIrrigateTime >= autoCooldownMs)) {
            beepBuzzer(100, 1);
            digitalWrite(PIN_RELAY_VALVE, RELAY_ON);
            digitalWrite(PIN_RELAY_PUMP, RELAY_ON);
            isValveOpen = true;
            valveOpenTime = now;
            valveDurationMs = autoPumpTimeMs;
            currentCommandId = "AUTO-" + String(now);

            Serial.printf(">>> 🤖 [TỰ ĐỘNG EDGE] Đất khô (%.1f%% < %.1f%%). TỰ ĐỘNG BẬT TƯỚI (%lu giây) <<<\n",
                          soilMoisture, autoSoilDryThreshold, autoPumpTimeMs / 1000UL);

            if (client.connected()) {
              sendCommandAck(currentCommandId.c_str(), 1, "SUCCESS");
            }
            sendTelemetryData(true); // Gửi telemetry ngay lập tức phản ánh đang tưới
          } else {
            // Đất khô nhưng đang trong thời gian nghỉ ngấm đất an toàn
            static unsigned long lastCooldownLog = 0;
            if (now - lastCooldownLog >= 5000) {
              lastCooldownLog = now;
              unsigned long waitSec = (autoCooldownMs - (now - lastAutoIrrigateTime)) / 1000UL;
              Serial.printf("⏳ [CHỜ NGẤM ĐẤT] Đất khô (%.1f%% < %.1f%%) nhưng đang trong thời gian nghỉ ngấm (còn %lu giây nữa mới tưới tiếp)...\n",
                            soilMoisture, autoSoilDryThreshold, waitSec);
            }
          }
        }
      } else {
        // Chỉ dừng theo ngưỡng ướt nếu đã tưới ít nhất 3 giây (tránh xung nhiễu lúc rơ-le vừa đóng)
        if (soilMoisture >= autoSoilWetThreshold && (now - valveOpenTime >= 3000)) {
          digitalWrite(PIN_RELAY_VALVE, RELAY_OFF);
          digitalWrite(PIN_RELAY_PUMP, RELAY_OFF);
          isValveOpen = false;
          valveDurationMs = 0;
          lastAutoIrrigateTime = now;
          hasCompletedAutoCycle = true;

          Serial.printf(">>> 🛑 [TỰ ĐỘNG DỪNG] Đất đã đủ ẩm (%.1f%% >= %.1f%%). KHÓA VAN BẢO VỆ RỄ! <<<\n",
                        soilMoisture, autoSoilWetThreshold);

          if (client.connected() && currentCommandId.length() > 0) {
            sendCommandAck(currentCommandId.c_str(), 1, "COMPLETED");
            currentCommandId = "";
          }
          sendTelemetryData(true); // Gửi telemetry ngay lập tức phản ánh đã khóa van
        }
      }
    }

    // --- 3.2 TỰ ĐỘNG HÓA CHIẾU SÁNG (THEO CƯỜNG ĐỘ ÁNH SÁNG BH1750 LUX) ---
    if (isAutoLightMode && ledDurationMs == 0) {
      if (!isLedLightOn) {
        // Trời tối hoặc thiếu sáng dưới ngưỡng -> Tự động bật đèn bù quang hợp
        if (currentLux < autoLightLowThreshold) {
          beepBuzzer(60, 1);
          digitalWrite(PIN_RELAY_LED, RELAY_ON);
          isLedLightOn = true;
          Serial.printf(">>> 💡 [TỰ ĐỘNG EDGE] Ánh sáng yếu (%.1f Lux < %.1f Lux). TỰ ĐỘNG BẬT ĐÈN BÙ SÁNG! <<<\n",
                        currentLux, autoLightLowThreshold);
          sendTelemetryData(true);
        }
      } else {
        // Trời sáng rõ trên ngưỡng -> Tự động ngắt đèn để tiết kiệm năng lượng
        if (currentLux >= autoLightHighThreshold) {
          beepBuzzer(40, 1);
          digitalWrite(PIN_RELAY_LED, RELAY_OFF);
          isLedLightOn = false;
          Serial.printf(">>> 💡 [TỰ ĐỘNG TẮT] Ánh sáng đã đủ (%.1f Lux >= %.1f Lux). TẮT ĐÈN TIẾT KIỆM ĐIỆN! <<<\n",
                        currentLux, autoLightHighThreshold);
          sendTelemetryData(true);
        }
      }
    }
  }

  // ================= 4. GỬI TELEMETRY ĐỊNH KỲ 5 GIÂY LÊN CLOUD =================
  sendTelemetryData(false);
}
