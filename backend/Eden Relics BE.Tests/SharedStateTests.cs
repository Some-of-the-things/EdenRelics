using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Eden_Relics_BE.Data;
using Eden_Relics_BE.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden_Relics_BE.Tests;

/// <summary>
/// Production runs two API machines and either can get the next request. These run two copies of
/// the API against one real PostgreSQL database, so anything left in one copy's memory shows up.
/// </summary>
public class SharedStateTests : IClassFixture<PostgresApiFactory>
{
    private readonly WebApplicationFactory<Program> _serverA;
    private readonly WebApplicationFactory<Program> _serverB;

    public SharedStateTests(PostgresApiFactory factory)
    {
        _serverA = factory;
        _ = factory.Services; // start A first, so the two don't both create the database
        _serverB = factory.WithWebHostBuilder(_ => { });
    }

    private static async Task<HttpResponseMessage> FinishPasskeySignIn(HttpClient client, string sessionId) =>
        await client.PostAsJsonAsync("/api/passkey/login", new
        {
            sessionId,
            response = new
            {
                id = "AAAAAAAAAAAAAAAAAAAAAA",
                rawId = "AAAAAAAAAAAAAAAAAAAAAA",
                type = "public-key",
                response = new { authenticatorData = "AAAA", clientDataJSON = "AAAA", signature = "AAAA" },
                extensions = new { },
            },
        });

    [Fact]
    public async Task PasskeySignIn_StartedOnOneServer_CanFinishOnTheOther()
    {
        HttpResponseMessage options = await _serverA.CreateClient().PostAsJsonAsync("/api/passkey/login-options", new { });
        string sessionId = (await options.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sessionId").GetString()!;

        // Made-up passkey: reaching "not recognised" means the other server found the sign-in.
        Assert.Equal(HttpStatusCode.Unauthorized, (await FinishPasskeySignIn(_serverB.CreateClient(), sessionId)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await FinishPasskeySignIn(_serverB.CreateClient(), "no-such-session")).StatusCode);
    }

    [Fact]
    public async Task TwoFactorGuesses_AreCountedAcrossServers_EvenAllAtOnce()
    {
        MfaAttemptLimiter a = _serverA.Services.GetRequiredService<MfaAttemptLimiter>();
        MfaAttemptLimiter b = _serverB.Services.GetRequiredService<MfaAttemptLimiter>();
        Assert.NotSame(a, b);
        Guid user = Guid.NewGuid();

        bool[] results = await Task.WhenAll(Enumerable.Range(0, 60).Select(i => (i % 2 == 0 ? a : b).TryBeginAsync(user)));
        Assert.Equal(MfaAttemptLimiter.MaxFailures, results.Count(allowed => allowed));

        Assert.True(await b.TryBeginAsync(Guid.NewGuid()));
        await a.SucceededAsync(user);
        Assert.True(await b.TryBeginAsync(user));
    }

    [Fact]
    public async Task Values_Expire_AndExpiredRowsAreCleared()
    {
        MovableClock clock = new();
        DatabaseSharedStateStore store = new(_serverA.Services.GetRequiredService<IServiceScopeFactory>(), clock);
        await store.SetAsync("test_value", "one", TimeSpan.FromMinutes(5));
        await store.SetAsync("test_value", "two", TimeSpan.FromMinutes(5));
        Assert.Equal("two", await store.GetAsync("test_value"));
        Assert.Equal(1, await store.IncrementAsync("test_count", TimeSpan.FromMinutes(15)));
        clock.Now += TimeSpan.FromMinutes(6);
        Assert.Null(await store.GetAsync("test_value"));
        // The window runs from the first count, not the latest.
        Assert.Equal(2, await store.IncrementAsync("test_count", TimeSpan.FromMinutes(15)));
        clock.Now += TimeSpan.FromMinutes(9);
        Assert.Equal(1, await store.IncrementAsync("test_count", TimeSpan.FromMinutes(15)));

        await store.SetAsync("test_other", "x", TimeSpan.FromMinutes(5));
        using IServiceScope scope = _serverA.Services.CreateScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        Assert.False(await db.SharedState.AnyAsync(e => e.Key == "test_value"));

        await store.RemoveAsync("test_other");
        Assert.Null(await store.GetAsync("test_other"));
    }

    private sealed class MovableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
