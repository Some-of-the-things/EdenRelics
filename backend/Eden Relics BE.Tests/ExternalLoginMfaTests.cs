using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Eden_Relics_BE.Data;
using Eden_Relics_BE.Data.Entities;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OtpNet;

namespace Eden_Relics_BE.Tests;

/// <summary>
/// Social sign-in must not skip the shop's own two-factor. Driven through Facebook, whose checks
/// go over HTTP and can be faked; the step under test is shared by every provider.
/// </summary>
public class ExternalLoginMfaTests : IClassFixture<ApiFactory>
{
    private readonly WebApplicationFactory<Program> _factory;

    public ExternalLoginMfaTests(ApiFactory factory)
    {
        _factory = factory.WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OAuth:Facebook:AppId"] = "test-app",
                ["OAuth:Facebook:AppSecret"] = "test-secret",
            }));
            b.ConfigureServices(s =>
            {
                s.RemoveAll<IHttpClientFactory>();
                s.AddSingleton<IHttpClientFactory, FakeFacebook>();
            });
        });
    }

    /// <summary>Accepts any token, and uses the token itself as the person's id and mailbox name.</summary>
    private sealed class FakeFacebook : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri uri = request.RequestUri!;
            string token = System.Web.HttpUtility.ParseQueryString(uri.Query)["access_token"]!;
            string json = uri.AbsolutePath == "/debug_token"
                ? """{"data":{"is_valid":true,"app_id":"test-app"}}"""
                : $$"""{"id":"{{token}}","email":"{{token}}@test.com","first_name":"Ann","last_name":"Buyer"}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
        }
    }

    private async Task<string> SeedUser(string name, bool mfa, bool alreadyLinked)
    {
        string secret = Base32Encoding.ToString(KeyGeneration.GenerateRandomKey(20));
        using IServiceScope scope = _factory.Services.CreateScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        db.Users.Add(new User
        {
            Email = $"{name}@test.com",
            FirstName = "Ann",
            LastName = "Buyer",
            PasswordHash = string.Empty,
            EmailVerified = true,
            MfaEnabled = mfa,
            MfaSecret = mfa ? secret : null,
            ExternalProvider = alreadyLinked ? "facebook" : null,
            ExternalProviderId = alreadyLinked ? name : null,
        });
        await db.SaveChangesAsync();
        return secret;
    }

    private async Task<JsonElement> SignIn(HttpClient client, string name)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync("/api/auth/external-login", new { provider = "facebook", idToken = name });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithTwoFactorOn_AsksForTheCode_ThenSignsIn(bool alreadyLinked)
    {
        string name = $"mfa-{alreadyLinked}".ToLowerInvariant();
        string secret = await SeedUser(name, mfa: true, alreadyLinked);
        HttpClient client = _factory.CreateClient();

        JsonElement challenge = await SignIn(client, name);

        Assert.True(challenge.GetProperty("mfaRequired").GetBoolean());
        Assert.False(challenge.TryGetProperty("token", out _));
        string mfaToken = challenge.GetProperty("mfaToken").GetString()!;

        // The challenge is not a session.
        using HttpRequestMessage profile = new(HttpMethod.Get, "/api/account/profile");
        profile.Headers.Authorization = new("Bearer", mfaToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(profile)).StatusCode);

        string code = new Totp(Base32Encoding.ToBytes(secret)).ComputeTotp();
        HttpResponseMessage verified = await client.PostAsJsonAsync("/api/auth/mfa-verify", new { mfaToken, code });
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        JsonElement session = await verified.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrEmpty(session.GetProperty("token").GetString()));
    }

    [Fact]
    public async Task WithTwoFactorOff_SignsInStraightAway()
    {
        await SeedUser("no-mfa", mfa: false, alreadyLinked: true);

        JsonElement session = await SignIn(_factory.CreateClient(), "no-mfa");

        Assert.False(string.IsNullOrEmpty(session.GetProperty("token").GetString()));
        Assert.False(session.TryGetProperty("mfaRequired", out _));
    }
}
