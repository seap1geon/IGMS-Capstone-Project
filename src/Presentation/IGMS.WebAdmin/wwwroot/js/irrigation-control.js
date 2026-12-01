(() => {
    "use strict";
    const root = document.getElementById("irrigation-control");
    const form = document.getElementById("irrigation-form");
    if (!root || !form) return;
    const device = document.getElementById("irrigation-device");
    const duration = document.getElementById("irrigation-duration");
    const on = document.getElementById("irrigation-on");
    const off = document.getElementById("irrigation-off");
    const result = document.getElementById("irrigation-result");
    const startLocked = on.disabled;
    let generation = 0;
    form.addEventListener("submit", event => event.preventDefault());
    const setText = (id, value) => { document.getElementById(id).textContent = value || "—"; };
    function render(command) {
        setText("irrigation-command-id", command.commandId);
        setText("irrigation-command-device", command.deviceId);
        setText("irrigation-command-time", new Date(command.sentAt).toLocaleString("vi-VN"));
        result.textContent = command.statusLabel + (command.failureReason ? ". " + command.failureReason : "");
    }
    async function poll(commandId, current) {
        for (let attempt = 0; attempt < 70 && current === generation; attempt++) {
            await new Promise(resolve => setTimeout(resolve, 2000));
            if (current !== generation) return;
            try {
                const response = await fetch(root.dataset.statusUrl + "?commandId=" + encodeURIComponent(commandId), { credentials: "same-origin" });
                if (!response.ok) throw new Error("Không lấy được trạng thái lệnh");
                const body = await response.json();
                if (current !== generation) return;
                if (!body.command) throw new Error("Thiếu dữ liệu trạng thái lệnh");
                render(body.command);
                if (!["Pending", "DeliveryUnknown"].includes(body.command.status)) return;
            } catch {
                if (current === generation) result.textContent = "Chưa tải được trạng thái lệnh. Không tự gửi lại; đang thử đọc lại trạng thái.";
            }
        }
        if (current === generation) result.textContent = "Chưa xác nhận được kết quả. Giữ mã lệnh để kiểm tra; có thể gửi OFF.";
    }
    async function send(action) {
        if (action === "ON" && (!document.getElementById("irrigation-confirm").checked || !duration.checkValidity())) {
            result.textContent = "Chọn thời lượng hợp lệ và xác nhận đã kiểm tra thiết bị trước khi bật tưới.";
            if (!duration.checkValidity()) duration.reportValidity();
            return;
        }
        const selected = device.selectedOptions[0];
        if (!selected) return;
        const current = ++generation;
        on.disabled = true;
        // OFF remains available while waiting for an ON response.
        if (action === "OFF") off.disabled = true;
        result.textContent = "Đang gửi lệnh " + action + ", chờ phản hồi…";
        try {
            const response = await fetch(root.dataset.sendUrl, {
                method: "POST", credentials: "same-origin",
                headers: { "Content-Type": "application/json", "RequestVerificationToken": form.querySelector("[name=__RequestVerificationToken]").value,
                    "Idempotency-Key": crypto.randomUUID() },
                body: JSON.stringify({ gardenId: Number(selected.dataset.garden), deviceId: selected.value,
                    relayId: 1, action, durationSec: action === "ON" ? Number(duration.value) : 1 })
            });
            const body = await response.json();
            if (current !== generation) return;
            if (body.command) {
                render(body.command);
                if (["Pending", "DeliveryUnknown"].includes(body.command.status)) void poll(body.command.commandId, current);
            } else result.textContent = body.message || "Không gửi được lệnh. Kiểm tra quyền và kết nối.";
        } catch {
            if (current === generation) result.textContent = "Chưa rõ kết quả gửi. Không tự gửi lại lệnh bật; có thể gửi lệnh tắt để dừng thiết bị.";
        } finally {
            if (current === generation) { on.disabled = startLocked; off.disabled = false; }
        }
    }
    on.addEventListener("click", () => void send("ON"));
    off.addEventListener("click", () => void send("OFF"));
})();
