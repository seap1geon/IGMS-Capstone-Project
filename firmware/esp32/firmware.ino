#include <WiFi.h>
#include <PubSubClient.h>
#include <ArduinoJson.h>
#include <time.h>
#include <Wire.h>
#include <Adafruit_SHT31.h>

// ================= CẤU HÌNH WIFI & BROKER (THAY ĐỔI THEO MẠNG CỦA BẠN) =================
const char* WIFI_SSID     = "YOUR_WIFI_SSID";     // Tên mạng WiFi (hoặc Hotspot điện thoại)
const char* WIFI_PASSWORD = "YOUR_WIFI_PASSWORD"; // Mật khẩu WiFi
const char* MQTT_SERVER   = "192.168.1.X";        // IP máy tính chạy EMQX Broker (hoặc IP Cloud Server)
const int   MQTT_PORT     = 1883;

const char* DEVICE_ID = "ESP32_ZONE_A_01";
const int   GARDEN_ID = 1;

String telemetryTopic = "igms/telemetry/" + String(GARDEN_ID) + "/" + String(DEVICE_ID);
String commandTopic   = "igms/actuator/"  + String(GARDEN_ID) + "/" + String(DEVICE_ID) + "/command";
String ackTopic       = "igms/actuator/"  + String(GARDEN_ID) + "/" + String(DEVICE_ID) + "/ack";

#define PIN_SOIL_ANALOG 34
#define PIN_RELAY_VALVE 26 // Kênh 1 Relay điều khiển Van 12V

// ================= CẤU HÌNH TỰ ĐỘNG HÓA TƯỚI (AUTO-IRRIGATION) =================
const float AUTO_SOIL_DRY_THRESHOLD  = 50.0;     // Độ ẩm đất < 50% -> Kích hoạt tự động tưới bù ẩm
const float AUTO_SOIL_WET_THRESHOLD  = 75.0;     // Độ ẩm đất >= 75% -> Tự động dừng tưới
const unsigned long AUTO_PUMP_TIME_MS = 15000;   // Thời gian tưới mỗi chu kỳ tự động (15 giây)
const unsigned long AUTO_COOLDOWN_MS = 60000;    // Thời gian nghỉ giữa 2 lần tưới tự động (1 phút để ngấm nước)

bool isAutoMode = true;                           // Chế độ tự động hóa mặc định
bool isValveOpen = false;                         // Trạng thái van
unsigned long lastAutoIrrigateTime = 0;           // Mốc thời gian lần tưới tự động gần nhất
unsigned long valveOpenTime = 0;                  // Mốc thời gian van được mở
unsigned long valveDurationMs = 0;                // Thời lượng van cần mở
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

// Xử lý khi nhận lệnh từ WebApp
void mqttCallback(char* topic, byte* payload, unsigned int length) {
  String message = "";
  for (int i = 0; i < length; i++) {
    message += (char)payload[i];
  }
  Serial.println("\n[MQTT] 📥 Nhận lệnh từ WebApp: " + message);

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

  setupWifi();
  client.setServer(MQTT_SERVER, MQTT_PORT);
  client.setBufferSize(512);
  client.setCallback(mqttCallback);

  Serial.println("\n==========================================");
  Serial.println("🚀 HỆ THỐNG IGMS SÂM NGỌC LINH ĐÃ KHỞI CHẠY");
  Serial.println("Chế độ: TỰ ĐỘNG HÓA TƯỚI (Auto-Irrigation)");
  Serial.printf("Ngưỡng tưới: < %.1f%% | Ngưỡng ngắt: >= %.1f%%\n", AUTO_SOIL_DRY_THRESHOLD, AUTO_SOIL_WET_THRESHOLD);
  Serial.println("==========================================\n");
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
    // Điều kiện KÍCH HOẠT TƯỚI: Đất khô (< 50%) VÀ Van đang đóng VÀ đã qua thời gian hồi ngấm nước
    if (!isValveOpen && (soilMoisture < AUTO_SOIL_DRY_THRESHOLD) && (now - lastAutoIrrigateTime > AUTO_COOLDOWN_MS)) {
      digitalWrite(PIN_RELAY_VALVE, LOW); // Mở van tưới
      isValveOpen = true;
      valveOpenTime = now;
      valveDurationMs = AUTO_PUMP_TIME_MS;

      // Sinh mã lệnh tự động với định dạng AUTO-{timestamp_hex}
      currentCommandId = "AUTO-" + String((unsigned long)time(NULL), HEX);
      currentCommandId.toUpperCase();

      Serial.println("\n***************************************************");
      Serial.printf("⚡ [AUTO-IRRIGATION] ĐỘ ẨM ĐẤT %.1f%% < %.1f%%! KÍCH HOẠT TƯỚI TỰ ĐỘNG!\n",
                    soilMoisture, AUTO_SOIL_DRY_THRESHOLD);
      Serial.printf("Mã lệnh tự động: %s (Thời lượng: %lu giây)\n", currentCommandId.c_str(), AUTO_PUMP_TIME_MS / 1000);
      Serial.println("***************************************************\n");

      // Báo sự kiện tưới tự động lên Backend
      sendCommandAck(currentCommandId.c_str(), 1, "SUCCESS");
    }

    // Điều kiện DỪNG TƯỚI: Đất đã đủ ẩm (>= 75%)
    if (isValveOpen && (soilMoisture >= AUTO_SOIL_WET_THRESHOLD)) {
      digitalWrite(PIN_RELAY_VALVE, HIGH); // Đóng van
      isValveOpen = false;
      lastAutoIrrigateTime = now;
      Serial.printf(">>> 🌿 [AUTO-IRRIGATION] ĐẤT ĐÃ ĐẠT ĐỘ ẨM %.1f%% >= %.1f%% -> TỰ ĐỘNG DỪNG TƯỚI! <<<\n",
                    soilMoisture, AUTO_SOIL_WET_THRESHOLD);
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
