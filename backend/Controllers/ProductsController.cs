using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Anthropic.SDK;
using Anthropic.SDK.Common;
using Anthropic.SDK.Constants;
using Anthropic.SDK.Messaging;
using Eden_Relics_BE.Data.Entities;
using Eden_Relics_BE.DTOs;
using Eden_Relics_BE.Repositories;
using Eden_Relics_BE.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Eden_Relics_BE.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ProductsController : ControllerBase
{
    private readonly IRepository<Product> _repository;
    private readonly IRepository<Favourite> _favouriteRepository;
    private readonly IRepository<ProductView> _viewRepository;
    private readonly IRepository<Transaction> _transactionRepository;
    private readonly IWebHostEnvironment _env;
    private readonly ImageStorageService _storage;
    private readonly GeoIpService _geoIp;
    private readonly IConfiguration _config;
    private readonly ISalesLedgerService _salesLedger;
    private readonly ILogger<ProductsController> _logger;

    private readonly CartInterestService _cartInterest;
    private readonly IEarlyAccessService _earlyAccess;
    private bool? _hasEarlyAccess;

    /// <summary>Default early-access window when the admin doesn't pick a release time.</summary>
    public static readonly TimeSpan DefaultEarlyAccess = TimeSpan.FromHours(24);

    /// <summary>Sanity ceiling on one bulk sale-price request — well above the whole catalogue.</summary>
    private const int MaxBulkSaleProducts = 500;

    private readonly ICheckoutHoldService _holds;

    public ProductsController(
        IRepository<Product> repository,
        IRepository<Favourite> favouriteRepository,
        IRepository<ProductView> viewRepository,
        IRepository<Transaction> transactionRepository,
        IWebHostEnvironment env,
        ImageStorageService storage,
        GeoIpService geoIp,
        CartInterestService cartInterest,
        IConfiguration config,
        ISalesLedgerService salesLedger,
        IEarlyAccessService earlyAccess,
        ICheckoutHoldService holds,
        ILogger<ProductsController> logger)
    {
        _holds = holds;
        _earlyAccess = earlyAccess;
        _repository = repository;
        _favouriteRepository = favouriteRepository;
        _viewRepository = viewRepository;
        _transactionRepository = transactionRepository;
        _env = env;
        _storage = storage;
        _geoIp = geoIp;
        _cartInterest = cartInterest;
        _config = config;
        _salesLedger = salesLedger;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult> GetAll([FromQuery] string? locale = null)
    {
        IEnumerable<Product> products = await _repository.GetAllAsync();
        if (User.IsInRole("Admin"))
        {
            return Ok(products.Select(ToAdminDto));
        }
        // Public listing is Live-only, except sold pieces that belong to a curated
        // collection — those stay visible so the collection page (and homepage
        // strip) can show them marked "Sold". Normal browsing filters to Live
        // on the client, so these don't leak into the shop/designer lists.
        // Early-access pieces are left out unless the visitor is a subscriber (link token or
        // signed-in subscribed account).
        DateTime now = DateTime.UtcNow;
        List<Product> visible = products
            .Where(p => p.Status == ProductStatus.Live || (p.Status == ProductStatus.Sold && p.InCollection))
            .ToList();
        if (visible.Any(p => p.IsEarlyAccessAt(now)) && !await HasEarlyAccessAsync())
        {
            visible = visible.Where(p => !p.IsEarlyAccessAt(now)).ToList();
        }
        Dictionary<Guid, DateTime> holds = await _holds.ActiveHoldsAsync();
        return Ok(visible.Select(p => ToDto(p, locale, holds)));
    }

    /// <summary>
    /// The pieces currently in early access, for the subscribers' page. Says whether this visitor
    /// has access; without it the list is empty, so nothing leaks.
    /// </summary>
    [HttpGet("early-access")]
    public async Task<ActionResult<EarlyAccessListDto>> GetEarlyAccess([FromQuery] string? locale = null)
    {
        bool access = await HasEarlyAccessAsync();
        if (!access)
        {
            return Ok(new EarlyAccessListDto(false, []));
        }
        DateTime now = DateTime.UtcNow;
        List<Product> pieces = await _repository.Query()
            .Where(p => p.Status == ProductStatus.Live && p.EarlyAccessUntilUtc > now)
            .OrderBy(p => p.EarlyAccessUntilUtc)
            .ToListAsync();
        Dictionary<Guid, DateTime> holds = await _holds.ActiveHoldsAsync();
        return Ok(new EarlyAccessListDto(true, pieces.Select(p => ToDto(p, locale, holds)).ToList()));
    }

    private async Task<bool> HasEarlyAccessAsync()
    {
        _hasEarlyAccess ??= await _earlyAccess.HasAccessAsync(User, Request.Headers[EarlyAccessService.HeaderName].FirstOrDefault());
        return _hasEarlyAccess.Value;
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult> GetById(Guid id, [FromQuery] string? locale = null)
    {
        Product? product = await _repository.GetByIdAsync(id);
        if (product is null)
        {
            return NotFound();
        }
        if (User.IsInRole("Admin"))
        {
            return Ok(ToAdminDto(product));
        }
        if (!await IsVisibleToCurrentUserAsync(product))
        {
            return NotFound();
        }
        return Ok(ToDto(product, locale, await _holds.ActiveHoldsAsync()));
    }

    [HttpGet("by-slug/{slug}")]
    public async Task<ActionResult> GetBySlug(string slug, [FromQuery] string? locale = null)
    {
        IEnumerable<Product> matches = await _repository.FindAsync(p => p.Slug == slug);
        Product? product = matches.FirstOrDefault();
        if (product is null)
        {
            return NotFound();
        }
        if (User.IsInRole("Admin"))
        {
            return Ok(ToAdminDto(product));
        }
        if (!await IsVisibleToCurrentUserAsync(product))
        {
            return NotFound();
        }
        return Ok(ToDto(product, locale, await _holds.ActiveHoldsAsync()));
    }

    /// <summary>Days a sold product's page stays live before the edge layer 301s it away.</summary>
    private const int SoldGraceDays = 60;

    /// <summary>
    /// Resolves a product slug for the edge redirect layer (frontend server.ts) so sold
    /// or removed product URLs 301 to a relevant page instead of dead-ending. Public and
    /// unauthenticated — crawlers and SSR call it. Returns one of:
    ///   <c>render</c>   serve the page normally (live, or sold within the grace window);
    ///   <c>redirect</c>  301 away (sold beyond the window, or soft-deleted) — includes
    ///                    Name/Era so the caller maps to a designer hub or decade page;
    ///   <c>gone</c>      no such product — caller falls back to its legacy map or a 404.
    /// </summary>
    [HttpGet("resolve/{slug}")]
    public async Task<ActionResult<ProductResolveDto>> Resolve(string slug)
    {
        IEnumerable<Product> matches = await _repository.FindAsync(p => p.Slug == slug, includeDeleted: true);
        Product? product = matches.FirstOrDefault();
        if (product is null)
        {
            return Ok(new ProductResolveDto { Action = "gone" });
        }
        if (product.IsDeleted)
        {
            return Ok(new ProductResolveDto { Action = "redirect", Name = product.Name, Era = product.Era });
        }
        if (product.Status == ProductStatus.WriteOff)
        {
            // A written-off piece is never coming back, and its URL may well be indexed from
            // when it was live, so send it on rather than rendering a page the product
            // endpoint will refuse to serve anyway.
            return Ok(new ProductResolveDto { Action = "redirect", Name = product.Name, Era = product.Era });
        }
        // Sold pieces in a curated collection keep their page for good: the collection page still
        // shows them, marked Sold, and links to it.
        if (product.Status == ProductStatus.Sold && !product.InCollection)
        {
            DateTime soldAt = product.SoldAtUtc ?? product.UpdatedAtUtc;
            if (soldAt <= DateTime.UtcNow.AddDays(-SoldGraceDays))
            {
                return Ok(new ProductResolveDto { Action = "redirect", Name = product.Name, Era = product.Era });
            }
        }
        return Ok(new ProductResolveDto { Action = "render" });
    }

    /// Sold products are hidden from the public, except: (a) sold pieces in a curated
    /// collection stay public (shown as "Sold" on their detail page), and (b) the user
    /// who favourited a sold piece can still see it — so their favourites list and any
    /// bookmarked URLs continue to render.
    private async Task<bool> IsVisibleToCurrentUserAsync(Product product)
    {
        if (product.Status == ProductStatus.Live)
        {
            return !product.IsEarlyAccessAt(DateTime.UtcNow) || await HasEarlyAccessAsync();
        }
        if (product.Status != ProductStatus.Sold)
        {
            return false;
        }
        if (product.InCollection)
        {
            return true;
        }
        // Sold pieces stay viewable on their own detail page for a grace window so the
        // URL doesn't dead-end the moment a piece sells; the edge redirect layer 301s
        // them away once the window passes.
        DateTime soldAt = product.SoldAtUtc ?? product.UpdatedAtUtc;
        if (soldAt > DateTime.UtcNow.AddDays(-SoldGraceDays))
        {
            return true;
        }
        string? userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdStr, out Guid userId))
        {
            return false;
        }
        IEnumerable<Favourite> favs = await _favouriteRepository.FindAsync(
            f => f.UserId == userId && f.ProductId == product.Id);
        return favs.Any();
    }

    [HttpGet("category/{category}")]
    public async Task<ActionResult> GetByCategory(string category, [FromQuery] string? locale = null)
    {
        IEnumerable<Product> products = await _repository.FindAsync(p => p.Category == category);
        if (User.IsInRole("Admin"))
        {
            return Ok(products.Select(ToAdminDto));
        }
        DateTime now = DateTime.UtcNow;
        Dictionary<Guid, DateTime> holds = await _holds.ActiveHoldsAsync();
        return Ok(products.Where(p => p.Status == ProductStatus.Live && !p.IsEarlyAccessAt(now)).Select(p => ToDto(p, locale, holds)));
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ProductDto>> Create(CreateProductDto dto)
    {
        if (dto.AdditionalImageUrls is { Count: > 10 })
        {
            return BadRequest(new { error = "A product can have at most 10 additional images." });
        }

        // Must include soft-deleted rows: Products.Sku / Products.Slug have
        // partial unique indexes that don't filter on IsDeleted, so a deleted
        // row still blocks a new insert with the same SKU or slug.
        IEnumerable<Product> existing = await _repository.GetAllAsync(includeDeleted: true);
        List<Product> existingList = existing.ToList();

        string baseSlug = SlugHelper.Generate(dto.Name);
        string uniqueSlug = string.IsNullOrEmpty(baseSlug)
            ? ""
            : SlugHelper.MakeUnique(baseSlug, existingList.Select(p => p.Slug));

        string sku;
        if (!string.IsNullOrWhiteSpace(dto.Sku))
        {
            string? validationError = SkuGenerator.Validate(dto.Sku);
            if (validationError is not null)
            {
                return BadRequest(new { error = validationError });
            }
            sku = dto.Sku.Trim();
            if (existingList.Any(p => string.Equals(p.Sku, sku, StringComparison.OrdinalIgnoreCase)))
            {
                return BadRequest(new { error = $"SKU '{sku}' is already in use." });
            }
        }
        else
        {
            sku = SkuGenerator.Next(existingList.Select(p => p.Sku));
        }

        ProductStatus status = dto.Status ?? (dto.InStock ? ProductStatus.Live : ProductStatus.Sold);
        if (status == ProductStatus.Sold && IsFutureDay(dto.SoldAtUtc))
        {
            return BadRequest(new { error = FutureSaleDateMessage });
        }

        Product product = new()
        {
            // Admin-created stock belongs to Eden Relics' own house seller. Seller self-serve
            // listing creation (attributed to the creating seller) arrives in a later phase.
            SellerId = HouseSeller.Id,
            Name = dto.Name,
            Slug = uniqueSlug,
            Sku = sku,
            Description = dto.Description,
            Price = dto.Price,
            CostPrice = dto.CostPrice,
            StockPurchaseDate = NormaliseToUtc(dto.StockPurchaseDate),
            Supplier = dto.Supplier,
            Era = dto.Era,
            Category = dto.Category,
            Size = dto.Size,
            Condition = dto.Condition,
            Material = string.IsNullOrWhiteSpace(dto.Material) ? null : dto.Material.Trim(),
            ImageUrl = dto.ImageUrl,
            AdditionalImageUrls = dto.AdditionalImageUrls ?? [],
            VideoUrls = dto.VideoUrls ?? [],
            Status = status,
            WentLiveAtUtc = status == ProductStatus.Live ? DateTime.UtcNow : null,
            SoldAtUtc = status == ProductStatus.Sold ? ResolveSoldAt(null, dto.SoldAtUtc) ?? DateTime.UtcNow : null,
            SalePrice = dto.SalePrice,
            PriceSetAtUtc = dto.BackdatePriceDays.HasValue
                ? DateTime.UtcNow.AddDays(-dto.BackdatePriceDays.Value)
                : DateTime.UtcNow,
            SalePriceSetAtUtc = dto.SalePrice.HasValue ? DateTime.UtcNow : null
        };
        if (dto.EarlyAccess)
        {
            string? earlyError = ApplyEarlyAccess(product, true, dto.EarlyAccessUntilUtc);
            if (earlyError is not null)
            {
                return BadRequest(new { error = earlyError });
            }
        }

        bool autoGenerated = string.IsNullOrWhiteSpace(dto.Sku);
        try
        {
            await _repository.AddAsync(product);
        }
        catch (DbUpdateException) when (autoGenerated)
        {
            // Race on auto-generated SKU: refetch and retry once with a new number.
            IEnumerable<Product> refetched = await _repository.GetAllAsync(includeDeleted: true);
            product.Sku = SkuGenerator.Next(refetched.Select(p => p.Sku));
            await _repository.AddAsync(product);
        }

        // Mirror the stock purchase into the finance ledger when we know the cost and date.
        // Failure here must not block product creation — log and move on.
        if (product.CostPrice > 0 && product.StockPurchaseDate.HasValue)
        {
            try
            {
                await _transactionRepository.AddAsync(new Transaction
                {
                    Date = product.StockPurchaseDate.Value,
                    Description = $"Stock: {product.Name}",
                    Amount = -product.CostPrice,
                    Category = TransactionCategories.Stock,
                    Platform = product.Supplier,
                    Reference = product.Id.ToString(),
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to create stock-purchase transaction for product {ProductId}", product.Id);
            }
        }

        TranslationBackgroundService.EnqueueProduct(product.Id);

        return CreatedAtAction(nameof(GetById), new { id = product.Id }, ToAdminDto(product));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ProductDto>> Update(Guid id, UpdateProductDto dto)
    {
        Product? product = await _repository.GetByIdAsync(id);
        if (product is null)
        {
            return NotFound();
        }

        ProductStatus previousStatus = product.Status;

        if (dto.Name is not null) { product.Name = dto.Name; }
        if (dto.Slug is not null)
        {
            string normalized = SlugHelper.Generate(dto.Slug);
            if (!string.IsNullOrEmpty(normalized) && normalized != product.Slug)
            {
                IEnumerable<Product> others = await _repository.FindAsync(p => p.Id != id);
                product.Slug = SlugHelper.MakeUnique(normalized, others.Select(p => p.Slug));
            }
        }
        if (dto.Sku is not null)
        {
            string? validationError = SkuGenerator.Validate(dto.Sku);
            if (validationError is not null)
            {
                return BadRequest(new { error = validationError });
            }
            string trimmedSku = dto.Sku.Trim();
            if (!string.Equals(trimmedSku, product.Sku, StringComparison.OrdinalIgnoreCase))
            {
                IEnumerable<Product> others = await _repository.FindAsync(p => p.Id != id);
                if (others.Any(p => string.Equals(p.Sku, trimmedSku, StringComparison.OrdinalIgnoreCase)))
                {
                    return BadRequest(new { error = $"SKU '{trimmedSku}' is already in use." });
                }
                product.Sku = trimmedSku;
            }
        }
        if (dto.Description is not null) { product.Description = dto.Description; }
        // Captured before the edits below, so we can tell whether the amount a recorded sale was
        // based on has actually moved.
        decimal previousPrice = product.Price;
        decimal? previousSalePrice = product.SalePrice;

        if (dto.Price.HasValue && dto.Price.Value != product.Price)
        {
            product.Price = dto.Price.Value;
            product.PriceSetAtUtc = DateTime.UtcNow;
        }
        if (dto.CostPrice.HasValue) { product.CostPrice = dto.CostPrice.Value; }
        if (dto.StockPurchaseDate.HasValue) { product.StockPurchaseDate = NormaliseToUtc(dto.StockPurchaseDate); }
        if (dto.Supplier is not null) { product.Supplier = dto.Supplier; }
        if (dto.Material is not null) { product.Material = string.IsNullOrWhiteSpace(dto.Material) ? null : dto.Material.Trim(); }
        if (dto.Era is not null) { product.Era = dto.Era; }
        if (dto.Category is not null) { product.Category = dto.Category; }
        if (dto.Size is not null) { product.Size = dto.Size; }
        if (dto.Condition is not null) { product.Condition = dto.Condition; }
        if (dto.ImageUrl is not null) { product.ImageUrl = dto.ImageUrl; }
        if (dto.AdditionalImageUrls is not null)
        {
            if (dto.AdditionalImageUrls.Count > 10)
            {
                return BadRequest(new { error = "A product can have at most 10 additional images." });
            }
            product.AdditionalImageUrls = dto.AdditionalImageUrls;
        }
        if (dto.VideoUrls is not null) { product.VideoUrls = dto.VideoUrls; }
        if (dto.Status.HasValue)
        {
            product.Status = dto.Status.Value;
        }
        else if (dto.InStock.HasValue)
        {
            // Backward-compat: callers that still send only InStock can flip between Live and Sold,
            // but cannot put a product into Stock without sending Status.
            product.Status = dto.InStock.Value ? ProductStatus.Live : ProductStatus.Sold;
        }
        // The sold date drives the 60-day "stay live then redirect" rule and dates the sale in
        // Finance. It is the day the admin gave, or now if they gave none, and is cleared if the
        // piece is relisted.
        DateTime? previousSoldAt = product.SoldAtUtc;
        if (product.Status == ProductStatus.Sold)
        {
            if (IsFutureDay(dto.SoldAtUtc))
            {
                return BadRequest(new { error = FutureSaleDateMessage });
            }
            if (previousStatus != ProductStatus.Sold)
            {
                product.SoldAtUtc = ResolveSoldAt(null, dto.SoldAtUtc) ?? DateTime.UtcNow;
            }
            else
            {
                product.SoldAtUtc = ResolveSoldAt(product.SoldAtUtc, dto.SoldAtUtc);
            }
        }
        else
        {
            product.SoldAtUtc = null;
        }
        // Stamp the go-live date so a piece that sat as Stock jumps to the top of the shop.
        if (product.Status == ProductStatus.Live && previousStatus != ProductStatus.Live)
        {
            product.WentLiveAtUtc = DateTime.UtcNow;
        }
        if (dto.EarlyAccess.HasValue)
        {
            string? earlyError = ApplyEarlyAccess(product, dto.EarlyAccess.Value, dto.EarlyAccessUntilUtc);
            if (earlyError is not null)
            {
                return BadRequest(new { error = earlyError });
            }
        }
        bool shouldNotifySale = false;
        if (dto.SalePrice.HasValue)
        {
            decimal? oldSalePrice = product.SalePrice;
            decimal? newSalePrice = dto.SalePrice.Value == 0 ? null : dto.SalePrice.Value;
            product.SalePrice = newSalePrice;
            if (newSalePrice.HasValue && oldSalePrice != newSalePrice)
            {
                product.SalePriceSetAtUtc = DateTime.UtcNow;
            }
            else if (!newSalePrice.HasValue)
            {
                product.SalePriceSetAtUtc = null;
            }
            shouldNotifySale = product.SalePrice.HasValue && oldSalePrice != product.SalePrice;
        }

        await _repository.UpdateAsync(product);

        // An admin just flipped this product to Sold (and it was not already Sold), so the sale
        // becomes money in the ledger. Shared with the marketplace "Mark sold on..." route via
        // ISalesLedgerService, because keeping this inline is how that route ended up recording
        // no income at all. Platform is null here: a status-dropdown edit does not say where it
        // sold, and the admin can fill it in on the transaction afterwards.
        if (product.Status == ProductStatus.Sold && previousStatus != ProductStatus.Sold)
        {
            await _salesLedger.RecordSaleAsync(product, platform: null);
        }
        else if (previousStatus == ProductStatus.Sold && product.Status != ProductStatus.Sold)
        {
            // Relisted, back to stock or written off: it didn't sell after all, so the income goes.
            await _salesLedger.RemoveSaleAsync(product);
        }
        else
        {
            if (product.SoldAtUtc != previousSoldAt)
            {
                await _salesLedger.SyncSaleDateAsync(product);
            }
            // The price changed on a piece whose sale is already in the ledger. Forgetting the
            // sale price until after marking it sold left the ledger holding the list price for
            // good: nothing re-read it, and backfill skips anything that already has a sale row.
            if (product.Price != previousPrice || product.SalePrice != previousSalePrice)
            {
                await _salesLedger.SyncSaleAmountAsync(product);
            }
        }

        if (dto.Name is not null || dto.Description is not null)
        {
            TranslationBackgroundService.EnqueueProduct(product.Id);
        }

        // Handed to a background service with its own DI scope. Doing it inline as
        // fire-and-forget lost the emails: the request scope (and its DbContext) is gone
        // by the time the favourites query completes.
        if (shouldNotifySale)
        {
            SaleNotificationBackgroundService.Enqueue(product.Id);
        }

        return Ok(ToAdminDto(product));
    }

    /// <summary>
    /// Applies one percentage discount across a hand-picked set of products. Each product's
    /// SalePrice is derived from its own Price (never from an existing SalePrice, so repeat
    /// runs don't compound), and Price/PriceSetAtUtc are left untouched so the 28-day
    /// reduction-rule history stays intact.
    /// </summary>
    [HttpPost("bulk-sale")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<BulkSaleResultDto>> BulkSetSalePrice(BulkSalePriceDto dto)
    {
        if (dto.ProductIds is null || dto.ProductIds.Count == 0)
        {
            return BadRequest(new { error = "Select at least one product." });
        }
        if (dto.ProductIds.Count > MaxBulkSaleProducts)
        {
            return BadRequest(new { error = $"Bulk sale is limited to {MaxBulkSaleProducts} products at a time." });
        }
        // Upper bound guards the fat-finger case (typing 90 meaning "90% of", or 200).
        // A 0% "discount" is a no-op, not a way to clear a sale — use bulk-sale/clear.
        if (dto.DiscountPercent <= 0 || dto.DiscountPercent > 90)
        {
            return BadRequest(new { error = "Discount must be between 1% and 90%." });
        }

        List<Guid> ids = dto.ProductIds.Distinct().ToList();
        List<Product> selected = (await _repository.FindAsync(p => ids.Contains(p.Id))).ToList();

        List<Product> changed = [];
        int skipped = 0;
        foreach (Product product in selected)
        {
            decimal? newSalePrice = DiscountedPrice(product.Price, dto.DiscountPercent);
            if (newSalePrice is null)
            {
                skipped++;
                continue;
            }
            if (product.SalePrice == newSalePrice)
            {
                // Already at this price — leave SalePriceSetAtUtc alone so re-running the
                // same sale doesn't restart the "on sale since" clock.
                continue;
            }
            product.SalePrice = newSalePrice;
            product.SalePriceSetAtUtc = DateTime.UtcNow;
            changed.Add(product);
        }

        // Every product here came out of the same request-scoped DbContext, so one save
        // commits the whole batch in a single transaction.
        if (changed.Count > 0)
        {
            await _repository.UpdateAsync(changed[0]);
        }

        int notified = 0;
        if (dto.NotifyFavourites)
        {
            // Queued for the background service, same as the single-product edit path.
            foreach (Product product in changed)
            {
                SaleNotificationBackgroundService.Enqueue(product.Id);
                notified++;
            }
        }

        _logger.LogInformation(
            "Bulk sale: {Percent}% off applied to {Updated} of {Selected} products (skipped {Skipped}, notify={Notify})",
            dto.DiscountPercent, changed.Count, selected.Count, skipped, dto.NotifyFavourites);

        skipped += ids.Count - selected.Count;
        return Ok(new BulkSaleResultDto(
            changed.Count,
            skipped,
            notified,
            selected.Select(ToAdminDto).ToList()));
    }

    /// <summary>Ends a sale on a hand-picked set of products, restoring the full price.</summary>
    [HttpPost("bulk-sale/clear")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<BulkSaleResultDto>> BulkClearSalePrice(BulkClearSaleDto dto)
    {
        if (dto.ProductIds is null || dto.ProductIds.Count == 0)
        {
            return BadRequest(new { error = "Select at least one product." });
        }
        if (dto.ProductIds.Count > MaxBulkSaleProducts)
        {
            return BadRequest(new { error = $"Bulk sale is limited to {MaxBulkSaleProducts} products at a time." });
        }

        List<Guid> ids = dto.ProductIds.Distinct().ToList();
        List<Product> selected = (await _repository.FindAsync(p => ids.Contains(p.Id))).ToList();

        List<Product> changed = [];
        foreach (Product product in selected)
        {
            if (!product.SalePrice.HasValue)
            {
                continue;
            }
            product.SalePrice = null;
            product.SalePriceSetAtUtc = null;
            changed.Add(product);
        }

        if (changed.Count > 0)
        {
            await _repository.UpdateAsync(changed[0]);
        }

        _logger.LogInformation("Bulk sale cleared on {Updated} of {Selected} products", changed.Count, selected.Count);

        return Ok(new BulkSaleResultDto(
            changed.Count,
            selected.Count - changed.Count,
            0,
            selected.Select(ToAdminDto).ToList()));
    }

    /// <summary>
    /// The sale price for a percentage off, rounded to the nearest penny, or null when the
    /// product can't sensibly go on sale (no price, or rounding leaves it at/above full price).
    /// </summary>
    private static decimal? DiscountedPrice(decimal price, decimal discountPercent)
    {
        if (price <= 0)
        {
            return null;
        }
        decimal sale = Math.Round(price * (100 - discountPercent) / 100, 2, MidpointRounding.AwayFromZero);
        if (sale <= 0 || sale >= price)
        {
            return null;
        }
        return sale;
    }

    [HttpPost("upload-image")]
    [Authorize(Roles = "Admin")]
    [RequestSizeLimit(long.MaxValue)]
    public async Task<ActionResult<object>> UploadImage([FromForm] IFormFile file)
    {
        string[] allowedExtensions = [".jpg", ".jpeg", ".png", ".webp", ".gif"];
        string extension = Path.GetExtension(file.FileName).ToLowerInvariant();

        if (!allowedExtensions.Contains(extension))
        {
            return BadRequest(new { error = "Only image files (jpg, png, webp, gif) are allowed." });
        }

        if (file.Length > UploadLimits.MaxUploadBytes)
        {
            return BadRequest(new { error = $"File size must be under {UploadLimits.MaxUploadDisplay}." });
        }

        try
        {
            string imageUrl = await ImageUploadHelper.ProcessAndUploadAsync(
                file.OpenReadStream(), _storage, _env, Request, "products",
                ImageUploadHelper.DefaultVariantWidths, quality: 75);
            return Ok(new { imageUrl });
        }
        catch (SixLabors.ImageSharp.UnknownImageFormatException)
        {
            return BadRequest(new { error = "That file isn't a JPG, PNG, WebP or GIF photo, whatever its name says." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload product image (file: {FileName}, size: {Size})", file.FileName, file.Length);
            return StatusCode(500, new { error = "Image upload failed. Please try again." });
        }
    }

    [HttpPost("upload-video")]
    [Authorize(Roles = "Admin")]
    [RequestSizeLimit(long.MaxValue)]
    public async Task<ActionResult<object>> UploadVideo([FromForm] IFormFile file)
    {
        string[] allowedExtensions = [".mp4", ".mov", ".webm", ".avi"];
        string extension = Path.GetExtension(file.FileName).ToLowerInvariant();

        if (!allowedExtensions.Contains(extension))
        {
            return BadRequest(new { error = "Only video files (mp4, mov, webm, avi) are allowed." });
        }

        if (file.Length > UploadLimits.MaxUploadBytes)
        {
            return BadRequest(new { error = $"File size must be under {UploadLimits.MaxUploadDisplay}." });
        }

        try
        {
            string contentType = extension switch
            {
                ".mp4" => "video/mp4",
                ".mov" => "video/quicktime",
                ".webm" => "video/webm",
                ".avi" => "video/x-msvideo",
                _ => "video/mp4",
            };

            string fileName = $"products/{Guid.NewGuid()}{extension}";

            if (_storage.IsConfigured)
            {
                using var stream = file.OpenReadStream();
                string videoUrl = await _storage.UploadAsync(stream, fileName, contentType);
                return Ok(new { videoUrl });
            }

            // Fallback to local filesystem
            string uploadsDir = Path.Combine(
                _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"),
                "uploads", "products");
            Directory.CreateDirectory(uploadsDir);

            string localFileName = Path.GetFileName(fileName);
            string filePath = Path.Combine(uploadsDir, localFileName);
            await using var fs = new FileStream(filePath, FileMode.Create);
            await file.OpenReadStream().CopyToAsync(fs);

            string videoUrlLocal = $"{Request.Scheme}://{Request.Host}/uploads/products/{localFileName}";
            return Ok(new { videoUrl = videoUrlLocal });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload product video (file: {FileName}, size: {Size})", file.FileName, file.Length);
            return StatusCode(500, new { error = "Video upload failed. Please try again." });
        }
    }

    [HttpPost("{id:guid}/view")]
    [EnableRateLimiting("counter")]
    public async Task<IActionResult> RecordView(Guid id, [FromBody] RecordViewDto? dto = null)
    {
        Product? product = await _repository.GetByIdAsync(id);
        if (product is null || (product.Status != ProductStatus.Live && !User.IsInRole("Admin")))
        {
            return NotFound();
        }

        string? userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        Guid? userId = Guid.TryParse(userIdStr, out Guid parsed) ? parsed : null;
        string? ip = Request.Headers["Fly-Client-IP"].FirstOrDefault()
            ?? Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
            ?? HttpContext.Connection.RemoteIpAddress?.ToString();

        // Check for existing view by this user or IP
        IEnumerable<ProductView> existingViews = await _viewRepository.FindAsync(v =>
            v.ProductId == id &&
            ((userId != null && v.UserId == userId) ||
             (userId == null && v.IpAddress == ip)));

        if (existingViews.Any())
        {
            return NoContent();
        }

        string? channel = DeriveChannel(dto?.Referrer, dto?.UtmSource, dto?.UtmMedium);
        string? country = await _geoIp.GetCountryAsync(ip);
        string? userAgent = Request.Headers.UserAgent.FirstOrDefault();
        (string deviceType, string os) = ParseUserAgent(userAgent);

        await _viewRepository.AddAsync(new ProductView
        {
            ProductId = id,
            UserId = userId,
            IpAddress = ip,
            ReferrerUrl = dto?.Referrer?[..Math.Min(dto.Referrer.Length, 2000)],
            UtmSource = dto?.UtmSource,
            UtmMedium = dto?.UtmMedium,
            UtmCampaign = dto?.UtmCampaign,
            Channel = channel,
            Country = country,
            UserAgent = userAgent?[..Math.Min(userAgent.Length, 500)],
            DeviceType = deviceType,
            OperatingSystem = os,
            ScreenResolution = dto?.ScreenResolution,
        });

        product.ViewCount++;
        await _repository.UpdateAsync(product);
        return NoContent();
    }

    public record RecordViewDto(string? Referrer = null, string? UtmSource = null, string? UtmMedium = null, string? UtmCampaign = null, string? ScreenResolution = null);

    [HttpPost("{id:guid}/cart-interest")]
    [EnableRateLimiting("counter")]
    public async Task<IActionResult> AddCartInterest(Guid id, [FromBody] CartInterestDto? dto = null)
    {
        Product? product = await _repository.GetByIdAsync(id);
        if (product is null || (product.Status != ProductStatus.Live && !User.IsInRole("Admin")))
        {
            return NotFound();
        }
        string sessionId = dto?.SessionId
            ?? Request.Headers["Fly-Client-IP"].FirstOrDefault()
            ?? Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
            ?? HttpContext.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";
        if (sessionId.Length > CartInterestService.MaxSessionIdLength)
        {
            return BadRequest();
        }
        _cartInterest.Add(id, sessionId);
        return Ok(new { count = _cartInterest.GetCount(id) });
    }

    [HttpDelete("{id:guid}/cart-interest")]
    [EnableRateLimiting("counter")]
    public async Task<IActionResult> RemoveCartInterest(Guid id, [FromQuery] string? sessionId = null)
    {
        Product? product = await _repository.GetByIdAsync(id);
        if (product is null || (product.Status != ProductStatus.Live && !User.IsInRole("Admin")))
        {
            return NotFound();
        }
        string sid = sessionId
            ?? Request.Headers["Fly-Client-IP"].FirstOrDefault()
            ?? Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
            ?? HttpContext.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";
        _cartInterest.Remove(id, sid);
        return Ok(new { count = _cartInterest.GetCount(id) });
    }

    [HttpGet("{id:guid}/cart-interest")]
    public async Task<IActionResult> GetCartInterest(Guid id)
    {
        Product? product = await _repository.GetByIdAsync(id);
        if (product is null || (product.Status != ProductStatus.Live && !User.IsInRole("Admin")))
        {
            return NotFound();
        }
        return Ok(new { count = _cartInterest.GetCount(id) });
    }

    public record CartInterestDto(string? SessionId = null);

    [HttpGet("{id:guid}/views")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult> GetViewAnalytics(Guid id)
    {
        Product? product = await _repository.GetByIdAsync(id);
        if (product is null)
        {
            return NotFound();
        }

        IEnumerable<ProductView> views = await _viewRepository.FindAsync(v => v.ProductId == id);
        List<ProductView> viewList = views.OrderByDescending(v => v.CreatedAtUtc).ToList();

        var individualViews = viewList.Select(v => new
        {
            v.CreatedAtUtc,
            channel = v.Channel ?? "direct",
            v.Country,
            referrer = !string.IsNullOrEmpty(v.ReferrerUrl) ? ExtractDomain(v.ReferrerUrl) : null,
            v.DeviceType,
            v.OperatingSystem,
            v.ScreenResolution,
            v.UtmSource,
            v.UtmMedium,
            v.UtmCampaign,
        }).ToList();

        var byChannel = viewList
            .GroupBy(v => v.Channel ?? "direct")
            .Select(g => new { channel = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToList();

        var byCountry = viewList
            .Where(v => !string.IsNullOrEmpty(v.Country))
            .GroupBy(v => v.Country!)
            .Select(g => new { country = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToList();

        var topReferrers = viewList
            .Where(v => !string.IsNullOrEmpty(v.ReferrerUrl))
            .GroupBy(v => ExtractDomain(v.ReferrerUrl!))
            .Select(g => new { referrer = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .Take(10)
            .ToList();

        var viewsByDate = viewList
            .Where(v => v.CreatedAtUtc >= DateTime.UtcNow.AddDays(-30))
            .GroupBy(v => v.CreatedAtUtc.ToString("yyyy-MM-dd"))
            .Select(g => new { date = g.Key, count = g.Count() })
            .OrderBy(x => x.date)
            .ToList();

        var byDevice = viewList
            .Where(v => !string.IsNullOrEmpty(v.DeviceType))
            .GroupBy(v => v.DeviceType!)
            .Select(g => new { device = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToList();

        var byOs = viewList
            .Where(v => !string.IsNullOrEmpty(v.OperatingSystem))
            .GroupBy(v => v.OperatingSystem!)
            .Select(g => new { os = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToList();

        return Ok(new
        {
            totalViews = Math.Max(product.ViewCount, viewList.Count),
            trackedViews = viewList.Count,
            views = individualViews,
            byChannel,
            byCountry,
            topReferrers,
            viewsByDate,
            byDevice,
            byOs,
        });
    }

    private static (string deviceType, string os) ParseUserAgent(string? ua)
    {
        if (string.IsNullOrEmpty(ua))
        {
            return ("Unknown", "Unknown");
        }

        string uaLower = ua.ToLowerInvariant();

        // Device type
        string device;
        if (uaLower.Contains("mobile") || uaLower.Contains("android") && !uaLower.Contains("tablet"))
        {
            device = "Mobile";
        }
        else if (uaLower.Contains("tablet") || uaLower.Contains("ipad"))
        {
            device = "Tablet";
        }
        else
        {
            device = "Desktop";
        }

        // OS
        string os;
        if (uaLower.Contains("windows"))
        {
            os = "Windows";
        }
        else if (uaLower.Contains("macintosh") || uaLower.Contains("mac os"))
        {
            os = "macOS";
        }
        else if (uaLower.Contains("iphone") || uaLower.Contains("ipad"))
        {
            os = "iOS";
        }
        else if (uaLower.Contains("android"))
        {
            os = "Android";
        }
        else if (uaLower.Contains("linux"))
        {
            os = "Linux";
        }
        else if (uaLower.Contains("cros"))
        {
            os = "ChromeOS";
        }
        else
        {
            os = "Other";
        }

        return (device, os);
    }

    private static string DeriveChannel(string? referrer, string? utmSource, string? utmMedium)
    {
        if (!string.IsNullOrEmpty(utmMedium))
        {
            string medium = utmMedium.ToLowerInvariant();
            if (medium is "cpc" or "ppc" or "paid")
            {
                return "paid";
            }
            if (medium == "email")
            {
                return "email";
            }
            if (medium == "social")
            {
                return "social";
            }
        }

        if (!string.IsNullOrEmpty(referrer))
        {
            string domain = ExtractDomain(referrer).ToLowerInvariant();
            string[] socialDomains = ["facebook.com", "instagram.com", "twitter.com", "x.com", "tiktok.com", "pinterest.com", "linkedin.com"];
            if (socialDomains.Any(s => domain.Contains(s)))
            {
                return "social";
            }

            string[] searchDomains = ["google.", "bing.com", "yahoo.com", "duckduckgo.com", "baidu.com"];
            if (searchDomains.Any(s => domain.Contains(s)))
            {
                return "search";
            }

            return "referral";
        }

        if (!string.IsNullOrEmpty(utmSource))
        {
            return "referral";
        }

        return "direct";
    }

    private static string ExtractDomain(string url)
    {
        try
        {
            return new Uri(url).Host;
        }
        catch
        {
            return url;
        }
    }

    [HttpPost("analyse-image")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult> AnalyseImage([FromBody] AnalyseImageRequest request)
    {
        string? apiKey = _config["Anthropic:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return StatusCode(503, new { error = "Anthropic API key not configured." });
        }

        try
        {
            AnthropicClient client = new(apiKey);

            // Fetch recent product descriptions as style examples
            IEnumerable<Product> recentProducts = await _repository.GetAllAsync();
            List<Product> examples = recentProducts
                .Where(p => !string.IsNullOrWhiteSpace(p.Description) && p.Description.Length > 20)
                .OrderByDescending(p => p.CreatedAtUtc)
                .Take(5)
                .ToList();

            string styleExamples = "";
            if (examples.Count > 0)
            {
                styleExamples = "\n\nHere are existing product listings from this shop. Match their writing style, tone, length, and formatting exactly:\n\n";
                foreach (Product ex in examples)
                {
                    styleExamples += $"Name: {ex.Name}\nDescription: {ex.Description}\n\n";
                }
            }

            // Fetch the image and convert to base64
            byte[] imageBytes;
            if (request.ImageUrl.Contains("/uploads/"))
            {
                // Local file — read from disk, but keep the resolved path inside the web root
                // so a "../" in the URL can't read arbitrary files (path traversal).
                string webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
                string relativePath = request.ImageUrl[(request.ImageUrl.IndexOf("/uploads/") + 1)..];
                string? filePath = UrlSafety.ResolveContainedPath(webRoot, relativePath);
                if (filePath is null || !System.IO.File.Exists(filePath))
                {
                    return BadRequest(new { error = "Invalid image path." });
                }
                imageBytes = await System.IO.File.ReadAllBytesAsync(filePath);
            }
            else
            {
                // Remote URL — SSRF guard: public http(s) only, no redirect to internal hosts.
                if (!await UrlSafety.IsSafePublicUrlAsync(request.ImageUrl))
                {
                    return BadRequest(new { error = "Image URL must be a public http(s) address." });
                }
                using SocketsHttpHandler handler = new() { AllowAutoRedirect = false };
                using HttpClient http = new(handler)
                {
                    Timeout = TimeSpan.FromSeconds(15),
                    MaxResponseContentBufferSize = 15 * 1024 * 1024,
                };
                imageBytes = await http.GetByteArrayAsync(request.ImageUrl);
            }
            string base64 = Convert.ToBase64String(imageBytes);
            string mediaType = request.ImageUrl.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/webp";

            List<Message> messages = new()
            {
                new()
                {
                    Role = RoleType.User,
                    Content =
                    [
                        new ImageContent
                        {
                            Source = new ImageSource
                            {
                                MediaType = mediaType,
                                Data = base64,
                            }
                        },
                        new TextContent
                        {
                            Text = $"""
                                You are a vintage clothing expert cataloguing items for an online shop called Eden Relics.
                                Analyse this clothing image and return a JSON object with these fields:
                                - "name": a short, appealing product name (e.g. "Silk Slip Dress", "Power Shoulder Blazer")
                                - "description": a rich product description highlighting era, fabric, details, and styling. Use the same HTML formatting as the examples below if provided.
                                - "era": the decade it's from as a string like "1950s", "1960s", "1970s", "1980s", "1990s", or "2000s"
                                - "category": one of "50s", "60s", "70s", "80s", "90s", or "y2k" (matching the era)
                                - "size": your best guess at UK size as a string (e.g. "8", "10", "12", "14", "16"), or "10" if unclear
                                - "condition": one of "mint", "excellent", "very good", "good", or "fair"
                                - "suggestedPrice": a suggested retail price in GBP as a number (no currency symbol)
                                {styleExamples}
                                Call the analyse_product tool with these fields. For "description", use the same HTML formatting as the examples above.
                                """
                        }
                    ]
                }
            };

            // Force a tool call so the model returns a well-formed, schema-validated
            // object. The description carries HTML, which broke the old hand-rolled
            // JSON parsing (unescaped quotes/angle brackets); a tool input is escaped
            // by the API, so it parses cleanly every time.
            InputSchema schema = new()
            {
                Type = "object",
                Properties = new Dictionary<string, Property>
                {
                    { "name", new Property { Type = "string", Description = "Short, appealing product name" } },
                    { "description", new Property { Type = "string", Description = "Rich product description as HTML, matching the example listings' style" } },
                    { "era", new Property { Type = "string", Description = "Decade, e.g. 1950s, 1960s, 1970s, 1980s, 1990s, 2000s" } },
                    { "category", new Property { Type = "string", Enum = ["50s", "60s", "70s", "80s", "90s", "y2k"], Description = "Category matching the era" } },
                    { "size", new Property { Type = "string", Description = "Best-guess UK size as a string, e.g. 10" } },
                    { "condition", new Property { Type = "string", Enum = ["mint", "excellent", "very good", "good", "fair"], Description = "Condition grade" } },
                    { "suggestedPrice", new Property { Type = "number", Description = "Suggested retail price in GBP, no currency symbol" } },
                },
                Required = ["name", "description", "era", "category", "size", "condition", "suggestedPrice"],
            };

            JsonSerializerOptions schemaOptions = new()
            {
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                Converters = { new JsonStringEnumConverter() },
                ReferenceHandler = ReferenceHandler.IgnoreCycles,
            };

            List<Anthropic.SDK.Common.Tool> tools =
            [
                new Function(
                    "analyse_product",
                    "Return the catalogue details for the analysed clothing item.",
                    JsonNode.Parse(JsonSerializer.Serialize(schema, schemaOptions))),
            ];

            MessageParameters parameters = new()
            {
                Messages = messages,
                MaxTokens = 2048,
                Model = AnthropicModels.Claude45Haiku,
                Stream = false,
                Temperature = 0.3m,
                Tools = tools,
                ToolChoice = new ToolChoice { Type = ToolChoiceType.Tool, Name = "analyse_product" },
            };

            MessageResponse result = await client.Messages.GetClaudeMessageAsync(parameters);

            ToolUseContent? toolUse = result.Content.OfType<ToolUseContent>().FirstOrDefault();
            if (toolUse?.Input is null)
            {
                _logger.LogWarning("Analyse-image returned no tool use. StopReason: {StopReason}", result.StopReason);
                return BadRequest(new { error = "Couldn't read the garment details from the image. Please try again or enter the details manually." });
            }

            return Ok(toolUse.Input);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to analyse product image");
            return StatusCode(500, new { error = "Image analysis failed. Please try again." });
        }
    }

    public record AnalyseImageRequest(string ImageUrl);

    /// <summary>Test helper: backdate PriceSetAtUtc for E2E testing of the 28-day rule.</summary>
    [HttpPut("{id:guid}/backdate-price")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> BackdatePrice(Guid id, [FromBody] BackdatePriceRequest request)
    {
        Product? product = await _repository.GetByIdAsync(id);
        if (product is null)
        {
            return NotFound();
        }

        product.PriceSetAtUtc = DateTime.UtcNow.AddDays(-request.Days);
        await _repository.UpdateAsync(product);
        return Ok();
    }

    public record BackdatePriceRequest(int Days);

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(Guid id)
    {
        Product? product = await _repository.GetByIdAsync(id);
        if (product is null)
        {
            return NotFound();
        }

        await _repository.DeleteAsync(id);
        return NoContent();
    }

    /// <summary>Whether a reduction may be advertised, and by how much.</summary>
    /// <remarks>
    /// UK Pricing Practices Guide compliance:
    /// 1. Original price must have been the genuine selling price for at least
    ///    28 consecutive days before a reduction can be advertised
    /// 2. The reduced price should not run for longer than the product was at
    ///    the original price — after that, the sale price becomes the new
    ///    "normal" price and the reduction framing must stop
    /// Admins get this too: they browse the shop with the admin payload, so without it
    /// the On Sale page and every struck-through price disappear for them.
    /// </remarks>
    private static (bool ShowReduction, int DiscountPercent) GetReduction(Product p)
    {
        if (!p.SalePrice.HasValue || p.SalePrice.Value >= p.Price)
        {
            return (false, 0);
        }

        DateTime priceSetAt = p.PriceSetAtUtc ?? p.CreatedAtUtc;
        TimeSpan timeAtOriginalPrice = (p.SalePriceSetAtUtc ?? DateTime.UtcNow) - priceSetAt;
        bool meetsMinimumDuration = timeAtOriginalPrice >= TimeSpan.FromDays(28);

        TimeSpan timeOnSale = DateTime.UtcNow - (p.SalePriceSetAtUtc ?? DateTime.UtcNow);
        bool saleNotExpired = timeOnSale <= timeAtOriginalPrice;

        return (meetsMinimumDuration && saleNotExpired, (int)Math.Round((1 - p.SalePrice.Value / p.Price) * 100));
    }

    /// <summary>
    /// Puts a piece into (or takes it out of) early access. Its go-live time moves to the public
    /// release, so it lands at the top of the shop on the day everyone can see it.
    /// </summary>
    private static string? ApplyEarlyAccess(Product product, bool on, DateTime? releaseUtc)
    {
        DateTime now = DateTime.UtcNow;
        if (!on)
        {
            if (product.EarlyAccessUntilUtc > now && product.Status == ProductStatus.Live)
            {
                product.WentLiveAtUtc = now;
            }
            product.EarlyAccessUntilUtc = null;
            return null;
        }
        DateTime? requested = NormaliseToUtc(releaseUtc);
        // Saving the form again without touching the time keeps the release already set.
        if (requested is null && product.EarlyAccessUntilUtc > now)
        {
            return null;
        }
        DateTime release = requested ?? now.Add(DefaultEarlyAccess);
        if (release <= now.AddMinutes(1))
        {
            return "The public release must be in the future.";
        }
        if (release > now.AddDays(60))
        {
            return "Early access can last at most 60 days.";
        }
        product.EarlyAccessUntilUtc = release;
        product.WentLiveAtUtc = release;
        return null;
    }

    private static ProductDto ToDto(Product p, string? locale = null, IReadOnlyDictionary<Guid, DateTime>? holds = null)
    {
        string name = p.Name;
        string description = p.Description;
        if (locale is not null && locale != "en")
        {
            if (p.NameTranslations.TryGetValue(locale, out string? tn))
            {
                name = tn;
            }
            if (p.DescriptionTranslations.TryGetValue(locale, out string? td))
            {
                description = td;
            }
        }

        (bool showReduction, int discountPercent) = GetReduction(p);

        return new(p.Id, name, p.Slug, description, p.Price, p.SalePrice, showReduction, discountPercent, p.Era,
            p.Category, p.Size, p.Condition, p.ImageUrl, p.AdditionalImageUrls, p.VideoUrls, p.IsLive, p.CreatedAtUtc, p.Material, p.WentLiveAtUtc,
            p.IsEarlyAccessAt(DateTime.UtcNow) ? p.EarlyAccessUntilUtc : null,
            holds is not null && holds.TryGetValue(p.Id, out DateTime reservedUntil) ? reservedUntil : null);
    }

    // JSON date-only values ("2026-05-28") deserialise into DateTime with
    // Kind=Unspecified, which Npgsql refuses to write to 'timestamp with time
    // zone'. Treat the wall-clock date as UTC midnight so the row goes in.
    private static DateTime? NormaliseToUtc(DateTime? value)
    {
        if (!value.HasValue)
        {
            return null;
        }
        DateTime v = value.Value;
        if (v.Kind == DateTimeKind.Utc)
        {
            return v;
        }
        if (v.Kind == DateTimeKind.Local)
        {
            return v.ToUniversalTime();
        }
        return DateTime.SpecifyKind(v, DateTimeKind.Utc);
    }

    private const string FutureSaleDateMessage = "The sale date can't be in the future.";

    /// <summary>True if the day hasn't started yet in the UK, which is at most an hour ahead of UTC.</summary>
    private static bool IsFutureDay(DateTime? value) =>
        NormaliseToUtc(value)?.Date > DateTime.UtcNow.AddHours(1).Date;

    /// <summary>
    /// The form sends a day with no time, and sends it on every save. Keep the recorded time when
    /// the day hasn't changed, so an unrelated edit doesn't alter when the piece sold.
    /// </summary>
    private static DateTime? ResolveSoldAt(DateTime? current, DateTime? requested)
    {
        DateTime? day = NormaliseToUtc(requested)?.Date;
        if (day is null || day == current?.Date)
        {
            return current;
        }
        return day == DateTime.UtcNow.Date ? DateTime.UtcNow : day;
    }

    private static ProductAdminDto ToAdminDto(Product p)
    {
        (bool showReduction, int discountPercent) = GetReduction(p);
        return new(
            p.Id, p.Name, p.Slug, p.Sku, p.Description, p.Price, p.SalePrice, p.CostPrice, p.StockPurchaseDate, p.Supplier, p.Era,
            p.Category, p.Size, p.Condition, p.ImageUrl, p.AdditionalImageUrls, p.VideoUrls, p.IsLive, p.Status, p.ViewCount,
            p.CreatedAtUtc, p.Material, p.WentLiveAtUtc, showReduction, discountPercent,
            p.IsEarlyAccessAt(DateTime.UtcNow) ? p.EarlyAccessUntilUtc : null, p.SoldAtUtc
        );
    }

}
