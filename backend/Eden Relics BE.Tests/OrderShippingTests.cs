using System.Net;
using System.Net.Http.Json;
using static Eden_Relics_BE.Tests.Helpers;

namespace Eden_Relics_BE.Tests;

/// <summary>
/// Tests for zone-based shipping cost calculation in the orders flow.
/// Note: Order creation calls Stripe which is not configured in tests,
/// so we test the shipping rate lookup logic via the shipping API
/// and verify the order controller validates correctly.
/// </summary>
public class OrderShippingTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    private static readonly Guid SeededProductId = Guid.Parse("a1b2c3d4-0001-0000-0000-000000000001");

    public OrderShippingTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("DE", "europe")]
    [InlineData("France", "international")]
    [InlineData("IE", "standard")] // the UK's free method must not get round it
    [InlineData("CH", "europe")]
    [InlineData("", "standard")]
    public async Task Create_ToACountryWeDontDeliverTo_IsRefused(string country, string shippingMethod)
    {
        HttpClient client = _factory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/orders", new
        {
            items = new[] { new { productId = SeededProductId, quantity = 1 } },
            guestEmail = "eu@test.com",
            shippingAddress = new { fullName = "Ann Buyer", addressLine1 = "1 High Street", city = "Town", postcode = "10115", country },
            shippingMethod
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        if (country != "")
        {
            Assert.Contains("deliver to that country", await response.Content.ReadAsStringAsync());
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/shipping/rate?country={country}")).StatusCode);
    }

    [Fact]
    public async Task ShippingRate_MiddleEast_CorrectPrice()
    {
        HttpClient client = _factory.CreateClient();
        string[] meCountries = ["AE", "SA", "QA"];

        foreach (string code in meCountries)
        {
            RateResponse? rate = await client.GetFromJsonAsync<RateResponse>($"/api/shipping/rate?country={code}", JsonOptions);
            Assert.NotNull(rate);
            Assert.Equal(14.95m, rate.Price);
        }
    }

    [Fact]
    public async Task Create_WithNoEmail_AndNoAuth_Returns400()
    {
        HttpClient client = _factory.CreateClient();
        HttpResponseMessage response = await client.PostAsJsonAsync("/api/orders", new
        {
            items = new[] { new { productId = SeededProductId, quantity = 1 } },
            shippingAddress = new { addressLine1 = "1 High Street", city = "Leeds", postcode = "LS1 1AA", country = "GB" },
            shippingMethod = "standard"
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithInvalidProduct_Returns400()
    {
        HttpClient client = _factory.CreateClient();
        HttpResponseMessage response = await client.PostAsJsonAsync("/api/orders", new
        {
            items = new[] { new { productId = Guid.Empty, quantity = 1 } },
            guestEmail = "intl@test.com",
            shippingAddress = new { addressLine1 = "123 Main St", city = "New York", postcode = "10001", country = "US" },
            shippingMethod = "international"
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private record RateResponse(string Zone, string Label, string DeliveryEstimate, decimal Price, string Method);
}
