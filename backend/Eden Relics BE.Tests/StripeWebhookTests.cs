using System.Net;
using System.Security.Cryptography;
using System.Text;
using Eden_Relics_BE.Data;
using Eden_Relics_BE.Data.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Eden_Relics_BE.Tests;

/// <summary>
/// The Stripe checkout.session.completed webhook, signed like Stripe signs it. The live webhook
/// endpoint was created on an older API version than the one Stripe.net pins, so events in another
/// API version must still be accepted, or paid orders are never marked paid and pieces never sold.
/// </summary>
public class StripeWebhookTests : IClassFixture<ApiFactory>
{
    private const string Secret = "whsec_test_secret_for_webhook_tests";
    private static readonly Guid SeededProductId = Guid.Parse("a1b2c3d4-0001-0000-0000-000000000001");
    private readonly WebApplicationFactory<Program> _factory;

    public StripeWebhookTests(ApiFactory factory)
    {
        _factory = factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["Stripe:WebhookSecret"] = Secret })));
    }

    private static string Sign(string payload, string secret)
    {
        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using HMACSHA256 hmac = new(Encoding.UTF8.GetBytes(secret));
        string signature = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{payload}"))).ToLowerInvariant();
        return $"t={timestamp},v1={signature}";
    }

    private static string CompletedEvent(Guid orderId, string apiVersion) => $$"""
        {
          "id": "evt_test_{{Guid.NewGuid():N}}",
          "object": "event",
          "api_version": "{{apiVersion}}",
          "created": {{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}},
          "livemode": false,
          "type": "checkout.session.completed",
          "data": {
            "object": {
              "id": "cs_test_1",
              "object": "checkout.session",
              "metadata": { "order_id": "{{orderId}}" },
              "customer_details": { "name": "Card Holder", "email": "buyer@test.com" },
              "collected_information": {
                "shipping_details": {
                  "name": "Ann Buyer",
                  "address": { "line1": "1 Stripe Street", "city": "Leeds", "postal_code": "LS1 1AA", "country": "GB" }
                }
              }
            }
          }
        }
        """;

    private async Task<Guid> SeedPendingOrder()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        Product product = await db.Products.FirstAsync(p => p.Id == SeededProductId);
        product.Status = ProductStatus.Live;
        Order order = new()
        {
            Status = "Pending",
            Total = 48m,
            GuestEmail = "buyer@test.com",
            ShippingMethod = "standard",
            Items = [new OrderItem { ProductId = SeededProductId, ProductName = product.Name, UnitPrice = 48m, Quantity = 1 }],
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    private async Task<HttpResponseMessage> Post(string payload, string signature)
    {
        HttpClient client = _factory.CreateClient();
        using StringContent content = new(payload, Encoding.UTF8, "application/json");
        content.Headers.Add("Stripe-Signature", signature);
        return await client.PostAsync("/api/orders/webhook", content);
    }

    [Theory]
    [InlineData("2026-02-25.clover")]   // what the live endpoint sends
    [InlineData("2026-06-24.dahlia")]   // what Stripe.net 52 pins
    public async Task CompletedCheckout_InAnyApiVersion_MarksOrderPaidAndPieceSold(string apiVersion)
    {
        Guid orderId = await SeedPendingOrder();
        string payload = CompletedEvent(orderId, apiVersion);

        HttpResponseMessage response = await Post(payload, Sign(payload, Secret));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using IServiceScope scope = _factory.Services.CreateScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        Order order = await db.Orders.AsNoTracking().FirstAsync(o => o.Id == orderId);
        Product product = await db.Products.AsNoTracking().FirstAsync(p => p.Id == SeededProductId);
        Assert.Equal("Paid", order.Status);
        Assert.Equal("Ann Buyer", order.ShipName);
        Assert.Equal(ProductStatus.Sold, product.Status);
        // Website sales get a sold date like hand-marked ones (missing on the first real order).
        Assert.NotNull(product.SoldAtUtc);
        Assert.InRange(product.SoldAtUtc!.Value, DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(1));
    }

    [Fact]
    public async Task BadSignature_IsRejected_AndChangesNothing()
    {
        Guid orderId = await SeedPendingOrder();
        string payload = CompletedEvent(orderId, "2026-06-24.dahlia");

        HttpResponseMessage response = await Post(payload, Sign(payload, "whsec_wrong"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using IServiceScope scope = _factory.Services.CreateScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        Order order = await db.Orders.AsNoTracking().FirstAsync(o => o.Id == orderId);
        Assert.Equal("Pending", order.Status);
    }
}
