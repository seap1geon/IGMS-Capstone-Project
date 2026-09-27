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

## 👥 3. Engineering Team & Responsibilities (4 Members)

Following internal team restructuring, the engineering team operates with 4 core members covering the full SDLC[cite: 1]:

| Member Name | Student ID | Academic Role | Primary Responsibilities |
| --- | --- | --- | --- |
| **Nguyen Van Nhat Nam** | **DE190458** | **Project Leader & Architect** | Solution Architecture (.NET 8 Clean Architecture), Ingestion Pipeline, SignalR Streaming, Web Admin Portal, SRS/SDD Lead[cite: 1, 4] |
| **Nguyen Thanh Minh** | **DE180825** | **Backend Core & IoT Integrator** | ASP.NET Core Web API, EF Core Migrations, MQTT Broker Integration, Threshold & Rules Engine[cite: 1, 4] |
| **Pham Tuan Dung** | **DE180069** | **Mobile Lead (.NET MAUI)** | Cross-platform Mobile Client (Android/iOS), Live Telemetry Gauges, Offline SQLite Sync, Push Notifications[cite: 1, 4] |
| **Le Xuan Son** | **DE190646** | **QA Lead & DevOps** | Docker Setup, CI/CD GitHub Actions, Unit & Integration Testing (xUnit), Test Reporting (Report 5)[cite: 1, 4] |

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
│   └── workflows/
│       ├── build-and-test.yml        # CI Pipeline (dotnet test & build verification)
│       └── docker-publish.yml        # Container build validation
├── docs/                             # Academic Deliverables (Report 1-5, SRS, SDD)
├── src/
│   ├── Core/
│   │   ├── IGMS.Domain/              # Entities: Garden, Device, AlertLog, TelemetryLog, User
│   │   └── IGMS.Application/         # CQRS / MediatR, DTOs, Business Rules, Interfaces
│   ├── Infrastructure/
│   │   ├── IGMS.Persistence/         # EF Core DbContext, Migrations, SQL Repositories
│   │   └── IGMS.Infrastructure/      # MQTT Background Services, SignalR Hubs, Notification Gateways
│   └── Presentation/
│       ├── IGMS.WebApi/              # ASP.NET Core 8 Web API, Swagger, JWT Bearer Auth
│       ├── IGMS.WebAdmin/            # Blazor Server / MVC Web Management Portal
│       └── IGMS.MobileApp/           # .NET MAUI Cross-Platform Client (Android & iOS)
├── tools/
│   └── IGMS.HardwareSimulator/       # C# Console App simulating ESP32 nodes & ACK packets
├── tests/
│   ├── IGMS.UnitTests/               # xUnit unit tests for rules engines and domain logic
│   └── IGMS.IntegrationTests/        # In-memory API and MQTT Ingestion integration tests
├── .gitignore
├── docker-compose.yml                # Local infrastructure (EMQX Broker, SQL Server 2022)
└── README.md

```

---

## ⚡ 7. Quick Start & Local Setup

Run the entire platform locally using the hardware simulator without requiring physical electronics[cite: 1, 8]:

### 7.1 Prerequisites

* [.NET 8.0 SDK](https://www.google.com/search?q=https://dotnet.microsoft.com/download/dotnet/8.0)[cite: 1, 4]
* [Docker Desktop](https://www.google.com/search?q=https://www.docker.com/products/docker-desktop)[cite: 1, 5]
* [Visual Studio 2022](https://www.google.com/search?q=https://visualstudio.microsoft.com/vs/) (with *.NET desktop development* and *.NET MAUI development* workloads)[cite: 1, 5]

### 7.2 Launch Local Infrastructure Containers

Start the EMQX MQTT Broker and Microsoft SQL Server 2022 containers[cite: 1, 8]:

```bash
git clone https://github.com/<your-org-or-username>/IGMS-Capstone-Project.git
cd IGMS-Capstone-Project

docker compose up -d

```

* **EMQX Dashboard:** `http://localhost:18083` (Credentials: `admin` / `public`)[cite: 1, 8]
* **SQL Server:** Port `1433` (User: `sa`, Password: `YourStrong@Password123`)[cite: 1, 8]

### 7.3 Apply Relational Migrations

```bash
dotnet ef database update --project src/Infrastructure/IGMS.Persistence --startup-project src/Presentation/IGMS.WebApi

```

### 7.4 Run Backend Web API

```bash
cd src/Presentation/IGMS.WebApi
dotnet run

```

* Access Swagger API documentation at: `https://localhost:7001/swagger`

### 7.5 Launch Hardware Simulator

In a separate terminal, launch the simulator to broadcast synthetic ginseng sensor metrics and process actuation commands[cite: 1, 8]:

```bash
cd tools/IGMS.HardwareSimulator
dotnet run

```

### 7.6 Farm Manager Parcel API and Telemetry

Start WebApi and WebAdmin in separate terminals after configuring a valid SQL Server connection string and JWT key in `src/Presentation/IGMS.WebApi/appsettings.json`:

```bash
dotnet run --project src/Presentation/IGMS.WebApi
dotnet run --project src/Presentation/IGMS.WebAdmin
```

WebAdmin uses the WebApi base URL configured in `src/Presentation/IGMS.WebAdmin/appsettings.json` (default: `http://localhost:50654`). Sign in with a `FarmManager` account. The `/Garden` and `/Parcel` pages call the authenticated API instead of writing static or local-only data. A manager can create a garden with initial parcels or leave it empty and add parcels later. Clicking a garden name opens its child parcel list. Parcel API routes are `GET/POST /api/parcels`, `GET/PUT/DELETE /api/parcels/{id}`, and `GET /api/gardens/assigned`. New gardens and parcels are scoped to the signed-in manager; the unassigned demo gardens are available to FarmManager accounts. Parcel irrigation threshold and cultivation status are stored on `Parcels`.

Apply the `AddParcelCultivationSettings` migration before using the updated application:

```bash
dotnet ef database update --project src/Infrastructure/IGMS.Persistence --startup-project src/Presentation/IGMS.WebApi
```

On an empty database, WebApi seeds three demo gardens, four parcels, and a simulator device on startup after migrations have been applied. The simulator publishes MQTT telemetry. The WebApi consumer validates the device code and garden against registered devices, persists accepted readings to `TelemetryLogs`, and the Nodes page reads the latest saved values through the API. By default, the simulator uses device code `ESP32_ZONE_A_02` and garden ID `1`. Configure `IGMS_DEVICE_ID`, `IGMS_GARDEN_ID`, `IGMS_MQTT_HOST`, `IGMS_MQTT_PORT`, and `IGMS_TELEMETRY_INTERVAL_MS` environment variables to match a different registered device or broker. Replace the placeholder connection password and JWT signing key before running the services.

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
