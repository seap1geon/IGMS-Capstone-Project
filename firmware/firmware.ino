#include <WiFi.h>
#include <WiFiClientSecure.h>
#include <PubSubClient.h>
#include <ArduinoJson.h>
#include <time.h>
#include <Wire.h>
#include <Adafruit_SHT31.h>
#include <BH1750.h>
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

// ================= CHÂN ĐIỀU KHIỂN PHẦN CỨNG =================
#define PIN_SOIL_ANALOG 34 // Cảm biến độ ẩm đất (ADC1)
#define PIN_RELAY_VALVE 26 // Kênh 1 Relay: Van điện từ 12V (IN1)
#define PIN_RELAY_PUMP  27 // Kênh 2 Relay: Động cơ bơm 12V (IN2)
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
unsigned long lastAutoIrrigateTime = 0; 
unsigned long valveOpenTime = 0;        // Mốc millis khi van bắt đầu mở
unsigned long valveDurationMs = 0;      // Thời lượng van được phép mở (ms)
String currentCommandId = "";           // CommandId của lệnh đang thực thi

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

// Lấy chuỗi thời gian UTC ISO-8601 chuẩn quốc tế (Mục 7)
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

// ================= TỰ ĐỘNG NGẮT VAN ĐÚNG THỜI LƯỢNG (FAIL-SAFE TIMER) =================
void checkValveSafetyTimer() {
  String currentMode = readStationSwitchMode();
  // Ở chế độ MANUAL tại chỗ do người trực xoay giữ, không áp dụng timer ngắt tự động Cloud
  if (currentMode == "MANUAL") return;

  if (isValveOpen) {
    unsigned long now = millis();
    if (now - valveOpenTime >= valveDurationMs) {
      // ĐÓNG CẢ VAN VÀ BƠM NGAY LẬP TỨC
      digitalWrite(PIN_RELAY_VALVE, RELAY_OFF);
      digitalWrite(PIN_RELAY_PUMP, RELAY_OFF);
      isValveOpen = false;

      unsigned long ranSec = (now - valveOpenTime) / 1000UL;
      Serial.println("\n-------------------------------------------------------------");
      Serial.printf(">>> ⏰ [TỰ ĐỘNG NGẮT] Đã tưới xong %lu giây. ĐÃ KHÓA VAN & BƠM AN TOÀN! <<<\n", ranSec);
      Serial.println("-------------------------------------------------------------\n");

      if (client.connected() && currentCommandId.length() > 0) {
        sendCommandAck(currentCommandId.c_str(), 1, "COMPLETED");
        currentCommandId = "";
      }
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

  // 2. Lệnh điều khiển từ xa (Chỉ thực thi khi công tắc thực địa ở vị trí AUTO)
  if (String(topic) == commandTopic) {
    StaticJsonDocument<256> doc;
    DeserializationError error = deserializeJson(doc, message);
    if (error) return;

    const char* commandId = doc["command_id"];
    int relayId = doc["relay_id"] | 1;
    const char* action = doc["action"];
    int durationSec = doc["duration_sec"] | 10;

    String currentMode = readStationSwitchMode();
    if (currentMode == "OFF") {
      Serial.println("\n-------------------------------------------------------------");
      Serial.println("🛑 [TỪ CHỐI LỆNH TỪ XA] Công tắc thực địa đang ở vị trí KHÓA BẢO TRÌ (OFF)!");
      Serial.println("👉 Hãy xoay công tắc LA38 sang vị trí AUTO (bên phải), hoặc nối chân D33 với GND để cho phép tưới!");
      Serial.println("-------------------------------------------------------------\n");
      beepBuzzer(50, 3); // 3 tiếng bíp ngắn báo hiệu lệnh bị chặn bởi công tắc an toàn
      sendCommandAck(commandId, relayId, "FAILED");
      return;
    }

    // Kiểm tra lệnh trùng lặp
    if (isCommandDuplicate(commandId)) {
      Serial.printf("⚠️ [BỎ QUA LỆNH TRÙNG] CommandId: %s đã được thực thi trước đó.\n", commandId);
      sendCommandAck(commandId, relayId, "SUCCESS");
      return;
    }
    saveHandledCommand(commandId);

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
    } else {
      // Đóng cưỡng bức cả Van và Bơm
      digitalWrite(PIN_RELAY_VALVE, RELAY_OFF);
      digitalWrite(PIN_RELAY_PUMP, RELAY_OFF);
      isValveOpen = false;
      valveOpenTime = 0;
      valveDurationMs = 0;
      currentCommandId = "";

      Serial.printf(">>> 🛑 [TỪ XA OFF] ĐÃ KHÓA VAN & BƠM (CMD: %s) <<<\n", commandId);
      sendCommandAck(commandId, relayId, "SUCCESS");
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
    syncNtpTime();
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
  autoSoilDryThreshold = preferences.getFloat("dry_th", 50.0);
  autoSoilWetThreshold = preferences.getFloat("wet_th", 75.0);
  autoPumpTimeMs       = preferences.getULong("pump_time", 15000);
  autoCooldownMs       = preferences.getULong("cooldown", 60000);
  isAutoMode           = preferences.getBool("is_auto", true);
  preferences.end();

  Serial.println("\n=======================================================");
  Serial.println("🚀 IGMS TRẠM GIÁM SÁT SÂM NGỌC LINH - PHIÊN BẢN PHẦN CỨNG 2.0");
  Serial.println("📍 Thiết bị: " + String(DEVICE_ID) + " | Vườn " + String(GARDEN_ID));
  Serial.println("🎛️ Công tắc: LA38 3 vị trí (AUTO - OFF - MANUAL)");
  Serial.println("🔊 Còi báo : SFM-27 (D18) | Ánh sáng: BH1750 (0x23)");
  Serial.println("=======================================================\n");

  setupWifi();
  client.setServer(MQTT_SERVER, MQTT_PORT);
  client.setBufferSize(512);
  client.setCallback(mqttCallback);
}

void loop() {
  // 1. Kiểm tra timer tự ngắt an toàn
  checkValveSafetyTimer();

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
  static String lastMode = "";
  if (currentMode != lastMode) {
    Serial.printf("\n🎛️ [CÔNG TẮC LA38] Chuyển vị trí: %s -> %s\n", lastMode.c_str(), currentMode.c_str());
    beepBuzzer(80, 1); // Bíp nhẹ phản hồi xúc giác
    lastMode = currentMode;
  }

  // Đọc cảm biến độ ẩm đất
  int rawSoil = analogRead(PIN_SOIL_ANALOG);
  float soilMoisture = map(rawSoil, 3500, 1200, 0, 100);
  soilMoisture = constrain(soilMoisture, 0.0, 100.0);

  if (currentMode == "OFF") {
    // VỊ TRÍ OFF (GIỮA): KHÓA AN TOÀN TUYỆT ĐỐI
    if (isValveOpen || digitalRead(PIN_RELAY_VALVE) == RELAY_ON || digitalRead(PIN_RELAY_PUMP) == RELAY_ON) {
      digitalWrite(PIN_RELAY_VALVE, RELAY_OFF);
      digitalWrite(PIN_RELAY_PUMP, RELAY_OFF);
      isValveOpen = false;
      Serial.println("🔒 [AN TOÀN - OFF] Khóa cưỡng bức Van & Bơm!");
    }
  } 
  else if (currentMode == "MANUAL") {
    // VỊ TRÍ MANUAL (TRÁI): BẬT THỦ CÔNG TẠI CHỖ (Không cần Internet)
    if (!isValveOpen) {
      digitalWrite(PIN_RELAY_VALVE, RELAY_ON);
      digitalWrite(PIN_RELAY_PUMP, RELAY_ON);
      isValveOpen = true;
      Serial.println("🛠️ [THỦ CÔNG - MANUAL] Đã kích hoạt mở Van & Bơm tại trạm!");
    }
  } 
  else if (currentMode == "AUTO") {
    // VỊ TRÍ AUTO (PHẢI): VẬN HÀNH TỰ ĐỘNG THEO CẢM BIẾN TẠI BIÊN & LỆNH CLOUD
    if (isAutoMode) {
      if (!isValveOpen) {
        if (soilMoisture < autoSoilDryThreshold && (now - lastAutoIrrigateTime >= autoCooldownMs)) {
          beepBuzzer(100, 1);
          digitalWrite(PIN_RELAY_VALVE, RELAY_ON);
          digitalWrite(PIN_RELAY_PUMP, RELAY_ON);
          isValveOpen = true;
          valveOpenTime = now;
          valveDurationMs = autoPumpTimeMs;
          lastAutoIrrigateTime = now;
          currentCommandId = "AUTO-" + String(now);

          Serial.printf(">>> 🤖 [TỰ ĐỘNG EDGE] Đất khô (%.1f%% < %.1f%%). TỰ ĐỘNG BẬT TƯỚI (%lu giây) <<<\n",
                        soilMoisture, autoSoilDryThreshold, autoPumpTimeMs / 1000UL);

          if (client.connected()) {
            sendCommandAck(currentCommandId.c_str(), 1, "SUCCESS");
          }
        }
      } else {
        if (soilMoisture >= autoSoilWetThreshold) {
          digitalWrite(PIN_RELAY_VALVE, RELAY_OFF);
          digitalWrite(PIN_RELAY_PUMP, RELAY_OFF);
          isValveOpen = false;

          Serial.printf(">>> 🛑 [TỰ ĐỘNG DỪNG] Đất đã đủ ẩm (%.1f%% >= %.1f%%). KHÓA VAN BẢO VỆ RỄ! <<<\n",
                        soilMoisture, autoSoilWetThreshold);

          if (client.connected() && currentCommandId.length() > 0) {
            sendCommandAck(currentCommandId.c_str(), 1, "COMPLETED");
            currentCommandId = "";
          }
        }
      }
    }
  }

  // ================= 4. GỬI TELEMETRY ĐỊNH KỲ 5 GIÂY LÊN CLOUD =================
  if (now - lastTelemetryTime > telemetryInterval) {
    lastTelemetryTime = now;

    // Đọc cảm biến SHT31
    float temp = sht31.readTemperature();
    float humidity = sht31.readHumidity();
    const bool temperatureMeasured = isfinite(temp) && temp >= -80.0 && temp <= 80.0;
    const bool humidityMeasured = isfinite(humidity) && humidity >= 0.0 && humidity <= 100.0;
    if (!temperatureMeasured) temp = 22.5;
    if (!humidityMeasured) humidity = 82.0;

    // Đọc cảm biến ánh sáng BH1750
    float lux = 0.0;
    if (isBh1750Ready) {
      lux = lightMeter.readLightLevel();
      if (!isfinite(lux) || lux < 0.0) lux = 0.0;
    } else {
      lux = 1800.0 + random(0, 500); // Dự phòng nếu chưa cắm BH1750
    }

    int battery = 98;
    int rssi = WiFi.RSSI();

    StaticJsonDocument<512> jsonDoc;
    jsonDoc["device_id"]     = DEVICE_ID;
    jsonDoc["garden_id"]     = GARDEN_ID;
    jsonDoc["timestamp"]     = getIsoUtcTime();
    jsonDoc["soil_moisture"] = round(soilMoisture * 10) / 10.0;
    jsonDoc["air_temp"]      = round(temp * 10) / 10.0;
    jsonDoc["air_humidity"]  = round(humidity * 10) / 10.0;
    jsonDoc["air_temp_measured"] = temperatureMeasured;
    jsonDoc["air_humidity_measured"] = humidityMeasured;
    jsonDoc["light_lux"]     = round(lux * 10) / 10.0;
    jsonDoc["battery_pct"]   = battery;
    jsonDoc["rssi_dbm"]      = rssi;
    jsonDoc["data_source"]   = "Device";
    jsonDoc["pump_status"]   = (isValveOpen || digitalRead(PIN_RELAY_VALVE) == RELAY_ON) ? "ON" : "OFF";
    jsonDoc["switch_mode"]   = currentMode;

    char buffer[512];
    serializeJson(jsonDoc, buffer);
    if (client.connected()) {
      client.publish(telemetryTopic.c_str(), buffer, false);
    }

    Serial.printf("[DỮ LIỆU ĐO] Đất: %.1f%% | Nhiệt: %.1f°C | Ẩm: %.1f%% | Cường độ sáng: %.1f Lux | Chế độ: %s | Van/Bơm: %s | Sóng WiFi: %d dBm\n",
                  soilMoisture, temp, humidity, lux, currentMode.c_str(), (isValveOpen ? "BẬT" : "TẮT"), rssi);
  }
}
