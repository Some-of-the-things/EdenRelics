using System.Security.Cryptography;
using System.Text;
using Eden_Relics_BE.Data.Entities;
using Eden_Relics_BE.Repositories;
using Microsoft.EntityFrameworkCore;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;

namespace Eden_Relics_BE.Services;

public interface IFeedImageService
{
    /// <summary>Source URL → JPEG copy URL, for every copy made so far.</summary>
    Task<IReadOnlyDictionary<string, string>> JpegCopiesAsync();

    /// <summary>
    /// Makes JPEG copies of the live pieces' images that don't have one yet, one at a time.
    /// Returns how many were made.
    /// </summary>
    Task<int> SyncAsync(CancellationToken ct = default);
}

/// <summary>
/// Keeps JPEG copies of live product images for shopping feeds. Pinterest's ad specs list only
/// JPEG and PNG, and the site stores every product image as WebP. The feed uses a copy once one
/// exists and the WebP until then, so a new piece is never left out of the feed.
/// </summary>
public class FeedImageService(
    IRepository<FeedImage> feedImages,
    IRepository<Product> products,
    ImageStorageService storage,
    IHttpClientFactory httpFactory,
    ILogger<FeedImageService> logger) : IFeedImageService
{
    /// <summary>Product images are stored up to 1600px wide; keep that, Pinterest wants 1000px+.</summary>
    public const int MaxWidth = 1600;

    /// <summary>Feeds carry at most 10 additional images per piece.</summary>
    private const int MaxAdditionalImages = 10;

    private const long MaxDownloadBytes = 25 * 1024 * 1024;

    public async Task<IReadOnlyDictionary<string, string>> JpegCopiesAsync()
    {
        List<FeedImage> rows = await feedImages.Query().ToListAsync();
        return rows.GroupBy(r => r.SourceUrl).ToDictionary(g => g.Key, g => g.First().JpegUrl);
    }

    public async Task<int> SyncAsync(CancellationToken ct = default)
    {
        if (!storage.IsConfigured)
        {
            return 0;
        }

        List<Product> live = await products.Query()
            .Where(p => p.Status == ProductStatus.Live)
            .ToListAsync(ct);
        HashSet<string> wanted = live
            .SelectMany(p => new[] { p.ImageUrl }.Concat(p.AdditionalImageUrls.Take(MaxAdditionalImages)))
            .Where(NeedsCopy)
            .ToHashSet(StringComparer.Ordinal);

        HashSet<string> done = (await feedImages.Query().Select(f => f.SourceUrl).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);

        int made = 0;
        foreach (string source in wanted.Where(u => !done.Contains(u)))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                string? jpeg = await ConvertAsync(source, ct);
                if (jpeg is null)
                {
                    continue;
                }
                await feedImages.AddAsync(new FeedImage { SourceUrl = source, JpegUrl = jpeg });
                made++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad image must not stop the rest; it is retried on the next run.
                logger.LogWarning(ex, "Could not make a feed JPEG of {Url}", source);
            }
        }
        return made;
    }

    /// <summary>Only our own WebP images need a copy; JPEG and PNG are fine as they are.</summary>
    private bool NeedsCopy(string? url) =>
        !string.IsNullOrWhiteSpace(url)
        && url.StartsWith(storage.PublicUrl.TrimEnd('/') + "/", StringComparison.Ordinal)
        && Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.AbsolutePath.EndsWith(".webp", StringComparison.OrdinalIgnoreCase);

    /// <summary>The storage key for a source URL's copy: stable, so a rerun overwrites rather than duplicates.</summary>
    public static string KeyFor(string sourceUrl) =>
        "feed/" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sourceUrl)))[..32] + ".jpg";

    private async Task<string?> ConvertAsync(string url, CancellationToken ct)
    {
        HttpClient http = httpFactory.CreateClient();
        http.Timeout = TimeSpan.FromSeconds(30);
        using HttpResponseMessage response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxDownloadBytes)
        {
            logger.LogWarning("Could not fetch {Url} for a feed JPEG ({Status})", url, (int)response.StatusCode);
            return null;
        }

        // Shared with uploads and email images, so a sync never piles onto live uploads and OOMs.
        await ImageUploadHelper.ProcessingGate.WaitAsync(ct);
        try
        {
            await using Stream source = await response.Content.ReadAsStreamAsync(ct);
            using Image image = await WebImage.LoadAsync(source, ct);
            if (image.Width > MaxWidth)
            {
                image.Mutate(x => x.Resize(new ResizeOptions { Size = new Size(MaxWidth, 0), Mode = ResizeMode.Max }));
            }
            using MemoryStream output = new();
            await image.SaveAsync(output, new JpegEncoder { Quality = 85 }, ct);
            output.Position = 0;
            return await storage.UploadAsync(output, KeyFor(url), "image/jpeg");
        }
        finally
        {
            ImageUploadHelper.ProcessingGate.Release();
        }
    }
}

/// <summary>Makes feed JPEGs shortly after start-up and then hourly, so new pieces get one within the hour.</summary>
public class FeedImageBackgroundService(
    IServiceScopeFactory scopes,
    IHostEnvironment env,
    ILogger<FeedImageBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan InitialDelay = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (env.EnvironmentName == "Testing")
        {
            return;
        }

        try
        {
            await Task.Delay(InitialDelay, stoppingToken);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using IServiceScope scope = scopes.CreateScope();
                int made = await scope.ServiceProvider.GetRequiredService<IFeedImageService>().SyncAsync(stoppingToken);
                if (made > 0)
                {
                    logger.LogInformation("Made {Count} feed JPEGs", made);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Feed JPEG sync failed");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (TaskCanceledException)
            {
                return;
            }
        }
    }
}
