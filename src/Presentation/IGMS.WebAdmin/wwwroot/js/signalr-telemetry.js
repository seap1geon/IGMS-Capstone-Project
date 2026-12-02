// IGMS - SignalR Telemetry Client
// Connects to the WebApi TelemetryHub and updates the dashboard in real-time.

"use strict";

const SIGNALR_HUB_URL = "http://localhost:5033/hubs/telemetry";
const GARDEN_ID = "1"; // Default garden to monitor

// Build the SignalR connection
const connection = new signalR.HubConnectionBuilder()
    .withUrl(SIGNALR_HUB_URL)
    .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
    .configureLogging(signalR.LogLevel.Information)
    .build();

// Update connection status badge
function updateConnectionStatus(status, cssClass) {
    const badge = document.getElementById("connection-status");
    if (badge) {
        badge.textContent = status;
        badge.className = `badge ${cssClass} ms-2`;
    }
}

// Handle incoming telemetry data
connection.on("ReceiveTelemetry", function (data) {
    console.log("Telemetry received:", data);

    // Update gauge values
    updateGauge("soil-moisture", data.soil_moisture, 1);
    updateGauge("air-temp", data.air_temp, 1);
    updateGauge("air-humidity", data.air_humidity, 1);
    updateGauge("light-lux", data.light_lux, 0);
    updateGauge("battery-pct", data.battery_pct, 0);
    updateGauge("rssi-dbm", data.rssi_dbm, 0);

    // Add row to telemetry table (prepend for newest first)
    const tbody = document.getElementById("telemetry-body");
    if (tbody) {
        const row = document.createElement("tr");
        row.innerHTML = `
            <td>${new Date(data.timestamp).toLocaleString()}</td>
            <td>${data.device_id}</td>
            <td>${data.soil_moisture.toFixed(1)}</td>
            <td>${data.air_temp.toFixed(1)}</td>
            <td>${data.air_humidity.toFixed(1)}</td>
            <td>${data.light_lux.toFixed(0)}</td>
            <td>${data.battery_pct}</td>
            <td>${data.rssi_dbm}</td>
        `;
        tbody.insertBefore(row, tbody.firstChild);

        // Keep only the latest 50 rows
        while (tbody.children.length > 50) {
            tbody.removeChild(tbody.lastChild);
        }
    }
});

function updateGauge(elementId, value, decimals) {
    const el = document.getElementById(elementId);
    if (el) {
        el.textContent = typeof value === "number" ? value.toFixed(decimals) : value;
    }
}

// Connection lifecycle events
connection.onreconnecting(() => updateConnectionStatus("Đang kết nối lại...", "bg-warning"));
connection.onreconnected(() => {
    updateConnectionStatus("Đã kết nối", "bg-success");
    connection.invoke("JoinGardenGroup", GARDEN_ID).catch(err => console.error(err));
});
connection.onclose(() => updateConnectionStatus("Mất kết nối", "bg-danger"));

// Start connection
async function startConnection() {
    try {
        await connection.start();
        updateConnectionStatus("Đã kết nối", "bg-success");
        console.log("SignalR connected.");

        // Join the default garden group
        await connection.invoke("JoinGardenGroup", GARDEN_ID);
        console.log(`Joined garden group: ${GARDEN_ID}`);
    } catch (err) {
        console.error("SignalR connection error:", err);
        updateConnectionStatus("Lỗi kết nối", "bg-danger");
        setTimeout(startConnection, 5000);
    }
}

startConnection();
