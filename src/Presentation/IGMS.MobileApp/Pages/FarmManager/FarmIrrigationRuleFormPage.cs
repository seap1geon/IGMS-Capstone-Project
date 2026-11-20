using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

/// <summary>
/// Tạo hoặc sửa quy tắc tưới tự động. Quy tắc tùy chỉnh: tên, 4 thông số, lịch và thiết bị áp dụng.
/// Quy tắc theo giai đoạn: chỉ sửa 4 thông số (giống mục "Theo giai đoạn" trên WebAdmin).
/// </summary>
public sealed class FarmIrrigationRuleFormPage : ManagerSubPage
{
    private readonly FarmManagerApi _api;
    private readonly IrrigationOverviewModel _overview;
    private readonly IrrigationRuleItem? _rule;
    private readonly Func<Task> _onSaved;
    private readonly bool _isStage;

    private readonly Entry _name = new() { Placeholder = "Ví dụ: Tưới bù ẩm lô A1", FontSize = 14, MaxLength = 200 };
    private readonly Entry _schedule = new() { Placeholder = "Tự Động 24/7 (AI Guard)", FontSize = 14, MaxLength = 100 };
    private readonly Entry _dry;
    private readonly Entry _wet;
    private readonly Entry _pump;
    private readonly Entry _cooldown;
    private readonly Dictionary<int, Switch> _deviceSwitches = new();
    private bool _built;

    public FarmIrrigationRuleFormPage(FarmManagerApi api, IrrigationOverviewModel overview, IrrigationRuleItem? rule, Func<Task> onSaved)
        : base(rule == null ? "Tạo quy tắc tưới" : rule.IsStageRule ? "Sửa quy tắc theo giai đoạn" : "Sửa quy tắc tưới",
            rule?.GrowthStageName ?? rule?.RuleName ?? "Quy tắc tùy chỉnh")
    {
        _api = api;
        _overview = overview;
        _rule = rule;
        _onSaved = onSaved;
        _isStage = rule?.IsStageRule == true;

        _name.Text = rule?.RuleName ?? string.Empty;
        _schedule.Text = rule?.ScheduleType ?? "Tự Động 24/7 (AI Guard)";
        _dry = ManagerUi.NumberEntry(rule?.DryThreshold ?? 50);
        _wet = ManagerUi.NumberEntry(rule?.WetThreshold ?? 75);
        _pump = ManagerUi.NumberEntry(rule?.PumpDurationSeconds ?? 15, "0");
        _cooldown = ManagerUi.NumberEntry(rule?.CooldownSeconds ?? 60, "0");
    }

    protected override bool ReloadOnAppearing => false;

    protected override Task LoadAsync()
    {
        if (_built) return Task.CompletedTask;
        _built = true;
        Body.Children.Clear();

        if (!_isStage)
        {
            Body.Children.Add(ManagerUi.Card(new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    ManagerUi.Field("Tên quy tắc", _name),
                    ManagerUi.Field("Lịch chạy", _schedule, "Mô tả lịch hiển thị trên web, ví dụ \"Tự Động 24/7 (AI Guard)\".")
                }
            }));
        }

        var dryHint = _isStage ? "20–80%" : "0–100%";
        var wetHint = _isStage ? "30–95%, lớn hơn ngưỡng bật" : "Lớn hơn ngưỡng bật";
        var grid = new Grid
        {
            ColumnSpacing = 10,
            RowSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) }
        };
        grid.Add(ManagerUi.Field("Bật bơm khi đất < (%)", _dry, dryHint), 0, 0);
        grid.Add(ManagerUi.Field("Dừng khi đất ≥ (%)", _wet, wetHint), 1, 0);
        grid.Add(ManagerUi.Field("Mỗi lần tưới (giây)", _pump, "5–300 giây"), 0, 1);
        grid.Add(ManagerUi.Field("Nghỉ ngấm (giây)", _cooldown, "10–600 giây"), 1, 1);
        Body.Children.Add(ManagerUi.SectionLabel("Thông số gửi xuống ESP32"));
        Body.Children.Add(ManagerUi.Card(grid));

        if (_isStage)
        {
            var stage = _overview.Stages.FirstOrDefault(item => item.Code == _rule!.GrowthStage);
            if (stage != null)
            {
                Body.Children.Add(ManagerUi.Card(new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        ManagerUi.Title($"{stage.Name} · {stage.MonthsLabel}", 14),
                        ManagerUi.Caption($"Giá trị đề xuất: bật < {stage.DryThreshold:0}%, dừng ≥ {stage.WetThreshold:0}%, tưới {stage.PumpDurationSeconds}s, nghỉ {stage.CooldownSeconds}s."),
                        ManagerUi.Caption(stage.Note, 12)
                    }
                }));
            }
        }
        else
        {
            RenderDevicePicker();
        }

        Body.Children.Add(ManagerUi.PrimaryBtn(_rule == null ? "Tạo quy tắc" : "Lưu thay đổi", () => SaveAsync(false)));
        return Task.CompletedTask;
    }

    private void RenderDevicePicker()
    {
        var devices = _overview.Devices.Where(device => device.CanUseRule).ToList();
        Body.Children.Add(ManagerUi.SectionLabel($"Thiết bị áp dụng ({devices.Count})"));
        if (devices.Count == 0)
        {
            Body.Children.Add(ManagerUi.Empty("Chưa có thiết bị đang hoạt động",
                "Có thể lưu quy tắc trước; quy tắc chưa gán thiết bị sẽ ở trạng thái tạm dừng."));
            return;
        }

        var list = new VerticalStackLayout { Spacing = 10 };
        foreach (var device in devices)
        {
            var assignedHere = _rule != null && device.RuleId == _rule.Id;
            var toggle = new Switch { IsToggled = assignedHere };
            _deviceSwitches[device.DeviceId] = toggle;
            var note = device.RuleId == null
                ? device.LocationText
                : assignedHere
                    ? $"{device.LocationText} · đang dùng quy tắc này"
                    : $"{device.LocationText} · đang dùng \"{device.RuleName}\" (sẽ chuyển sang)";
            list.Children.Add(ManagerUi.SwitchRow(device.DeviceCode, note, toggle));
        }
        Body.Children.Add(ManagerUi.Card(list));
    }

    private async Task SaveAsync(bool confirmReassignment)
    {
        if (!ManagerUi.TryReadDouble(_dry, out var dry) || !ManagerUi.TryReadDouble(_wet, out var wet)
            || !ManagerUi.TryReadInt(_pump, out var pump) || !ManagerUi.TryReadInt(_cooldown, out var cooldown))
        {
            await DisplayAlert("Thiếu thông tin", "Nhập số hợp lệ cho các ngưỡng và thời gian.", "Đóng");
            return;
        }
        if (dry >= wet)
        {
            await DisplayAlert("Ngưỡng chưa đúng", "Ngưỡng bật bơm phải nhỏ hơn ngưỡng dừng.", "Đóng");
            return;
        }

        ApiMessage result;
        if (_isStage)
        {
            result = await _api.UpdateStageRuleAsync(_rule!.Id, new StageRuleRequest
            {
                DryThreshold = dry, WetThreshold = wet, PumpDurationSeconds = pump, CooldownSeconds = cooldown
            });
        }
        else
        {
            if (string.IsNullOrWhiteSpace(_name.Text))
            {
                await DisplayAlert("Thiếu tên", "Nhập tên quy tắc.", "Đóng");
                return;
            }

            var request = new RuleUpsertRequest
            {
                RuleName = _name.Text.Trim(),
                ScheduleType = _schedule.Text,
                DryThreshold = dry,
                WetThreshold = wet,
                PumpDurationSeconds = pump,
                CooldownSeconds = cooldown,
                DeviceIds = _deviceSwitches.Where(item => item.Value.IsToggled).Select(item => item.Key).ToList(),
                ConfirmReassignment = confirmReassignment
            };
            try
            {
                result = _rule == null ? await _api.CreateRuleAsync(request) : await _api.UpdateRuleAsync(_rule.Id, request);
            }
            catch (ApiException exception) when (exception.RequiresReassignmentConfirmation && !confirmReassignment)
            {
                if (await DisplayAlert("Chuyển thiết bị", exception.Message, "Chuyển", "Hủy"))
                    await SaveAsync(true);
                return;
            }
        }

        await DisplayAlert("Đã lưu", result.Message ?? "Đã lưu quy tắc.", "Đóng");
        await Navigation.PopAsync();
        await _onSaved();
    }
}
