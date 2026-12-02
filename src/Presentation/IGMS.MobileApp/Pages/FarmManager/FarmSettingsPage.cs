using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

/// <summary>Địa chỉ WebApi (local hoặc cloud) và tài khoản đang đăng nhập.</summary>
public sealed class FarmSettingsPage : ManagerSubPage
{
    private readonly FarmManagerApi _api;
    private readonly Entry _url = new() { Placeholder = "https://igms-webapi.onrender.com/", Keyboard = Keyboard.Url, FontSize = 14 };
    private readonly Label _status = ManagerUi.Caption("", 12);

    public FarmSettingsPage(FarmManagerApi api) : base("Máy chủ API và tài khoản", "Web và điện thoại dùng chung một WebApi")
    {
        _api = api;
    }

    protected override bool ReloadOnAppearing => false;

    protected override async Task LoadAsync()
    {
        Body.Children.Clear();
        _url.Text = ApiEndpoint.SavedUrl ?? _api.BaseAddress?.ToString() ?? ApiEndpoint.DefaultUrl;

        Body.Children.Add(ManagerUi.SectionLabel("Máy chủ đang dùng"));
        Body.Children.Add(ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                ManagerUi.Title(_api.BaseAddress?.ToString() ?? "--", 14),
                ManagerUi.Caption(ApiEndpoint.SavedUrl == null
                    ? $"Mặc định của bản build này ({(ApiEndpoint.DefaultUrl == ApiEndpoint.CloudUrl ? "cloud" : "local")})."
                    : "Địa chỉ bạn đã lưu.", 12)
            }
        }, 12));

        Body.Children.Add(ManagerUi.SectionLabel("Đổi máy chủ"));
        var presets = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        presets.Add(ManagerUi.SecondaryBtn("Máy chủ Cloud", () => { _url.Text = ApiEndpoint.CloudUrl; return Task.CompletedTask; }), 0, 0);
        presets.Add(ManagerUi.SecondaryBtn("Máy chủ Local (dev)", () => { _url.Text = ApiEndpoint.LocalUrl; return Task.CompletedTask; }), 1, 0);
        Body.Children.Add(ManagerUi.Card(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                ManagerUi.Field("Địa chỉ WebApi", _url,
                    "Local: máy ảo Android dùng http://10.0.2.2:5033/, điện thoại thật dùng IP LAN của máy chạy WebApi, ví dụ http://192.168.1.10:5033/."),
                presets,
                ManagerUi.OutlineBtn("Kiểm tra kết nối", CheckAsync),
                _status,
                ManagerUi.PrimaryBtn("Lưu địa chỉ", SaveAsync),
                ManagerUi.SecondaryBtn("Dùng mặc định của bản build", async () =>
                {
                    ApiEndpoint.Save(null);
                    _url.Text = ApiEndpoint.DefaultUrl;
                    await DisplayAlert("Đã lưu", "Mở lại ứng dụng và đăng nhập để dùng máy chủ mặc định.", "Đóng");
                })
            }
        }));

        Body.Children.Add(ManagerUi.SectionLabel("Tài khoản"));
        try
        {
            var user = await _api.GetCurrentUserAsync();
            Body.Children.Add(ManagerUi.Card(new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    ManagerUi.Title(string.IsNullOrWhiteSpace(user.FullName) ? user.Email : user.FullName, 15),
                    ManagerUi.Caption(user.Email, 12),
                    ManagerUi.ChipRow(user.Roles.Select(role => (View)ManagerUi.Chip(role, ManagerUi.Tone.Info)).ToArray())
                }
            }, 12));
        }
        catch (Exception exception)
        {
            Body.Children.Add(ManagerUi.Caption($"Không đọc được tài khoản: {exception.Message}", 12));
        }
    }

    private async Task CheckAsync()
    {
        if (!ApiEndpoint.TryNormalize(_url.Text ?? string.Empty, out var uri))
        {
            _status.Text = "Địa chỉ không hợp lệ (cần bắt đầu bằng http:// hoặc https://).";
            _status.TextColor = ManagerUi.Danger;
            return;
        }

        _status.Text = "Đang kiểm tra... (máy chủ cloud có thể mất tới 1 phút để khởi động)";
        _status.TextColor = ManagerUi.Muted;
        try
        {
            using var client = new HttpClient { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(70) };
            using var response = await client.GetAsync("api/Auth/me");
            // 401 nghĩa là WebApi đang chạy và yêu cầu đăng nhập: kết nối tốt.
            _status.Text = $"Kết nối được {uri} (mã {(int)response.StatusCode}).";
            _status.TextColor = ManagerUi.Ok;
        }
        catch (Exception exception)
        {
            _status.Text = $"Không kết nối được: {exception.Message}";
            _status.TextColor = ManagerUi.Danger;
        }
    }

    private async Task SaveAsync()
    {
        if (!ApiEndpoint.Save(_url.Text))
        {
            await DisplayAlert("Địa chỉ không hợp lệ", "Nhập địa chỉ bắt đầu bằng http:// hoặc https://.", "Đóng");
            return;
        }
        await DisplayAlert("Đã lưu", "Đóng hẳn và mở lại ứng dụng, sau đó đăng nhập lại để dùng máy chủ mới.", "Đóng");
    }
}
