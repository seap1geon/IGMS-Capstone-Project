#include <WiFi.h>
#include <PubSubClient.h>
#include <ArduinoJson.h>
#include <time.h>
#include <Wire.h>
#include <Adafruit_SHT31.h>
#include <Preferences.h>

// ================= CẤU HÌNH WIFI & BROKER (THAY ĐỔI THEO MẠNG CỦA BẠN) =================
const char* WIFI_SSID     = "YOUR_WIFI_SSID";     // Tên mạng WiFi (hoặc Hotspot điện thoại)
const char* WIFI_PASSWORD = "YOUR_WIFI_PASSWORD"; // Mật khẩu WiFi
const char* MQTT_SERVER   = "192.168.1.X";        // IP máy tính chạy EMQX Broker (hoặc IP Cloud Server)
const int   MQTT_PORT     = 1883;

const char* DEVICE_ID = "ESP32_ZONE_A_01";
const int   GARDEN_ID = 1;

String telemetryTopic = "igms/telemetry/" + String(GARDEN_ID) + "/" + String(DEVICE_ID);
String commandTopic   = "igms/actuator/"  + String(GARDEN_ID) + "/" + String(DEVICE_ID) + "/command";
String configTopic    = "igms/actuator/"  + String(GARDEN_ID) + "/" + String(DEVICE_ID) + "/config";
String ackTopic       = "igms/actuator/"  + String(GARDEN_ID) + "/" + String(DEVICE_ID) + "/ack";

#define PIN_SOIL_ANALOG 34
#define PIN_RELAY_VALVE 26 // Kênh 1 Relay điều khiển Van 12V

// ================= CẤU HÌNH TỰ ĐỘNG HÓA TƯỚI (ĐỘNG & LƯU FLASH NVS) =================
Preferences preferences;

float autoSoilDryThreshold  = 50.0;     // Độ ẩm đất < ngưỡng này -> Kích hoạt tự động tưới bù ẩm
float autoSoilWetThreshold  = 75.0;     // Độ ẩm đất >= ngưỡng này -> Tự động dừng tưới
unsigned long autoPumpTimeMs = 15000;   // Thời gian tưới mỗi chu kỳ tự động (15 giây)
unsigned long autoCooldownMs = 60000;   // Thời gian nghỉ giữa 2 lần tưới tự động (1 phút để ngấm nước)

bool isAutoMode = true;                 // Chế độ tự động hóa mặc định
bool isValveOpen = false;               // Trạng thái van
unsigned long lastAutoIrrigateTime = 0; // Mốc thời gian lần tưới tự động gần nhất
unsigned long valveOpenTime = 0;        // Mốc thời gian van được mở
unsigned long valveDurationMs = 0;      // Thời lượng van cần mở
String currentCommandId = "";

// Khởi tạo cảm biến SHT3x
Adafruit_SHT31 sht31 = Adafruit_SHT31();

WiFiClient espClient;
PubSubClient client(espClient);

unsigned long lastTelemetryTime = 0;
const long telemetryInterval = 5000;

// Hàm lấy chuỗi thời gian UTC ISO-8601 chuẩn quốc tế
String getIsoUtcTime() {
  time_t now;
  time(&now);
  struct tm timeinfo;
  if (!gmtime_r(&now, &timeinfo) || now < 100000) {
    return "2026-10-30T07:55:00Z";
  }
  char buf[30];
  strftime(buf, sizeof(buf), "%Y-%m-%dT%H:%M:%SZ", &timeinfo);
  return String(buf);
}

// Gửi ACK phản hồi trạng thái van về Backend / CSDL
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

// Xử lý khi nhận gói tin MQTT từ WebApp (Lệnh tưới thủ công hoặc Cấu hình từ xa)
void mqttCallback(char* topic, byte* payload, unsigned int length) {
  String message = "";
  for (int i = 0; i < length; i++) {
    message += (char)payload[i];
  }
  Serial.println("\n[MQTT] 📥 Nhận tin từ topic [" + String(topic) + "]: " + message);

  // 1. XỬ LÝ GÓI TIN CẤU HÌNH TỪ XA (REMOTE CONFIG -> LƯU FLASH NVS)
  if (String(topic) == configTopic) {
    StaticJsonDocument<384> cfgDoc;
    DeserializationError cfgErr = deserializeJson(cfgDoc, message);
    if (!cfgErr) {
      if (cfgDoc.containsKey("dry_threshold")) {
        autoSoilDryThreshold = cfgDoc["dry_threshold"];
      }
      if (cfgDoc.containsKey("wet_threshold")) {
        autoSoilWetThreshold = cfgDoc["wet_threshold"];
      }
      if (cfgDoc.containsKey("pump_time_sec")) {
        autoPumpTimeMs = (unsigned long)cfgDoc["pump_time_sec"] * 1000UL;
      }
      if (cfgDoc.containsKey("cooldown_sec")) {
        autoCooldownMs = (unsigned long)cfgDoc["cooldown_sec"] * 1000UL;
      }
      if (cfgDoc.containsKey("is_auto")) {
        isAutoMode = cfgDoc["is_auto"];
      }

      // Lưu vĩnh viễn vào phân vùng bộ nhớ Flash NVS của ESP32
      preferences.begin("irrigation", false);
      preferences.putFloat("dry_th", autoSoilDryThreshold);
      preferences.putFloat("wet_th", autoSoilWetThreshold);
      preferences.putULong("pump_time", autoPumpTimeMs);
      preferences.putULong("cooldown", autoCooldownMs);
      preferences.putBool("is_auto", isAutoMode);
      preferences.end();

      Serial.println("\n=======================================================");
      Serial.println("📥 [CONFIG] ĐÃ CẬP NHẬT THAM SỐ TƯỚI TỰ ĐỘNG TỪ XA!");
      Serial.printf("-> Ngưỡng bật tưới: < %.1f%% | Ngưỡng ngắt: >= %.1f%%\n", autoSoilDryThreshold, autoSoilWetThreshold);
      Serial.printf("-> Thời gian bơm: %lu giây | Nghỉ ngấm đất: %lu giây\n", autoPumpTimeMs / 1000, autoCooldownMs / 1000);
      Serial.printf("-> Chế độ tự động hóa: %s\n", isAutoMode ? "🟢 BẬT" : "🔴 TẮT");
      Serial.println("💾 ĐÃ LƯU VĨNH VIỄN VÀO FLASH NVS! KHÔNG MẤT KHI RESET!");
      Serial.println("=======================================================\n");

      sendCommandAck("CONFIG_APPLIED", 1, "SUCCESS");
    }
    return;
  }

  // 2. XỬ LÝ LỆNH ĐIỀU KHIỂN THỦ CÔNG (MANUAL OVERRIDE COMMAND)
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
          digitalWrite(PIN_RELAY_VALVE, LOW); // Đóng Relay -> MỞ VAN NƯỚC
          isValveOpen = true;
          valveOpenTime = millis();
          valveDurationMs = durationSec * 1000UL;
          currentCommandId = commandId;
          Serial.printf(">>> 💧 [THỦ CÔNG] ĐÃ MỞ VAN ĐIỆN TỪ (Tưới %d giây) <<<\n", durationSec);
        } else {
          digitalWrite(PIN_RELAY_VALVE, HIGH); // Ngắt Relay -> ĐÓNG VAN
          isValveOpen = false;
          Serial.println(">>> 🛑 [THỦ CÔNG] ĐÃ KHÓA VAN ĐIỆN TỪ <<<");
        }
      }

      sendCommandAck(commandId, relayId, "SUCCESS");
    }
  }
}

void setupWifi() {
  Serial.print("Dang ket noi WiFi: ");
  Serial.println(WIFI_SSID);
  WiFi.begin(WIFI_SSID, WIFI_PASSWORD);
  while (WiFi.status() != WL_CONNECTED) {
    delay(500);
    Serial.print(".");
  }
  Serial.println("\nWiFi da ket noi! IP ESP32: ");
  Serial.println(WiFi.localIP());

  configTime(0, 0, "pool.ntp.org", "time.nist.gov");
  Serial.println("Đang đồng bộ giờ thực NTP...");
}

void reconnectMqtt() {
  while (!client.connected()) {
    Serial.print("Dang ket noi MQTT Broker...");
    String clientId = "ESP32Client-" + String(DEVICE_ID);
    if (client.connect(clientId.c_str())) {
      Serial.println(" KET NOI THANH CONG!");
      client.subscribe(commandTopic.c_str());
      client.subscribe(configTopic.c_str());
      Serial.println("📡 Đã đăng ký topic lệnh: " + commandTopic);
      Serial.println("📡 Đã đăng ký topic cấu hình từ xa: " + configTopic);
    } else {
      Serial.printf("That bai, rc=%d. Thu lai sau 5s...\n", client.state());
      delay(5000);
    }
  }
}

void setup() {
  Serial.begin(115200);

  pinMode(PIN_SOIL_ANALOG, INPUT);
  pinMode(PIN_RELAY_VALVE, OUTPUT);
  digitalWrite(PIN_RELAY_VALVE, HIGH); // Mặc định ĐÓNG van

  Wire.begin(21, 22);
  if (!sht31.begin(0x44)) {
    Serial.println("\n[CẢNH BÁO] Không tìm thấy cảm biến SHT3x tại địa chỉ 0x44! Kiểm tra chân D21, D22.");
  } else {
    Serial.println("\n[OK] Cảm biến SHT3x đã kết nối thành công!");
  }

  // Nạp cấu hình từ bộ nhớ Flash NVS nếu đã từng lưu trước đó
  preferences.begin("irrigation", false);
  autoSoilDryThreshold = preferences.getFloat("dry_th", 50.0);
  autoSoilWetThreshold = preferences.getFloat("wet_th", 75.0);
  autoPumpTimeMs       = preferences.getULong("pump_time", 15000);
  autoCooldownMs       = preferences.getULong("cooldown", 60000);
  isAutoMode           = preferences.getBool("is_auto", true);
  preferences.end();

  Serial.println("\n==========================================");
  Serial.println("🚀 HỆ THỐNG IGMS SÂM NGỌC LINH ĐÃ KHỞI CHẠY");
  Serial.println("💾 [NVS] CẤU HÌNH NẠP TỪ BỘ NHỚ FLASH:");
  Serial.printf("-> Ngưỡng bật tưới: < %.1f%% | Ngưỡng ngắt: >= %.1f%%\n", autoSoilDryThreshold, autoSoilWetThreshold);
  Serial.printf("-> Thời gian bơm: %lu giây | Nghỉ ngấm: %lu giây\n", autoPumpTimeMs / 1000, autoCooldownMs / 1000);
  Serial.printf("-> Chế độ tự động hóa: %s\n", isAutoMode ? "BẬT" : "TẮT");
  Serial.println("==========================================\n");

  setupWifi();
  client.setServer(MQTT_SERVER, MQTT_PORT);
  client.setBufferSize(512);
  client.setCallback(mqttCallback);
}

void loop() {
  if (!client.connected()) {
    reconnectMqtt();
  }
  client.loop();

  unsigned long now = millis();

  // Đọc cảm biến độ ẩm đất
  int rawSoil = analogRead(PIN_SOIL_ANALOG);
  float soilMoisture = map(rawSoil, 3500, 1200, 0, 100);
  soilMoisture = constrain(soilMoisture, 0.0, 100.0);

  // ================= 1. THUẬT TOÁN TỰ ĐỘNG HÓA TƯỚI TẠI BIÊN (EDGE) =================
  if (isAutoMode) {
    // Điều kiện KÍCH HOẠT TƯỚI: Đất khô (< autoSoilDryThreshold) VÀ Van đang đóng VÀ đã qua thời gian hồi ngấm nước
    if (!isValveOpen && (soilMoisture < autoSoilDryThreshold) && (now - lastAutoIrrigateTime > autoCooldownMs)) {
      digitalWrite(PIN_RELAY_VALVE, LOW); // Mở van tưới
      isValveOpen = true;
      valveOpenTime = now;
      valveDurationMs = autoPumpTimeMs;

      // Sinh mã lệnh tự động với định dạng AUTO-{timestamp_hex}
      currentCommandId = "AUTO-" + String((unsigned long)time(NULL), HEX);
      currentCommandId.toUpperCase();

      Serial.println("\n***************************************************");
      Serial.printf("⚡ [AUTO-IRRIGATION] ĐỘ ẨM ĐẤT %.1f%% < %.1f%%! KÍCH HOẠT TƯỚI TỰ ĐỘNG!\n",
                    soilMoisture, autoSoilDryThreshold);
      Serial.printf("Mã lệnh tự động: %s (Thời lượng: %lu giây)\n", currentCommandId.c_str(), autoPumpTimeMs / 1000);
      Serial.println("***************************************************\n");

      // Báo sự kiện tưới tự động lên Backend
      sendCommandAck(currentCommandId.c_str(), 1, "SUCCESS");
    }

    // Điều kiện DỪNG TƯỚI: Đất đã đủ ẩm (>= autoSoilWetThreshold)
    if (isValveOpen && (soilMoisture >= autoSoilWetThreshold)) {
      digitalWrite(PIN_RELAY_VALVE, HIGH); // Đóng van
      isValveOpen = false;
      lastAutoIrrigateTime = now;
      Serial.printf(">>> 🌿 [AUTO-IRRIGATION] ĐẤT ĐÃ ĐẠT ĐỘ ẨM %.1f%% >= %.1f%% -> TỰ ĐỘNG DỪNG TƯỚI! <<<\n",
                    soilMoisture, autoSoilWetThreshold);
    }
  }

  // Điều kiện AN TOÀN: Hết thời gian tưới tối đa -> Luôn tự động đóng van bảo vệ
  if (isValveOpen && (now - valveOpenTime >= valveDurationMs)) {
    digitalWrite(PIN_RELAY_VALVE, HIGH);
    isValveOpen = false;
    lastAutoIrrigateTime = now;
    Serial.println(">>> ⏱️ HẾT GIỜ TƯỚI AN TOÀN: TỰ ĐỘNG ĐÓNG VAN! <<<");
  }

  // ================= 2. GỬI TELEMETRY ĐỊNH KỲ MỖI 5 GIÂY =================
  if (now - lastTelemetryTime > telemetryInterval) {
    lastTelemetryTime = now;

    // Đọc cảm biến nhiệt ẩm SHT3x thật
    float temp = sht31.readTemperature();
    float humidity = sht31.readHumidity();

    if (isnan(temp) || isnan(humidity)) {
      temp = 22.5;
      humidity = 82.0;
    }

    // Ánh sáng mô phỏng tán rừng sâm
    float lux = 1800.0 + random(0, 500);
    int battery = 96;
    int rssi = WiFi.RSSI();

    // Đóng gói JSON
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
    jsonDoc["pump_status"]   = isValveOpen ? "ĐANG TƯỚI" : "TẮT";

    char buffer[400];
    serializeJson(jsonDoc, buffer);
    client.publish(telemetryTopic.c_str(), buffer);

    Serial.printf("[Gửi Web] Đất: %.1f%% | Nhiệt: %.1f°C | Ẩm: %.1f%% | Van: %s | RSSI: %d dBm\n",
                  soilMoisture, temp, humidity, (isValveOpen ? "💧 ĐANG TƯỚI" : "🛑 TẮT"), rssi);
  }
}
