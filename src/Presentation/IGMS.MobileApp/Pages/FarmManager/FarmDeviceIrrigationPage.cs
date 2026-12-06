using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

/// <summary>
/// Chế độ tưới của một thiết bị: tự động theo giai đoạn sinh trưởng (server tự đổi quy tắc mẫu)
/// hoặc dùng một quy tắc tùy chỉnh. Kèm loại lô và ngày trồng để xác định giai đoạn.
/// </summary>
public sealed class FarmDeviceIrrigationPage : ManagerSubPage
{
    private readonly FarmManagerApi _api;
    private readonly IrrigationOverviewModel _overview;
    private readonly IrrigationDeviceItem _device;
    private readonly Func<Task> _onSaved;

    private readonly SegmentedControl _mode;
    private readonly OptionSelector _parcelType = new() { Title = "Loại lô", FontSize = 14 };
    private readonly Switch _hasPlantedOn = new();
    private readonly DatePicker _plantedOn = new() { Format = "dd/MM/yyyy", FontSize = 14 };
    private readonly OptionSelector _rulePicker = new() { Title = "Chọn quy tắc tùy chỉnh", FontSize = 14 };
    private readonly VerticalStackLayout _manualSection = new() { Spacing = 8 };
    private List<IrrigationRuleItem> _customRules = [];
    private bool _built;

    public FarmDeviceIrrigationPage(FarmManagerApi api, IrrigationOverviewModel overview, IrrigationDeviceItem device, Func<Task> onSaved)
        : base("Chế độ tưới thiết bị", $"{device.DeviceCode} · {device.LocationText}")
    {
        _api = api;
        _overview = overview;
        _device = device;
        _onSaved = onSaved;
        _mode = new SegmentedControl(["Tự động theo giai đoạn", "Quy tắc tùy chỉnh"], device.IsAuto || device.RuleId == null ? 0 : 1);
        _parcelType.Borderless = true;
        _rulePicker.Borderless = true;
    }

    protected override bool ReloadOnAppearing => false;

    protected override Task LoadAsync()
    {
        if (_built) return Task.CompletedTask;
        _built = true;
        Body.Children.Clear();

        Body.Children.Add(ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                ManagerUi.Title(_device.DeviceCode, 15),
                ManagerUi.Caption(_device.LocationText),
                ManagerUi.ChipRow(
                    _device.RuleId == null
                        ? ManagerUi.Chip("Chưa có quy tắc", ManagerUi.Tone.Gray)
                        : ManagerUi.Chip(_device.IsAuto ? "Tự động theo giai đoạn" : "Thủ công", _device.IsAuto ? ManagerUi.Tone.Ok : ManagerUi.Tone.Info),
                    ManagerUi.Chip($"Giai đoạn lô: {_device.StageName}", ManagerUi.Tone.Gray)),
                ManagerUi.Caption(_device.RuleName == null ? "Chưa gắn quy tắc." : $"Đang dùng: {_device.RuleName}", 12)
            }
        }));

        Body.Children.Add(ManagerUi.SectionLabel("Chế độ"));
        Body.Children.Add(_mode);
        if (!_overview.HasTemplates)
            Body.Children.Add(ManagerUi.Caption("Chưa có bộ quy tắc mẫu: vào Tưới → Giai đoạn → \"Tạo bộ quy tắc mẫu\" trước khi chọn tự động.", 12));

        _parcelType.ItemsSource = new List<string> { "Trồng chính", "Vườn ươm" };
        _parcelType.SelectedIndex = _device.ParcelType == "Nursery" ? 1 : 0;
        _hasPlantedOn.IsToggled = _device.PlantedOn.HasValue;
        _plantedOn.Date = _device.PlantedOn?.Date ?? DateTime.Today;
        _plantedOn.MaximumDate = DateTime.Today;
        _plantedOn.IsEnabled = _hasPlantedOn.IsToggled;
        _hasPlantedOn.Toggled += (_, args) => _plantedOn.IsEnabled = args.Value;

        Body.Children.Add(ManagerUi.SectionLabel("Thông tin lô (xác định giai đoạn)"));
        if (_device.ParcelId == null)
        {
            Body.Children.Add(ManagerUi.Caption("Thiết bị chưa gắn lô nên dùng giai đoạn của lô trồng chính theo tháng.", 12));
        }
        Body.Children.Add(ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                ManagerUi.Field("Loại lô", _parcelType),
                ManagerUi.SwitchRow("Có ngày trồng", "60 ngày đầu sau khi trồng dùng quy tắc \"Mới trồng\".", _hasPlantedOn),
                ManagerUi.Field("Ngày trồng", _plantedOn)
            }
        }));

        _customRules = _overview.Rules.Where(rule => !rule.IsStageRule).OrderBy(rule => rule.RuleName).ToList();
        _rulePicker.ItemsSource = _customRules.Select(rule => $"{rule.RuleName} (< {rule.DryThreshold:0}% / ≥ {rule.WetThreshold:0}%)").ToList();
        var current = _customRules.FindIndex(rule => rule.Id == _device.RuleId);
        _rulePicker.SelectedIndex = current;
        _manualSection.Children.Add(ManagerUi.SectionLabel("Quy tắc tùy chỉnh"));
        _manualSection.Children.Add(_customRules.Count == 0
            ? ManagerUi.Empty("Chưa có quy tắc tùy chỉnh", "Tạo quy tắc ở Tưới → Quy tắc.")
            : ManagerUi.Card(ManagerUi.Field("Quy tắc", _rulePicker), 12));
        _manualSection.IsVisible = _mode.SelectedIndex == 1;
        _mode.SelectionChanged += (_, index) => _manualSection.IsVisible = index == 1;
        Body.Children.Add(_manualSection);

        Body.Children.Add(ManagerUi.PrimaryBtn("Lưu chế độ tưới", SaveAsync));
        if (_device.RuleId != null)
        {
            Body.Children.Add(ManagerUi.DangerBtn("Bỏ gắn quy tắc", async () =>
            {
                if (!await DisplayAlert("Bỏ gắn quy tắc", $"Thiết bị {_device.DeviceCode} sẽ ngừng tưới tự động.", "Bỏ gắn", "Hủy")) return;
                var result = await _api.AssignRuleAsync(_device.DeviceId, null);
                await DisplayAlert("Đã lưu", result.Message ?? "Đã bỏ gắn quy tắc.", "Đóng");
                await Navigation.PopAsync();
                await _onSaved();
            }));
        }
        return Task.CompletedTask;
    }

    private async Task SaveAsync()
    {
        var auto = _mode.SelectedIndex == 0;
        int? ruleId = null;
        if (!auto)
        {
            if (_rulePicker.SelectedIndex < 0 || _rulePicker.SelectedIndex >= _customRules.Count)
            {
                await DisplayAlert("Chưa chọn quy tắc", "Chọn một quy tắc tùy chỉnh cho chế độ thủ công.", "Đóng");
                return;
            }
            ruleId = _customRules[_rulePicker.SelectedIndex].Id;
        }

        var result = await _api.SetDeviceModeAsync(_device.DeviceId, new DeviceModeRequest
        {
            Mode = auto ? "Auto" : "Manual",
            RuleId = ruleId,
            ParcelType = _parcelType.SelectedIndex == 1 ? "Nursery" : "Main",
            PlantedOn = _hasPlantedOn.IsToggled ? DateTime.SpecifyKind(_plantedOn.Date.Date, DateTimeKind.Unspecified) : null
        });
        await DisplayAlert(result.Synced ? "Đã lưu" : "Đã lưu (chưa gửi tới thiết bị)", result.Message ?? "Đã lưu chế độ tưới.", "Đóng");
        await Navigation.PopAsync();
        await _onSaved();
    }
}
