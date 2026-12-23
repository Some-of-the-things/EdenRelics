using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Eden_Relics_BE.Tests;

public class RequestHardeningTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    [Theory]
    [InlineData("/api/auth/login", """{"email":"a\u0000b@example.com","password":"x"}""")]
    [InlineData("/api/auth/forgot-password", """{"email":"a\u0000b@example.com"}""")]
    [InlineData("/api/mailing-list/unsubscribe-token", """{"token":"a\u0000b"}""")]
    public async Task NulInABody_IsABadRequest(string url, string body)
    {
        HttpResponseMessage response = await factory.CreateClient().PostAsync(url, Json(body));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task NulInAQuery_IsABadRequest()
    {
        HttpClient client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/products?search=a%00b")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/products?search=100%25")).StatusCode);
    }

    /// <summary>The default is small, so an upload route without its own limit would stop working.</summary>
    [Fact]
    public void EveryFileUploadRoute_SetsItsOwnSizeLimit()
    {
        List<MethodInfo> uploads = typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.GetParameters().Any(p => p.ParameterType == typeof(IFormFile)))
            .ToList();

        Assert.NotEmpty(uploads);
        Assert.All(uploads, m => Assert.True(
            m.GetCustomAttribute<RequestSizeLimitAttribute>() is not null, $"{m.DeclaringType!.Name}.{m.Name} has no [RequestSizeLimit]"));
    }

    [Fact]
    public async Task Login_TakesAsLongForAnUnknownEmail_AsForAKnownOne()
    {
        HttpClient client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = "timing@test.com", password = "TestPass123!", firstName = "Tim", lastName = "Ing",
        });

        double known = await FastestLoginAsync(client, "timing@test.com");
        double unknown = await FastestLoginAsync(client, "nobody-timing@test.com");

        // Without the dummy check the unknown one is many times faster.
        Assert.True(unknown > known / 3, $"known {known:F1} ms, unknown {unknown:F1} ms");
    }

    private static async Task<double> FastestLoginAsync(HttpClient client, string email)
    {
        double best = double.MaxValue;
        for (int i = 0; i < 8; i++)
        {
            Stopwatch watch = Stopwatch.StartNew();
            HttpResponseMessage response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "WrongPass123!" });
            best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        return best;
    }
}

/// <summary>Body limits are enforced by Kestrel, which the in-memory test server doesn't use.</summary>
public class RequestSizeTests
{
    [Fact]
    public async Task OnlyRoutesThatNeedIt_AcceptALargeBody()
    {
        await using ApiFactory factory = new();
        factory.UseKestrel(0);
        HttpClient client = factory.CreateClient();
        string threeMegabytes = new('A', 3 * 1024 * 1024);

        HttpResponseMessage login = await client.PostAsJsonAsync("/api/auth/login", new { email = "a@example.com", password = threeMegabytes });
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, login.StatusCode);

        HttpResponseMessage photo = await client.PostAsJsonAsync("/api/care/identify", new { imageBase64 = threeMegabytes, mediaType = "image/jpeg" });
        Assert.NotEqual(HttpStatusCode.RequestEntityTooLarge, photo.StatusCode);
    }
}
