using IGMS.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Services;

/// <summary>
/// Chạy chính sách tưới sâm Ngọc Linh định kỳ (mặc định 5 phút): đổi quy tắc khi lô sang giai đoạn mới
/// và khóa/mở tưới tự động theo điều kiện phòng bệnh. Cấu hình: "GinsengIrrigation:IntervalMinutes".
/// </summary>
public sealed class GinsengIrrigationBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<GinsengIrrigationBackgroundService> _logger;

    public GinsengIrrigationBackgroundService(IServiceScopeFactory scopeFactory, IConfiguration configuration,
        ILogger<GinsengIrrigationBackgroundService> logger)
        => (_scopeFactory, _configuration, _logger) = (scopeFactory, configuration, logger);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_configuration.GetValue("GinsengIrrigation:Enabled", true))
        {
            _logger.LogInformation("Chính sách tưới sâm Ngọc Linh đang tắt (GinsengIrrigation:Enabled=false)");
            return;
        }

        var minutes = Math.Clamp(_configuration.GetValue("GinsengIrrigation:IntervalMinutes", 5), 1, 60);
        // Chờ một chút để migration và MQTT khởi động xong.
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes));
        do
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<IGinsengIrrigationService>();
                var result = await service.RunAsync(DateTime.UtcNow, null, stoppingToken);
                if (result.DevicesReassigned + result.HoldsStarted + result.HoldsReleased > 0)
                    _logger.LogInformation("Chính sách tưới sâm: đổi quy tắc {Reassigned} thiết bị, khóa {Started}, mở {Released}",
                        result.DevicesReassigned, result.HoldsStarted, result.HoldsReleased);
                foreach (var missing in result.MissingStageRules)
                    _logger.LogWarning("Lô tự động thiếu quy tắc mẫu cho giai đoạn hiện tại: {Missing}", missing);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Không chạy được chính sách tưới sâm Ngọc Linh");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
