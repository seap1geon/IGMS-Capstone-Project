# IGMS - IoT-Based Smart Monitoring & Precision Irrigation Management System
### *Tailored for High-Tech Ngoc Linh Ginseng (Panax vietnamensis) Cultivation*

[![Platform](https://img.shields.io/badge/.NET-8.0-blue.svg?logo=dotnet)](https://dotnet.microsoft.com/)
[![Architecture](https://img.shields.io/badge/Architecture-Clean%20Architecture-brightgreen.svg)]()
[![Hardware](https://img.shields.io/badge/IoT-ESP32%20%7C%20FreeRTOS-orange.svg?logo=espressif)](https://www.espressif.com/)
[![Protocol](https://img.shields.io/badge/Protocol-MQTT%20%26%20SignalR-purple.svg)]()
[![Database](https://img.shields.io/badge/Database-SQL%20Server%202022-red.svg?logo=microsoftsqlserver)](https://www.microsoft.com/sql-server)
[![Mobile](https://img.shields.io/badge/Mobile-.NET%20MAUI%20(iOS%2FAndroid)-512BD4.svg?logo=dotnet)](https://dotnet.microsoft.com/apps/maui)
[![License](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

---

## 📌 Executive Summary & Academic Context

* **Project Title (English):** IoT-based Smart Monitoring and Irrigation Management System for Ngoc Linh Ginseng Cultivation (IGMS)
* **Project Title (Vietnamese):** Xây dựng hệ thống giám sát môi trường và quản lý tưới tiêu thông minh bằng IoT cho vùng trồng sâm Ngọc Linh
* **Project Code:** IGMS | **Group Name:** SE_56 | **Class:** CP_SEP490
* **Institution:** FPT University Danang (FPTU) - Faculty of Information Technology & Software Engineering
* **Specialty:** Software Engineering (Capstone Project - Fall 2026)
* **Academic Supervisors:** 
  * Mr. **Trần Thanh Tùng** (`TungTT76@fe.edu.vn` | `0905888475`)
  * Mr. **Nguyễn Văn Nam** (`namnv16@fe.edu.vn` | `0935979935`)

---

## 🌿 1. Product Introduction & Botanical Background

### 1.1 Botanical Context & Problem Statement
Ngoc Linh Ginseng (*Panax vietnamensis*) is recognized as Vietnam's "national treasure" and one of the world's most valuable medicinal flora due to its exceptionally high saponin concentration. Cultivated primarily in remote primeval forest canopies across Kon Tum and Quang Nam provinces (at elevations ranging from **1,200m to 2,100m** above sea level), its survival, root biomass, and saponin accumulation rely on an extremely delicate microclimatic balance:
* **Soil Moisture:** Kept strictly between **65% and 85%** (falling below 50% causes severe root dehydration; exceeding 85% triggers fungal root rot).
* **Ambient Air Temperature:** Restricted to **15°C – 22°C**.
* **Relative Air Humidity:** Maintained at **75% – 95%**.
* **Canopy Light Intensity:** Filtered between **1,000 – 3,000 Lux**.

### 1.2 Limitations of Traditional Practices
1. **Manual Inspection Lag:** Ginseng gardens span steep mountain ridges; daily manual checks are labor-intensive, risky during flash floods, and detect root rot or drought stress too late.
2. **Open-Loop Timer Irrigation:** Conventional mechanical timers irrigate blindly regardless of actual soil wetness or upcoming mountain downpours, leading to fatal waterlogging.
3. **Expensive Proprietary Stations:** Industrial solutions (e.g., Libelium) cost $1,000–$3,000 per node and lack domain-specific agronomic models for Ngoc Linh ginseng.

### 1.3 The Solution: The IGMS Platform
**IGMS** delivers a complete closed-loop precision agriculture solution: combining 24/7 continuous IoT telemetry, sub-second live streaming via SignalR, dynamic threshold-driven automated misting, and a digital growth journal for botanical traceability.

---

## 🎯 2. Project Objectives

* **Continuous Multi-Sensor Capture:** Collect soil moisture, air temperature, relative humidity, light intensity, node battery level, and RSSI signal strength via ESP32 nodes over MQTT.
* **Sub-Second Real-Time Telemetry Streaming:** Stream environmental readings from the ingestion engine to Web and Mobile clients in less than 1 second via SignalR WebSockets.
* **Closed-Loop Automated Irrigation:** Automatically activate misting pumps when soil moisture drops below threshold (e.g., < 60%), with automated shut-off and a 45-minute safety cutoff.
* **Multi-Channel Anomaly Alerting:** Immediately dispatch Push Notifications (FCM), Emails, and SMS when microclimate breaches persist (>10 minutes) or sensor nodes go offline (>15 minutes).
* **Offline-First Digital Growth Journal:** Enable farmers in low-connectivity mountain forests to record cultivation logs (fertilization, weeding, photos) locally in SQLite and auto-sync upon signal restoration.
* **Long-Term Analytics & Compliance Export:** Aggregate time-series telemetry data, render multi-axis comparative charts, and export water consumption audits to Excel (.xlsx) and PDF.

---

## 👥 3. Engineering Team & Technical Responsibilities (4 Members)

Following internal restructuring, the project is executed by a 4-member software engineering team:

| Member Name | Student ID | Capstone Role | Primary Technical Responsibilities |
| :--- | :--- | :--- | :--- |
| **Nguyễn Văn Nhật Nam** | **DE190458** | **Project Leader & Architect** | Solution Architecture (.NET 8 Clean Architecture), SRS/SDD Specifications, Telemetry Ingestion Pipeline, SignalR Streaming, Web Admin Portal |
| **Nguyễn Thanh Minh** | **DE180825** | **Backend Core & IoT Integrator** | ASP.NET Core Web API, Entity Framework Core Migrations, MQTT Broker Integration, Threshold Rules Engine, Water Reporting |
| **Phạm Tuấn Dũng** | **DE180069** | **Mobile Lead (.NET MAUI)** | Cross-platform Mobile App (Android/iOS), Real-Time Telemetry Gauges, Offline-First SQLite Sync, Push Notifications (FCM) |
| **Lê Xuân Sơn** | **DE190646** | **QA Lead & DevOps** | Docker Infrastructure, CI/CD GitHub Actions Pipelines, Unit & Integration Testing (xUnit), Test & Quality Reporting (Report 5) |

---

## 🏛️ 4. System Architecture & Closed-Loop Workflow

The platform operates on a **Contract-First & Simulator-Driven Development** methodology, allowing the entire software ecosystem to be developed and verified independently of physical IC delivery:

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
      
📡 5. Unified MQTT Data Contracts5.1 Telemetry Ingestion (ESP32 $\rightarrow$ Backend)Topic: igms/telemetry/{garden_id}/{device_id}JSON{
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
5.2 Irrigation Actuator Command (Backend $\rightarrow$ ESP32)Topic: igms/actuator/{garden_id}/{device_id}/commandJSON{
  "command_id": "CMD-982312",
  "relay_id": 1,
  "action": "ON",
  "duration_sec": 900
}
5.3 Command Execution ACK (ESP32 $\rightarrow$ Backend)Topic: igms/actuator/{garden_id}/{device_id}/ackJSON{
  "command_id": "CMD-982312",
  "status": "SUCCESS",
  "relay_id": 1,
  "executed_at": "2026-09-10T14:30:02Z"
}
📂 6. Repository LayoutPlaintextIGMS-Capstone-Project/
├── .github/
│   └── workflows/
│       ├── build-and-test.yml        # Continuous Integration (Build & xUnit Tests)
│       └── docker-publish.yml        # Docker build validation
├── docs/                             # Academic Deliverables (Report 1-5, SRS, SDD, PMP)
├── src/
│   ├── Core/
│   │   ├── IGMS.Domain/              # Entities: Garden, Parcel, Device, TelemetryLog, Alert
│   │   └── IGMS.Application/         # CQRS / MediatR, DTOs, Business Rules, Interfaces
│   ├── Infrastructure/
│   │   ├── IGMS.Persistence/         # EF Core DbContext, Migrations, SQL Repositories
│   │   └── IGMS.Infrastructure/      # MQTT Background Worker, SignalR Hubs, Gateways
│   └── Presentation/
│       ├── IGMS.WebApi/              # ASP.NET Core 8 Web API, Swagger, JWT Auth
│       ├── IGMS.WebAdmin/            # Blazor / MVC Web Management Portal
│       └── IGMS.MobileApp/           # .NET MAUI Cross-Platform Client (Android & iOS)
├── tools/
│   └── IGMS.HardwareSimulator/       # C# Console App simulating ESP32 nodes & ACK responses
├── tests/
│   ├── IGMS.UnitTests/               # xUnit unit tests for rules engines and services
│   └── IGMS.IntegrationTests/        # Integration tests for API endpoints & Ingestion
├── .gitignore
├── docker-compose.yml                # Local infrastructure (EMQX Broker, SQL Server 2022)
├── LICENSE
└── README.md
⚡ 7. Quick Start & Local SetupRun the full end-to-end software stack on your local machine without needing physical hardware:7.1 Prerequisites.NET 8.0 SDKDocker DesktopVisual Studio 2022 with .NET desktop and .NET MAUI workloads.7.2 Launch Infrastructure ContainersBashgit clone [https://github.com/your-org/IGMS-Capstone-Project.git](https://github.com/your-org/IGMS-Capstone-Project.git)
cd IGMS-Capstone-Project

# Start EMQX MQTT Broker and SQL Server 2022
docker compose up -d
EMQX Dashboard: http://localhost:18083 (Credentials: admin / public)SQL Server: Port 1433 (User: sa, Password: YourStrong@Password123)7.3 Apply Relational MigrationsBashdotnet ef database update --project src/Infrastructure/IGMS.Persistence --startup-project src/Presentation/IGMS.WebApi
7.4 Start Web API & SignalR ServerBashcd src/Presentation/IGMS.WebApi
dotnet run
Swagger UI documentation available at: https://localhost:7001/swagger7.5 Run Hardware SimulatorIn a separate terminal, launch the simulator to broadcast synthetic sensor packets and handle actuator commands:Bashcd tools/IGMS.HardwareSimulator
dotnet run
🛡️ 8. GitFlow Branching & Quality GatesThe repository strictly enforces the GitFlow branching model:main: Production release baseline. Direct commits are blocked.develop: Active integration branch for sprint deliverables.feature/<issue-id>-<description>: Isolated feature branches branched from develop.bugfix/<issue-id>-<description>: Defect resolution branches.hotfix/<patch-version>: Emergency production bugfixes.Quality Gate & PR Standards:Every Pull Request requires at least 1 peer review approval before merging into develop or main.Automated CI workflow must pass without build warnings or test failures (Code Coverage target: $\ge 80\%$).
📄 9. License & Academic RightsThis project is developed as part of the Capstone Graduation Project at FPT University Danang. Licensed under the MIT License.