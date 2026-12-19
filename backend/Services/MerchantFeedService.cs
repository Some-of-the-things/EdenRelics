using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Eden_Relics_BE.Data.Entities;
using Eden_Relics_BE.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Eden_Relics_BE.Services;

/// <summary>
/// Generates a live Google Merchant Center product feed (RSS 2.0 with the
/// http://base.google.com/ns/1.0 namespace) from currently-live products.
/// Served fresh so one-of-one availability never goes stale — a sold piece
/// drops out of the feed on the next fetch rather than being flagged as an
/// availability mismatch.
/// </summary>
public partial class MerchantFeedService(
    IRepository<Product> products,
    IRepository<SubCategory> subCategories,
    IRepository<SubCategoryProduct> categoryOverrides,
    IFeedImageService feedImages) : IMerchantFeedService
{
    private const string BaseUrl = "https://edenrelics.co.uk";

    // One shipping rate per destination country, sourced from ShippingZones so
    // the feed can never advertise a country (or price) checkout won't honour.
    // Deduped by country code, keeping the first (standard) rate — e.g. GB maps
    // to free standard UK shipping, not the £6.95 express rate.
    private static readonly IReadOnlyList<(string Country, decimal Price)> ShippingRates = BuildShippingRates();

    private static List<(string Country, decimal Price)> BuildShippingRates()
    {
        List<(string, decimal)> rates = [];
        HashSet<string> seen = [];
        foreach (ShippingZone zone in ShippingZones.All)
        {
            foreach (ShippingCountry country in zone.Countries)
            {
                if (seen.Add(country.Code))
                {
                    rates.Add((country.Code, zone.Price));
                }
            }
        }
        return rates;
    }

    // Google Shopping requires a real colour word for apparel. Ordered longest-first
    // so multi-word tells ("forest green") win over their single-word substring.
    private static readonly string[] ColourWords =
    [
        "powder blue", "forest green", "navy blue", "off white", "dusky pink",
        "black", "white", "cream", "ivory", "navy", "blue", "teal", "green",
        "olive", "sage", "khaki", "burgundy", "maroon", "crimson", "scarlet",
        "raspberry", "red", "coral", "magenta", "pink", "purple", "aubergine",
        "lilac", "lavender", "plum", "yellow", "mustard", "amber", "ochre",
        "orange", "terracotta", "rust", "brown", "chocolate", "tan", "taupe",
        "beige", "ecru", "camel", "charcoal", "grey", "gray", "gold", "silver",
        "turquoise", "emerald", "jade", "indigo", "peach", "wine",
    ];

    public async Task<string> BuildFeedXmlAsync()
    {
        List<Product> liveProducts = await products.Query()
            .Where(p => p.Status == ProductStatus.Live && (p.EarlyAccessUntilUtc == null || p.EarlyAccessUntilUtc <= DateTime.UtcNow))
            .OrderByDescending(p => p.UpdatedAtUtc)
            .ToListAsync();

        StringBuilder xml = new();
        xml.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        xml.AppendLine("<rss version=\"2.0\" xmlns:g=\"http://base.google.com/ns/1.0\">");
        xml.AppendLine("  <channel>");
        xml.AppendLine("    <title>Eden Relics</title>");
        xml.AppendLine($"    <link>{BaseUrl}</link>");
        xml.AppendLine("    <description>Curated one-of-one vintage dresses.</description>");

        IReadOnlyDictionary<string, string> jpegs = await feedImages.JpegCopiesAsync();
        Dictionary<Guid, string> brands = await BrandsAsync(liveProducts);

        foreach (Product product in liveProducts)
        {
            AppendItem(xml, product, brands.GetValueOrDefault(product.Id), jpegs);
        }

        xml.AppendLine("  </channel>");
        xml.AppendLine("</rss>");
        return xml.ToString();
    }

    /// <summary>
    /// Each piece's maker, from the Designers pages it belongs to: the pages' name keywords, with
    /// the admin's hand-made exceptions applied. Pieces by makers without a page get no brand.
    /// </summary>
    private async Task<Dictionary<Guid, string>> BrandsAsync(List<Product> pieces)
    {
        List<SubCategory> designers = await subCategories.Query()
            .Where(s => s.HubKey == "designers")
            .OrderBy(s => s.DisplayOrder).ThenBy(s => s.Name)
            .ToListAsync();
        if (designers.Count == 0)
        {
            return [];
        }
        HashSet<Guid> designerIds = designers.Select(d => d.Id).ToHashSet();
        List<SubCategoryProduct> overrides = await categoryOverrides.Query()
            .Where(o => designerIds.Contains(o.SubCategoryId))
            .ToListAsync();

        Dictionary<Guid, string> brands = [];
        foreach (Product piece in pieces)
        {
            foreach (SubCategory designer in designers)
            {
                SubCategoryProduct? exception = overrides.FirstOrDefault(o => o.SubCategoryId == designer.Id && o.ProductId == piece.Id);
                bool member = exception?.Included
                    ?? CategoryService.KeywordMatches(piece.Name, designer.IncludeKeywords, designer.ExcludeKeywords);
                if (member)
                {
                    brands[piece.Id] = BrandName(designer.Name);
                    break;
                }
            }
        }
        return brands;
    }

    /// <summary>"St Michael (Marks & Spencer)" → "St Michael": the label as written in the garment.</summary>
    public static string BrandName(string designerPageName)
    {
        int bracket = designerPageName.IndexOf(" (", StringComparison.Ordinal);
        return (bracket > 0 ? designerPageName[..bracket] : designerPageName).Trim();
    }

    private static void AppendItem(StringBuilder xml, Product product, string? brand, IReadOnlyDictionary<string, string> jpegs)
    {
        Garment garment = GarmentOf(product.Name);
        string era = EraOf(product.Era, product.Category);
        string pathSegment = string.IsNullOrEmpty(product.Slug)
            ? product.Id.ToString()
            : Escape(product.Slug);
        string offerId = string.IsNullOrWhiteSpace(product.Sku) ? product.Id.ToString() : product.Sku;
        bool onSale = product is { SalePrice: > 0 } && product.SalePrice < product.Price;

        xml.AppendLine("    <item>");
        xml.AppendLine($"      <g:id>{Escape(offerId)}</g:id>");
        xml.AppendLine($"      <g:title>{Escape(product.Name)}</g:title>");
        xml.AppendLine($"      <g:description><![CDATA[{PlainText(product.Description)}]]></g:description>");
        xml.AppendLine($"      <g:link>{BaseUrl}/product/{pathSegment}</g:link>");
        xml.AppendLine($"      <g:image_link>{Escape(FeedImageUrl(product.ImageUrl, jpegs))}</g:image_link>");

        // Google accepts up to 10 additional images.
        foreach (string extra in product.AdditionalImageUrls.Where(u => !string.IsNullOrWhiteSpace(u)).Take(10))
        {
            xml.AppendLine($"      <g:additional_image_link>{Escape(FeedImageUrl(extra, jpegs))}</g:additional_image_link>");
        }

        xml.AppendLine("      <g:availability>in_stock</g:availability>");
        xml.AppendLine($"      <g:price>{Money(product.Price)}</g:price>");
        if (onSale)
        {
            xml.AppendLine($"      <g:sale_price>{Money(product.SalePrice!.Value)}</g:sale_price>");
        }

        // Every item is genuine vintage, so used condition with no manufacturer
        // barcode. Declaring identifier_exists=no makes brand/GTIN optional.
        xml.AppendLine("      <g:condition>used</g:condition>");
        xml.AppendLine("      <g:identifier_exists>no</g:identifier_exists>");
        if (brand is not null)
        {
            xml.AppendLine($"      <g:brand>{Escape(brand)}</g:brand>");
        }
        xml.AppendLine($"      <g:google_product_category>{Escape(garment.GoogleCategory)}</g:google_product_category>");
        xml.AppendLine($"      <g:product_type>{Escape($"{garment.Name} > {era}")}</g:product_type>");

        // For grouping ads and bids: by era, maker, price band and garment.
        xml.AppendLine($"      <g:custom_label_0>{Escape(era)}</g:custom_label_0>");
        xml.AppendLine($"      <g:custom_label_1>{Escape(brand ?? "Other makers")}</g:custom_label_1>");
        xml.AppendLine($"      <g:custom_label_2>{PriceBand(onSale ? product.SalePrice!.Value : product.Price)}</g:custom_label_2>");
        xml.AppendLine($"      <g:custom_label_3>{Escape(garment.Name)}</g:custom_label_3>");

        // Apparel attributes Google expects for GB Shopping. Not for artwork.
        if (!garment.IsApparel)
        {
            AppendShipping(xml);
            xml.AppendLine("    </item>");
            return;
        }
        xml.AppendLine("      <g:gender>female</g:gender>");
        xml.AppendLine("      <g:age_group>adult</g:age_group>");
        if (!string.IsNullOrWhiteSpace(product.Size))
        {
            xml.AppendLine($"      <g:size>{Escape(product.Size)}</g:size>");
        }

        // color is a required attribute for UK apparel. Use the colour named in
        // the title where we can spot one; otherwise the piece is a print or
        // pattern, for which Multicolour is the accurate value.
        xml.AppendLine($"      <g:color>{Escape(DetectColour(product.Name) ?? "Multicolour")}</g:color>");

        if (!string.IsNullOrWhiteSpace(product.Material))
        {
            xml.AppendLine($"      <g:material>{Escape(product.Material)}</g:material>");
        }

        AppendShipping(xml);
        xml.AppendLine("    </item>");
    }

    private static void AppendShipping(StringBuilder xml)
    {
        foreach ((string country, decimal price) in ShippingRates)
        {
            xml.AppendLine("      <g:shipping>");
            xml.AppendLine($"        <g:country>{country}</g:country>");
            xml.AppendLine($"        <g:price>{Money(price)}</g:price>");
            xml.AppendLine("      </g:shipping>");
        }
    }

    /// <summary>The JPEG copy when one has been made, the original otherwise.</summary>
    private static string FeedImageUrl(string url, IReadOnlyDictionary<string, string> jpegs) =>
        jpegs.TryGetValue(url, out string? jpeg) ? jpeg : url;

    /// <summary>What kind of piece this is, and where it sits in Google's product taxonomy (also used by Pinterest).</summary>
    public record Garment(string Name, string GoogleCategory, bool IsApparel = true);

    private const string Clothing = "Apparel & Accessories > Clothing";

    // Checked in order, first match wins. "Dress" comes first so a shirt dress or a sweater
    // dress is a dress; "set"/"suit" before skirt and jacket so a two-piece isn't half of itself.
    private static readonly (string[] Words, Garment Garment)[] GarmentRules =
    [
        (["dress", "gown", "pinafore"], new Garment("Dresses", $"{Clothing} > Dresses")),
        (["suit", "skirt set", "two-piece", "two piece", "co-ord"],
            new Garment("Suits & sets", $"{Clothing} > Suits")),
        (["skirt"], new Garment("Skirts", $"{Clothing} > Skirts")),
        (["cardigan", "jumper", "sweater", "pullover", "knit"], new Garment("Knitwear", $"{Clothing} > Shirts & Tops")),
        (["coat", "jacket", "blazer", "cape", "gilet", "waistcoat"], new Garment("Outerwear", $"{Clothing} > Outerwear")),
        (["blouse", "shirt", "top", "tunic"], new Garment("Tops", $"{Clothing} > Shirts & Tops")),
        (["trousers", "jeans", "culottes", "shorts"], new Garment("Trousers", $"{Clothing} > Pants")),
        (["jumpsuit", "playsuit", "dungarees"], new Garment("Jumpsuits", $"{Clothing} > One-Pieces")),
        (["painting", "artwork", "art print"], new Garment("Art", "Home & Garden > Decor > Artwork", IsApparel: false)),
    ];

    private static readonly Garment OtherClothing = new("Clothing", Clothing);

    /// <summary>Works out the garment from words in the piece's name.</summary>
    public static Garment GarmentOf(string name)
    {
        string lower = name.ToLowerInvariant();
        foreach ((string[] words, Garment garment) in GarmentRules)
        {
            if (words.Any(w => WordPattern(w).IsMatch(lower)))
            {
                return garment;
            }
        }
        return OtherClothing;
    }

    // Whole words with plural endings, so "top" doesn't match "stop" but "dresses" and
    // "skirts" count; "knitted" counts as knitwear.
    private static Regex WordPattern(string word) =>
        new($@"(?<![a-z]){Regex.Escape(word)}(?:s|es|ted|wear)?(?![a-z])", RegexOptions.CultureInvariant);

    /// <summary>"80s", "1980", "late 1980s" → "1980s"; falls back to the shop category ("80s") when Era is blank.</summary>
    public static string EraOf(string? era, string? category)
    {
        foreach (string? text in new[] { era, category })
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }
            Match full = FullDecadePattern().Match(text);
            if (full.Success)
            {
                return full.Groups[1].Value + "0s";
            }
            Match shortDecade = ShortDecadePattern().Match(text);
            if (shortDecade.Success)
            {
                // "60s" to "90s" are the 1900s; "00s" and "10s" are the 2000s.
                string digit = shortDecade.Groups[1].Value;
                return (digit is "0" or "1" ? "20" : "19") + digit + "0s";
            }
        }
        return "Vintage";
    }

    /// <summary>Price bands for bidding: cheap pieces can't carry the same cost per click as dear ones.</summary>
    public static string PriceBand(decimal price) => price switch
    {
        < 25m => "Under 25",
        < 50m => "25 to 49",
        _ => "50 and over",
    };

    /// <summary>Picks the first recognisable colour word from the product name, or null.</summary>
    private static string? DetectColour(string name)
    {
        string lower = name.ToLowerInvariant();
        foreach (string colour in ColourWords)
        {
            if (lower.Contains(colour, StringComparison.Ordinal))
            {
                return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(colour);
            }
        }
        return null;
    }

    private static string Money(decimal amount) =>
        amount.ToString("0.00", CultureInfo.InvariantCulture) + " GBP";

    /// <summary>Strips HTML tags/entities from a description down to feed-safe plain text.</summary>
    private static string PlainText(string html)
    {
        string withBreaks = html.Replace("<br>", " ").Replace("<br/>", " ").Replace("<br />", " ");
        string stripped = TagPattern().Replace(withBreaks, string.Empty);
        string decoded = System.Net.WebUtility.HtmlDecode(stripped);
        string collapsed = WhitespacePattern().Replace(decoded, " ").Trim();
        // CDATA can't contain the literal terminator.
        return collapsed.Replace("]]>", "]] >");
    }

    private static string Escape(string value) =>
        value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    [GeneratedRegex(@"(19\d|20\d)\d")]
    private static partial Regex FullDecadePattern();

    [GeneratedRegex(@"(?<!\d)(\d)0'?s")]
    private static partial Regex ShortDecadePattern();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
