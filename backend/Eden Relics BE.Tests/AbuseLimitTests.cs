using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Eden_Relics_BE.Data;
using Eden_Relics_BE.Data.Entities;
using Eden_Relics_BE.Services;
using Google.Apis.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OtpNet;

namespace Eden_Relics_BE.Tests;

/// <summary>Two-factor guessing, unverified Google addresses, and the public counters.</summary>
public class AbuseLimitTests : IClassFixture<ApiFactory>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly MovableClock _clock = new();
    private readonly FakeGoogle _google = new();

    public AbuseLimitTests(ApiFactory factory)
    {
        _factory = factory.WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OAuth:Google:ClientId"] = "test-client-id-0123456789",
            }));
            b.ConfigureServices(s =>
            {
                s.RemoveAll<MfaAttemptLimiter>();
                s.AddSingleton(new MfaAttemptLimiter(_clock));
                s.RemoveAll<IGoogleTokenVerifier>();
                s.AddSingleton<IGoogleTokenVerifier>(_google);
            });
        });
    }

    private sealed class MovableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeGoogle : IGoogleTokenVerifier
    {
        public bool EmailVerified { get; set; }

        public Task<GoogleJsonWebSignature.Payload> VerifyAsync(string idToken, string clientId) =>
            Task.FromResult(new GoogleJsonWebSignature.Payload
            {
                Subject = "google-" + idToken,
                Email = idToken + "@test.com",
                EmailVerified = EmailVerified,
            });
    }

    /// <summary>Registers an account, turns two-factor on and returns a signed-in client and the secret.</summary>
    private async Task<(HttpClient SignedIn, string Secret)> AccountWithMfa(string email)
    {
        HttpClient client = _factory.CreateClient();
        await Helpers.RegisterAndLogin(client, email);
        string secret = Base32Encoding.ToString(KeyGeneration.GenerateRandomKey(20));
        using IServiceScope scope = _factory.Services.CreateScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        User user = await db.Users.FirstAsync(u => u.Email == email);
        user.MfaEnabled = true;
        user.MfaSecret = secret;
        await db.SaveChangesAsync();
        return (client, secret);
    }

    /// <summary>A fresh password sign-in each time, as an attacker who knows the password would do.</summary>
    private async Task<HttpStatusCode> SignInWithCode(string email, string code)
    {
        HttpClient client = _factory.CreateClient();
        HttpResponseMessage login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "TestPass123!" });
        string mfaToken = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("mfaToken").GetString()!;
        return (await client.PostAsJsonAsync("/api/auth/mfa-verify", new { mfaToken, code })).StatusCode;
    }

    private static string RightCode(string secret) => new Totp(Base32Encoding.ToBytes(secret)).ComputeTotp();

    /// <summary>Six digits that aren't any code near now.</summary>
    private static string WrongCode(string secret)
    {
        Totp totp = new(Base32Encoding.ToBytes(secret));
        HashSet<string> valid = Enumerable.Range(-4, 9).Select(i => totp.ComputeTotp(DateTime.UtcNow.AddSeconds(30 * i))).ToHashSet();
        return Enumerable.Range(0, 20).Select(i => i.ToString("D6")).First(c => !valid.Contains(c));
    }

    [Fact]
    public async Task FiveWrongCodes_LockTheAccount_EvenForNewSignIns_Until15MinutesPass()
    {
        const string email = "mfa-lock@test.com";
        (HttpClient signedIn, string secret) = await AccountWithMfa(email);
        for (int i = 0; i < MfaAttemptLimiter.MaxFailures; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, await SignInWithCode(email, WrongCode(secret)));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await SignInWithCode(email, RightCode(secret)));
        // A signed-in session can't use the "turn off" form to keep guessing.
        HttpResponseMessage disable = await signedIn.PostAsJsonAsync("/api/account/mfa/disable", new { code = RightCode(secret) });
        Assert.Equal(HttpStatusCode.TooManyRequests, disable.StatusCode);

        // Nobody else is affected.
        (_, string otherSecret) = await AccountWithMfa("mfa-other@test.com");
        Assert.Equal(HttpStatusCode.OK, await SignInWithCode("mfa-other@test.com", RightCode(otherSecret)));

        _clock.Now += MfaAttemptLimiter.Window;
        Assert.Equal(HttpStatusCode.OK, await SignInWithCode(email, RightCode(secret)));
    }

    [Fact]
    public async Task ARightCode_ClearsEarlierMistakes()
    {
        const string email = "mfa-typo@test.com";
        (_, string secret) = await AccountWithMfa(email);
        for (int round = 0; round < 3; round++)
        {
            for (int i = 0; i < MfaAttemptLimiter.MaxFailures - 1; i++)
            {
                Assert.Equal(HttpStatusCode.BadRequest, await SignInWithCode(email, WrongCode(secret)));
            }
            Assert.Equal(HttpStatusCode.OK, await SignInWithCode(email, RightCode(secret)));
        }
    }

    [Fact]
    public void SimultaneousGuesses_CannotPassTheLimit()
    {
        MfaAttemptLimiter limiter = new();
        Guid user = Guid.NewGuid();
        int allowed = 0;
        Parallel.For(0, 200, _ => { if (limiter.TryBegin(user)) { Interlocked.Increment(ref allowed); } });
        Assert.Equal(MfaAttemptLimiter.MaxFailures, allowed);
    }

    private Task<HttpResponseMessage> GoogleSignIn(string name) =>
        _factory.CreateClient().PostAsJsonAsync("/api/auth/external-login", new { provider = "google", idToken = name });

    [Fact]
    public async Task Google_WithAnUnverifiedAddress_CannotOpenOrCreateAnAccount()
    {
        using (IServiceScope scope = _factory.Services.CreateScope())
        {
            EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
            db.Users.Add(new User { Email = "victim@test.com", FirstName = "V", LastName = "V", PasswordHash = "x", EmailVerified = true });
            await db.SaveChangesAsync();
        }
        _google.EmailVerified = false;

        Assert.Equal(HttpStatusCode.BadRequest, (await GoogleSignIn("victim")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await GoogleSignIn("newcomer")).StatusCode);

        using (IServiceScope scope = _factory.Services.CreateScope())
        {
            EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
            Assert.Null((await db.Users.AsNoTracking().FirstAsync(u => u.Email == "victim@test.com")).ExternalProviderId);
            Assert.False(await db.Users.AnyAsync(u => u.Email == "newcomer@test.com"));
        }

        _google.EmailVerified = true;
        Assert.Equal(HttpStatusCode.OK, (await GoogleSignIn("victim")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GoogleSignIn("newcomer")).StatusCode);
    }

    [Theory]
    [InlineData("POST", "api/Products/{id:guid}/view")]
    [InlineData("POST", "api/Products/{id:guid}/cart-interest")]
    [InlineData("DELETE", "api/Products/{id:guid}/cart-interest")]
    public void Counters_AreRateLimited(string method, string route)
    {
        // The limits themselves are switched off under test, so check the wiring.
        RouteEndpoint endpoint = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Single(e => string.Equals(e.RoutePattern.RawText, route, StringComparison.OrdinalIgnoreCase)
                && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method));
        Assert.Equal("counter", endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
    }

    [Fact]
    public async Task CartInterest_RefusesOverlongSessionIds()
    {
        Product product;
        using (IServiceScope scope = _factory.Services.CreateScope())
        {
            EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
            product = new Product { Name = "Counter Dress", Description = "d", Price = 10, Era = "1970s", Category = "70s", Size = "10", Condition = "good", ImageUrl = "x", Status = ProductStatus.Live };
            db.Products.Add(product);
            await db.SaveChangesAsync();
        }
        HttpClient client = _factory.CreateClient();
        string url = $"/api/products/{product.Id}/cart-interest";

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url, new { sessionId = new string('x', 65) })).StatusCode);
        HttpResponseMessage ok = await client.PostAsJsonAsync(url, new { sessionId = "k3j2h1g0f9mc4q8z1a2b" });
        Assert.Equal(1, (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("count").GetInt32());
    }

    [Fact]
    public void CartInterest_StopsGrowing_ButKeepsExistingEntriesWorking()
    {
        CartInterestService service = new();
        Guid product = Guid.NewGuid();
        for (int i = 0; i < CartInterestService.MaxEntries + 500; i++)
        {
            service.Add(product, $"s{i}");
        }
        Assert.Equal(CartInterestService.MaxEntries, service.GetCount(product));
        service.Add(product, "s1");
        service.Remove(product, "s1");
        Assert.Equal(CartInterestService.MaxEntries - 1, service.GetCount(product));
    }
}
