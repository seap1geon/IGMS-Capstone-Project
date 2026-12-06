using IGMS.MobileApp.Models;
using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

/// <summary>Parcel climate rule revisions and daily telemetry history from the shared WebApi workflow.</summary>
public sealed class FarmParcelClimatePage : ManagerSubPage
{
    private readonly FarmManagerApi _api;
    private readonly ParcelSummary _parcel;
    private readonly VerticalStackLayout _profiles = new() { Spacing = 10 };
    private readonly VerticalStackLayout _history = new() { Spacing = 10 };
    private readonly DatePicker _datePicker = new() { Date = DateTime.Today };
    private List<ParcelClimateProfileModel> _loadedProfiles = [];

    public FarmParcelClimatePage(FarmManagerApi api, ParcelSummary parcel)
        : base("Khí hậu lô", $"{parcel.GardenName} · {parcel.Name}")
    {
        _api = api;
        _parcel = parcel;
        SetFab(() => ManagerUi.PushAsync(new FarmClimateProfileFormPage(_api, _parcel.Id, () => SafeLoadAsync())));

        Body.Children.Add(ManagerUi.SectionLabel("Hồ sơ ngưỡng theo giai đoạn"));
        Body.Children.Add(ManagerUi.Caption("Mỗi lần lưu tạo một phiên bản mới. Hồ sơ đã dùng để đánh giá số đo vẫn được giữ trong lịch sử."));
        Body.Children.Add(_profiles);
        Body.Children.Add(ManagerUi.SectionLabel("Lịch sử vi khí hậu theo ngày"));
        Body.Children.Add(ManagerUi.Caption("Chỉ số được nhóm theo thiết bị và phiên bản hồ sơ đã gắn với từng số đo."));
        Body.Children.Add(ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 8,
            Children = { ManagerUi.Caption("Ngày (UTC+7)"), _datePicker }
        }));
        Body.Children.Add(_history);
        _datePicker.DateSelected += async (_, _) => await LoadHistoryAsync();
    }

    protected override async Task LoadAsync()
    {
        try
        {
            var profiles = await _api.GetParcelClimateProfilesAsync(_parcel.Id);
            _loadedProfiles = profiles;
            _profiles.Children.Clear();
            if (profiles.Count == 0)
                _profiles.Children.Add(ManagerUi.Empty("Chưa có hồ sơ khí hậu", "Nhấn + để lưu ngưỡng đầu tiên cho lô này."));
            foreach (var profile in profiles.OrderByDescending(item => item.EffectiveAt))
                _profiles.Children.Add(CreateProfileCard(profile));
        }
        catch (Exception exception)
        {
            _profiles.Children.Clear();
            _profiles.Children.Add(ManagerUi.Empty("Không tải được hồ sơ", exception.Message));
        }
        await LoadHistoryAsync();
    }

    private Border CreateProfileCard(ParcelClimateProfileModel profile)
    {
        var card = new VerticalStackLayout
        {
            Spacing = 5,
            Children =
            {
                ManagerUi.TitleRow(ManagerUi.Title(profile.GrowthStage, 15), ManagerUi.Chip(profile.Approved ? "Đã duyệt" : "Bản ghi", profile.Approved ? ManagerUi.Tone.Ok : ManagerUi.Tone.Warn)),
                ManagerUi.Caption($"Hiệu lực {ManagerUi.LocalTime(profile.EffectiveAt, "dd/MM/yyyy HH:mm")} · ID hồ sơ {profile.Id}"),
                ManagerUi.Body($"Nhiệt độ: cảnh báo > {profile.HighTemperatureC:0.#}°C, nghiêm trọng > {profile.CriticalTemperatureC:0.#}°C"),
                ManagerUi.Body($"Ẩm không khí: cảnh báo < {profile.LowHumidityRh:0.#}%, nghiêm trọng < {profile.CriticalHumidityRh:0.#}%"),
                ManagerUi.Caption($"Duy trì {profile.SustainMinutes} phút · hồi phục {profile.RecoveryMinutes} phút · khoảng mẫu tối đa {profile.MaxSampleGapSeconds}s"),
                ManagerUi.LinkLabel("Mở tài liệu căn cứ", async () => await Launcher.Default.OpenAsync(new Uri(profile.SourceUrl)))
            }
        };
        return ManagerUi.Card(card, 12);
    }

    private async Task LoadHistoryAsync()
    {
        _history.Children.Clear();
        try
        {
            var daily = await WorkspaceDialogs.RunWithLoadingAsync(
                "Đang tải lịch sử vi khí hậu…",
                () => _api.GetParcelClimateDailyAsync(_parcel.Id, DateOnly.FromDateTime(_datePicker.Date)));
            if (daily.Series.Count == 0)
            {
                _history.Children.Add(ManagerUi.Empty("Không có số đo lịch sử", "Ngày này chưa có số đo được gắn với hồ sơ khí hậu. Kiểm tra ngày khác hoặc xác nhận thiết bị đang gửi mã hồ sơ."));
                return;
            }

            foreach (var series in daily.Series.OrderBy(item => item.DeviceId).ThenBy(item => item.ProfileId))
            {
                var profile = _loadedProfiles.FirstOrDefault(item => item.Id == series.ProfileId);
                var stack = new VerticalStackLayout
                {
                    Spacing = 5,
                    Children =
                    {
                        ManagerUi.Title($"{series.DeviceId} · Hồ sơ #{series.ProfileId}", 14),
                        ManagerUi.Caption($"{profile?.GrowthStage ?? "Giai đoạn không còn trong danh sách"} · {series.Samples} số đo"),
                        ManagerUi.SectionLabel("Nhiệt độ không khí"),
                        MetricLine(series.Temperature),
                        ManagerUi.Caption($"Trong ngưỡng {series.Temperature.CoveredMinutes:0.#} phút · vượt ngưỡng {series.Temperature.BreachMinutes:0.#} phút"),
                        ManagerUi.SectionLabel("Độ ẩm không khí"),
                        MetricLine(series.Humidity),
                        ManagerUi.Caption($"Trong ngưỡng {series.Humidity.CoveredMinutes:0.#} phút · dưới ngưỡng {series.Humidity.BreachMinutes:0.#} phút")
                    }
                };
                if (series.Hourly.Count > 0)
                {
                    stack.Children.Add(ManagerUi.SectionLabel("Trung bình theo giờ (UTC+7)"));
                    foreach (var hour in series.Hourly.OrderBy(item => item.Hour))
                        stack.Children.Add(ManagerUi.Caption($"{hour.Hour:00}:00 · {Format(hour.Temperature)}°C · {Format(hour.Humidity)}% RH", 12));
                }
                _history.Children.Add(ManagerUi.Card(stack, 12));
            }
        }
        catch (Exception exception)
        {
            _history.Children.Clear();
            _history.Children.Add(ManagerUi.Empty("Không tải được lịch sử", exception.Message));
        }
    }

    private static View MetricLine(ClimateMetricSummaryModel metric) => ManagerUi.Body(
        $"Trung bình {Format(metric.Average)} · thấp nhất {Format(metric.Min)} · cao nhất {Format(metric.Max)} · {metric.ValidSamples} số đo hợp lệ", 12.5);

    private static string Format(double? value) => value.HasValue ? value.Value.ToString("0.##", ManagerUi.Vi) : "--";
}

public sealed class FarmClimateProfileFormPage : ManagerSubPage
{
    private readonly FarmManagerApi _api;
    private readonly int _parcelId;
    private readonly Func<Task> _onSaved;
    private readonly Entry _stage = new() { Placeholder = "Ví dụ: Giai đoạn sinh trưởng" };
    private readonly Entry _source = new() { Placeholder = "https://...", Keyboard = Keyboard.Url };
    private readonly Entry _highTemp = ManagerUi.NumberEntry(25);
    private readonly Entry _criticalTemp = ManagerUi.NumberEntry(30);
    private readonly Entry _lowHumidity = ManagerUi.NumberEntry(70);
    private readonly Entry _criticalHumidity = ManagerUi.NumberEntry(55);
    private readonly Entry _sustain = ManagerUi.NumberEntry(10, "0");
    private readonly Entry _recovery = ManagerUi.NumberEntry(10, "0");
    private readonly Entry _sampleGap = ManagerUi.NumberEntry(30, "0");
    private readonly Switch _approved = new();

    public FarmClimateProfileFormPage(FarmManagerApi api, int parcelId, Func<Task> onSaved)
        : base("Hồ sơ khí hậu mới", "Lưu một phiên bản ngưỡng mới cho lô")
    {
        _api = api;
        _parcelId = parcelId;
        _onSaved = onSaved;
        Body.Children.Add(ManagerUi.Caption("Các phiên bản đã lưu không bị ghi đè. Gắn mã hồ sơ tương ứng khi gửi số đo nếu muốn lưu lịch sử theo phiên bản."));
        Body.Children.Add(ManagerUi.Field("Giai đoạn cây", _stage));
        Body.Children.Add(ManagerUi.Field("Liên kết tài liệu căn cứ (HTTPS)", _source));
        Body.Children.Add(ManagerUi.Field("Ngưỡng cảnh báo nhiệt độ cao (°C)", _highTemp));
        Body.Children.Add(ManagerUi.Field("Ngưỡng nghiêm trọng nhiệt độ cao (°C)", _criticalTemp));
        Body.Children.Add(ManagerUi.Field("Ngưỡng cảnh báo ẩm thấp (% RH)", _lowHumidity));
        Body.Children.Add(ManagerUi.Field("Ngưỡng nghiêm trọng ẩm thấp (% RH)", _criticalHumidity));
        Body.Children.Add(ManagerUi.Field("Thời gian duy trì (phút)", _sustain));
        Body.Children.Add(ManagerUi.Field("Thời gian hồi phục (phút)", _recovery));
        Body.Children.Add(ManagerUi.Field("Khoảng cách mẫu tối đa (giây)", _sampleGap));
        Body.Children.Add(ManagerUi.SwitchRow("Đã được duyệt", "Chỉ đánh dấu nếu nguồn và ngưỡng đã được người có trách nhiệm duyệt.", _approved));
        Body.Children.Add(ManagerUi.PrimaryBtn("Lưu phiên bản hồ sơ", SaveAsync));
    }

    protected override Task LoadAsync() => Task.CompletedTask;

    private async Task SaveAsync()
    {
        if (!ManagerUi.TryReadDouble(_highTemp, out var high) || !ManagerUi.TryReadDouble(_criticalTemp, out var criticalTemp)
            || !ManagerUi.TryReadDouble(_lowHumidity, out var lowHumidity) || !ManagerUi.TryReadDouble(_criticalHumidity, out var criticalHumidity)
            || !ManagerUi.TryReadInt(_sustain, out var sustain) || !ManagerUi.TryReadInt(_recovery, out var recovery)
            || !ManagerUi.TryReadInt(_sampleGap, out var gap))
        {
            await ManagerUi.AlertAsync("Thông tin chưa hợp lệ", "Kiểm tra các giá trị số rồi thử lại.");
            return;
        }
        if (string.IsNullOrWhiteSpace(_stage.Text) || string.IsNullOrWhiteSpace(_source.Text)
            || criticalTemp <= high || criticalHumidity >= lowHumidity || gap >= 60 * Math.Min(sustain, recovery))
        {
            await ManagerUi.AlertAsync("Kiểm tra hồ sơ", "Nhập giai đoạn và liên kết HTTPS; ngưỡng nghiêm trọng phải cao hơn nhiệt độ cảnh báo và thấp hơn ngưỡng ẩm cảnh báo. Khoảng mẫu phải nhỏ hơn thời gian duy trì và hồi phục.");
            return;
        }

        var profile = await _api.CreateParcelClimateProfileAsync(_parcelId, new ParcelClimateProfileRequestModel
        {
            GrowthStage = _stage.Text.Trim(), SourceUrl = _source.Text.Trim(), Approved = _approved.IsToggled,
            HighTemperatureC = high, CriticalTemperatureC = criticalTemp, LowHumidityRh = lowHumidity,
            CriticalHumidityRh = criticalHumidity, SustainMinutes = sustain, RecoveryMinutes = recovery, MaxSampleGapSeconds = gap
        });
        await ManagerUi.AlertAsync("Đã lưu", $"Đã tạo phiên bản hồ sơ #{profile.Id}.");
        await _onSaved();
        await Navigation.PopAsync();
    }
}
