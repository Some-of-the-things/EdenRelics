using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Eden_Relics_BE.Data;
using Eden_Relics_BE.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden_Relics_BE.Tests;

/// <summary>
/// A piece in someone's open checkout is held for them: nobody else can check out with it until
/// their payment page closes, the shop shows it as reserved, and the holder can still retry.
/// </summary>
public class CheckoutHoldTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public CheckoutHoldTests(ApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<Product> NewLiveProduct()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        Product template = await db.Products.AsNoTracking().FirstAsync();
        Product product = new()
        {
            Name = $"Hold test dress {Guid.NewGuid():N}",
            Slug = $"hold-test-{Guid.NewGuid():N}",
            Sku = $"ER-H{Random.Shared.Next(100000, 999999)}",
            Description = "Test",
            Price = 48m,
            Era = template.Era,
            Category = template.Category,
            Size = template.Size,
            Condition = template.Condition,
            ImageUrl = template.ImageUrl,
            Status = ProductStatus.Live,
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }

    private async Task OpenCheckout(Product product, string email, DateTime expiresAtUtc, string status = "Pending")
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        db.Orders.Add(new Order
        {
            Status = status,
            GuestEmail = email,
            Total = product.Price,
            StripeSessionId = "cs_test_hold",
            CheckoutExpiresAtUtc = expiresAtUtc,
            Items = [new OrderItem { ProductId = product.Id, ProductName = product.Name, UnitPrice = product.Price, Quantity = 1 }],
        });
        await db.SaveChangesAsync();
    }

    /// <summary>The checkout's error text, or <see cref="ReachedStripe"/> when it got past every check
    /// (the test host has no Stripe key, so creating the payment page then throws).</summary>
    private async Task<string> Checkout(Product product, string email)
    {
        try
        {
            HttpResponseMessage response = await _factory.CreateClient().PostAsJsonAsync("/api/orders", new
            {
                items = new[] { new { productId = product.Id, quantity = 1 } },
                guestEmail = email,
                shippingMethod = "standard",
                shippingAddress = new { fullName = "Second Buyer", addressLine1 = "1 Road", city = "York", postcode = "YO1 7HH", country = "GB" },
            });
            return await response.Content.ReadAsStringAsync();
        }
        catch (Stripe.StripeException)
        {
            return ReachedStripe;
        }
    }

    private const string ReachedStripe = "REACHED_STRIPE";

    [Fact]
    public async Task AnotherBuyer_CannotCheckOutWithAHeldPiece()
    {
        Product product = await NewLiveProduct();
        await OpenCheckout(product, "first@test.com", DateTime.UtcNow.AddMinutes(20));

        string result = await Checkout(product, "second@test.com");

        Assert.Contains("reserved for another customer", result);
    }

    [Fact]
    public async Task TheBuyerHoldingIt_IsNotBlockedFromRetrying()
    {
        Product product = await NewLiveProduct();
        await OpenCheckout(product, "holder@test.com", DateTime.UtcNow.AddMinutes(20));

        Assert.Equal(ReachedStripe, await Checkout(product, "Holder@Test.com "));
    }

    [Theory]
    [InlineData(-1, "Pending")]  // payment page already closed
    [InlineData(20, "Paid")]     // not an open checkout
    public async Task ExpiredOrFinishedCheckouts_HoldNothing(int minutesLeft, string status)
    {
        Product product = await NewLiveProduct();
        await OpenCheckout(product, "first@test.com", DateTime.UtcNow.AddMinutes(minutesLeft), status);

        Assert.Equal(ReachedStripe, await Checkout(product, "second@test.com"));
    }

    private async Task<Guid> PendingOrderFor(Product product, string email)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
        Order order = new()
        {
            Status = "Pending",
            GuestEmail = email,
            Total = product.Price,
            StripeSessionId = "cs_test_expired",
            CheckoutExpiresAtUtc = DateTime.UtcNow.AddMinutes(-5),
            Items = [new OrderItem { ProductId = product.Id, ProductName = product.Name, UnitPrice = product.Price, Quantity = 1 }],
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    [Fact]
    public async Task AdminHold_KeepsThePieceForTheOriginalBuyerOnly_UntilReleased()
    {
        HttpClient admin = _factory.CreateClient();
        await Helpers.RegisterAdmin(admin, _factory, $"hold-admin-{Guid.NewGuid():N}@test.com");
        Product product = await NewLiveProduct();
        Guid orderId = await PendingOrderFor(product, "original@test.com");

        DateTime wanted = DateTime.UtcNow.AddDays(23);
        HttpResponseMessage held = await admin.PostAsJsonAsync($"/api/orders/admin/{orderId}/hold", new { untilUtc = wanted });
        Assert.Equal(HttpStatusCode.OK, held.StatusCode);
        DateTime until = JsonDocument.Parse(await held.Content.ReadAsStringAsync()).RootElement.GetProperty("heldUntilUtc").GetDateTime().ToUniversalTime();
        Assert.InRange(until, wanted.AddSeconds(-1), wanted.AddSeconds(1));

        Assert.Contains("reserved for another customer", await Checkout(product, "someone-else@test.com"));
        Assert.Equal(ReachedStripe, await Checkout(product, "original@test.com"));

        HttpResponseMessage released = await admin.DeleteAsync($"/api/orders/admin/{orderId}/hold");
        Assert.Equal(HttpStatusCode.OK, released.StatusCode);
        Assert.Equal(ReachedStripe, await Checkout(product, "someone-else@test.com"));
    }

    [Theory]
    [InlineData(-1)]     // in the past
    [InlineData(400)]    // more than a year
    public async Task AdminHold_OutOfRangeEnd_IsRefused(int daysFromNow)
    {
        HttpClient admin = _factory.CreateClient();
        await Helpers.RegisterAdmin(admin, _factory, $"hold-admin-{Guid.NewGuid():N}@test.com");
        Guid orderId = await PendingOrderFor(await NewLiveProduct(), "original@test.com");

        HttpResponseMessage response = await admin.PostAsJsonAsync($"/api/orders/admin/{orderId}/hold", new { untilUtc = DateTime.UtcNow.AddDays(daysFromNow) });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AdminHold_IsAdminOnly()
    {
        Guid orderId = await PendingOrderFor(await NewLiveProduct(), "original@test.com");
        HttpResponseMessage response = await _factory.CreateClient().PostAsJsonAsync($"/api/orders/admin/{orderId}/hold", new { untilUtc = DateTime.UtcNow.AddDays(7) });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Shop_ShowsAHeldPieceAsReserved()
    {
        Product held = await NewLiveProduct();
        Product free = await NewLiveProduct();
        DateTime until = DateTime.UtcNow.AddMinutes(20);
        await OpenCheckout(held, "first@test.com", until);

        JsonElement list = JsonDocument.Parse(await _factory.CreateClient().GetStringAsync("/api/products")).RootElement;
        JsonElement heldRow = list.EnumerateArray().First(p => p.GetProperty("id").GetGuid() == held.Id);
        JsonElement freeRow = list.EnumerateArray().First(p => p.GetProperty("id").GetGuid() == free.Id);
        Assert.Equal(JsonValueKind.String, heldRow.GetProperty("reservedUntilUtc").ValueKind);
        Assert.Equal(JsonValueKind.Null, freeRow.GetProperty("reservedUntilUtc").ValueKind);

        JsonElement detail = JsonDocument.Parse(await _factory.CreateClient().GetStringAsync($"/api/products/{held.Id}")).RootElement;
        Assert.Equal(JsonValueKind.String, detail.GetProperty("reservedUntilUtc").ValueKind);
    }
}
