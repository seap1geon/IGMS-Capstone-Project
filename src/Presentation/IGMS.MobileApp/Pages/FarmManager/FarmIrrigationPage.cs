using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;
using Microsoft.Maui.Layouts;

namespace IGMS.MobileApp;

/// <summary>
/// Tab "Tưới" của FarmManager: điều khiển bơm tay, quy tắc tưới tự động, quy tắc theo giai đoạn
/// sâm Ngọc Linh và điều kiện tự dừng tưới. Dữ liệu lấy từ api/manager/irrigation (dùng chung với WebAdmin).
/// </summary>
public sealed class FarmIrrigationPage : ContentView
{
    private static readonly string[] Sections = ["Điều khiển", "Quy tắc", "Giai đoạn", "Tự dừng"];

    private readonly FarmManagerApi _api;
    private readonly TelemetryHubService _telemetryHub;
    private readonly RefreshView _refresh;
    private readonly Label _stageLabel = ManagerUi.Caption("Đang tải...");
    private readonly FlexLayout _summaryChips = ManagerUi.ChipRow();
    private readonly SegmentedControl _sections = new(Sections);
    private readonly VerticalStackLayout _content = new() { Spacing = 12 };
    private readonly VerticalStackLayout _deviceCardsContainer = new() { Spacing = 12 };
    private readonly Dictionary<string, DeviceTelemetryLabels> _telemetryLabels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Button _fab;
    private readonly OptionSelector _gardenFilter = new() { Title = "Tất cả vườn", FontSize = 13 };
    private readonly OptionSelector _parcelFilter = new() { Title = "Tất cả lô", FontSize = 13 };
    private readonly OptionSelector _statusFilter = new() { Title = "Tất cả trạng thái", FontSize = 13 };
    private readonly StyledSearchField _deviceSearch = new() { Placeholder = "Tìm mã thiết bị, tên lô...", FontSize = 14 };
    private readonly Button _filterToggleButton = new()
    {
        Text = "Bộ lọc  ▾",
        FontSize = 12,
        FontAttributes = FontAttributes.Bold,
        TextColor = ManagerUi.Primary,
        BackgroundColor = Colors.White,
        BorderColor = ManagerUi.Line,
        BorderWidth = 1,
        CornerRadius = 10,
        HeightRequest = 40,
        Padding = new Thickness(12, 0),
        HorizontalOptions = LayoutOptions.Start
    };
    private readonly Button _resetDeviceFilters = new()
    {
        Text = "Đặt lại",
        FontSize = 12,
        TextColor = ManagerUi.Text,
        BackgroundColor = Colors.White,
        BorderColor = ManagerUi.Line,
        BorderWidth = 1,
        CornerRadius = 10,
        HeightRequest = 48,
        Padding = new Thickness(12, 0)
    };
    private readonly List<(int? Id, string Name)> _gardenFilterOptions = [];
    private readonly List<(string Key, string Name)> _parcelFilterOptions = [];
    private readonly List<(string Key, string Name)> _statusFilterOptions = [];

    private IrrigationOverviewModel? _overview;
    private Dictionary<string, TelemetryReading> _latest = new();
    private List<IrrigationCommandItem> _commands = [];
    private bool _loading;
    private bool _updatingFilters;
    private bool _filtersExpanded;
    private View? _deviceFilterPanel;
    private int? _selectedGardenId;
    private string _selectedParcelKey = "all";
    private string _selectedDeviceStatus = "all";
    private string _deviceSearchText = string.Empty;

    public FarmIrrigationPage(FarmManagerApi api, TelemetryHubService telemetryHub)
    {
        _api = api;
        _telemetryHub = telemetryHub;
        BackgroundColor = ManagerUi.PageBackground;

        _gardenFilter.SelectedIndexChanged += (_, _) =>
        {
            if (_updatingFilters) return;
            _selectedGardenId = _gardenFilter.SelectedIndex > 0 && _gardenFilter.SelectedIndex < _gardenFilterOptions.Count
                ? _gardenFilterOptions[_gardenFilter.SelectedIndex].Id
                : null;
            _selectedParcelKey = "all";
            _updatingFilters = true;
            _parcelFilter.SelectedIndex = 0;
            _updatingFilters = false;
            RefreshControlDeviceCards();
        };
        _parcelFilter.SelectedIndexChanged += (_, _) =>
        {
            if (_updatingFilters) return;
            _selectedParcelKey = _parcelFilter.SelectedIndex >= 0 && _parcelFilter.SelectedIndex < _parcelFilterOptions.Count
                ? _parcelFilterOptions[_parcelFilter.SelectedIndex].Key
                : "all";
            RefreshControlDeviceCards();
        };
        _statusFilter.SelectedIndexChanged += (_, _) =>
        {
            if (_updatingFilters) return;
            _selectedDeviceStatus = _statusFilter.SelectedIndex >= 0 && _statusFilter.SelectedIndex < _statusFilterOptions.Count
                ? _statusFilterOptions[_statusFilter.SelectedIndex].Key
                : "all";
            RefreshControlDeviceCards();
        };
        _filterToggleButton.Clicked += (_, _) =>
        {
            _filtersExpanded = !_filtersExpanded;
            UpdateFilterToggle();
        };
        _deviceSearch.TextChanged += (_, args) =>
        {
            _deviceSearchText = args.NewTextValue?.Trim() ?? string.Empty;
            RefreshControlDeviceCards();
        };
        _resetDeviceFilters.Clicked += (_, _) =>
        {
            _selectedGardenId = null;
            _selectedParcelKey = "all";
            _selectedDeviceStatus = "all";
            _deviceSearchText = string.Empty;
            _deviceSearch.Text = string.Empty;
            _updatingFilters = true;
            _gardenFilter.SelectedIndex = 0;
            _parcelFilter.SelectedIndex = 0;
            _statusFilter.SelectedIndex = 0;
            _updatingFilters = false;
            RefreshControlDeviceCards();
        };

        var header = ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                ManagerUi.Title("Tưới và điều khiển thiết bị"),
                _stageLabel,
                _summaryChips
            }
        });

        _sections.SelectionChanged += (_, _) => Render();

        _refresh = new RefreshView
        {
            RefreshColor = ManagerUi.Primary,
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Spacing = 12,
                    Padding = new Thickness(16, 14, 16, 90),
                    Children = { header, _sections, _content }
                }
            }
        };
        _refresh.Refreshing += async (_, _) => await LoadDataAsync();

        // Nút "+" chỉ hiện ở mục Quy tắc để tạo quy tắc mới.
        _fab = ManagerUi.Fab(() => _overview == null
            ? Task.CompletedTask
            : ManagerUi.PushAsync(new FarmIrrigationRuleFormPage(_api, _overview, null, LoadDataAsync)));
        _fab.IsVisible = false;
        Content = ManagerUi.Overlay(_refresh, _fab);
    }

    public Task RefreshDataAsync() => LoadDataAsync();

    public async Task RefreshLiveReadingsAsync()
    {
        if (_sections.SelectedIndex != 0) return;
        try
        {
            var readings = await _api.GetLatestTelemetryAsync();
            _latest = readings
                .GroupBy(reading => reading.DeviceId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.OrderByDescending(reading => reading.Timestamp).First(), StringComparer.OrdinalIgnoreCase);

            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                foreach (var (deviceCode, labels) in _telemetryLabels)
                {
                    _latest.TryGetValue(deviceCode, out var reading);
                    labels.Soil.Text = reading is null ? "--" : $"{ManagerUi.Number(reading.SoilMoisture)}%";
                    labels.Temperature.Text = reading is null ? "--" : $"{ManagerUi.Number(reading.AirTemp)}°C";
                    labels.Updated.Text = reading is null ? "Chưa có" : ManagerUi.LocalTime(reading.Timestamp, "HH:mm");
                }
            });
        }
        catch (Exception)
        {
            // Keep the last values visible if the periodic request briefly fails.
        }
    }

    private async Task LoadDataAsync()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            var overviewTask = _api.GetIrrigationOverviewAsync();
            var telemetryTask = _api.GetLatestTelemetryAsync();
            var commandsTask = _api.GetRecentCommandsAsync(take: 15);
            _overview = await overviewTask;
            try { _latest = (await telemetryTask).GroupBy(t => t.DeviceId).ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.Timestamp).First()); }
            catch { _latest = new(); }
            try { _commands = await commandsTask; }
            catch { _commands = []; }

            _stageLabel.Text = $"Giai đoạn hiện tại của lô trồng chính: {_overview.CurrentStageName} ({_overview.SeasonLabel}).";
            _summaryChips.Children.Clear();
            var irrigable = _overview.Devices.Count(device => device.CanIrrigate);
            var enabledRules = _overview.Rules.Count(rule => rule.IsEnabled);
            AddChip($"{irrigable} thiết bị điều khiển được", ManagerUi.Tone.Info);
            AddChip($"{enabledRules} quy tắc đang chạy", enabledRules > 0 ? ManagerUi.Tone.Ok : ManagerUi.Tone.Gray);
            if (_overview.Holds.Count > 0) AddChip($"{_overview.Holds.Count} thiết bị đang tạm dừng tưới", ManagerUi.Tone.Warn);
            Render();
        }
        catch (Exception exception)
        {
            _content.Children.Clear();
            _content.Children.Add(ManagerUi.Empty("Không tải được dữ liệu tưới", exception.Message));
        }
        finally
        {
            _loading = false;
            _refresh.IsRefreshing = false;
        }
    }

    private void AddChip(string text, ManagerUi.Tone tone)
    {
        var chip = ManagerUi.Chip(text, tone);
        chip.Margin = new Thickness(0, 0, 6, 6);
        _summaryChips.Children.Add(chip);
    }

    private void Render()
    {
        _content.Children.Clear();
        _telemetryLabels.Clear();
        _fab.IsVisible = _sections.SelectedIndex == 1 && _overview != null;
        if (_overview == null) return;
        switch (_sections.SelectedIndex)
        {
            case 0: RenderControl(_overview); break;
            case 1: RenderRules(_overview); break;
            case 2: RenderStages(_overview); break;
            default: RenderGuards(_overview); break;
        }
    }

    #region Điều khiển

    private void RenderControl(IrrigationOverviewModel overview)
    {
        if (!overview.CanStartManual)
        {
            _content.Children.Add(Notice("Máy chủ đang khóa lệnh bật tưới tay cho đến khi xác nhận firmware tự ngắt van an toàn. Bạn vẫn có thể gửi lệnh tắt.", ManagerUi.Tone.Warn));
        }

        ConfigureDeviceFilters(overview);
        UpdateFilterToggle();
        _deviceFilterPanel ??= BuildDeviceFilterPanel();
        _deviceFilterPanel.IsVisible = _filtersExpanded;
        _content.Children.Add(_filterToggleButton);
        _content.Children.Add(_deviceFilterPanel);
        _deviceCardsContainer.Children.Clear();
        _content.Children.Add(_deviceCardsContainer);
        RefreshControlDeviceCards();

        _content.Children.Add(ManagerUi.SectionLabel("Lệnh gần đây"));
        if (_commands.Count == 0)
        {
            _content.Children.Add(ManagerUi.Empty("Chưa có lệnh tưới", "Lệnh bật/tắt từ web, điện thoại và lệnh tự động sẽ hiện ở đây."));
            return;
        }
        var list = new VerticalStackLayout { Spacing = 0 };
        for (var i = 0; i < _commands.Count; i++)
        {
            var command = _commands[i];
            var row = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                Padding = new Thickness(0, 8),
                ColumnSpacing = 8
            };
            row.Add(new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    ManagerUi.Body($"{(command.Action == "ON" ? "Bật" : "Tắt")} · {command.DeviceId}", 13.5),
                    ManagerUi.Caption($"{ManagerUi.LocalTime(command.SentAtUtc)} · {(command.CommandSource == "Automatic" ? "Tự động" : "Thủ công")}"
                        + (command.Action == "ON" ? $" · {ManagerUi.Duration(command.DurationSec)}" : "")
                        + (string.IsNullOrWhiteSpace(command.FailureReason) ? "" : $" · {command.FailureReason}"), 12)
                }
            }, 0, 0);
            row.Add(ManagerUi.Chip(CommandStatusText(command.Status), CommandTone(command.Status)), 1, 0);
            list.Children.Add(row);
            if (i < _commands.Count - 1) list.Children.Add(new BoxView { HeightRequest = 1, Color = ManagerUi.Line });
        }
        _content.Children.Add(ManagerUi.Card(list, 12));
    }

    private void RefreshControlDeviceCards()
    {
        if (_overview is null || _sections.SelectedIndex != 0) return;
        var devices = FilterControlDevices(_overview.Devices);
        _telemetryLabels.Clear();
        _deviceCardsContainer.Children.Clear();
        _deviceCardsContainer.Children.Add(ManagerUi.SectionLabel($"Thiết bị tưới ({devices.Count})"));
        if (devices.Count == 0)
        {
            _deviceCardsContainer.Children.Add(ManagerUi.Empty("Không tìm thấy thiết bị phù hợp",
                "Hãy đổi vườn, lô, trạng thái hoặc từ khóa tìm kiếm."));
            return;
        }
        foreach (var device in devices)
            _deviceCardsContainer.Children.Add(DeviceControlCard(device, _overview));
    }

    private void ConfigureDeviceFilters(IrrigationOverviewModel overview)
    {
        _updatingFilters = true;
        try
        {
            var gardens = overview.Devices
                .GroupBy(device => device.GardenId)
                .Select(group => (Id: (int?)group.Key, Name: group.Select(device => device.GardenName).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? $"Vườn #{group.Key}"))
                .OrderBy(garden => garden.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            _gardenFilterOptions.Clear();
            _gardenFilterOptions.Add((null, "Tất cả vườn"));
            _gardenFilterOptions.AddRange(gardens);
            _gardenFilter.Items.Clear();
            _gardenFilter.Items.Add($"Tất cả vườn ({overview.Devices.Count})");
            foreach (var garden in gardens)
                _gardenFilter.Items.Add($"{garden.Name} ({overview.Devices.Count(device => device.GardenId == garden.Id)})");
            var gardenIndex = _selectedGardenId.HasValue
                ? _gardenFilterOptions.FindIndex(option => option.Id == _selectedGardenId)
                : 0;
            _gardenFilter.SelectedIndex = gardenIndex < 0 ? 0 : gardenIndex;

            var parcels = overview.Devices
                .Where(device => device.ParcelId.HasValue)
                .GroupBy(device => device.ParcelId!.Value)
                .Select(group => (Id: group.Key, Name: group.Select(device => device.ParcelName).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? $"Lô #{group.Key}"))
                .OrderBy(parcel => parcel.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            _parcelFilterOptions.Clear();
            _parcelFilterOptions.Add(("all", "Tất cả lô"));
            _parcelFilterOptions.Add(("unassigned", "Chưa gắn lô"));
            _parcelFilterOptions.AddRange(parcels.Select(parcel => ($"id:{parcel.Id}", parcel.Name)));
            _parcelFilter.Items.Clear();
            _parcelFilter.Items.Add($"Tất cả lô ({overview.Devices.Count})");
            _parcelFilter.Items.Add($"Chưa gắn lô ({overview.Devices.Count(device => !device.ParcelId.HasValue)})");
            foreach (var parcel in parcels)
                _parcelFilter.Items.Add($"{parcel.Name} ({overview.Devices.Count(device => device.ParcelId == parcel.Id)})");
            var parcelIndex = _parcelFilterOptions.FindIndex(option => option.Key == _selectedParcelKey);
            _parcelFilter.SelectedIndex = parcelIndex < 0 ? 0 : parcelIndex;

            ConfigureStatusFilter(overview.Devices);
        }
        finally
        {
            _updatingFilters = false;
        }
    }

    private View BuildDeviceFilterPanel()
    {
        var selectors = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8,
            Children = { _gardenFilter, _parcelFilter }
        };
        selectors.SetColumn(_parcelFilter, 1);
        var searchRow = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8,
            Children = { _deviceSearch, _resetDeviceFilters }
        };
        searchRow.SetColumn(_resetDeviceFilters, 1);
        return ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children = { selectors, _statusFilter, searchRow }
        }, 12);
    }

    private void ConfigureStatusFilter(IReadOnlyList<IrrigationDeviceItem> devices)
    {
        var baseDevices = devices.ToList();
        var filters = new (string Key, string Label, int Count)[]
        {
            ("all", "Tất cả", baseDevices.Count),
            ("online", "Trực tuyến", baseDevices.Count(IsDeviceOnline)),
            ("offline", "Mất kết nối", baseDevices.Count(device => !IsDeviceOnline(device))),
            ("unassigned", "Chưa gắn lô", baseDevices.Count(device => !device.ParcelId.HasValue)),
            ("irrigating", "Đang tưới", baseDevices.Count(device => string.Equals(device.PumpStatus, "ON", StringComparison.OrdinalIgnoreCase)))
        };

        _statusFilterOptions.Clear();
        _statusFilter.Items.Clear();
        foreach (var filter in filters)
        {
            _statusFilterOptions.Add((filter.Key, filter.Label));
            _statusFilter.Items.Add($"{filter.Label} ({filter.Count})");
        }
        var selectedIndex = _statusFilterOptions.FindIndex(option => option.Key == _selectedDeviceStatus);
        _statusFilter.SelectedIndex = selectedIndex < 0 ? 0 : selectedIndex;
    }

    private void UpdateFilterToggle()
    {
        _filterToggleButton.Text = _filtersExpanded ? "Bộ lọc  ▴" : "Bộ lọc  ▾";
        if (_deviceFilterPanel is not null) _deviceFilterPanel.IsVisible = _filtersExpanded;
    }

    private List<IrrigationDeviceItem> FilterControlDevices(IEnumerable<IrrigationDeviceItem> devices) => devices
        .Where(MatchesGardenAndParcel)
        .Where(MatchesDeviceSearch)
        .Where(device => _selectedDeviceStatus switch
        {
            "online" => IsDeviceOnline(device),
            "offline" => !IsDeviceOnline(device),
            "unassigned" => !device.ParcelId.HasValue,
            "irrigating" => string.Equals(device.PumpStatus, "ON", StringComparison.OrdinalIgnoreCase),
            _ => true
        })
        .ToList();

    private bool MatchesGardenAndParcel(IrrigationDeviceItem device)
    {
        if (_selectedGardenId.HasValue && device.GardenId != _selectedGardenId.Value) return false;
        return _selectedParcelKey switch
        {
            "unassigned" => !device.ParcelId.HasValue,
            var key when key.StartsWith("id:", StringComparison.Ordinal) && int.TryParse(key.AsSpan(3), out var parcelId) => device.ParcelId == parcelId,
            _ => true
        };
    }

    private bool MatchesDeviceSearch(IrrigationDeviceItem device) => string.IsNullOrWhiteSpace(_deviceSearchText)
        || device.DeviceCode.Contains(_deviceSearchText, StringComparison.CurrentCultureIgnoreCase)
        || device.GardenName.Contains(_deviceSearchText, StringComparison.CurrentCultureIgnoreCase)
        || (device.ParcelName?.Contains(_deviceSearchText, StringComparison.CurrentCultureIgnoreCase) ?? false)
        || (device.DeviceType?.Contains(_deviceSearchText, StringComparison.CurrentCultureIgnoreCase) ?? false);

    private bool IsDeviceOnline(IrrigationDeviceItem device) =>
        _latest.TryGetValue(device.DeviceCode, out var reading)
        && TelemetryTimestamp.AsUtc(reading.Timestamp) >= DateTime.UtcNow.AddMinutes(-15);

    private View DeviceControlCard(IrrigationDeviceItem device, IrrigationOverviewModel overview)
    {
        var chips = new List<View>
        {
            ManagerUi.Chip(IsDeviceOnline(device.DeviceCode) ? "Trực tuyến" : "Mất kết nối",
                IsDeviceOnline(device.DeviceCode) ? ManagerUi.Tone.Ok : ManagerUi.Tone.Danger),
            device.RuleId == null
                ? ManagerUi.Chip("Chưa có quy tắc", ManagerUi.Tone.Gray)
                : ManagerUi.Chip(device.IsAuto ? "Tự động theo giai đoạn" : "Quy tắc tùy chỉnh", device.RuleEnabled ? ManagerUi.Tone.Info : ManagerUi.Tone.Gray)
        };
        if (device.Holds.Count > 0) chips.Add(ManagerUi.Chip("Đang tạm dừng tưới", ManagerUi.Tone.Warn));
        if (device.Diseases.Count > 0) chips.Add(ManagerUi.Chip("Lô có bệnh", ManagerUi.Tone.Danger));

        var stack = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                ManagerUi.TitleRow(ManagerUi.Title(device.DeviceCode, 15),
                    ManagerUi.MoreButton(device.DeviceCode, () =>
                    [
                        new ManagerUi.MenuAction("Chế độ và quy tắc tưới", () => OpenDeviceSettingsAsync(device)),
                        new ManagerUi.MenuAction("Lịch sử lệnh của thiết bị", () => ShowDeviceCommandsAsync(device))
                    ])),
                ManagerUi.Caption(device.LocationText),
                ManagerUi.ChipRow(chips.ToArray())
            }
        };

        _latest.TryGetValue(device.DeviceCode, out var reading);
        var telemetryLabels = new DeviceTelemetryLabels(
            ReadingValue(reading == null ? "--" : $"{ManagerUi.Number(reading.SoilMoisture)}%"),
            ReadingValue(reading == null ? "--" : $"{ManagerUi.Number(reading.AirTemp)}°C"),
            ReadingValue(reading == null ? "Chưa có" : ManagerUi.LocalTime(reading.Timestamp, "HH:mm")));
        _telemetryLabels[device.DeviceCode] = telemetryLabels;
        var telemetryRow = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8
        };
        telemetryRow.Add(ReadingStat("💧 Độ ẩm đất", telemetryLabels.Soil), 0, 0);
        telemetryRow.Add(ReadingStat("🌡️ Nhiệt độ", telemetryLabels.Temperature), 1, 0);
        telemetryRow.Add(ReadingStat("⟳ Cập nhật", telemetryLabels.Updated), 2, 0);
        stack.Children.Add(telemetryRow);

        if (device.RuleName != null)
            stack.Children.Add(ManagerUi.Caption($"Quy tắc: {device.RuleName}{(device.RuleEnabled ? "" : " (đang tạm dừng)")}", 12));
        foreach (var hold in device.Holds)
            stack.Children.Add(Notice($"{hold.GuardLabel}: {hold.Reason}. Tự {hold.ReleaseText}. Gợi ý: {hold.SuggestedAction}.", ManagerUi.Tone.Warn));

        var last = _commands.FirstOrDefault(command => command.DeviceId == device.DeviceCode && command.GardenId == device.GardenId);
        var commandLabel = ManagerUi.Caption(last == null
            ? "Chưa có lệnh nào."
            : $"Lệnh cuối: {(last.Action == "ON" ? "Bật" : "Tắt")} lúc {ManagerUi.LocalTime(last.SentAtUtc)} · {CommandStatusText(last.Status)}", 12);
        stack.Children.Add(commandLabel);

        stack.Children.Add(ManagerUi.PrimaryBtn("Điều khiển", () => ManagerUi.PushAsync(
            new FarmManagerDeviceControlPage(
                _api,
                _telemetryHub,
                device,
                reading,
                IsDeviceOnline(device.DeviceCode),
                overview.CanStartManual,
                overview.MaxManualDurationSeconds))));
        return ManagerUi.Card(stack);
    }

    private static Label ReadingValue(string text) => new()
    {
        Text = text,
        FontSize = 14,
        FontAttributes = FontAttributes.Bold,
        TextColor = ManagerUi.Text,
        LineBreakMode = LineBreakMode.TailTruncation
    };

    private static View ReadingStat(string caption, Label value) => new VerticalStackLayout
    {
        Spacing = 1,
        Children = { ManagerUi.Caption(caption, 10.5), value }
    };

    private sealed record DeviceTelemetryLabels(Label Soil, Label Temperature, Label Updated);

    private async Task ShowDeviceCommandsAsync(IrrigationDeviceItem device)
    {
        var commands = await _api.GetRecentCommandsAsync(device.DeviceCode, 10);
        var text = commands.Count == 0
            ? "Thiết bị chưa có lệnh tưới nào."
            : string.Join("\n", commands.Select(command =>
                $"• {ManagerUi.LocalTime(command.SentAtUtc)} · {(command.Action == "ON" ? "Bật" : "Tắt")}"
                + (command.Action == "ON" ? $" {ManagerUi.Duration(command.DurationSec)}" : "")
                + $" · {CommandStatusText(command.Status)}"));
        await ManagerUi.AlertAsync($"Lệnh gần đây · {device.DeviceCode}", text);
    }

    private Task OpenDeviceSettingsAsync(IrrigationDeviceItem device)
    {
        if (_overview == null) return Task.CompletedTask;
        if (!device.CanUseRule)
            return ManagerUi.AlertAsync("Chưa gắn quy tắc được", "Chỉ thiết bị đang hoạt động (không phải loại Actuator) mới nhận quy tắc tưới tự động.");
        return ManagerUi.PushAsync(new FarmDeviceIrrigationPage(_api, _overview, device, LoadDataAsync));
    }

    #endregion

    #region Quy tắc tùy chỉnh

    private void RenderRules(IrrigationOverviewModel overview)
    {
        var rules = overview.Rules.Where(rule => !rule.IsStageRule).ToList();
        _content.Children.Add(ManagerUi.SectionLabel($"Quy tắc tùy chỉnh ({rules.Count})"));
        if (rules.Count == 0)
        {
            _content.Children.Add(ManagerUi.Empty("Chưa có quy tắc tùy chỉnh",
                "Nhấn nút + để tạo quy tắc: thiết bị tự bật bơm khi độ ẩm đất xuống dưới ngưỡng và tự dừng khi đủ ẩm."));
            return;
        }
        foreach (var rule in rules) _content.Children.Add(RuleCard(rule, overview));
    }

    private View RuleCard(IrrigationRuleItem rule, IrrigationOverviewModel overview)
    {
        // Công tắc bật/tạm dừng ngay trên card; sửa, đồng bộ, xóa nằm trong menu "⋮".
        var toggle = new Switch { IsToggled = rule.IsEnabled, OnColor = ManagerUi.Ok, VerticalOptions = LayoutOptions.Center };
        var busy = false;
        toggle.Toggled += async (_, args) =>
        {
            if (busy || args.Value == rule.IsEnabled) return;
            busy = true;
            try
            {
                var result = await _api.ToggleRuleAsync(rule.Id);
                rule.IsEnabled = args.Value;
                if (!result.Synced && !string.IsNullOrWhiteSpace(result.Message))
                    await ManagerUi.AlertAsync("Đã lưu", result.Message!);
                await LoadDataAsync();
            }
            catch (Exception exception)
            {
                toggle.IsToggled = rule.IsEnabled;
                await ManagerUi.ShowErrorAsync(exception);
            }
            finally
            {
                busy = false;
            }
        };

        var menu = ManagerUi.MoreButton(rule.RuleName, () =>
        [
            new ManagerUi.MenuAction("Sửa quy tắc", () => ManagerUi.PushAsync(new FarmIrrigationRuleFormPage(_api, overview, rule, LoadDataAsync))),
            new ManagerUi.MenuAction("Đồng bộ xuống thiết bị", async () =>
            {
                var result = await _api.SyncRuleAsync(rule.Id);
                await ManagerUi.ShowResultAsync(result, "Đã đồng bộ.");
                await LoadDataAsync();
            }),
            new ManagerUi.MenuAction("Xóa quy tắc", async () =>
            {
                if (!await ManagerUi.ConfirmAsync("Xóa quy tắc", $"Xóa quy tắc '{rule.RuleName}'? Thiết bị đang dùng sẽ tắt tưới tự động.", "Xóa")) return;
                var result = await _api.DeleteRuleAsync(rule.Id);
                await ManagerUi.ShowResultAsync(result, "Đã xóa quy tắc.");
                await LoadDataAsync();
            }, Destructive: true)
        ]);

        var stack = new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                ManagerUi.TitleRow(ManagerUi.Title(rule.RuleName, 15), toggle, menu),
                ManagerUi.ChipRow(
                    ManagerUi.Chip(rule.IsEnabled ? "Đang chạy" : "Tạm dừng", rule.IsEnabled ? ManagerUi.Tone.Ok : ManagerUi.Tone.Gray),
                    ManagerUi.Chip(rule.IsSynced ? "Đã đồng bộ" : "Chưa đồng bộ", rule.IsSynced ? ManagerUi.Tone.Info : ManagerUi.Tone.Warn),
                    ManagerUi.Chip($"{rule.Devices.Count} thiết bị", ManagerUi.Tone.Gray)),
                ManagerUi.StatRow(
                    ("Bật khi <", $"{ManagerUi.Number(rule.DryThreshold)}%"),
                    ("Dừng khi ≥", $"{ManagerUi.Number(rule.WetThreshold)}%"),
                    ("Tưới", $"{rule.PumpDurationSeconds}s"),
                    ("Nghỉ", $"{rule.CooldownSeconds}s")),
                ManagerUi.Caption(rule.Devices.Count == 0
                    ? "Chưa gán thiết bị."
                    : "Thiết bị: " + string.Join(", ", rule.Devices.Select(device => device.ParcelName == null ? device.DeviceCode : $"{device.DeviceCode} ({device.ParcelName})")), 12),
                ManagerUi.Caption($"{rule.ScheduleType}" + (rule.LastSyncedAt.HasValue ? $" · đồng bộ lúc {ManagerUi.LocalTime(rule.LastSyncedAt.Value)}" : ""), 12)
            }
        };
        return ManagerUi.Card(stack);
    }

    #endregion

    #region Theo giai đoạn

    private void RenderStages(IrrigationOverviewModel overview)
    {
        if (!overview.HasTemplates)
        {
            _content.Children.Add(ManagerUi.Card(new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    ManagerUi.Title("Chưa đủ bộ quy tắc mẫu", 15),
                    ManagerUi.Caption("Tạo 8 quy tắc mẫu theo giai đoạn sinh trưởng sâm Ngọc Linh (vườn ươm, mới trồng, ra lá, mùa mưa, ngủ đông, lô có bệnh...) và bật 3 điều kiện tự dừng tưới mặc định. Server tự đổi quy tắc khi lô sang giai đoạn mới."),
                    ManagerUi.PrimaryBtn("Tạo bộ quy tắc mẫu", async () =>
                    {
                        var result = await _api.SetupTemplatesAsync();
                        await ManagerUi.ShowResultAsync(result, "Đã tạo bộ quy tắc mẫu.");
                        await LoadDataAsync();
                    })
                }
            }));
        }

        var stageRules = overview.Rules.Where(rule => rule.IsStageRule).ToList();
        _content.Children.Add(ManagerUi.SectionLabel($"Quy tắc theo giai đoạn ({stageRules.Count})"));
        foreach (var rule in stageRules)
        {
            var stage = overview.Stages.FirstOrDefault(item => item.Code == rule.GrowthStage);
            var isCurrent = rule.GrowthStage == overview.CurrentStage;
            var card = new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    ManagerUi.TitleRow(ManagerUi.Title(rule.GrowthStageName ?? rule.RuleName, 15),
                        ManagerUi.MoreButton(rule.GrowthStageName ?? rule.RuleName, () =>
                        [
                            new ManagerUi.MenuAction("Sửa thông số", () => ManagerUi.PushAsync(new FarmIrrigationRuleFormPage(_api, overview, rule, LoadDataAsync)))
                        ])),
                    ManagerUi.ChipRow(
                        ManagerUi.Chip(rule.StageMonths ?? "", ManagerUi.Tone.Gray),
                        ManagerUi.Chip($"{rule.Devices.Count} thiết bị đang dùng", rule.Devices.Count > 0 ? ManagerUi.Tone.Info : ManagerUi.Tone.Gray),
                        isCurrent ? (View)ManagerUi.Chip("Giai đoạn hiện tại", ManagerUi.Tone.Ok) : new ContentView()),
                    ManagerUi.StatRow(
                        ("Bật khi <", $"{ManagerUi.Number(rule.DryThreshold)}%"),
                        ("Dừng khi ≥", $"{ManagerUi.Number(rule.WetThreshold)}%"),
                        ("Tưới", $"{rule.PumpDurationSeconds}s"),
                        ("Nghỉ", $"{rule.CooldownSeconds}s"))
                }
            };
            if (stage != null && !string.IsNullOrWhiteSpace(stage.Note)) card.Children.Add(ManagerUi.Caption(stage.Note, 12));
            _content.Children.Add(ManagerUi.Card(card));
        }

        var devices = overview.Devices.Where(device => device.CanUseRule).ToList();
        _content.Children.Add(ManagerUi.SectionLabel($"Chế độ tưới của thiết bị ({devices.Count})"));
        if (devices.Count == 0)
        {
            _content.Children.Add(ManagerUi.Empty("Chưa có thiết bị đang hoạt động", "Thiết bị cần gửi dữ liệu để chuyển sang trạng thái hoạt động."));
            return;
        }
        foreach (var device in devices)
        {
            var info = new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    ManagerUi.TitleRow(ManagerUi.Title(device.DeviceCode, 15),
                        new Label { Text = "›", FontSize = 22, TextColor = ManagerUi.Muted }),
                    ManagerUi.Caption($"{device.LocationText} · {(device.ParcelType == "Nursery" ? "Vườn ươm" : "Trồng chính")}"
                        + (device.PlantedOn.HasValue ? $" · trồng {device.PlantedOn.Value:dd/MM/yyyy}" : "")),
                    ManagerUi.ChipRow(
                        device.RuleId == null
                            ? ManagerUi.Chip("Chưa có quy tắc", ManagerUi.Tone.Gray)
                            : ManagerUi.Chip(device.IsAuto ? "Tự động theo giai đoạn" : "Thủ công", device.IsAuto ? ManagerUi.Tone.Ok : ManagerUi.Tone.Info),
                        ManagerUi.Chip($"Giai đoạn lô: {device.StageName}", ManagerUi.Tone.Gray)),
                    ManagerUi.Caption(device.RuleName == null ? "Chưa gắn quy tắc." : $"Đang dùng: {device.RuleName}", 12)
                }
            };
            if (device.Diseases.Count > 0) info.Children.Add(ManagerUi.Caption($"Bệnh đang xử lý: {string.Join(", ", device.Diseases)}", 12));
            // Chạm vào card để đổi chế độ hoặc quy tắc tưới của thiết bị.
            _content.Children.Add(ManagerUi.OnTap(ManagerUi.Card(info), () => OpenDeviceSettingsAsync(device)));
        }
    }

    #endregion

    #region Tự dừng tưới

    private void RenderGuards(IrrigationOverviewModel overview)
    {
        _content.Children.Add(ManagerUi.SectionLabel($"Đang tạm dừng tưới ({overview.Holds.Count})"));
        if (overview.Holds.Count == 0)
        {
            _content.Children.Add(Notice("Không có thiết bị nào đang bị tạm dừng tưới.", ManagerUi.Tone.Ok));
        }
        foreach (var hold in overview.Holds)
        {
            _content.Children.Add(ManagerUi.Card(new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    ManagerUi.ChipRow(ManagerUi.Chip(hold.GuardLabel, ManagerUi.Tone.Warn)),
                    ManagerUi.Title($"{hold.DeviceCode} · {hold.ParcelName ?? hold.GardenName}", 14),
                    ManagerUi.Caption($"{hold.Reason} Từ {ManagerUi.LocalTime(hold.StartedAtUtc)}; {hold.ReleaseText}."),
                    ManagerUi.Caption($"Gợi ý: {hold.SuggestedAction}.", 12)
                }
            }, 12));
        }

        var rootRot = Guard(overview, "RootRot");
        var leaf = Guard(overview, "LeafDisease");
        var frost = Guard(overview, "Frost");

        var rootEnabled = new Switch { IsToggled = rootRot.IsEnabled };
        var rootHumidity = ManagerUi.NumberEntry(rootRot.TriggerValue);
        var rootMinutes = ManagerUi.NumberEntry(rootRot.SustainMinutes, "0");
        var rootSoil = ManagerUi.NumberEntry(rootRot.SecondaryValue ?? 80);
        var rootRelease = ManagerUi.NumberEntry(rootRot.ReleaseValue);

        var leafEnabled = new Switch { IsToggled = leaf.IsEnabled };
        var leafStart = ManagerUi.NumberEntry(leaf.StartHour ?? 18, "0");
        var leafEnd = ManagerUi.NumberEntry(leaf.EndHour ?? 6, "0");
        var leafHumidity = ManagerUi.NumberEntry(leaf.TriggerValue);
        var leafRelease = ManagerUi.NumberEntry(leaf.ReleaseValue);

        var frostEnabled = new Switch { IsToggled = frost.IsEnabled };
        var frostTemp = ManagerUi.NumberEntry(frost.TriggerValue);
        var frostRelease = ManagerUi.NumberEntry(frost.ReleaseValue);

        _content.Children.Add(ManagerUi.SectionLabel("Điều kiện tự dừng tưới"));
        _content.Children.Add(ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                ManagerUi.SwitchRow("Phòng thối củ", "Dừng khi không khí ẩm kéo dài và đất đã ướt.", rootEnabled),
                TwoFields(ManagerUi.Field("Ẩm không khí ≥ (%)", rootHumidity), ManagerUi.Field("Kéo dài (phút)", rootMinutes)),
                TwoFields(ManagerUi.Field("Đất ướt ≥ (%)", rootSoil), ManagerUi.Field("Mở lại khi KK < (%)", rootRelease))
            }
        }));
        _content.Children.Add(ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                ManagerUi.SwitchRow("Phòng bệnh lá", "Không tưới ban đêm khi không khí quá ẩm.", leafEnabled),
                TwoFields(ManagerUi.Field("Từ giờ (0–23)", leafStart), ManagerUi.Field("Đến giờ (0–23)", leafEnd)),
                TwoFields(ManagerUi.Field("Ẩm không khí ≥ (%)", leafHumidity), ManagerUi.Field("Mở lại khi KK < (%)", leafRelease))
            }
        }));
        _content.Children.Add(ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                ManagerUi.SwitchRow("Phòng sương muối", "Dừng tưới khi nhiệt độ xuống thấp.", frostEnabled),
                TwoFields(ManagerUi.Field("Nhiệt độ ≤ (°C)", frostTemp), ManagerUi.Field("Mở lại khi ≥ (°C)", frostRelease))
            }
        }));

        _content.Children.Add(ManagerUi.PrimaryBtn("Lưu điều kiện tự dừng", async () =>
        {
            if (!ManagerUi.TryReadDouble(rootHumidity, out var rh) || !ManagerUi.TryReadInt(rootMinutes, out var rm)
                || !ManagerUi.TryReadDouble(rootSoil, out var rs) || !ManagerUi.TryReadDouble(rootRelease, out var rr)
                || !ManagerUi.TryReadInt(leafStart, out var ls) || !ManagerUi.TryReadInt(leafEnd, out var le)
                || !ManagerUi.TryReadDouble(leafHumidity, out var lh) || !ManagerUi.TryReadDouble(leafRelease, out var lr)
                || !ManagerUi.TryReadDouble(frostTemp, out var ft) || !ManagerUi.TryReadDouble(frostRelease, out var fr))
            {
                await ManagerUi.AlertAsync("Thiếu thông tin", "Nhập số hợp lệ cho tất cả các ô.");
                return;
            }

            var result = await _api.SaveGuardsAsync(new GuardSettingsRequest
            {
                RootRotEnabled = rootEnabled.IsToggled, RootRotHumidity = rh, RootRotMinutes = rm, RootRotSoil = rs, RootRotRelease = rr,
                LeafEnabled = leafEnabled.IsToggled, LeafStartHour = ls, LeafEndHour = le, LeafHumidity = lh, LeafRelease = lr,
                FrostEnabled = frostEnabled.IsToggled, FrostTemperature = ft, FrostRelease = fr
            });
            await ManagerUi.ShowResultAsync(result, "Đã lưu điều kiện tự dừng tưới.");
            await LoadDataAsync();
        }));
    }

    private static GuardSettingModel Guard(IrrigationOverviewModel overview, string type) =>
        overview.Guards.FirstOrDefault(guard => guard.GuardType == type) ?? new GuardSettingModel { GuardType = type };

    private static Grid TwoFields(View left, View right)
    {
        var grid = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        grid.Add(left, 0, 0);
        grid.Add(right, 1, 0);
        return grid;
    }

    #endregion

    #region Hỗ trợ

    private static View Notice(string text, ManagerUi.Tone tone)
    {
        var (fg, bg) = ManagerUi.Colors(tone);
        return new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = bg,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(12, 10),
            Content = new Label { Text = text, FontSize = 12.5, TextColor = fg, LineBreakMode = LineBreakMode.WordWrap }
        };
    }

    private bool IsDeviceOnline(string deviceCode) =>
        _latest.TryGetValue(deviceCode, out var reading)
        && TelemetryTimestamp.AsUtc(reading.Timestamp) >= DateTime.UtcNow.AddMinutes(-15);

    private static string CommandStatusText(string status) => status switch
    {
        "Pending" => "Đang chờ",
        "DeliveryUnknown" => "Chưa rõ",
        "Acknowledged" or "SUCCESS" => "Đã nhận",
        "COMPLETED" => "Hoàn tất",
        "FAILED" => "Thất bại",
        "TIMEOUT" => "Hết thời gian",
        _ => status
    };

    private static ManagerUi.Tone CommandTone(string status) => status switch
    {
        "Acknowledged" or "SUCCESS" or "COMPLETED" => ManagerUi.Tone.Ok,
        "FAILED" or "TIMEOUT" => ManagerUi.Tone.Danger,
        "Pending" or "DeliveryUnknown" => ManagerUi.Tone.Warn,
        _ => ManagerUi.Tone.Gray
    };

    #endregion
}
