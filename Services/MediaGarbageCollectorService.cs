using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;

namespace MiniPIM.Services;

/// <summary>
/// Dọn dẹp định kỳ mỗi 24 giờ các bản ghi MediaAssets mồ côi (không còn được Products.ImageUrl tham chiếu
/// và đã cũ hơn 24 giờ), giới hạn tối đa 200 bản ghi mỗi chu kỳ.
/// </summary>
public sealed class MediaGarbageCollectorService(
    IServiceScopeFactory scopeFactory,
    ILogger<MediaGarbageCollectorService> logger) : BackgroundService
{
    private const int BatchLimit = 200;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        await RunCleanupCycleAsync(stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunCleanupCycleAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task RunCleanupCycleAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var cutoff = DateTime.UtcNow.AddHours(-24);

            var referencedUrls = (await db.Products
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(p => p.ImageUrl != null && p.ImageUrl != "")
                    .Select(p => p.ImageUrl!)
                    .Distinct()
                    .ToListAsync(ct))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var candidates = await db.MediaAssets
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(m => !m.IsFolder
                    && m.UpdatedAt < cutoff
                    && (m.CreateBy == null || m.CreateBy != "system")
                    && !m.FileName.StartsWith("seed-"))
                .Select(m => new { m.Id, m.UrlPath })
                .ToListAsync(ct);

            var orphanIds = candidates
                .Where(m =>
                    !referencedUrls.Contains($"/api/v1/media/{m.Id}") &&
                    !referencedUrls.Contains($"/api/v1/media/content/{m.Id}") &&
                    (string.IsNullOrEmpty(m.UrlPath) || !referencedUrls.Contains(m.UrlPath)))
                .Select(m => m.Id)
                .Take(BatchLimit)
                .ToList();

            if (orphanIds.Count == 0)
            {
                return;
            }

            var deleted = await db.MediaAssets
                .IgnoreQueryFilters()
                .Where(m => orphanIds.Contains(m.Id))
                .ExecuteDeleteAsync(ct);

            logger.LogInformation("MediaGarbageCollector deleted {DeletedCount} orphaned MediaAssets.", deleted);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal shutdown
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "MediaGarbageCollector cleanup cycle failed.");
        }
    }
}
