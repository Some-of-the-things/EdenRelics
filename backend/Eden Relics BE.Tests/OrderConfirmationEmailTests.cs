using Eden_Relics_BE.Data.Entities;
using Eden_Relics_BE.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Eden_Relics_BE.Tests;

/// <summary>The buyer's order confirmation email: Instagram only, no review ask, a reply-to-me line.</summary>
public class OrderConfirmationEmailTests
{
    private static string Html(bool subscriber = false, string productName = "1990s Italian Viscose Utility Shirt Dress with Full Skirt & Wide Belt — Black")
    {
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        EmailService service = new(null!, config, NullLogger<EmailService>.Instance);
        Order order = new()
        {
            Status = "Paid",
            Total = 48m,
            GuestEmail = "buyer@test.com",
            ShippingMethod = "standard",
            Items =
            [
                new OrderItem { ProductId = Guid.NewGuid(), ProductName = productName, UnitPrice = 48m, Quantity = 1 },
            ],
        };
        return service.BuildOrderInvoiceHtml(order, null, subscriber);
    }

    [Fact]
    public void ComeFindUs_ListsInstagramOnly()
    {
        string html = Html();
        Assert.Contains("Follow along on Instagram for new arrivals and a look behind the scenes.", html);
        Assert.Contains("https://www.instagram.com/edenrelics", html);
        Assert.Contains("Tag us when your piece arrives, we'd love to see where it ends up.", html);
        foreach (string gone in new[] { ">Etsy<", ">Depop<", ">Vinted<", ">eBay<", ">Web<", "EdenRelicsNorwich" })
        {
            Assert.DoesNotContain(gone, html);
        }
    }

    [Fact]
    public void ReviewAsk_IsReplacedByReplyLine()
    {
        string html = Html();
        Assert.DoesNotContain("A small favour", html);
        Assert.DoesNotContain("Google", html);
        Assert.DoesNotContain("maps.app.goo.gl", html);
        Assert.Contains("Anything not quite right?", html);
        Assert.Contains("Just reply to this email, it comes straight to me and I'll sort it.", html);
    }

    [Fact]
    public void Copy_UsesCommasNotDashes_AndSpacedBrandName()
    {
        string html = Html();
        Assert.Contains("as much care as we put into finding it, and we hope it brings you real joy to wear.", html);
        Assert.Contains("If in doubt, do reach out, we're always happy to advise.", html);
        Assert.Contains("<div class=\"logo-text\">Eden Relics</div>", html);
        Assert.Contains("<title>Eden Relics | Thank You</title>", html);
    }

    [Fact]
    public void ProductTitle_IsShownInFull_WithAmpersandEscaped()
    {
        string html = Html();
        Assert.Contains("1990s Italian Viscose Utility Shirt Dress with Full Skirt &amp; Wide Belt — Black", html);
        Assert.Contains("£48.00", html);
    }

    [Fact]
    public void MailingListBlock_ShownToNonSubscribers_HiddenFromSubscribers()
    {
        string html = Html();
        Assert.Contains("See new pieces first", html);
        Assert.Contains("/early-access", html);
        Assert.DoesNotContain("15%", html);
        Assert.DoesNotContain("@@MAILING_LIST@@", html);

        string subscriberHtml = Html(subscriber: true);
        Assert.DoesNotContain("See new pieces first", subscriberHtml);
        Assert.DoesNotContain("@@MAILING_LIST@@", subscriberHtml);
    }

    [Fact]
    public void UnusedCss_IsGone()
    {
        string html = Html();
        foreach (string cls in new[] { ".platform-list", ".platform-pill", ".review-panel", ".review-btn", ".review-google-note" })
        {
            Assert.DoesNotContain(cls, html);
        }
    }

    [Fact]
    public void MailingListBlock_StatesTheRealEarlyAccessWindow()
    {
        int hours = (int)Eden_Relics_BE.Controllers.ProductsController.DefaultEarlyAccess.TotalHours;
        Assert.Contains($"you'll see each new drop {hours} hours before it goes anywhere else", Html());
    }
}
