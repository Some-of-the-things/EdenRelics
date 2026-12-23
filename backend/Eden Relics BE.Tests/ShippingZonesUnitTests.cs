using Eden_Relics_BE.Services;

namespace Eden_Relics_BE.Tests;

public class ShippingZonesUnitTests
{
    [Fact]
    public void GetShippingCost_Standard_IsFree()
    {
        Assert.Equal(0m, ShippingZones.GetShippingCost("standard", null));
    }

    [Fact]
    public void GetShippingCost_Express_Returns695()
    {
        Assert.Equal(6.95m, ShippingZones.GetShippingCost("express", null));
    }

    [Theory]
    [InlineData("GB", true)]
    [InlineData("united kingdom", true)]
    [InlineData(" us ", true)]
    [InlineData("DE", false)]
    [InlineData("France", false)]
    [InlineData("BG", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void DeliversTo_OnlyListedCountries(string? country, bool expected)
    {
        Assert.Equal(expected, ShippingZones.DeliversTo(country));
    }

    [Fact]
    public void NoEuCountryIsListed()
    {
        string[] eu = ["AT", "BE", "BG", "HR", "CY", "CZ", "DK", "EE", "FI", "FR", "DE", "GR", "HU", "IE", "IT", "LV", "LT",
            "LU", "MT", "NL", "PL", "PT", "RO", "SK", "SI", "ES", "SE"];
        Assert.DoesNotContain(ShippingZones.All.SelectMany(z => z.Countries), c => eu.Contains(c.Code));
    }

    [Fact]
    public void GetShippingCost_US_ReturnsNorthAmericaRate()
    {
        Assert.Equal(14.95m, ShippingZones.GetShippingCost("international", "US"));
    }

    [Fact]
    public void GetShippingCost_Australia_ReturnsAustralasiaRate()
    {
        Assert.Equal(16.95m, ShippingZones.GetShippingCost("international", "AU"));
    }

    [Fact]
    public void GetShippingCost_Japan_ReturnsAsiaRate()
    {
        Assert.Equal(14.95m, ShippingZones.GetShippingCost("international", "JP"));
    }

    [Fact]
    public void GetShippingCost_UAE_ReturnsMiddleEastRate()
    {
        Assert.Equal(14.95m, ShippingZones.GetShippingCost("international", "AE"));
    }

    [Fact]
    public void GetShippingCost_SouthAfrica_ReturnsRestOfWorldRate()
    {
        Assert.Equal(18.95m, ShippingZones.GetShippingCost("international", "ZA"));
    }

    [Fact]
    public void GetShippingCost_UnknownCountry_ReturnsFallback()
    {
        Assert.Equal(12.95m, ShippingZones.GetShippingCost("international", "XX"));
    }

    [Fact]
    public void GetShippingCost_NullCountry_ReturnsFallback()
    {
        Assert.Equal(12.95m, ShippingZones.GetShippingCost("international", null));
    }

    [Fact]
    public void GetShippingCost_CaseInsensitive()
    {
        Assert.Equal(16.95m, ShippingZones.GetShippingCost("international", "au"));
        Assert.Equal(14.95m, ShippingZones.GetShippingCost("international", "united states"));
    }

    [Fact]
    public void AllZones_HaveAtLeastOneCountry()
    {
        foreach (var zone in ShippingZones.All)
        {
            Assert.NotEmpty(zone.Countries);
        }
    }

    [Fact]
    public void AllZones_HaveNonNegativePrice()
    {
        // UK standard is intentionally free (£0); every other zone charges a
        // positive rate. A negative price would be the real bug to catch.
        foreach (var zone in ShippingZones.All)
        {
            Assert.True(zone.Price >= 0, $"Zone {zone.Zone} has a negative price");
        }
    }

    [Fact]
    public void AllZones_HaveDeliveryEstimate()
    {
        foreach (var zone in ShippingZones.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(zone.DeliveryEstimate), $"Zone {zone.Zone} has no delivery estimate");
        }
    }
}
