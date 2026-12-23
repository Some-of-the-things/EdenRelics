using Eden_Relics_BE.Data;
using Microsoft.EntityFrameworkCore;

namespace Eden_Relics_BE.Services;

/// <summary>
/// Short-lived values shared by every web machine. Anything one request leaves for a later one
/// belongs here, not in memory: production runs two machines and either can get the next request.
/// </summary>
public interface ISharedStateStore
{
    Task SetAsync(string key, string value, TimeSpan lifetime);

    /// <summary>Null if missing or expired.</summary>
    Task<string?> GetAsync(string key);

    Task RemoveAsync(string key);

    /// <summary>Adds one and returns the new count. The count starts again once <paramref name="window"/> has passed since its first.</summary>
    Task<int> IncrementAsync(string key, TimeSpan window);
}

/// <summary>
/// Keeps the values in PostgreSQL. Each write is a single statement, so simultaneous requests on
/// different machines can't miscount. Uses its own scope so it never saves a caller's pending changes.
/// </summary>
public class DatabaseSharedStateStore(IServiceScopeFactory scopes, TimeProvider clock) : ISharedStateStore
{
    public async Task SetAsync(string key, string value, TimeSpan lifetime)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        DateTime now = clock.GetUtcNow().UtcDateTime;
        DateTime expires = now + lifetime;
        await db.Database.ExecuteSqlAsync($"""DELETE FROM "SharedState" WHERE "ExpiresAtUtc" <= {now}""");
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "SharedState" ("Key", "Value", "Count", "ExpiresAtUtc") VALUES ({key}, {value}, 0, {expires})
            ON CONFLICT ("Key") DO UPDATE SET "Value" = EXCLUDED."Value", "Count" = 0, "ExpiresAtUtc" = EXCLUDED."ExpiresAtUtc"
            """);
    }

    public async Task<string?> GetAsync(string key)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        DateTime now = clock.GetUtcNow().UtcDateTime;
        return await db.SharedState.Where(e => e.Key == key && e.ExpiresAtUtc > now).Select(e => e.Value).FirstOrDefaultAsync();
    }

    public async Task RemoveAsync(string key)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        await db.Database.ExecuteSqlAsync($"""DELETE FROM "SharedState" WHERE "Key" = {key}""");
    }

    public async Task<int> IncrementAsync(string key, TimeSpan window)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        DateTime now = clock.GetUtcNow().UtcDateTime;
        DateTime expires = now + window;
        List<int> count = await db.Database.SqlQuery<int>($"""
            INSERT INTO "SharedState" AS s ("Key", "Count", "ExpiresAtUtc") VALUES ({key}, 1, {expires})
            ON CONFLICT ("Key") DO UPDATE SET
                "Count" = CASE WHEN s."ExpiresAtUtc" <= {now} THEN 1 ELSE s."Count" + 1 END,
                "ExpiresAtUtc" = CASE WHEN s."ExpiresAtUtc" <= {now} THEN EXCLUDED."ExpiresAtUtc" ELSE s."ExpiresAtUtc" END
            RETURNING "Count" AS "Value"
            """).ToListAsync();
        return count.Single();
    }
}
