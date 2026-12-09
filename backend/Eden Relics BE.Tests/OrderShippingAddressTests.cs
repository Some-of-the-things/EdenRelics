using System.Text.Json;
using Eden_Relics_BE.Data;
using Eden_Relics_BE.Data.Entities;
using Eden_Relics_BE.Services;
using Microsoft.Extensions.DependencyInjection;
using Stripe;
using Stripe.Checkout;
using static Eden_Relics_BE.Tests.Helpers;

namespace Eden_Relics_BE.Tests;

/// <summary>
/// Where to post an order: the admin orders list carries the shipping name and address, and the
/// name and (as a fallback) the address Stripe Checkout collected are saved onto the order.
/// </summary>
public class OrderShippingAddressTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public OrderShippingAddressTests(ApiFactory factory)
    {
        _factory = factory;
    }

    private static Order NewOrder() => new()
    {
        Status = "Paid",
        Total = 96m,
        ShippingMethod = "standard",
        Items =
        [
            new OrderItem
            {
                ProductId = Guid.Parse("a1b2c3d4-0001-0000-0000-000000000001"),
                ProductName = "Bohemian Maxi Dress",
                UnitPrice = 96m,
                Quantity = 1,
            },
        ],
    };

    private static Session StripeSession(string? name, Address? address, string? customerName = null) => new()
    {
        CollectedInformation = new SessionCollectedInformation
        {
            ShippingDetails = new SessionCollectedInformationShippingDetails { Name = name, Address = address },
        },
        CustomerDetails = new SessionCustomerDetails { Name = customerName },
    };

    private static Address StripeAddress() => new()
    {
        Line1 = "1 Stripe Street",
        Line2 = "Flat 2",
        City = "Leeds",
        State = "West Yorkshire",
        PostalCode = "LS1 1AA",
        Country = "GB",
    };

    [Fact]
    public async Task AdminOrders_IncludeShippingNameAndAddress()
    {
        HttpClient client = _factory.CreateClient();
        var (_, auth) = await RegisterAdmin(client, _factory, "order-address-admin@test.com");

        Guid orderId;
        using (IServiceScope scope = _factory.Services.CreateScope())
        {
            EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
            Order order = NewOrder();
            order.UserId = db.Users.First(u => u.Email == auth.User.Email).Id;
            order.ShipName = "Ann Buyer";
            order.ShipAddressLine1 = "12 High Street";
            order.ShipCity = "York";
            order.ShipPostcode = "YO1 7HH";
            order.ShipCountry = "GB";
            db.Orders.Add(order);
            await db.SaveChangesAsync();
            orderId = order.Id;
        }

        string json = await client.GetStringAsync("/api/orders/admin/all");
        JsonElement row = JsonDocument.Parse(json).RootElement.EnumerateArray()
            .First(o => o.GetProperty("id").GetGuid() == orderId);
        Assert.Equal("Ann Buyer", row.GetProperty("shipName").GetString());
        JsonElement address = row.GetProperty("shippingAddress");
        Assert.Equal("12 High Street", address.GetProperty("addressLine1").GetString());
        Assert.Equal("York", address.GetProperty("city").GetString());
        Assert.Equal("YO1 7HH", address.GetProperty("postcode").GetString());
        Assert.Equal("standard", row.GetProperty("shippingMethod").GetString());
    }

    [Fact]
    public async Task AdminOrders_NoAddress_IsNull()
    {
        HttpClient client = _factory.CreateClient();
        var (_, auth) = await RegisterAdmin(client, _factory, "order-noaddress-admin@test.com");

        Guid orderId;
        using (IServiceScope scope = _factory.Services.CreateScope())
        {
            EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
            Order order = NewOrder();
            order.UserId = db.Users.First(u => u.Email == auth.User.Email).Id;
            db.Orders.Add(order);
            await db.SaveChangesAsync();
            orderId = order.Id;
        }

        string json = await client.GetStringAsync("/api/orders/admin/all");
        JsonElement row = JsonDocument.Parse(json).RootElement.EnumerateArray()
            .First(o => o.GetProperty("id").GetGuid() == orderId);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("shippingAddress").ValueKind);
    }

    [Fact]
    public void ApplyStripeShipping_OrderWithoutAddress_TakesStripesNameAndAddress()
    {
        Order order = NewOrder();
        OrderService.ApplyStripeShipping(order, StripeSession("Ann Buyer", StripeAddress()));

        Assert.Equal("Ann Buyer", order.ShipName);
        Assert.Equal("1 Stripe Street", order.ShipAddressLine1);
        Assert.Equal("Flat 2", order.ShipAddressLine2);
        Assert.Equal("Leeds", order.ShipCity);
        Assert.Equal("West Yorkshire", order.ShipCounty);
        Assert.Equal("LS1 1AA", order.ShipPostcode);
        Assert.Equal("GB", order.ShipCountry);
    }

    [Fact]
    public void ApplyStripeShipping_KeepsTheAddressFromOurCheckoutForm()
    {
        Order order = NewOrder();
        order.ShipAddressLine1 = "12 High Street";
        order.ShipPostcode = "YO1 7HH";

        OrderService.ApplyStripeShipping(order, StripeSession("Ann Buyer", StripeAddress()));

        Assert.Equal("Ann Buyer", order.ShipName);
        Assert.Equal("12 High Street", order.ShipAddressLine1);
        Assert.Equal("YO1 7HH", order.ShipPostcode);
    }

    [Fact]
    public void ApplyStripeShipping_NoShippingDetails_FallsBackToCustomerName()
    {
        Order order = NewOrder();
        OrderService.ApplyStripeShipping(order, new Session { CustomerDetails = new SessionCustomerDetails { Name = "Card Holder" } });

        Assert.Equal("Card Holder", order.ShipName);
        Assert.Null(order.ShipAddressLine1);
    }

    [Fact]
    public void ApplyStripeShipping_NothingFromStripe_LeavesOrderAlone()
    {
        Order order = NewOrder();
        order.ShipAddressLine1 = "12 High Street";

        OrderService.ApplyStripeShipping(order, new Session());

        Assert.Null(order.ShipName);
        Assert.Equal("12 High Street", order.ShipAddressLine1);
    }

    [Fact]
    public void ApplyStripeShipping_TruncatesOverlongValuesToTheColumnSize()
    {
        Order order = NewOrder();
        Address address = StripeAddress();
        address.PostalCode = new string('A', 30);

        OrderService.ApplyStripeShipping(order, StripeSession(new string('N', 250), address));

        Assert.Equal(200, order.ShipName!.Length);
        Assert.Equal(20, order.ShipPostcode!.Length);
    }

    [Fact]
    public void OwnerNotification_ShowsTheRecipientNameAboveTheAddress()
    {
        Order order = NewOrder();
        order.ShipName = "Ann <Buyer>";
        order.ShipAddressLine1 = "12 High Street";

        (_, string html) = EmailService.BuildOwnerSaleNotification(order, "https://example.test");

        Assert.Contains("Ann &lt;Buyer&gt;<br/>12 High Street", html);
    }
}
