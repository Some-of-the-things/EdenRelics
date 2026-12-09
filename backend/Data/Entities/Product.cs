using System.ComponentModel.DataAnnotations.Schema;

namespace Eden_Relics_BE.Data.Entities;

public enum ProductStatus
{
    Stock = 0,
    Live = 1,
    Sold = 2,

    /// <summary>Written off: the piece will never sell (damaged, lost, spoiled in cleaning,
    /// returned to the supplier). Hidden from the public site exactly like Stock, but unlike
    /// Stock it is no longer inventory you hold, so it drops out of the inventory valuation
    /// in the accounts. Its cost already sits in the ledger as the original Stock purchase,
    /// so writing a piece off books no further transaction.</summary>
    WriteOff = 3,
}

/// <summary>
/// Curation state of a listing, orthogonal to <see cref="ProductStatus"/>. Seller-submitted
/// listings enter as PendingReview (and Status=Stock, so they're already hidden from the public);
/// admin approval flips them to Approved + Status=Live. Platform/house stock is Approved by default
/// (the column default), so nothing about the existing shop changes. Public visibility is still
/// governed by Status==Live — this only drives the moderation queue and audit.
/// </summary>
public enum ProductModerationStatus
{
    Draft = 0,
    PendingReview = 1,
    Approved = 2,
    Rejected = 3,
}

public class Product : BaseEntity
{
    /// <summary>The seller who owns this listing. Every product belongs to exactly one seller;
    /// pre-marketplace stock belongs to the well-known <see cref="HouseSeller"/>.</summary>
    public Guid SellerId { get; set; }
    public Seller Seller { get; set; } = null!;

    public required string Name { get; set; }
    public string Slug { get; set; } = "";
    public string Sku { get; set; } = "";
    public required string Description { get; set; }
    public decimal Price { get; set; }
    public decimal CostPrice { get; set; }
    public DateTime? StockPurchaseDate { get; set; }
    public string? Supplier { get; set; }
    public required string Era { get; set; }
    public required string Category { get; set; }
    public required string Size { get; set; }
    public required string Condition { get; set; }

    /// <summary>Primary fabric/material (e.g. "Viyella", "Rayon"). Optional; links to the
    /// matching vintage-care guide and powers "shop this fabric" cross-links.</summary>
    public string? Material { get; set; }

    public required string ImageUrl { get; set; }
    public List<string> AdditionalImageUrls { get; set; } = [];
    public List<string> VideoUrls { get; set; } = [];
    public ProductStatus Status { get; set; } = ProductStatus.Live;

    /// <summary>Curation state (see <see cref="ProductModerationStatus"/>). Defaults to Approved so
    /// platform/admin-created stock needs no moderation; seller listings set PendingReview.</summary>
    public ProductModerationStatus ModerationStatus { get; set; } = ProductModerationStatus.Approved;

    /// <summary>Admin note attached to a moderation decision (e.g. reason for rejection).</summary>
    public string? ModerationNote { get; set; }

    /// <summary>
    /// True when this product belongs to a curated collection. Collection members
    /// stay publicly visible after they sell (shown as "Sold" on the collection
    /// page and their own detail page) — every other sold product is hidden from
    /// the public. Set by the collection publish flow.
    /// </summary>
    public bool InCollection { get; set; }

    /// <summary>When this product transitioned to Sold. Drives the "sold listings
    /// stay live for ~60 days, then 301-redirect" rule so sold URLs never dead-end.
    /// Set on the Sold transition; cleared if the product is relisted.</summary>
    public DateTime? SoldAtUtc { get; set; }

    /// <summary>When this product last went Live. Pieces are often entered as Stock well before
    /// they're listed, so the shop orders by this (newest first) rather than CreatedAtUtc.
    /// Stamped on every transition into Live, including a relist.</summary>
    public DateTime? WentLiveAtUtc { get; set; }

    public decimal? SalePrice { get; set; }

    /// <summary>
    /// Early access: until this time a Live piece is shown only to newsletter subscribers (via
    /// their emailed link, or signed in with a subscribed account). It is hidden from the shop,
    /// category pages, search, the sitemap and the feeds, and goes public by itself at this time.
    /// Null for an ordinary listing.
    /// </summary>
    public DateTime? EarlyAccessUntilUtc { get; set; }

    /// <summary>Set by an admin to keep this piece for one customer: only they can buy it until <see cref="HeldUntilUtc"/>.</summary>
    public string? HeldForEmail { get; set; }

    /// <summary>When an admin hold for <see cref="HeldForEmail"/> ends.</summary>
    public DateTime? HeldUntilUtc { get; set; }

    /// <summary>True while the piece is Live but still in its subscribers-only window.</summary>
    public bool IsEarlyAccessAt(DateTime utcNow) => Status == ProductStatus.Live && EarlyAccessUntilUtc > utcNow;

    /// <summary>When the current Price was set (for 28-day reduction rule compliance)</summary>
    public DateTime? PriceSetAtUtc { get; set; }

    /// <summary>When the sale price was applied (to enforce max reduction duration)</summary>
    public DateTime? SalePriceSetAtUtc { get; set; }

    public int ViewCount { get; set; }
    public List<ProductListing> Listings { get; set; } = [];

    /// <summary>Locale -> translated name</summary>
    public Dictionary<string, string> NameTranslations { get; set; } = [];

    /// <summary>Locale -> translated description HTML</summary>
    public Dictionary<string, string> DescriptionTranslations { get; set; } = [];

    [NotMapped]
    public bool IsLive => Status == ProductStatus.Live;

    [NotMapped]
    public bool IsStock => Status == ProductStatus.Stock;

    [NotMapped]
    public bool IsSold => Status == ProductStatus.Sold;

    [NotMapped]
    public bool IsWrittenOff => Status == ProductStatus.WriteOff;
}
