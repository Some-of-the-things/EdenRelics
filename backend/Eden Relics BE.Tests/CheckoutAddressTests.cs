using System.Net;
using System.Net.Http.Json;
using Eden_Relics_BE.Data.Entities;
using Eden_Relics_BE.DTOs;
using Eden_Relics_BE.Services;
using Stripe.Checkout;

namespace Eden_Relics_BE.Tests;

/// <summary>
/// Stripe Checkout no longer asks for a delivery address, so our checkout's address (with the
/// recipient's name) is the only one an order gets and must be present.
/// </summary>
public class CheckoutAddressTests : IClassFixture<ApiFactory>
{
    private static readonly Guid SeededProductId = Guid.Parse("a1b2c3d4-0001-0000-0000-000000000001");
    private readonly ApiFactory _factory;

    public CheckoutAddressTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void ValidateShippingAddress_AcceptsACompleteAddress()
    {
        Assert.Null(OrderService.ValidateShippingAddress(new OrderAddressDto("12 High Street", null, "York", null, "YO1 7HH", "GB", "Ann Buyer")));
    }

    [Theory]
    [InlineData(null, "York", "YO1 7HH", "GB")]
    [InlineData("12 High Street", " ", "YO1 7HH", "GB")]
    [InlineData("12 High Street", "York", "", "GB")]
    [InlineData("12 High Street", "York", "YO1 7HH", null)]
    public void ValidateShippingAddress_RejectsMissingParts(string? line1, string? city, string? postcode, string? country)
    {
        Assert.NotNull(OrderService.ValidateShippingAddress(new OrderAddressDto(line1, null, city, null, postcode, country)));
    }

    [Fact]
    public void ValidateShippingAddress_RejectsNoAddress()
    {
        Assert.NotNull(OrderService.ValidateShippingAddress(null));
    }

    [Fact]
    public async Task Checkout_WithoutAnAddress_IsRefused()
    {
        HttpResponseMessage response = await _factory.CreateClient().PostAsJsonAsync("/api/orders", new
        {
            items = new[] { new { productId = SeededProductId, quantity = 1 } },
            guestEmail = "no-address@test.com",
            shippingMethod = "standard",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("delivery address", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public void ApplyStripeShipping_KeepsTheNameTypedOnOurCheckout()
    {
        Order order = new() { ShipName = "Ann Buyer", ShipAddressLine1 = "12 High Street" };
        OrderService.ApplyStripeShipping(order, new Session { CustomerDetails = new SessionCustomerDetails { Name = "A CARDHOLDER" } });

        Assert.Equal("Ann Buyer", order.ShipName);
    }
}
