using System.Text.Json;
using Eden_Relics_BE.Data;
using Eden_Relics_BE.Data.Entities;
using Eden_Relics_BE.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Eden_Relics_BE.Tests;

public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = "TestDb_" + Guid.NewGuid();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "TestSecretKeyThatIsAtLeast32CharsLong!!",
                ["Jwt:Issuer"] = "TestIssuer",
                ["Jwt:Audience"] = "TestAudience",
                ["Stripe:SecretKey"] = "",
                ["Resend:WebhookSecret"] = "whsec_dGVzdC13ZWJob29rLXNpZ25pbmcta2V5LTEyMzQ1Ng==",
                ["Stripe:WebhookSecret"] = "",
                ["Stripe:FrontendUrl"] = "http://localhost:4200",
                ["Email:ResendApiKey"] = "",
                ["Email:From"] = "Test <test@test.com>",
                ["Email:FrontendUrl"] = "http://localhost:4200",
                ["Fido2:ServerDomain"] = "localhost",
                ["Fido2:Origins:0"] = "http://localhost:4200",
                ["Cors:AllowedOrigins:0"] = "http://localhost:4200",
                ["Analytics:IngestSecret"] = "test-analytics-secret",
                ["Marketplace:Enabled"] = "true",
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=unused",
            });
        });

        builder.ConfigureServices(services =>
        {
            // Remove ALL EF Core service registrations to avoid provider conflicts
            List<ServiceDescriptor> efServiceTypes = services
                .Where(d =>
                    d.ServiceType.FullName?.StartsWith("Microsoft.EntityFrameworkCore") == true
                    || d.ServiceType.FullName?.Contains("Npgsql") == true
                    || d.ImplementationType?.FullName?.Contains("Npgsql") == true
                    || d.ServiceType == typeof(EdenRelicsDbContext))
                .ToList();
            foreach (ServiceDescriptor d in efServiceTypes)
                services.Remove(d);

            services.AddDbContext<EdenRelicsDbContext>(options =>
                options.UseInMemoryDatabase(_dbName));

            // The real store is raw PostgreSQL; SharedStateTests covers it.
            services.RemoveAll<ISharedStateStore>();
            services.AddSingleton<ISharedStateStore>(new InMemorySharedStateStore(TimeProvider.System));

            // Replace email service with no-op
            ServiceDescriptor? emailDescriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(IEmailService));
            if (emailDescriptor is not null)
            {
                services.Remove(emailDescriptor);
            }
            services.AddTransient<IEmailService, FakeEmailService>();

            // Newsletters and review requests: record instead of sending.
            services.RemoveAll<INewsletterMailer>();
            services.AddSingleton<FakeNewsletterMailer>();
            services.AddSingleton<INewsletterMailer>(sp => sp.GetRequiredService<FakeNewsletterMailer>());

            // Replace Stripe Connect with a fake so onboarding tests don't hit Stripe.
            ServiceDescriptor? connectDescriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(IStripeConnectService));
            if (connectDescriptor is not null)
            {
                services.Remove(connectDescriptor);
            }
            services.AddScoped<IStripeConnectService, FakeStripeConnectService>();

            // Remove background services that interfere with test host disposal
            services.RemoveAll(typeof(Microsoft.Extensions.Hosting.IHostedService));

        });
    }
}

public class InMemorySharedStateStore(TimeProvider clock) : ISharedStateStore
{
    private readonly Dictionary<string, (string? Value, int Count, DateTimeOffset Expires)> _entries = [];
    private readonly Lock _lock = new();

    public Task SetAsync(string key, string value, TimeSpan lifetime)
    {
        lock (_lock) { _entries[key] = (value, 0, clock.GetUtcNow() + lifetime); }
        return Task.CompletedTask;
    }

    public Task<string?> GetAsync(string key)
    {
        lock (_lock) { return Task.FromResult(_entries.TryGetValue(key, out var e) && e.Expires > clock.GetUtcNow() ? e.Value : null); }
    }

    public Task RemoveAsync(string key)
    {
        lock (_lock) { _entries.Remove(key); }
        return Task.CompletedTask;
    }

    public Task<int> IncrementAsync(string key, TimeSpan window)
    {
        lock (_lock)
        {
            DateTimeOffset now = clock.GetUtcNow();
            (string? Value, int Count, DateTimeOffset Expires) e =
                _entries.TryGetValue(key, out var found) && found.Expires > now ? found : (null, 0, now + window);
            _entries[key] = (e.Value, e.Count + 1, e.Expires);
            return Task.FromResult(e.Count + 1);
        }
    }
}

public class FakeStripeConnectService : IStripeConnectService
{
    public Task<string> CreateAccountAsync(string? email) =>
        Task.FromResult("acct_fake_" + Guid.NewGuid().ToString("N")[..12]);

    public Task<string> CreateAccountLinkAsync(string connectedAccountId, string returnUrl, string refreshUrl) =>
        Task.FromResult($"https://connect.stripe.test/onboarding/{connectedAccountId}");

    // Pretend the account finishes onboarding immediately (charges + payouts enabled).
    public Task<(bool ChargesEnabled, bool PayoutsEnabled)> GetAccountStatusAsync(string connectedAccountId) =>
        Task.FromResult((true, true));

    public Task<string> CreateTransferAsync(string connectedAccountId, long amountMinor, string currency, string idempotencyKey) =>
        Task.FromResult("tr_fake_" + idempotencyKey);
}

public class FakeEmailService : IEmailService
{
    /// <summary>
    /// Sale notifications actually sent, newest last. Static because the service is transient:
    /// the instance that sends is not the one a test could hold a reference to. Tests that
    /// assert on this must call <see cref="ClearSentSaleNotifications"/> first.
    /// </summary>
    private static readonly List<SentSaleNotification> SentSales = [];

    public record SentSaleNotification(string ToEmail, string ProductName, decimal OriginalPrice, decimal SalePrice);

    public static void ClearSentSaleNotifications()
    {
        lock (SentSales) { SentSales.Clear(); }
    }

    public static List<SentSaleNotification> SentSaleNotifications()
    {
        lock (SentSales) { return [.. SentSales]; }
    }

    public Task SendVerificationEmailAsync(string toEmail, string firstName, string token) => Task.CompletedTask;
    public Task SendPasswordResetEmailAsync(string toEmail, string firstName, string token) => Task.CompletedTask;
    public Task SendContactEmailAsync(string fromName, string fromEmail, string subject, string message) => Task.CompletedTask;

    public Task SendSaleNotificationAsync(string toEmail, string firstName, string productName, decimal originalPrice, decimal salePrice)
    {
        lock (SentSales)
        {
            SentSales.Add(new SentSaleNotification(toEmail, productName, originalPrice, salePrice));
        }
        return Task.CompletedTask;
    }
    public Task SendOwnerSaleNotificationAsync(Eden_Relics_BE.Data.Entities.Order order) => Task.CompletedTask;
    public Task SendOrderInvoiceEmailAsync(Eden_Relics_BE.Data.Entities.Order order, string? platform = null, bool buyerIsSubscriber = false) => Task.CompletedTask;
    public string BuildOrderInvoiceHtml(Eden_Relics_BE.Data.Entities.Order order, string? platform = null, bool buyerIsSubscriber = false) => string.Empty;
    public Task SendOperatorReminderEmailAsync(string toEmail, string title, string body) => Task.CompletedTask;
}

/// <summary>Records newsletter and review-request email. Set <see cref="FailNextBatches"/> to make batch sends throw.</summary>
public class FakeNewsletterMailer : INewsletterMailer
{
    private readonly object _lock = new();
    public List<OutgoingEmail> Sent { get; } = [];
    public List<string> BatchKeys { get; } = [];
    public int FailNextBatches { get; set; }

    public int FailNextSends { get; set; }

    public Task SendAsync(OutgoingEmail email, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (FailNextSends > 0)
            {
                FailNextSends--;
                throw new HttpRequestException("provider timed out");
            }
            Sent.Add(email);
        }
        return Task.CompletedTask;
    }

    public Task<BatchOutcome> SendBatchAsync(string idempotencyKey, IReadOnlyList<OutgoingEmail> emails, CancellationToken ct = default)
    {
        lock (_lock)
        {
            BatchKeys.Add(idempotencyKey);
            if (FailNextBatches > 0)
            {
                FailNextBatches--;
                throw new HttpRequestException("provider timed out");
            }
            Sent.AddRange(emails);
        }
        return Task.FromResult(new BatchOutcome([], emails.Select(e => (string?)$"fake-{Guid.NewGuid():N}").ToList()));
    }

    public void Clear()
    {
        lock (_lock)
        {
            Sent.Clear();
            BatchKeys.Clear();
            FailNextBatches = 0;
        }
    }
}
