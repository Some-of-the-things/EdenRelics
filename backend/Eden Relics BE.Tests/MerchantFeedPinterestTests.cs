using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Eden_Relics_BE.Data;
using Eden_Relics_BE.Data.Entities;
using Eden_Relics_BE.Services;
using Microsoft.Extensions.DependencyInjection;
using static Eden_Relics_BE.Tests.Helpers;

namespace Eden_Relics_BE.Tests;

/// <summary>
/// What the feed needs for Pinterest catalogues and ad grouping: the maker, the right kind of
/// garment, labels to bid by, and JPEG images (Pinterest's ad specs take only JPEG and PNG).
/// </summary>
public class MerchantFeedPinterestTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public MerchantFeedPinterestTests(ApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<Guid> Live(HttpClient admin, string name, decimal price, string era = "1980s", string image = "https://example.com/p.webp")
    {
        HttpResponseMessage response = await admin.PostAsJsonAsync("/api/products", new
        {
            name,
            description = "Test piece",
            price,
            era,
            category = "80s",
            size = "12",
            condition = "good",
            imageUrl = image,
            inStock = true,
            status = "live",
        });
        response.EnsureSuccessStatusCode();
        ProductResponse? created = await response.Content.ReadFromJsonAsync<ProductResponse>(JsonOptions);
        return created!.Id;
    }

    private async Task<string> ItemFor(string title)
    {
        string xml = await (await _factory.CreateClient().GetAsync("/api/merchant-feed.xml")).Content.ReadAsStringAsync();
        Match item = Regex.Match(xml, $@"<item>(?:(?!</item>).)*?{Regex.Escape(title)}.*?</item>", RegexOptions.Singleline);
        Assert.True(item.Success, $"No feed item for {title}");
        return item.Value;
    }

    [Fact]
    public async Task APieceByAMakerWithADesignerPage_CarriesThatBrand()
    {
        HttpClient admin = _factory.CreateClient();
        await RegisterAdmin(admin, _factory, "feed-brand@test.com");
        await Live(admin, "1980s Laura Ashley Brand Test Maxi Dress", 65m);
        await Live(admin, "1970s St Michael Brand Test Tartan Skirt", 30m);
        await Live(admin, "1990s Unknown Maker Brand Test Midi Dress", 20m);

        Assert.Contains("<g:brand>Laura Ashley</g:brand>", await ItemFor("Laura Ashley Brand Test"));
        // The page is "St Michael (Marks & Spencer)"; the label says St Michael.
        Assert.Contains("<g:brand>St Michael</g:brand>", await ItemFor("St Michael Brand Test"));

        string unknown = await ItemFor("Unknown Maker Brand Test");
        Assert.DoesNotContain("<g:brand>", unknown);
        Assert.Contains("<g:custom_label_1>Other makers</g:custom_label_1>", unknown);
    }

    [Fact]
    public async Task EachPieceIsFiledAsTheGarmentItIs()
    {
        HttpClient admin = _factory.CreateClient();
        await RegisterAdmin(admin, _factory, "feed-garment@test.com");
        await Live(admin, "Garment Test Geometric Print Belted Shirt Dress", 58m);
        await Live(admin, "Garment Test Floral Rayon Midi Skirt", 25m);
        await Live(admin, "Garment Test Hand-Knitted Cable Jumper", 26m);
        await Live(admin, "Garment Test Tartan Jacket & Pleated Skirt Set", 40m);
        await Live(admin, "Garment Test River Dove Painting", 45m);

        Assert.Contains("Clothing &gt; Dresses</g:google_product_category>", await ItemFor("Belted Shirt Dress"));
        Assert.Contains("Clothing &gt; Skirts</g:google_product_category>", await ItemFor("Floral Rayon Midi Skirt"));
        Assert.Contains("<g:custom_label_3>Knitwear</g:custom_label_3>", await ItemFor("Cable Jumper"));
        Assert.Contains("Clothing &gt; Suits</g:google_product_category>", await ItemFor("Pleated Skirt Set"));

        string painting = await ItemFor("River Dove Painting");
        Assert.Contains("Decor &gt; Artwork</g:google_product_category>", painting);
        // A painting has no gender, size or apparel colour.
        Assert.DoesNotContain("<g:gender>", painting);
        Assert.Contains("<g:shipping>", painting);
    }

    [Fact]
    public async Task LabelsGroupByEraAndPriceBand()
    {
        HttpClient admin = _factory.CreateClient();
        await RegisterAdmin(admin, _factory, "feed-labels@test.com");
        await Live(admin, "Label Test Cheap Dress", 15m, era: "80s");
        await Live(admin, "Label Test Dear Dress", 75m, era: "late 1960s");

        string cheap = await ItemFor("Label Test Cheap Dress");
        Assert.Contains("<g:custom_label_0>1980s</g:custom_label_0>", cheap);
        Assert.Contains("<g:custom_label_2>Under 25</g:custom_label_2>", cheap);
        Assert.Contains("<g:product_type>Dresses &gt; 1980s</g:product_type>", cheap);

        string dear = await ItemFor("Label Test Dear Dress");
        Assert.Contains("<g:custom_label_0>1960s</g:custom_label_0>", dear);
        Assert.Contains("<g:custom_label_2>50 and over</g:custom_label_2>", dear);
    }

    [Fact]
    public async Task TheFeedUsesTheJpegCopyOnceOneExists()
    {
        HttpClient admin = _factory.CreateClient();
        await RegisterAdmin(admin, _factory, "feed-jpeg@test.com");
        await Live(admin, "Jpeg Test Dress", 40m, image: "https://example.com/jpeg-test-1600.webp");
        await Live(admin, "Jpeg Test Waiting Dress", 40m, image: "https://example.com/jpeg-waiting-1600.webp");

        using (IServiceScope scope = _factory.Services.CreateScope())
        {
            EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
            db.FeedImages.Add(new FeedImage
            {
                SourceUrl = "https://example.com/jpeg-test-1600.webp",
                JpegUrl = "https://example.com/feed/abc.jpg",
            });
            await db.SaveChangesAsync();
        }

        Assert.Contains("<g:image_link>https://example.com/feed/abc.jpg</g:image_link>", await ItemFor("Jpeg Test Dress"));
        // No copy yet: the piece stays in the feed with its original image rather than dropping out.
        Assert.Contains("<g:image_link>https://example.com/jpeg-waiting-1600.webp</g:image_link>", await ItemFor("Jpeg Test Waiting Dress"));
    }

    [Theory]
    [InlineData("St Michael (Marks & Spencer)", "St Michael")]
    [InlineData("Laura Ashley", "Laura Ashley")]
    public void BrandNameDropsTheBracketedNote(string page, string brand)
    {
        Assert.Equal(brand, MerchantFeedService.BrandName(page));
    }

    [Theory]
    [InlineData("1990", null, "1990s")]
    [InlineData("80s", null, "1980s")]
    [InlineData("late 1980s", null, "1980s")]
    [InlineData("", "70s", "1970s")]
    [InlineData(null, null, "Vintage")]
    public void EraIsNormalisedToADecade(string? era, string? category, string expected)
    {
        Assert.Equal(expected, MerchantFeedService.EraOf(era, category));
    }

    [Theory]
    [InlineData("Vintage 90s Miss Dorby Emerald Faux Waistcoat Maxi Dress", "Dresses")]
    [InlineData("1980s/1990s Robert Mackie Chunky Wool Cardigan", "Knitwear")]
    [InlineData("Vintage Stop Sign Pin", "Clothing")]
    [InlineData("1990s Green Tartan Shirt Dress", "Dresses")]
    [InlineData("1970s Floral Blouse", "Tops")]
    public void GarmentComesFromTheName(string name, string garment)
    {
        Assert.Equal(garment, MerchantFeedService.GarmentOf(name).Name);
    }
}
