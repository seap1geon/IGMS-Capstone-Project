using IGMS.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IGMS.Infrastructure.Services;

/// <summary>
/// Background service that periodically purges expired and revoked refresh tokens
/// older than 14 days to prevent database bloat.
/// </summary>
public class TokenCleanupBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TokenCleanupBackgroundService> _logger;
    private readonly TimeSpan _checkInterval = TimeSpan.FromHours(24);

    public TokenCleanupBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<TokenCleanupBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("TokenCleanupBackgroundService started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PurgeObsoleteTokensAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Error occurred during refresh token cleanup.");
            }

            try
            {
                await Task.Delay(_checkInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("TokenCleanupBackgroundService stopped.");
    }

    private async Task PurgeObsoleteTokensAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IGMSDbContext>();

        var cutoffDate = DateTime.UtcNow.AddDays(-14);

        // Delete tokens that expired or were revoked more than 14 days ago
        var obsoleteTokens = await context.UserRefreshTokens
            .Where(t => (t.RevokedAt != null && t.RevokedAt < cutoffDate) ||
                        (t.ExpiresAt < cutoffDate))
            .ToListAsync(cancellationToken);

        if (obsoleteTokens.Count > 0)
        {
            context.UserRefreshTokens.RemoveRange(obsoleteTokens);
            await context.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Purged {Count} obsolete refresh tokens older than {CutoffDate}.", obsoleteTokens.Count, cutoffDate);
        }
    }
}
