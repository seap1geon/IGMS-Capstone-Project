# IGMS - IoT-Based Smart Monitoring & Precision Irrigation Management System

### *Tailored for High-Tech Ngoc Linh Ginseng (Panax vietnamensis) Cultivation*

---

## 📌 Executive Summary & Academic Context

* **Project Title (English):** IoT-based Smart Monitoring and Irrigation Management System for Ngoc Linh Ginseng Cultivation (IGMS)[cite: 4, 7]
* **Project Title (Vietnamese):** Xay dung he thong giam sat moi truong va quan ly tuoi tieu thong minh bang IoT cho vung trong sam Ngoc Linh[cite: 4]
* **Project Code:** IGMS[cite: 4, 7]
* **Group Name:** SE_56[cite: 4, 7]
* **Class:** CP_SEP490[cite: 4]
* **Academic Period:** Fall 2026 (01/09/2026 – 31/12/2026)[cite: 4]
* **Institution:** FPT University Danang (FPTU) - Department of Information Technology & Software Engineering[cite: 4]
* **Academic Supervisors:**
* Mr. **Tran Thanh Tung** (`TungTT76@fe.edu.vn` | `0905888475`)[cite: 4, 7]
* Mr. **Nguyen Van Nam** (`namnv16@fe.edu.vn` | `0935979935`)[cite: 7]



---

## 🌿 1. Product Introduction & Botanical Background

### 1.1 Botanical Context & Problem Statement

Ngoc Linh Ginseng (*Panax vietnamensis*) is recognized as Vietnam's "national treasure" and one of the world's most valuable medicinal flora due to its exceptionally high saponin concentration[cite: 4, 7]. Naturally growing under primary forest canopies across Kon Tum and Quang Nam provinces at elevations ranging from 1,200m to 2,100m above sea level, its survival, biomass yield, and medicinal quality rely on strict microclimatic parameters[cite: 4, 6, 7]:

* **Soil Moisture:** 65% – 85% (dropping below 50% causes severe root dehydration; exceeding 85% triggers fungal rot and mortality)[cite: 6].
* **Ambient Air Temperature:** 15°C – 22°C[cite: 6].
* **Relative Humidity:** 75% – 95%[cite: 6].
* **Canopy Light Intensity:** 1,000 – 3,000 Lux[cite: 6].

### 1.2 Limitations of Traditional Practices

1. **Manual Inspection Inefficiencies:** Ginseng plantations are located across steep mountain ridges; daily manual rounds require high labor effort and fail to detect localized moisture stress or frost in time[cite: 7].
2. **Open-Loop Timer Irrigation:** Conventional irrigation relies on static mechanical timers without measuring real-time soil hydration, risking waterlogging during heavy mountain rainfall.
3. **Hardware & Agronomic Mismatch:** Off-the-shelf industrial IoT stations are prohibitively expensive and lack agronomic models configured for the growth cycles of Ngoc Linh ginseng[cite: 6].

### 1.3 Product Vision

For farmers and farm managers of Ngoc Linh Ginseng seeking optimized cultivation solutions in remote mountainous regions, the **IoT-based Smart Monitoring and Irrigation Management System (IGMS)** is a comprehensive precision agriculture platform. By integrating real-time environmental monitoring, intelligent alerting, remote and automatic irrigation control, and in-depth historical analytics, IGMS addresses the limitations of traditional, manual farming methods[cite: 6]. This system empowers users with 24/7 plantation management, allowing for prompt responses to environmental anomalies and extreme weather risks[cite: 1, 6]. Ultimately, IGMS minimizes economic damage, optimizes operational costs, and sustainably enhances the medicinal quality of Ngoc Linh Ginseng through data-driven decision-making[cite: 4, 6].

---

## 🎯 2. Core Project Objectives

* **Continuous Environmental Capture:** Deploy low-power ESP32 nodes to capture soil moisture, air temperature, air humidity, light intensity, battery level, and RSSI metrics over MQTT[cite: 1, 8].
* **Sub-Second Real-Time Telemetry:** Stream telemetry packets from the ingestion engine to Web and Mobile dashboards via SignalR WebSockets with under 1 second latency[cite: 1, 8].
* **Closed-Loop Automated Irrigation:** Automatically actuate solenoid valves and misting pumps when soil moisture drops below threshold (e.g., < 60%), enforced with a 45-minute safety cutoff[cite: 1, 6].
* **Multi-Channel Anomaly Alerting:** Dispatch instant alerts (Push Notifications, Emails, SMS) when microclimatic values exceed safety limits (> 10 minutes) or nodes go offline (> 15 minutes)[cite: 1, 6].
* **Offline-First Digital Growth Journal:** Allow farmers in low-connectivity mountain canopies to log farming operations and field photos into local SQLite storage, auto-syncing upon signal recovery[cite: 1, 8].
* **Historical Analytics & Traceability Export:** Aggregate time-series sensor data and export water consumption and environmental audits into Excel (.xlsx) and PDF formats[cite: 1, 6].

---

## 👥 3. Engineering Team & Responsibilities

The engineering team has **4 members**: 3 from the SE (Software Engineering) track handling the full SDLC, and 1 from the IC IoT class focusing on hardware/firmware while also supporting the SE team with Mobile UI development[cite: 1]:

| Member Name | Student ID | Track | Academic Role | Primary Responsibilities |
| --- | --- | --- | --- | --- |
| **Nguyen Van Nhat Nam** | **DE190458** | SE | **Leader / Fullstack Developer / Architect** | Solution Architecture (.NET 8 Clean Architecture), Ingestion Pipeline, SignalR Streaming, Web Admin Portal, CI/CD, SRS/SDD Lead[cite: 1, 4] |
| **Nguyen Thanh Minh** | **DE180825** | SE | **Backend & Mobile app / Database** | ASP.NET Core Web API, EF Core Migrations, Database Design, Mobile UI & Backend API Integration[cite: 1, 4] |
| **Le Xuan Son** | **DE190646** | SE | **Backend & Mobile app** | Cross-platform Mobile Client (Android/iOS), Live Telemetry Gauges, Offline SQLite Sync, Push Notifications[cite: 1, 4] |
| **Pham Tuan Dung** | **DE180069** | IC IoT | **Hardware Engineer / ESP32 Firmware & Support Frontend** | ESP32 Firmware (C/C++), Sensor Integration, Relay Control via MQTT, Hardware Watchdog; additionally supports the SE team with Frontend development[cite: 1, 4] |

---

## 🏛️ 4. System Architecture & Closed-Loop Workflow

IGMS is developed following the **Contract-First & Simulator-Driven Development** methodology, decoupling software services from physical microcontroller assembly[cite: 1, 8]:

```text
 [ESP32 Field Nodes] / [Hardware Simulator]
 (Soil Moisture / DHT22 / Lux / Battery)
               │
               ▼ MQTT Protocol (TCP: 1883)
    ┌──────────────────────┐
    │  EMQX MQTT Broker    │
    └──────────┬───────────┘
               │
       [MQTTnet Client]
               │
               ▼
    ┌────────────────────────────────────────────────────────┐
    │           ASP.NET Core 8 Web API & Worker              │
    │  ┌────────────────────┐      ┌──────────────────────┐  │
    │  │ MqttConsumerService│ ───► │ RuleEngine / Alert   │  │
    │  └─────────┬──────────┘      └──────────┬───────────┘  │
    └────────────┼────────────────────────────┼──────────────┘
                 │                            │
        ┌────────┴────────┐          ┌────────┴────────┐
        │                 │          │                 │
        ▼                 ▼          ▼                 ▼
  ┌───────────┐    ┌─────────────┐  ┌─────────────┐  ┌──────────────────┐
  │SQL Server │    │ SignalR Hub │  │Firebase FCM │  │Actuator Feedback │
  │   2022    │    │ (WebSocket) │  │ / SMS / Mail│  │  (Relay Control) │
  └───────────┘    └──────┬──────┘  └─────────────┘  └────────┬─────────┘
                          │                                   │
               ┌──────────┴──────────┐                        ▼
               │                     │               [Misting Pumps &]
               ▼                     ▼               [Solenoid Valves]
      [Web Admin Portal]     [.NET MAUI Mobile]
      (Blazor / MVC)         (Farmer Client)

```

---

## 📡 5. Unified Data Contracts (MQTT Schemas)

### 5.1 Telemetry Ingestion (ESP32 -> Backend)

* **Topic:** `igms/telemetry/{garden_id}/{device_id}`[cite: 1, 8]

```json
{
  "device_id": "ESP32_ZONE_A_01",
  "garden_id": 1,
  "timestamp": "2026-09-10T14:30:00Z",
  "soil_moisture": 62.5,
  "air_temp": 18.4,
  "air_humidity": 82.0,
  "light_lux": 2450.0,
  "battery_pct": 94,
  "rssi_dbm": -68
}

```

### 5.2 Irrigation Actuation Command (Backend -> ESP32)

* **Topic:** `igms/actuator/{garden_id}/{device_id}/command`[cite: 1, 8]

```json
{
  "command_id": "CMD-982312",
  "relay_id": 1,
  "action": "ON",
  "duration_sec": 900
}

```

### 5.3 Command Execution Acknowledgment (ESP32 -> Backend)

* **Topic:** `igms/actuator/{garden_id}/{device_id}/ack`[cite: 1, 8]

```json
{
  "command_id": "CMD-982312",
  "status": "SUCCESS",
  "relay_id": 1,
  "executed_at": "2026-09-10T14:30:02Z"
}

```

---

## 📂 6. Repository Layout

```text
IGMS-Capstone-Project/
├── .github/
│   └── workflows/                    # CI/CD pipelines (in progress)
├── src/
│   ├── Core/
│   │   ├── IGMS.Domain/              # Entities: Garden, Parcel, Device, AlertLog, TelemetryLog, User
│   │   └── IGMS.Application/         # CQRS / MediatR, DTOs, Business Rules, Interfaces
│   ├── Infrastructure/
│   │   ├── IGMS.Persistence/         # EF Core DbContext, Migrations, SQL Repositories
│   │   └── IGMS.Infrastructure/      # MQTT Background Services, SignalR Hubs, Notification Gateways
│   └── Presentation/
│       ├── IGMS.WebApi/              # ASP.NET Core 8 Web API, Swagger, JWT Bearer Auth
│       ├── IGMS.WebAdmin/            # Blazor Server / MVC Web Management Portal
│       └── IGMS.MobileApp/           # .NET MAUI Cross-Platform Client (Android & iOS)
├── Dockerfile.WebApi                 # Container image for the Web API
├── Dockerfile.WebAdmin               # Container image for the Web Admin
├── docker-compose.yml                # Local infrastructure (EMQX Broker, SQL Server 2022)
├── SetupGuide.md                     # Step-by-step local development setup guide (Vietnamese)
└── README.md

```

---

## ⚡ 7. Quick Start & Local Setup

> For full detailed instructions in Vietnamese, see [SetupGuide.md](./SetupGuide.md).

Run the entire platform locally using the hardware simulator without requiring physical electronics[cite: 1, 8]:

### 7.1 Prerequisites

* [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)[cite: 1, 4]
* [Docker Desktop](https://www.docker.com/products/docker-desktop)[cite: 1, 5]
* [Visual Studio 2022](https://visualstudio.microsoft.com/vs/) (with *.NET desktop development* and *.NET MAUI development* workloads)[cite: 1, 5]
* EF Core CLI: `dotnet tool install --global dotnet-ef --version 8.0.8`

### 7.2 Configure Environment

Copy `.env.example` to `.env` and fill in your database password, JWT secret, and other required values. **Never commit real credentials to source control.**

### 7.3 Launch Local Infrastructure Containers

Start the EMQX MQTT Broker and Microsoft SQL Server 2022 containers[cite: 1, 8]:

```bash
git clone https://github.com/<your-org-or-username>/IGMS-Capstone-Project.git
cd IGMS-Capstone-Project
docker compose up -d
```

* **EMQX Dashboard:** `http://localhost:18083` (default credentials — change after first login)[cite: 1, 8]
* **SQL Server:** Port `14333` (credentials configured via your `.env` file)[cite: 1, 8]

### 7.4 Apply Relational Migrations

```bash
dotnet build IGMS_Solution.sln
dotnet ef database update --project src/Infrastructure/IGMS.Persistence --startup-project src/Presentation/IGMS.WebApi
```

### 7.5 Run Backend Web API

```bash
cd src/Presentation/IGMS.WebApi
dotnet run
```

* Access Swagger API documentation at: `http://localhost:5033/swagger`

### 7.6 Run Web Admin Portal

```bash
cd src/Presentation/IGMS.WebAdmin
dotnet run
```

* Access the admin UI at: `http://localhost:5197` (auto-redirects to Login page)

### 7.7 Bật cảm biến giả lập cho buổi demo

Chọn 1–12 ID **lô** đã tồn tại trong database demo. Nên chọn các lô chưa có cảm biến thật để dễ đối chiếu. Farm Manager có thể lấy ID từ trang hồ sơ khí hậu của lô, trong tham số `parcelId` trên URL.

```powershell
$env:DemoTelemetry__Enabled = 'true'
$env:DemoTelemetry__ParcelIds = '12,15,18'
dotnet run --project src/Presentation/IGMS.WebApi
```

Thay các ID ví dụ bằng ID thực. WebAPI tạo một thiết bị `SIM-<ID vườn>-<ID lô>` cho mỗi lô đã chọn, điền trước 24 mẫu theo giờ và gửi mẫu mới mỗi 30 giây. Dùng một instance WebAPI phát dữ liệu cho mỗi database demo. WebAdmin lấy dữ liệu qua các luồng giám sát, biểu đồ và SignalR hiện có. Để Farmer thấy một lô, hãy phân công lô đó cho tài khoản theo cấu hình phân quyền của môi trường.

Trên máy chủ demo, đặt hai biến cùng tên cho **WebAPI** và khởi động lại dịch vụ. Cảm biến giả lập mang nhãn **Giả lập**, nguồn đọc là `Simulator` và chỉ phục vụ giám sát. Biểu đồ chọn tất cả lô có thể tổng hợp cả hai nguồn. Các phép đánh giá khí hậu dựa trên mẫu đo thật, cảnh báo vận hành và điều khiển tưới vẫn dựa trên thiết bị thật.

Đặt `DemoTelemetry__Enabled=false` rồi khởi động lại WebAPI để dừng tạo mẫu. Dữ liệu đã ghi vẫn có thể xem trong lịch sử. Nếu chỉ muốn ngừng một lô, bỏ ID đó khỏi danh sách và khởi động lại.

---

## 🛡️ 8. GitFlow Branching & Quality Gates

The development team strictly enforces the **GitFlow** branching strategy[cite: 1, 5]:

* `main`: Production-ready release baseline. Direct commits are blocked[cite: 1, 5].
* `develop`: Active integration branch for sprint deliverables[cite: 1, 5].
* `feature/<issue-id>-<description>`: Isolated feature branches branched from `develop`[cite: 1, 5].
* `bugfix/<issue-id>-<description>`: Defect resolution branches[cite: 5].
* `hotfix/<patch-version>`: Emergency production bugfixes[cite: 5].

**Quality Gate & PR Standards:**

* Every Pull Request requires at least **1 peer review approval** before merging into `develop` or `main`[cite: 1, 5].
* Automated CI pipeline must pass without build warnings or test failures (Code Coverage target: $\ge 80\%$)[cite: 1].

---

## 📄 9. Intellectual Property & Academic Rights

Copyright (c) 2026 IGMS Engineering Team - FPT University Danang. All Rights Reserved.

This software project, system architecture, and associated deliverables are developed solely for academic evaluation in the Capstone Graduation Project (CP_SEP490) at FPT University Danang[cite: 4]. No permission is granted to copy, distribute, modify, or commercialize any part of this source code and system design without explicit prior written authorization from the authors.


## Account invitations and first-time password setup

System Admin creates accounts without choosing a password, through the Users page or `POST /api/auth/register`. New accounts remain pending activation. The recipient opens `/Account/Activate`, chooses and confirms their password, and then signs in. The successful form submission confirms email ownership and consumes the invitation; opening the link alone does not activate an account.

- Invitations expire after 24 hours by default. Resending invalidates the previous link and is limited to once per minute per account. Admin can resend from the Users page or `POST /api/auth/invitations/{userId}/resend`.
- A delivery failure leaves the account pending and reports the failure to Admin. Audit records distinguish invitation creation, SMTP acceptance, delivery failure and completed activation. SMTP acceptance does not prove inbox delivery.
- Pending accounts are rejected by web/API/Google login, token generation/refresh and password recovery. Disabled accounts cannot activate. Existing accounts retain their previous login behavior through a migration default of `RequiresAccountActivation = false`; email confirmation is enforced for newly invited accounts through the activation gate.
- `POST /api/auth/register` now accepts `email`, `fullName`, `role`, and optional `assignedGardenId`. It returns `userId`, `emailSent`, and `message`, rather than tokens for the new user. Password input is no longer used. `emailSent: false` means the account was created but the email could not be sent; retry delivery instead of creating a duplicate account.

Configure both WebAdmin and WebAPI through environment variables or untracked local configuration:

| Setting | Purpose |
| --- | --- |
| `AccountInvitation__PublicBaseUrl` | Trusted public URL of **WebAdmin**, used by both services. Defaults to `http://localhost:5197` for local development. Set a reachable HTTPS URL for deployment. URLs are not constructed from the incoming Host header. |
| `AccountInvitation__ExpiryHours` | Invitation lifetime, default 24 hours; supported range 1–168 hours. |
| `Email__SmtpHost`, `Email__SmtpPort` | SMTP server and port. |
| `Email__SmtpUser`, `Email__SmtpPass` | SMTP credentials; keep outside tracked files. |
| `Email__SenderEmail`, `Email__SenderName`, `Email__EnableSsl` | Valid sender identity and TLS setting appropriate to the mail service. |

Restart both applications with the new build. Their existing startup migration step applies `AddAccountInvitations`, adding four columns to `AspNetUsers` without marking existing users as pending. Back up deployment databases through the normal release process before applying schema changes.

Run the invitation integration checks after building WebAPI:

```powershell
dotnet build src/Presentation/IGMS.WebApi
dotnet run --project tests/IGMS.InvitationChecks
```

The checks use local SQL configuration, create and remove a uniquely named `IGMS_InvitationChecks_*` database, start isolated web/API processes, and deliver all test mail to a loopback SMTP stub. They require permission to create/drop the QA database and open local ports. They do not test delivery through a real mail provider or a real Google OAuth exchange.

Validation on 26 October 2026: WebAdmin and WebAPI built successfully; the migration matched the EF model; 41 invitation checks passed with `-- --browser`, including concurrent activation and desktop/mobile overflow checks. The QA database was removed after the run. The check project reported NU1900 because NuGet vulnerability data was unavailable. Real inbox delivery and a real Google OAuth exchange remain unverified.

## Cloud telemetry on Render (B1)

Current URLs supplied by the team: WebAdmin `https://igms-webadmin.onrender.com`, WebAPI `https://igms-webapi.onrender.com`. These are deployment targets, not evidence that the code in this branch has been deployed. No cloud broker has been supplied yet. Hardware operation was tested by the team before B1; end-to-end cloud acceptance remains pending.

### Connection path and ownership

ESP32 publishes to a private MQTT cloud deployment; WebAPI subscribes, writes to Somee SQL Server and broadcasts through `/hubs/telemetry`. WebAdmin connects to WebAPI using the signed-in user's token. ESP32 does not connect to SQL Server. Keep one WebAPI instance initially: multiple independent consumers currently duplicate ingestion/broadcasts. MQTT reconnect uses a clean session; this implementation does not guarantee recovery of measurements sent while the backend is offline. Retained telemetry is intentionally ignored; replay/backfill and durable device buffering need a separate contract.

### Render environment variables

Set these in Render **Environment**, never commit actual passwords or connection strings. Use the existing Dockerfiles with repository root build context. Both .NET containers listen on HTTP 8080 when `ASPNETCORE_HTTP_PORTS=8080`; set Render `PORT=8080` to match. Public access stays HTTPS through Render.

| Setting | WebAPI | WebAdmin |
| --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` | `Production` |
| `ASPNETCORE_HTTP_PORTS`, `PORT` | `8080`, `8080` | `8080`, `8080` |
| `ConnectionStrings__IGMSDatabase` | Existing Somee secret | Existing same database secret |
| `Jwt__Key`, `Jwt__Issuer`, `Jwt__Audience` | Existing valid auth configuration | Retain existing matching auth configuration |
| `Cors__AllowedOrigins__0` | `https://igms-webadmin.onrender.com` | Not needed |
| `WebApi__BaseUrl` | Not needed | `https://igms-webapi.onrender.com` |
| `WebApi__HubBaseUrl` | Not needed | `https://igms-webapi.onrender.com` |
| `Mqtt__Host` | Cloud broker DNS name, no scheme or port | Same broker host |
| `Mqtt__Port` | `8883` for the selected TLS listener | Same listener |
| `Mqtt__UseTls` | `true` | `true` |
| `Mqtt__Username`, `Mqtt__Password` | Backend credentials | Publisher credentials with permitted topics |

Both MQTT services share the same connection factory and normal certificate/hostname validation. There is no insecure-certificate switch. If `Mqtt:Port` is absent it defaults to 8883 with TLS, otherwise 1883; an existing explicit port takes precedence. Local defaults remain localhost:1883 without credentials/TLS. Supply exact HTTPS browser origins for Production; wildcard/path/userinfo/query/fragment and HTTP origins are rejected. No configured production origins means browser cross-origin access is denied. Native clients and server-to-server requests do not use browser CORS.

FarmManager now falls back from `WebApi:HubBaseUrl` to `WebApi:BaseUrl`, as the other dashboards do. HubBaseUrl must be publicly reachable by the browser even if BaseUrl later uses private networking.

WebAPI exposes anonymous `GET /health/live` for Render health checks **after deploying this branch**. It only indicates the process is serving HTTP, not that MQTT/SQL/devices are healthy. Do not use the API root `/` returning 404 as evidence that the service is down. Existing API startup still applies migrations and seeds the admin; existing WebAdmin startup behavior is unchanged. Back up Somee and test against an isolated QA database before restarting an updated service against business data. B1 does not change the schema.

### Provision a broker and hand off to the hardware member

Recommended starting option: an EMQX Cloud deployment with MQTT TLS and per-device authorization. Confirm current quotas/cost controls and region in the account before creating it. A public anonymous test broker is unsuitable for device control. The team supplies/provisions the account; this branch does not create external resources or incur charges.

1. Create a private deployment, copy its DNS endpoint/port and CA instructions. Configure authentication and explicit topic permissions; verify that unmatched topics are denied.
2. Give the backend permission to subscribe to `igms/telemetry/+/+` and `igms/actuator/+/+/ack`. It needs publish permission for command/config topics used by the app. WebAdmin's publisher only needs the relevant publish permissions, not broad telemetry subscriptions.
3. Give each ESP32 its own credentials. Permit publishing only its telemetry/ACK topics and subscribing only its command/config topics. Match the actual registered GardenId/DeviceCode, not a default garden 1.
4. Send broker host/port, CA reference, topic mapping and assigned device identity to the member holding ESP32. Transfer credentials through a private secret channel, not Git/chat reports.
5. The current firmware uses WiFiClient/plain TCP with no credentials. The hardware member must configure a TLS-capable client, trusted CA, time synchronization and authenticated connect. Merely changing host/port does not enable TLS. This branch deliberately does not modify firmware; prior local hardware success does not prove cloud TLS compatibility.
6. After deployment, confirm WebAPI logs show connected/subscribed, then confirm ESP32 appears as a separate authenticated broker client. Do not send ON/config changes during read-only B1 acceptance.

### Acceptance and remaining boundaries

- Register the device in the deployed database and assign it to the correct garden/parcel; log in as an authorized user.
- Hardware member sends measurements from their network. Open WebAdmin on a separate device over 4G; verify actual measured fields change without refresh, timestamp is correct and SQL history contains the correct device. Current firmware still has sample light/battery and SHT fallback values: do not label those fields as verified measurements.
- Test backend reconnect, browser reconnect and loss of telemetry. Existing clean-session behavior may lose samples during outages; no claim of complete history or exactly-once ingestion is made by this patch.
- Validate anonymous/wrong-garden hub access, including token expiration. Existing per-garden authorization remains in place; this patch does not implement B3 per-parcel authorization.
- Render Free can sleep after 15 minutes without inbound traffic; outbound MQTT is not a continuous-ingestion guarantee. Confirm the compute plan for both services before a mentor demo.
- Remote irrigation lifecycle, stale/offline UX, idempotency and physical actuator acceptance remain B2/follow-up work. B1 cloud connectivity must not be mistaken for completion of the entire roadmap.

Run the maintained DB-free checks with:

```powershell
dotnet run --project tests/IGMS.CloudConfigurationChecks/IGMS.CloudConfigurationChecks.csproj
```

They check local/cloud MQTT options, certificate-validation defaults and browser-origin policy. They do not connect to Somee, a broker, Render or hardware. The PR/manual CI workflow builds both web projects and runs these checks without secrets; CI has not run until pushed and triggered.

References: [Render web service ports](https://render.com/docs/web-services), [Render Free limitations](https://render.com/docs/free), [EMQX Serverless TLS/authentication](https://docs.emqx.com/en/cloud/latest/deployments/port_guide_serverless.html), [MQTTnet 4.3.7 connection samples](https://github.com/dotnet/MQTTnet/blob/v4.3.7.1207/Samples/Client/Client_Connection_Samples.cs).

## B3 — Parcel assignments

FarmManager opens **Quản lý lô** to see the devices and designated Farmer for each parcel, filter the list, and assign, replace, or revoke the Farmer. A Farmer can manage multiple parcels in their current garden. A parcel has at most one open assignment. The API keeps the start, end and actor for each assignment. Updates require the assignment ID last shown by the API, or null for a parcel that has never been assigned or has already been revoked.

### Rollout on Render

1. Apply the EF migration on a QA database before deploying WebAPI and WebAdmin together. Both applications can apply migrations on startup. Back up and confirm the production database target before deploying.
2. With `ParcelAssignments__EnforceAccess` absent or false on WebAPI, FarmManager can prepare assignments using the existing garden-level Farmer scope. Assign a Farmer and attach each device to the correct parcel before switching access.
3. Coordinate the journal workflow with the mobile team. The existing Farmer API routes remain available. `GET /api/farmer/parcels` lists the accessible parcels. Dashboard devices and alerts include `parcelId`. Creating a journal without a parcel automatically selects the only assigned parcel, if there is exactly one. With several assigned parcels, send the selected `parcelId`. Updating a journal without `parcelId` retains the existing value when parcel access is enabled.
4. Set `ParcelAssignments__EnforceAccess=true` on **WebAPI** when assignments are ready. Farmers in a garden without an assigned parcel receive empty device, telemetry, report and alert data. Their own legacy journals in their current garden remain visible.
5. Verify both an assigned and an unassigned Farmer on the deployed web and with the mobile team. Reassign a parcel and verify refresh and new telemetry on an already-open session. Rollback of the access switch restores garden-wide Farmer visibility, so review that scope before switching it off.

New telemetry, alerts and irrigation commands retain their originating parcel after a device moves. Existing records without a known parcel remain usable in garden-level manager views. SignalR keeps the `/hubs/telemetry` route, `JoinGardenGroup` and `ReceiveTelemetry`; each new event checks live parcel access before sending. MQTT topics and firmware remain compatible.

## B4 — Cảnh báo khí hậu sâm Ngọc Linh

Trong WebAdmin, FarmManager mở **Quản lý lô → Khí hậu** để xem và lưu phiên bản hồ sơ theo lô. Hồ sơ có giai đoạn cây, nguồn HTTPS, ngưỡng nóng và RH thấp, thời gian vượt ngưỡng và hồi phục. Nút xác nhận đã duyệt ghi nhận quyết định của người quản lý. Thống kê theo giờ và ngày dùng múi giờ UTC+7, phân riêng thiết bị và phiên bản hồ sơ. Phút vượt ngưỡng là thời gian ước tính giữa hai mẫu liên tiếp hợp lệ cùng vượt ngưỡng, trong giới hạn khoảng mất mẫu.

- `AlertRules__UseParcelClimateProfiles` mặc định `false`. Sau khi migration `AddParcelClimateProfiles` đã qua QA, kiểm tra firmware và chuẩn bị hồ sơ đã duyệt, bật trên WebAPI để dùng hồ sơ. Khi bật, cảnh báo môi trường cũ được thay bằng cảnh báo nóng và RH thấp của hồ sơ. Các cảnh báo tín hiệu yếu và thiết bị offline tiếp tục hoạt động.
- `AlertRules__AllowTrialClimateProfiles` mặc định `false`. Chỉ bật với dữ liệu QA. Bản tin firmware có thêm `air_temp_measured` và `air_humidity_measured`. Firmware cũ thiếu cờ và các mẫu dự phòng bị loại khỏi phép đánh giá B4; không suy ra giá trị đất, tán che hay lượng nước.
- Xác nhận xử lý và hồi phục là hai trạng thái riêng. Hồi phục yêu cầu đủ mẫu hợp lệ liên tục. Phiên bản hồ sơ ghi trên bản tin và cảnh báo dùng để truy xuất lô, nguồn và ngưỡng từng áp dụng.
- Bản tích hợp lưu mã lô vào dữ liệu đo và cảnh báo khí hậu. Trước khi phát hành, xác nhận quyền theo lô, SignalR và dữ liệu ESP32 thực địa. Ngưỡng trên WebAPI phục vụ cảnh báo, độc lập với điều khiển tưới trên thiết bị.

Nguồn tham khảo về bối cảnh kỹ thuật tại vườn, không dùng giá trị trung bình làm ngưỡng tức thời. [Hướng dẫn trồng và chăm sóc](https://samngoclinh.danang.gov.vn/huong-dan-ky-thuat-trong-va-cham-soc-cay-sam-ngoc-linh-122.html) · [Khuyến cáo thời tiết cực đoan](https://samngoclinh.danang.gov.vn/khuyen-cao-chu-dong-ung-pho-voi-thoi-tiet-cuc-doan-bao-ve-vuon-sam-ngoc-linh-duoi-tan-rung-191.html)

### Bàn giao nghiệm thu B2, B3 và B4

Từ thư mục IGMS, thành viên giữ ESP32 lấy nhánh bàn giao với một checkout sạch:

```bash
git fetch origin
git switch --track origin/feature/b2-b3-b4-integration
```

Nếu đã có nhánh local, dùng `git switch feature/b2-b3-b4-integration` rồi `git pull --ff-only`.

1. Chạy WebAdmin và WebAPI trỏ cùng database SQL Server QA. Dùng MQTT broker QA và tài khoản thiết bị QA. FarmManager gắn ESP32 vào lô và giao lô cho Farmer cùng vườn.
2. Trên **WebAPI QA**, đặt `ParcelAssignments__EnforceAccess=true` và `AlertRules__UseParcelClimateProfiles=true`. Với hồ sơ thử nghiệm QA, đặt thêm `AlertRules__AllowTrialClimateProfiles=true`. Tạo và lưu hồ sơ trước khi gửi mẫu.
3. Build và nạp `firmware/esp32/firmware.ino`. Xác nhận timestamp UTC của thiết bị đã đồng bộ, đúng topic và mã thiết bị, và hai cờ đo thật theo trạng thái cảm biến. Các bản tin phải có timestamp đúng để được dùng cho B4.
4. Tạo một đợt vượt ngưỡng trong QA. Kiểm tra đúng Farmer xem được cảnh báo và nhận thông báo. Đăng nhập bằng Farmer lô khác để kiểm tra cách ly. Đổi phân công rồi gửi mẫu mới, xác nhận Farmer cũ ngừng nhận số đo và mất quyền xem cảnh báo. Ghi lại commit, mã vườn/lô/thiết bị, thời gian và kết quả.

Các cờ mặc định tắt. Trước khi đưa lên môi trường thật, nhóm xác nhận ngưỡng theo lô và kiểm tra cấu hình deploy cùng database đích. Kiểm tra lệnh tưới trên thiết bị QA có loại hỗ trợ tưới. API kiểm tra phân công lô khi Farmer xem danh sách thiết bị, gửi lệnh và xem trạng thái. Giữ `Irrigation__AllowStartCommands=false` cho đến khi nhóm phần cứng xác nhận van tự ngắt khi mất Wi-Fi hoặc broker.

## Remote irrigation delivery lifecycle (B2)

The B2 implementation adds a shared command service for manager/admin `POST /api/irrigation/trigger` and farmer `POST /api/farmer/irrigation`. Active accounts, current database roles/assignments, garden ownership, device status and relay 1 are checked before publishing. Status reads use the same live garden access checks. The web control page is `/Irrigation`; links are available from Farmer Devices and FarmManager AutoIrrigation.

### Start readiness and firmware handoff

`Irrigation__AllowStartCommands` defaults to `false`. OFF remains available to authorized users. In firmware at base commit `2946f05`, the callback sets the relay and duration and immediately emits `SUCCESS`, but `loop()` no longer applies `valveDurationMs` to close the valve. Successful telemetry reception does not verify local auto-stop. Do not enable ON until the hardware owner has verified boot-OFF, bounded duration, auto-stop during Wi-Fi/broker loss, nonblocking reconnect, duplicate CommandId handling, and OFF priority/manual-auto interaction. No firmware is changed by this backend work.

After those checks, configure WebAPI only:

| Environment variable | Default / purpose |
| --- | --- |
| `Irrigation__AllowStartCommands` | `false`; enable only after firmware readiness evidence |
| `Irrigation__MaxDurationSeconds` | `120`, valid 1–2700; ON requests above this are rejected |
| `Irrigation__AckTimeoutSeconds` | `30`, valid 5–300; missing ACK becomes TIMEOUT |

The shipped ESP32 supports relay 1. OFF duration is normalized to 1 and is never blocked by an outstanding ON. ON requests for the same relay are held for the previous expected duration plus ACK timeout, including commands with uncertain delivery; this is a conservative overlap guard, not proof that a valve is off.

### Delivery, status and retries

- Clients may send a UUID `Idempotency-Key`. It is scoped to the requesting identity and persisted through the derived CommandId; replay returns the same command without publishing again. Reusing it for a different payload returns 409. API calls without a key remain compatible, but clients should supply one for retry safety.
- SQL Server transaction-owned `sp_getapplock` locks serialize command-key and relay reservations across instances. MQTT publishing is outside the database transaction; commands are never automatically republished. Verify app-lock permission/behavior on an isolated SQL Server database before release.
- Poll `GET /api/irrigation/commands/{commandId}` or the existing farmer alias `GET /api/farmer/irrigation/{commandId}`. Submit responses preserve top-level `commandId`/`status` and include a detailed `command`. Valid status reads return 404 outside the user's scope.
- `Pending` means waiting for ACK. Firmware `SUCCESS` becomes `Acknowledged`, which means the device responded, not watering completion. `FAILED` records device failure. MQTT exceptions produce `DeliveryUnknown` because delivery may have happened before the exception. Missing ACK becomes `TIMEOUT`; it never means the valve was stopped.
- Timely ACKs must match topic garden/device, registered active device, CommandId and relay; only SUCCESS/FAILED with a valid UTC execution time can change Pending/DeliveryUnknown. Duplicate, retained, mismatched and late ACKs do not overwrite a terminal result. Manual ACKs use the command lifecycle above. A registered device can also report an automatic edge event using the firmware AUTO format. Edge completion only updates a matching automatic event. These events keep the parcel assigned when first recorded.
- The response always has `completionConfirmed=false` with the current firmware contract. No response claims measured water volume or proves the relay's physical position.
- A 5-second worker expires pending delivery; reading a command also expires it so restart/worker delay cannot leave a stale pending status indefinitely. User submissions and accepted ACKs write audit records. Schema and migrations are unchanged.

### Verification without hardware or business data

```powershell
dotnet build src/Presentation/IGMS.WebApi/IGMS.WebApi.csproj -m:1
dotnet build src/Presentation/IGMS.WebAdmin/IGMS.WebAdmin.csproj -m:1
dotnet run --project tests/IGMS.IrrigationChecks/IGMS.IrrigationChecks.csproj
```

The harness creates an SQLite database in memory, uses recording/failing MQTT doubles, and runs the real controllers/Razor through TestServer with test-only authentication. It does not run production startup, use Somee, connect to EMQX, or send commands to hardware. It exercises live assignment/role changes, command validation, deduplication, ACK matching/timeout and HTTP role/antiforgery boundaries. SQL Server app-lock behavior is verified locally by the optional SQL runner described below. Actual Somee account permissions, JWT/cookie expiry, broker QoS duplicate delivery and hardware auto-stop still need separate acceptance. `--capture-ui` exports ignored Razor HTML under `artifacts/b2-browser` for browser QA. Browser simulations do not prove firmware or cloud behavior.

References for transaction boundaries and explicit conditional updates: [EF Core ExecuteUpdate](https://learn.microsoft.com/en-us/ef/core/saving/execute-insert-update-delete), [SQL Server application locks](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql).

### SQL Server QA runner (B2)

On Windows with a local SQL Server default instance and Windows authentication, run:

```powershell
dotnet run --project tests/IGMS.IrrigationChecks/IGMS.IrrigationChecks.csproj -- --sqlserver
```

This optional mode is deliberately fixed to `localhost`; it never reads the application connection string or accepts a remote target. It creates a database named `IGMS_IrrigationChecks_<GUID>`, applies the committed migrations, seeds only QA identities/devices and removes that exact database in `finally`. The Windows user needs permission to create/drop the QA database. MQTT is a recording/failing test double; no broker or hardware commands are sent. Results are written to ignored `artifacts/b2-sql/result.json`.

The SQL checks exercise parallel replay, competing ON commands, cross-device idempotency, duplicate/late ACKs, timeout, publish/ACK races, transaction-owned locks and live ownership revocation with independent DbContexts. An additional database user created without a login has only SELECT/INSERT/UPDATE on the QA schema; the test verifies that command reservation/app locks/audit work without db_owner. This does not verify the permissions or network behavior of the Somee account.

A SQL round-trip test exposed that datetime2 values lose DateTime.Kind. B2 command snapshots now explicitly mark persisted UTC sent/ACK timestamps as UTC so JSON carries a timezone and browsers do not interpret them as local wall-clock times. No schema/migration change was needed.

## B6 – Trợ lý theo lô

Farmer mở **Trợ lý theo lô** ở trang Cảnh báo hoặc Báo cáo. FarmManager mở mục này ở trang Khí hậu của lô. Chọn **Tóm tắt 24 giờ**, hoặc chọn một cảnh báo B4 để giải thích và kiểm tra hồi phục. Kết quả hiển thị lô, cửa sổ UTC+7 và nguồn TelemetryLogs hoặc mã AlertLogs.

WebAPI dùng JWT và các truy vấn B3 trên dữ liệu hiện tại. Quyền Farmer theo phân công đang có hiệu lực, kể cả khi cờ triển khai B3 của các trang khác đang tắt. Quyền FarmManager theo vườn quản lý. Cả quyền và phân công được kiểm tra lại ngay trước khi gọi mô hình và trước khi trả kết quả. Số liệu tổng hợp từ các mẫu có cờ đo hợp lệ, trong khoảng đo được chấp nhận và có nhãn nguồn Device. Nhãn này do luồng nhập dữ liệu gán và tự nó không xác thực phần cứng. Ngưỡng và trạng thái hồi phục của cảnh báo dùng bản ghi B4 gốc. Ngưỡng mẫu cũ đọc từ `AlertRules:MaxSampleAgeSeconds` (mặc định 120 giây).

| Thiết lập trên WebAPI | Giá trị |
| --- | --- |
| `FarmAssistant__Mode` | `OpenAI` hoặc `Gemini` để gọi API, `Mock` chỉ hoạt động khi ASP.NET Core chạy ở môi trường `QA`. Bỏ trống để dùng kết quả từ backend. |
| `FarmAssistant__ApiKey` | Khóa dự án OpenAI lưu bằng biến môi trường. Chỉ đặt trên WebAPI. |
| `FarmAssistant__Model` | Mặc định `gpt-6-luna`. Có thể đổi sang mô hình Responses API hỗ trợ Structured Outputs. |
| `FarmAssistant__GeminiApiKey` | Key Gemini Developer API. Chỉ đặt trên WebAPI, dùng khi mode là `Gemini`. |
| `FarmAssistant__GeminiModel` | Mặc định `gemini-3.1-flash-lite`. |

Render cấu hình các biến trên trong mục **Environment** của WebAPI. WebAdmin dùng URL WebAPI đang cấu hình sẵn. Dùng dữ liệu QA ở lần thử đầu. WebAPI gửi các nhận định dựa trên số liệu tổng hợp và mã đối chiếu, không gửi tên lô, nội dung câu hỏi tự do, nội dung tài liệu, tên người dùng hay token đăng nhập. Mô hình trả về thứ tự hiển thị. WebAPI kiểm tra việc hoán vị và hiển thị nguyên các nhận định đã dựng. Ở chế độ OpenAI, `store=false` tắt lưu phản hồi để truy xuất qua API. Chính sách lưu giữ khác của nhà cung cấp vẫn áp dụng.

Mỗi lần hỏi gọi tối đa một lần, giới hạn 160 token đầu ra, timeout 8 giây, 6 lần/phút/tài khoản trên mỗi instance. Khi nhà cung cấp lỗi, nội dung từ backend vẫn hiển thị. Giá tham khảo GPT-6 Luna là 0,10 USD/triệu token vào và 0,50 USD/triệu token ra. Với 1.000 token vào và 160 token ra mỗi lần, 1.000 lượt khoảng **0,18 USD**, chưa tính hạ tầng.

- [OpenAI Models](https://developers.openai.com/api/docs/models)
- [OpenAI Responses API](https://developers.openai.com/api/reference/resources/responses/methods/create)
- [OpenAI Data Controls](https://developers.openai.com/api/docs/guides/your-data)
- [Biến môi trường và secrets trên Render](https://render.com/docs/configure-environment-variables)

### Kết nối Gemini Free Tier trên Render QA

1. Mở [API Keys của Google AI Studio](https://aistudio.google.com/api-keys). Tạo key cho project QA riêng (ví dụ `IGMS-QA`). Kiểm tra project có trạng thái **Free Tier** và chưa bật billing trả phí. Quota phụ thuộc vào model và project, xem tại [Rate Limits](https://aistudio.google.com/rate-limit).
2. Trong [Render Dashboard](https://dashboard.render.com/), mở **WebAPI QA → Environment**. Đặt `FarmAssistant__Mode=Gemini`, `FarmAssistant__GeminiApiKey` bằng key Gemini, và `FarmAssistant__GeminiModel=gemini-3.1-flash-lite` nếu muốn đặt model rõ ràng. Dán secret trực tiếp tại Render. Biến OpenAI có thể giữ nguyên để chuyển lại bằng cấu hình.
3. Chọn **Save only** nếu mã Gemini chưa có trên Render. Triển khai WebAPI và WebAdmin QA từ revision có B6, dùng database QA chứa dữ liệu giả lập và tài khoản Farmer đã được phân công lô. WebAdmin QA phải trỏ về URL WebAPI QA qua `WebApi__BaseUrl`. Khi lưu cấu hình cùng lúc triển khai revision mới có thể chọn **Save, rebuild, and deploy** nếu nhánh đã trỏ tới revision đó.
4. Mở **Cảnh báo → Trợ lý theo lô**, chọn lô và bấm **Tóm tắt 24 giờ**. Dòng **AI sắp xếp nhận định từ dữ liệu hệ thống** (API trả `mode: "ai"`) xác nhận mô hình đã trả thứ tự hợp lệ. Nếu API trả `mode: "fallback"`, xem log WebAPI. HTTP 429 thường liên quan đến giới hạn hoặc quota. IGMS vẫn hiển thị dữ liệu backend và không chuyển qua OpenAI khi Gemini lỗi. Nếu thấy `mode: "backend"`, kiểm tra mode và key trên WebAPI QA.

Free Tier phụ thuộc hạn mức của Google. Google có thể dùng nội dung gửi qua Free Tier để cải thiện sản phẩm theo điều khoản áp dụng, vì vậy bản demo dùng dữ liệu giả lập. Xem [Gemini pricing](https://ai.google.dev/gemini-api/docs/pricing#gemini-3.1-flash-lite), [Gemini API Keys](https://ai.google.dev/gemini-api/docs/api-key) và [điều khoản Gemini API](https://ai.google.dev/gemini-api/terms).
