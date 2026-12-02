# Bàn giao kiểm tra ESP32 → EMQX Cloud → IGMS

## 1. Mục tiêu cần xác nhận

Kiểm tra ESP32 đang giữ có thể:

1. Kết nối EMQX Cloud qua Internet bằng TLS và tài khoản riêng.
2. Gửi số đo từ cảm biến lên đúng topic.
3. Khi backend sẵn sàng, số đo xuất hiện trên web IGMS mà không cần refresh.
4. Ghi rõ chỉ số nào đo thật, chỉ số nào đang là giá trị mẫu.

**Lần kiểm tra đầu chỉ gửi dữ liệu. Chưa bật tưới, chưa gửi cấu hình ngưỡng từ web.**

WebAdmin: https://igms-webadmin.onrender.com  
WebAPI: https://igms-webapi.onrender.com

Code hỗ trợ MQTT cloud của backend đang trong PR #26. Cần xác nhận bản này đã deploy trước khi kết luận bước hiển thị web thành công hoặc thất bại.

## 2. Phân công

| Thành viên giữ phần cứng | Thành viên phụ trách web/backend |
|---|---|
| Cấu hình, compile và nạp firmware | Cung cấp thông tin broker và tài khoản thiết bị |
| Kiểm tra ESP32 kết nối cloud | Kiểm tra tài khoản, quyền topic trên EMQX |
| Kiểm tra cảm biến và Serial Monitor | Kiểm tra thiết bị được đăng ký đúng trong IGMS |
| Gửi log, phiên bản firmware và video | Kiểm tra backend nhận/lưu/phát dữ liệu lên web |

Không cần hai người ở cùng mạng Wi-Fi.

## 3. Thông tin cần nhận trước khi nạp

Nhận từ người phụ trách cloud:

| Thông tin | Giá trị |
|---|---|
| MQTT Host | Lấy chính xác từ **Overview → Connection Information** của deployment EMQX |
| MQTT TLS Port | `8883`, đối chiếu lại trên deployment |
| MQTT Username | `esp32-zone-a-01` |
| MQTT Password | Nhận qua kênh riêng |
| CA Certificate | File CA tải từ deployment EMQX |
| Garden ID | Dự kiến `1`; phải khớp database deploy |
| Device ID | Dự kiến `ESP32_ZONE_A_01`; phải khớp database deploy |

Không dùng username/password đăng nhập website để kết nối MQTT. Không đưa mật khẩu Wi-Fi/MQTT vào commit hoặc log bàn giao.

## 4. Kiểm tra phiên bản firmware

Trước khi sửa, ghi lại:

- Nhánh và commit firmware đang sử dụng.
- Loại board ESP32.
- Tên và phiên bản thư viện.
- Cảm biến, relay đang gắn thực tế.
- Garden ID và Device ID đang khai báo.

Source trong repo: `firmware/esp32/firmware.ino`.

Firmware trước đó dùng MQTT thường qua cổng `1883`. **Chỉ đổi host sang EMQX Cloud và đổi port thành 8883 sẽ chưa đủ.**

## 5. Cấu hình kết nối TLS trên ESP32

Thành viên firmware cần thực hiện:

1. Dùng MQTT client chạy trên kết nối TLS của ESP32, chẳng hạn `WiFiClientSecure` thay cho `WiFiClient`.
2. Nạp CA phù hợp với chứng chỉ của broker.
3. Đồng bộ thời gian qua NTP trước khi kết nối TLS.
4. Cấu hình đúng MQTT host, port, username và password.
5. Kết nối bằng client ID riêng của thiết bị.
6. Đăng ký lại các topic nhận sau mỗi lần reconnect.

Giữ kiểm tra chứng chỉ máy chủ; không dùng `setInsecure()` để coi như đã nghiệm thu kết nối TLS.

**Kết quả cần thấy:** Wi-Fi đã kết nối, đồng bộ giờ thành công, MQTT kết nối thành công và đăng ký topic thành công.

Nếu lỗi, gửi mã lỗi MQTT/TLS cùng log đã che thông tin nhạy cảm; không gửi mật khẩu.

## 6. Topic phải khớp giữa firmware và cloud

Nếu thiết bị dùng Garden ID `1`, Device ID `ESP32_ZONE_A_01`:

| Chiều | Topic |
|---|---|
| ESP32 gửi telemetry | `igms/telemetry/1/ESP32_ZONE_A_01` |
| ESP32 gửi ACK | `igms/actuator/1/ESP32_ZONE_A_01/ack` |
| ESP32 nhận lệnh | `igms/actuator/1/ESP32_ZONE_A_01/command` |
| ESP32 nhận cấu hình | `igms/actuator/1/ESP32_ZONE_A_01/config` |

Nếu dùng ID khác, thay đồng thời trong firmware, quyền EMQX và đăng ký thiết bị trên IGMS.

Tài khoản ESP32 chỉ cần:

- **Publish:** telemetry và ACK của chính nó.
- **Subscribe:** command và config của chính nó.

**Lưu ý:** kết nối MQTT thành công chưa chứng minh có quyền gửi/nhận đúng topic.

## 7. Đối chiếu bản tin telemetry

Backend hiện yêu cầu các trường sau:

| Trường | Yêu cầu |
|---|---|
| `device_id` | Khớp mã thiết bị đã đăng ký |
| `garden_id` | Khớp vườn của thiết bị |
| `timestamp` | UTC, dạng ISO 8601 kết thúc bằng `Z` |
| `soil_moisture` | Số hữu hạn, trong khoảng 0–100 |
| `air_temp` | Số hữu hạn, trong khoảng −80 đến 80 |
| `air_humidity` | Số hữu hạn, trong khoảng 0–100 |
| `light_lux` | Số hữu hạn, không âm |
| `battery_pct` | Số nguyên, trong khoảng 0–100 |
| `rssi_dbm` | Số nguyên, trong khoảng −150 đến 0 |
| `data_source` | `Device` |
| `pump_status` | Trạng thái van theo firmware hiện tại |

Gửi telemetry định kỳ khoảng 5 giây như firmware đang thiết kế. Không bật retained cho telemetry vì consumer hiện bỏ qua bản tin retained.

Đối chiếu ít nhất một JSON thực tế từ Serial Monitor. Không tự tạo số giả gửi vào database nghiệp vụ để thay bằng chứng phần cứng.

**Cần báo rõ:** firmware đã khảo sát có ánh sáng/pin là giá trị mẫu và có giá trị thay thế khi SHT3x lỗi. Nếu phiên bản đang chạy vẫn như vậy, ghi các trường đó là **chưa xác minh số đo thật**, dù bản tin được gửi từ ESP32.

## 8. Kiểm tra A — ESP32 gửi được lên EMQX Cloud

Bước này có thể thực hiện trước khi backend deploy xong.

1. Bật ESP32, mở Serial Monitor.
2. Xác nhận Wi-Fi, NTP và MQTT đã kết nối.
3. Người phụ trách cloud kiểm tra thiết bị xuất hiện trong danh sách **Clients** của EMQX.
4. Dùng MQTTX với tài khoản được cấp quyền nhận topic telemetry để xem bản tin.
5. Tác động nhẹ, có kiểm soát vào một cảm biến đang hoạt động để quan sát số đo thay đổi.
6. Đối chiếu JSON nhận được với log trên ESP32.

Ghi lại:

- Thời điểm kiểm tra.
- Client ID của ESP32.
- Topic thực tế.
- Một bản tin đã che thông tin nhạy cảm nếu có.
- Chỉ số thay đổi và cách tác động.

**Đạt A khi:** nhận được bản tin từ thiết bị thật trên broker cloud, đúng topic, đúng identity và thời gian; ít nhất một chỉ số đo thật có thay đổi phù hợp.

Nếu A đạt nhưng web chưa có dữ liệu, chưa kết luận firmware lỗi; chuyển sang kiểm tra backend.

## 9. Kiểm tra B — Dữ liệu xuất hiện trên web deploy

Chỉ làm sau khi người phụ trách backend xác nhận code B1 đã deploy và kết nối broker.

Người phụ trách backend cần xác nhận:

- WebAPI có log kết nối MQTT và đăng ký topic.
- Thiết bị đã đăng ký đúng Garden ID/Device ID, không bị vô hiệu hóa.
- Tài khoản xem web có quyền với vườn.
- Domain WebAdmin được cho phép kết nối SignalR.
- Thiết bị đang gửi bản tin hợp lệ.

Sau đó phối hợp:

1. ESP32 tiếp tục gửi từ mạng của thành viên phần cứng.
2. Người phụ trách web dùng điện thoại **4G** mở WebAdmin.
3. Đăng nhập, chọn đúng vườn/thiết bị.
4. Quan sát số đo mới mà không refresh.
5. Tác động lại cảm biến, đối chiếu số đo và thời điểm giữa Serial Monitor, broker và web.
6. Người phụ trách backend kiểm tra lịch sử đã được lưu.

**Đạt B khi:** số đo thật đi qua đủ ESP32 → EMQX → backend → database → web và người xem ở mạng khác nhận được cập nhật.

Chỉ thấy thiết bị online trên EMQX chưa đủ để đánh dấu B đạt.

## 10. Kiểm tra ngắt/kết nối lại

Thực hiện với **van ở trạng thái OFF**:

1. Cho ESP32 gửi ổn định.
2. Ngắt mạng thiết bị trong khoảng 30 giây.
3. Ghi nhận thời điểm ngừng nhận bản tin.
4. Kết nối mạng trở lại.
5. Kiểm tra ESP32 tự kết nối lại, đăng ký topic và tiếp tục gửi.
6. Kiểm tra web nhận lại dữ liệu mới.

Ghi riêng trạng thái reconnect của thiết bị và của web. Backend hiện chưa bảo đảm khôi phục toàn bộ số đo trong thời gian mất kết nối; không đánh dấu lịch sử đầy đủ nếu chưa có cơ chế lưu đệm được kiểm chứng.

## 11. Chưa thuộc lần xác nhận này

Các mục sau sẽ kiểm tra riêng khi tiếp tục điều khiển từ xa:

- Gửi ON/OFF từ web.
- Xác nhận relay mở/đóng và van tự ngắt.
- ACK thiếu, trùng, đến muộn hoặc sai thiết bị.
- Thay đổi ngưỡng từ web xuống ESP32.
- Phân biệt “đã gửi lệnh”, “thiết bị đã nhận” và “tưới hoàn tất”.

Không dùng ACK `SUCCESS` đơn lẻ để khẳng định đã tưới xong.

## 12. Mẫu phản hồi bàn giao

Điền và gửi lại:

```text
Ngày/giờ kiểm tra:
Người kiểm tra:
Board ESP32:
Nhánh/commit firmware:
Thư viện và phiên bản:
Garden ID / Device ID:
MQTT client ID:

A. ESP32 → EMQX Cloud:
[ ] TLS + tài khoản kết nối thành công
[ ] Thiết bị xuất hiện trong Clients
[ ] MQTTX nhận được telemetry đúng topic
[ ] Timestamp UTC đúng
[ ] Có số đo thật thay đổi khi tác động cảm biến
[ ] Mất mạng rồi tự kết nối/gửi lại được

Các chỉ số đo thật:
Các chỉ số mẫu/fallback/chưa xác minh:

B. EMQX → backend → web:
[ ] Backend đã deploy bản B1
[ ] Backend kết nối và nhận telemetry
[ ] Đã lưu lịch sử đúng thiết bị
[ ] Web qua 4G cập nhật không refresh
[ ] Đã đối chiếu với số đo tại ESP32

Mục chưa làm hoặc chưa đạt:
Lỗi/log liên quan, đã che thông tin nhạy cảm:
Link ảnh/video bằng chứng:
Kết luận: A đạt/chưa đạt; B đạt/chưa đạt/chờ backend.
```

**Điều kiện bàn giao:** có kết quả A rõ ràng và bằng chứng kèm theo. B chỉ đánh dấu đạt khi kiểm tra xuyên suốt trên bản web deploy; nếu đang chờ backend thì ghi đúng “chờ backend”.