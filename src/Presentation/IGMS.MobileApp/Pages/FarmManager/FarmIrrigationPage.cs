using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

/// <summary>
/// Tab "Tưới" của FarmManager: điều khiển bơm tay, quy tắc tưới tự động, quy tắc theo giai đoạn
/// sâm Ngọc Linh và điều kiện tự dừng tưới. Dữ liệu lấy từ api/manager/irrigation (dùng chung với WebAdmin).
/// </summary>
public sealed class FarmIrrigationPage : ContentView
{
    private static readonly string[] Sections = ["Điều khiển", "Quy tắc", "Giai đoạn", "Tự dừng"];

    private readonly FarmManagerApi _api;
    private readonly RefreshView _refresh;
    private readonly Label _stageLabel = ManagerUi.Caption("Đang tải...");
    private readonly FlexLayout _summaryChips = ManagerUi.ChipRow();
    private readonly SegmentedControl _sections = new(Sections);
    private readonly VerticalStackLayout _content = new() { Spacing = 12 };
    private readonly Dictionary<string, Label> _commandLabels = new();
    private readonly Dictionary<string, DeviceTelemetryLabels> _telemetryLabels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Button _fab;

    private IrrigationOverviewModel? _overview;
    private Dictionary<string, TelemetryReading> _latest = new();
    private List<IrrigationCommandItem> _commands = [];
    private bool _loading;

    public FarmIrrigationPage(FarmManagerApi api)
    {
        _api = api;
        BackgroundColor = ManagerUi.PageBackground;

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
        _commandLabels.Clear();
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

        var devices = overview.Devices.Where(device => device.CanIrrigate).ToList();
        _content.Children.Add(ManagerUi.SectionLabel($"Thiết bị tưới ({devices.Count})"));
        if (devices.Count == 0)
        {
            _content.Children.Add(ManagerUi.Empty("Chưa có thiết bị điều khiển được",
                "Thiết bị cần ở trạng thái hoạt động và có loại cảm biến/van tưới (ESP32, Actuator, Pump...)."));
        }
        foreach (var device in devices) _content.Children.Add(DeviceControlCard(device, overview));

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
        _commandLabels[device.DeviceCode] = commandLabel;
        stack.Children.Add(commandLabel);

        var buttons = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }
        };
        var on = ManagerUi.PrimaryBtn("Bật tưới", () => StartAsync(device, overview));
        on.IsEnabled = overview.CanStartManual;
        buttons.Add(on, 0, 0);
        buttons.Add(ManagerUi.SecondaryBtn("Tắt", () => SendAsync(device, "OFF", 1, false)), 1, 0);
        stack.Children.Add(buttons);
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

    private async Task StartAsync(IrrigationDeviceItem device, IrrigationOverviewModel overview)
    {
        var max = Math.Max(1, overview.MaxManualDurationSeconds);
        var presets = new[] { 30, 60, 120, 300, 600, 900, 1800 }.Where(seconds => seconds <= max).ToList();
        if (presets.Count == 0 || presets[^1] != max) presets.Add(max);
        var options = presets.Select(ManagerUi.Duration).Append("Nhập số giây...").ToList();
        var choice = await ManagerUi.ChooseAsync($"Tưới {device.DeviceCode} trong bao lâu?", options);
        if (choice == null) return;

        int seconds;
        if (choice == "Nhập số giây...")
        {
            var text = await ManagerUi.PromptAsync("Thời gian tưới", $"Nhập số giây (1–{max}).", "60", Keyboard.Numeric, 5);
            if (string.IsNullOrWhiteSpace(text)) return;
            if (!int.TryParse(text, out seconds) || seconds < 1 || seconds > max)
            {
                await ManagerUi.AlertAsync("Thời gian không hợp lệ", $"Nhập từ 1 đến {max} giây.");
                return;
            }
        }
        else
        {
            seconds = presets[options.IndexOf(choice)];
        }

        await SendAsync(device, "ON", seconds, false);
    }

    private async Task SendAsync(IrrigationDeviceItem device, string action, int seconds, bool confirmHold)
    {
        IrrigationCommandReply reply;
        try
        {
            reply = await _api.SendManualIrrigationAsync(device.GardenId, device.DeviceCode, action, seconds, confirmHold);
        }
        catch (ApiException exception) when (exception.RequiresHoldConfirmation && !confirmHold)
        {
            if (await ManagerUi.ConfirmAsync("Lô đang tạm dừng tưới", exception.Message, "Vẫn tưới"))
                await SendAsync(device, action, seconds, true);
            return;
        }

        var label = _commandLabels.GetValueOrDefault(device.DeviceCode);
        if (label != null) label.Text = $"{(action == "ON" ? "Bật" : "Tắt")}: {reply.Message ?? "Đã gửi lệnh."}";
        if (!string.IsNullOrWhiteSpace(reply.CommandId)) _ = TrackCommandAsync(reply.CommandId!, device.DeviceCode, action);
    }

    /// <summary>Theo dõi lệnh tối đa ~40 giây cho đến khi thiết bị phản hồi hoặc hết thời gian chờ.</summary>
    private async Task TrackCommandAsync(string commandId, string deviceCode, string action)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            await Task.Delay(2000);
            try
            {
                var status = await _api.GetCommandStatusAsync(commandId);
                var command = status.Command;
                if (command == null) continue;
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    if (_commandLabels.TryGetValue(deviceCode, out var label))
                        label.Text = $"{(action == "ON" ? "Bật" : "Tắt")} lúc {ManagerUi.LocalTime(command.SentAt, "HH:mm:ss")}: {command.StatusLabel}"
                            + (string.IsNullOrWhiteSpace(command.FailureReason) ? "" : $" ({command.FailureReason})");
                });
                if (command.IsFinal) return;
            }
            catch
            {
                // Mất mạng tạm thời: thử lại ở lần sau.
            }
        }
    }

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
        && reading.Timestamp.ToUniversalTime() >= DateTime.UtcNow.AddMinutes(-15);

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
