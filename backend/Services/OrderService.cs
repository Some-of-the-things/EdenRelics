using Eden_Relics_BE.Data.Entities;
using Eden_Relics_BE.DTOs;
using Eden_Relics_BE.Repositories;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Stripe.Checkout;
using Product = Eden_Relics_BE.Data.Entities.Product;

namespace Eden_Relics_BE.Services;

public class OrderService(
    IRepository<Order> orders,
    IRepository<Product> products,
    IRepository<Transaction> transactions,
    IRepository<User> users,
    IRepository<MailingListSubscriber> subscribers,
    ISignupOfferService signupOffer,
    IEarlyAccessService earlyAccess,
    IHttpContextAccessor httpContext,
    IConfiguration configuration,
    IEmailService emailService,
    ICheckoutHoldService holds,
    ILogger<OrderService> logger) : IOrderService
{
    public async Task<CreateOrderResult> CreateAsync(CreateOrderDto dto, Guid? userId)
    {
        bool? earlyAccessAllowed = null;
        if (userId is null && string.IsNullOrWhiteSpace(dto.GuestEmail))
        {
            return new CreateOrderResult(null, "Guest email is required for anonymous checkout.");
        }

        if (dto.Items is null || dto.Items.Count == 0)
        {
            return new CreateOrderResult(null, "Order must contain at least one item.");
        }

        GiftDetails gift = NormaliseGift(dto.IsGift, dto.GiftMessage, dto.GiftTo);
        if (gift.Error is not null)
        {
            return new CreateOrderResult(null, gift.Error);
        }

        List<Product> orderProducts = [];
        foreach (CreateOrderItemDto item in dto.Items)
        {
            // Every product is one-of-one, so quantity is always 1 and an item can't repeat.
            if (item.Quantity != 1)
            {
                return new CreateOrderResult(null, "Each item is one-of-a-kind; quantity must be 1.");
            }
            if (orderProducts.Any(p => p.Id == item.ProductId))
            {
                return new CreateOrderResult(null, "An item appears more than once in the order.");
            }
            Product? product = await products.GetByIdAsync(item.ProductId);
            if (product is null)
            {
                return new CreateOrderResult(null, $"Product {item.ProductId} not found.");
            }
            if (product.Status != ProductStatus.Live)
            {
                return new CreateOrderResult(null, $"Product {item.ProductId} is not available for purchase.");
            }
            if (product.IsEarlyAccessAt(DateTime.UtcNow))
            {
                earlyAccessAllowed ??= httpContext.HttpContext is HttpContext ctx
                    && await earlyAccess.HasAccessAsync(ctx.User, dto.EarlyAccessToken);
                if (earlyAccessAllowed != true)
                {
                    return new CreateOrderResult(null, $"Product {item.ProductId} is not available for purchase.");
                }
            }
            orderProducts.Add(product);
        }

        // A sign-up code is checked against the address the order is for: the guest email, or
        // the signed-in account's address.
        DiscountCode? discountCode = null;
        decimal discountAmount = 0;
        if (!string.IsNullOrWhiteSpace(dto.DiscountCode))
        {
            string? orderEmail = dto.GuestEmail;
            if (userId is Guid uid)
            {
                orderEmail = (await users.GetByIdAsync(uid))?.Email;
            }
            List<DiscountLine> lines = orderProducts
                .Select(p => new DiscountLine(p.SalePrice ?? p.Price, p.SalePrice != null))
                .ToList();
            (DiscountCode? code, DiscountEvaluation evaluation) = await signupOffer.EvaluateAsync(dto.DiscountCode, orderEmail, lines, dto.IsGift);
            if (code is null || evaluation.Error is not null)
            {
                return new CreateOrderResult(null, evaluation.Error ?? "That code can't be used.");
            }
            discountCode = code;
            discountAmount = evaluation.Discount;
        }

        // One-of-one stock: refuse a piece someone else is paying for right now.
        string? buyerEmail = dto.GuestEmail;
        if (userId is Guid buyerId)
        {
            buyerEmail = (await users.GetByIdAsync(buyerId))?.Email;
        }
        Dictionary<Guid, DateTime> heldByOthers = await holds.HeldByOthersAsync(dto.Items.Select(i => i.ProductId), userId, buyerEmail);
        if (heldByOthers.Count > 0)
        {
            Product held = orderProducts.First(p => heldByOthers.ContainsKey(p.Id));
            string until = DescribeUkTime(heldByOthers[held.Id]);
            return new CreateOrderResult(null,
                $"{held.Name} is reserved for another customer right now. If they don't buy it, it will be available again at {until}.");
        }

        // Stripe Checkout no longer asks for an address, so our checkout's is the only one we get.
        string? addressError = ValidateShippingAddress(dto.ShippingAddress);
        if (addressError is not null)
        {
            return new CreateOrderResult(null, addressError);
        }

        if (!ShippingZones.DeliversTo(dto.ShippingAddress?.Country))
        {
            return new CreateOrderResult(null, "Sorry, we don't currently deliver to that country.");
        }

        // Determine shipping cost based on zone
        decimal shippingCost = ShippingZones.GetShippingCost(
            dto.ShippingMethod, dto.ShippingAddress?.Country);

        Order order = new()
        {
            UserId = userId,
            GuestEmail = userId is null ? dto.GuestEmail!.Trim().ToLowerInvariant() : null,
            ShippingMethod = dto.ShippingMethod ?? "standard",
            ShippingCost = shippingCost,
            ShipName = Fit(dto.ShippingAddress?.FullName?.Trim() is { Length: > 0 } fullName ? fullName : null, 200),
            ShipAddressLine1 = dto.ShippingAddress?.AddressLine1,
            ShipAddressLine2 = dto.ShippingAddress?.AddressLine2,
            ShipCity = dto.ShippingAddress?.City,
            ShipCounty = dto.ShippingAddress?.County,
            ShipPostcode = dto.ShippingAddress?.Postcode,
            ShipCountry = dto.ShippingAddress?.Country,
            BillAddressLine1 = dto.BillingAddress?.AddressLine1,
            BillAddressLine2 = dto.BillingAddress?.AddressLine2,
            BillCity = dto.BillingAddress?.City,
            BillCounty = dto.BillingAddress?.County,
            BillPostcode = dto.BillingAddress?.Postcode,
            BillCountry = dto.BillingAddress?.Country,
            IsGift = dto.IsGift,
            GiftMessage = gift.Message,
            GiftTo = gift.To,
            DiscountCode = discountCode?.Code,
            DiscountAmount = discountAmount,
            Items =dto.Items.Select(item =>
            {
                Product product = orderProducts.First(p => p.Id == item.ProductId);
                return new OrderItem
                {
                    ProductId = product.Id,
                    SellerId = product.SellerId,
                    ProductName = product.Name,
                    UnitPrice = product.SalePrice ?? product.Price,
                    Quantity = item.Quantity
                };
            }).ToList()
        };

        order.Total = order.Items.Sum(i => i.UnitPrice * i.Quantity) - discountAmount + shippingCost;

        await orders.AddAsync(order);

        // Create Stripe Checkout Session
        StripeConfiguration.ApiKey = configuration["Stripe:SecretKey"];
        string frontendUrl = configuration["Stripe:FrontendUrl"] ?? "http://localhost:4200";

        List<SessionLineItemOptions> lineItems = order.Items.Select(item => new SessionLineItemOptions
        {
            PriceData = new SessionLineItemPriceDataOptions
            {
                Currency = "gbp",
                UnitAmountDecimal = item.UnitPrice * 100,
                ProductData = new SessionLineItemPriceDataProductDataOptions
                {
                    Name = item.ProductName,
                },
            },
            Quantity = item.Quantity,
        }).ToList();

        if (shippingCost > 0)
        {
            lineItems.Add(new SessionLineItemOptions
            {
                PriceData = new SessionLineItemPriceDataOptions
                {
                    Currency = "gbp",
                    UnitAmountDecimal = shippingCost * 100,
                    ProductData = new SessionLineItemPriceDataProductDataOptions
                    {
                        Name = $"Shipping ({order.ShippingMethod})",
                    },
                },
                Quantity = 1,
            });
        }

        SessionCreateOptions sessionOptions = new()
        {
            PaymentMethodTypes = ["card"],
            LineItems = lineItems,
            Mode = "payment",
            // Without a sign-up code, Stripe Checkout keeps its promotion-code field so codes
            // issued in Stripe before the sign-up offer moved here (WELCOME15) still work. With
            // one, the discount is applied below instead; Stripe allows one or the other, which
            // is also what stops codes being stacked.
            AllowPromotionCodes = discountCode is null ? true : null,
            SuccessUrl = $"{frontendUrl}/order-confirmation/{order.Id}?session_id={{CHECKOUT_SESSION_ID}}",
            CancelUrl = $"{frontendUrl}/cart",
            Metadata = new Dictionary<string, string>
            {
                { "order_id", order.Id.ToString() }
            },
            // The payment page closes when the hold on the pieces ends.
            ExpiresAt = DateTime.UtcNow.Add(CheckoutHoldService.HoldLength).AddSeconds(30),
        };

        if (userId is null)
        {
            sessionOptions.CustomerEmail = dto.GuestEmail!.Trim().ToLowerInvariant();
        }

        if (discountCode is not null && discountAmount > 0)
        {
            // A one-off Stripe coupon for exactly the amount worked out above, so what Stripe
            // charges matches the order total.
            Coupon coupon = await new CouponService().CreateAsync(new CouponCreateOptions
            {
                AmountOff = (long)Math.Round(discountAmount * 100, MidpointRounding.AwayFromZero),
                Currency = "gbp",
                Duration = "once",
                MaxRedemptions = 1,
                Name = $"Welcome code {discountCode.Code}",
            });
            sessionOptions.Discounts = [new SessionDiscountOptions { Coupon = coupon.Id }];
        }

        SessionService service = new();
        Session session = await service.CreateAsync(sessionOptions);

        order.StripeSessionId = session.Id;
        order.CheckoutExpiresAtUtc = session.ExpiresAt.ToUniversalTime();
        await orders.UpdateAsync(order);

        return new CreateOrderResult(new CheckoutResponseDto(order.Id, session.Url!), null);
    }

    public async Task<bool> HandleWebhookAsync(string json, string signature)
    {
        string endpointSecret = configuration["Stripe:WebhookSecret"]!;

        try
        {
            // The live webhook endpoint was created on an older Stripe API version than the one
            // Stripe.net pins (2026-02-25.clover vs 2026-06-24.dahlia since the 52.x upgrade). With the
            // default strict check every event was rejected, so paid orders were never marked paid.
            // The signature is still verified; only the version check is relaxed.
            Event stripeEvent = EventUtility.ConstructEvent(json, signature, endpointSecret, throwOnApiVersionMismatch: false);

            if (stripeEvent.Type == EventTypes.CheckoutSessionCompleted)
            {
                Session? session = stripeEvent.Data.Object as Session;
                if (session?.Metadata.TryGetValue("order_id", out string? orderIdStr) == true
                    && Guid.TryParse(orderIdStr, out Guid orderId))
                {
                    Order? order = await orders.Query()
                        .Include(o => o.Items)
                        .Include(o => o.User)
                        .FirstOrDefaultAsync(o => o.Id == orderId);
                    if (order is not null)
                    {
                        // Captured before we flip it: on a Stripe webhook RETRY this order is
                        // already Paid and its products are already Sold, which must not be
                        // mistaken for two customers buying the same piece.
                        bool firstDelivery = order.Status != "Paid";
                        order.Status = "Paid";
                        ApplyStripeShipping(order, session);

                        // Mark sold products and flag marketplace listings for removal.
                        // Statuses are captured BEFORE anything is mutated, so the
                        // double-sale check sees what was true when the payment landed.
                        List<Product> soldProducts = [];
                        List<(Product Product, ProductStatus StatusBeforePayment)> beforePayment = [];
                        foreach (OrderItem item in order.Items)
                        {
                            Product? product = await products.Query()
                                .Include(p => p.Listings)
                                .FirstOrDefaultAsync(p => p.Id == item.ProductId);
                            if (product is not null)
                            {
                                beforePayment.Add((product, product.Status));
                                product.Status = ProductStatus.Sold;
                                // Same stamp the listing form sets; it drives the "stay live 60 days,
                                // then redirect" rule for sold pages.
                                product.SoldAtUtc ??= DateTime.UtcNow;
                                foreach (ProductListing listing in product.Listings.Where(l => l.Status == "Active"))
                                {
                                    listing.Status = listing.Platform == "Website" ? "Sold" : "PendingRemoval";
                                }
                                soldProducts.Add(product);
                            }
                        }

                        List<Product> alreadySold = DetectDoubleSales(firstDelivery, beforePayment);
                        if (alreadySold.Count > 0)
                        {
                            await AlertDoubleSaleAsync(order, alreadySold);
                        }

                        // Mirror the sale into the finance ledger. Idempotent by order-id Reference
                        // so Stripe webhook retries don't create duplicates.
                        string orderRef = order.Id.ToString();
                        bool alreadyLogged = await transactions.Query().AnyAsync(t => t.Reference == orderRef);
                        bool isNewSale = !alreadyLogged;
                        List<Transaction> ledgerEntries = [];
                        if (isNewSale)
                        {
                            string description = order.Items.Count == 1
                                ? $"Sale: {order.Items[0].ProductName}"
                                : $"Sale: {order.Items.Count} items";
                            ledgerEntries.Add(new Transaction
                            {
                                Date = DateTime.UtcNow,
                                Description = description,
                                Amount = order.Total,
                                Category = "Sales",
                                Platform = "Website",
                                Reference = orderRef,
                            });

                            // Record cost of goods sold: each dress contributes an expense
                            // equal to its cost price, keyed by product so it stays idempotent
                            // (stock is one-of-one, so a dress sells exactly once).
                            foreach (Product soldProduct in soldProducts)
                            {
                                if (soldProduct.CostPrice <= 0) { continue; }
                                string cogsRef = $"cogs:{soldProduct.Id}";
                                if (await transactions.Query().AnyAsync(t => t.Reference == cogsRef)) { continue; }
                                ledgerEntries.Add(new Transaction
                                {
                                    Date = DateTime.UtcNow,
                                    Description = $"Cost of goods: {soldProduct.Name}",
                                    Amount = -soldProduct.CostPrice,
                                    Category = "Stock",
                                    Reference = cogsRef,
                                });
                            }
                        }

                        if (firstDelivery && !string.IsNullOrEmpty(order.DiscountCode)
                            && !await signupOffer.MarkUsedAsync(order.DiscountCode, order.Id))
                        {
                            logger.LogWarning("Order {OrderId} was paid with code {Code}, which another order had already used", order.Id, order.DiscountCode);
                        }

                        // Single save commits the Paid status, product/listing changes, and any
                        // new ledger entries together. AddRangeAsync also flushes the tracked
                        // mutations above (it runs SaveChanges even when the list is empty).
                        await transactions.AddRangeAsync(ledgerEntries);

                        // Notify the owner once, only on the first time we process this
                        // order's payment. Stripe retries the webhook, and the ledger
                        // Reference acts as the idempotency marker, so guarding on
                        // isNewSale ensures exactly one notification per sale.
                        if (isNewSale)
                        {
                            await emailService.SendOwnerSaleNotificationAsync(order);

                            // Email the customer their invoice. Never let a delivery failure
                            // fail the webhook — Stripe would retry and double-process the sale.
                            try
                            {
                                await emailService.SendOrderInvoiceEmailAsync(order, null, await IsSubscriberAsync(order));
                            }
                            catch (Exception ex)
                            {
                                logger.LogError(ex, "Failed to send customer invoice for order {OrderId}", order.Id);
                            }
                        }
                    }
                }
            }

            return true;
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Rejected Stripe webhook: {Message}", ex.Message);
            return false;
        }
    }

    public async Task<List<OrderDto>> GetMyOrdersAsync(Guid userId)
    {
        List<Order> rows = await orders.Query()
            .Include(o => o.Items)
            .Where(o => o.UserId == userId)
            .OrderByDescending(o => o.CreatedAtUtc)
            .ToListAsync();

        return rows.Select(ToDto).ToList();
    }

    public async Task<OrderDto?> GetByIdForViewerAsync(Guid id, Guid? userId, bool isAdmin)
    {
        Order? order = await orders.Query()
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order is null)
        {
            return null;
        }

        // Verify ownership: authenticated users can only view their own orders (admins any).
        if (userId is Guid uid)
        {
            if (order.UserId != uid && !isAdmin)
            {
                return null;
            }
        }
        else if (order.UserId is not null)
        {
            // Unauthenticated user trying to access a registered user's order
            return null;
        }

        return ToDto(order);
    }

    public async Task<List<AdminOrderDto>> GetAllForAdminAsync()
    {
        List<Order> rows = await orders.Query()
            .Include(o => o.Items)
            .Include(o => o.User)
            .OrderByDescending(o => o.CreatedAtUtc)
            .ToListAsync();

        return await WithHoldsAsync(rows);
    }

    public async Task<AdminOrderDto?> UpdateStatusAsync(Guid id, UpdateOrderStatusDto dto)
    {
        Order? order = await orders.Query()
            .Include(o => o.Items)
            .Include(o => o.User)
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order is null)
        {
            return null;
        }

        order.Status = dto.Status;

        // The review request goes out a set number of days after dispatch (ReviewRequestService).
        // Delivered without passing through Shipped counts as dispatched then too.
        if (order.DispatchedAtUtc is null && (order.Status == "Shipped" || order.Status == "Delivered"))
        {
            order.DispatchedAtUtc = DateTime.UtcNow;
        }

        await orders.UpdateAsync(order);

        return await ToAdminDtoWithHoldAsync(order);
    }

    public async Task<SendInvoiceResult> SendInvoiceAsync(Guid id, string? platform)
    {
        Order? order = await orders.Query()
            .Include(o => o.Items)
            .Include(o => o.User)
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order is null)
        {
            return new SendInvoiceResult(SendInvoiceOutcome.NotFound, null);
        }

        string? recipient = order.User?.Email ?? order.GuestEmail;
        if (string.IsNullOrWhiteSpace(recipient))
        {
            return new SendInvoiceResult(SendInvoiceOutcome.NoEmail, null);
        }

        try
        {
            await emailService.SendOrderInvoiceEmailAsync(order, platform, await IsSubscriberAsync(order));
            return new SendInvoiceResult(SendInvoiceOutcome.Sent, recipient);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Manual invoice send failed for order {OrderId}", order.Id);
            return new SendInvoiceResult(SendInvoiceOutcome.Failed, null);
        }
    }

    public async Task<string?> BuildInvoicePreviewAsync(Guid id, string? platform)
    {
        Order? order = await orders.Query()
            .Include(o => o.Items)
            .Include(o => o.User)
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order is null)
        {
            return null;
        }

        return emailService.BuildOrderInvoiceHtml(order, platform, await IsSubscriberAsync(order));
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        Order? order = await orders.GetByIdAsync(id);
        if (order is null)
        {
            return false;
        }

        await orders.DeleteAsync(id);
        return true;
    }

    /// <summary>
    /// The pieces in a just-paid order that something else had already sold.
    ///
    /// Stock is one-of-one and nothing reserves a piece during checkout — the availability
    /// check happens when the Stripe session is created, so two buyers can both pass it and
    /// both pay. This spots that after the fact.
    ///
    /// <paramref name="firstDelivery"/> is what keeps it honest: Stripe re-delivers webhook
    /// events, and on a retry the order is already Paid and its pieces already Sold — by this
    /// very order. Treating that as a conflict would alert on every single retry.
    /// </summary>
    public static List<Product> DetectDoubleSales(
        bool firstDelivery,
        IReadOnlyList<(Product Product, ProductStatus StatusBeforePayment)> beforePayment)
    {
        if (!firstDelivery)
        {
            return [];
        }
        return beforePayment
            .Where(p => p.StatusBeforePayment == ProductStatus.Sold)
            .Select(p => p.Product)
            .ToList();
    }

    /// <summary>
    /// Shouts about a piece that was paid for twice. There is no automatic remedy — one of the
    /// two buyers has to be refunded by hand — so the only failure worth avoiding is nobody
    /// noticing. Logs at Critical and emails the operator; an email failure must not break the
    /// webhook (Stripe would retry it and re-run everything).
    /// </summary>
    private async Task AlertDoubleSaleAsync(Order order, List<Product> alreadySold)
    {
        string names = string.Join(", ", alreadySold.Select(p => $"{p.Name} ({p.Sku})"));
        logger.LogCritical(
            "Double sale: order {OrderId} was paid for {Count} piece(s) already marked Sold — {Names}. Manual refund required.",
            order.Id, alreadySold.Count, names);

        try
        {
            string? recipient = configuration["Email:SaleNotificationRecipient"];
            if (string.IsNullOrWhiteSpace(recipient))
            {
                return;
            }
            string body =
                $"Order {order.Id} has been paid, but {alreadySold.Count} item(s) in it were already sold:\n\n"
                + names
                + "\n\nStock is one-of-one, so this piece has been paid for twice and one buyer "
                + $"needs refunding. Customer on this order: {order.User?.Email ?? order.GuestEmail ?? "unknown"}."
                + "\n\nRefund via the Stripe dashboard, then reconcile the Sales entries on the admin Finance tab.";
            await emailService.SendOperatorReminderEmailAsync(recipient, "Double sale needs a refund", body);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send the double-sale alert for order {OrderId}", order.Id);
        }
    }

    public record GiftDetails(string? Message, string? To, string? Error);

    /// <summary>
    /// Cleans the buyer-typed gift fields before they're stored. Unticked → both dropped, so a
    /// stale message can't ride along on a normal order. Trims, turns blank into null, keeps line
    /// breaks in the message (it goes on a card) but strips every other control character, and
    /// enforces the same limits as the checkout form. The text is otherwise stored as typed;
    /// escaping happens at render time.
    /// </summary>
    public static GiftDetails NormaliseGift(bool isGift, string? message, string? to)
    {
        if (!isGift)
        {
            return new GiftDetails(null, null, null);
        }

        string? cleanMessage = CleanGiftText(message, keepLineBreaks: true);
        string? cleanTo = CleanGiftText(to, keepLineBreaks: false);

        if (cleanMessage is not null && cleanMessage.Length > Order.GiftMessageMaxLength)
        {
            return new GiftDetails(null, null, $"Gift message must be {Order.GiftMessageMaxLength} characters or fewer.");
        }
        if (cleanTo is not null && cleanTo.Length > Order.GiftToMaxLength)
        {
            return new GiftDetails(null, null, $"Recipient's name must be {Order.GiftToMaxLength} characters or fewer.");
        }
        return new GiftDetails(cleanMessage, cleanTo, null);
    }

    private static string? CleanGiftText(string? value, bool keepLineBreaks)
    {
        if (value is null)
        {
            return null;
        }
        string normalised = value.Replace("\r\n", "\n").Replace('\r', '\n');
        System.Text.StringBuilder sb = new(normalised.Length);
        foreach (char c in normalised)
        {
            if (c == '\n')
            {
                sb.Append(keepLineBreaks ? '\n' : ' ');
            }
            else if (c == '\t')
            {
                sb.Append(' ');
            }
            else if (!char.IsControl(c))
            {
                sb.Append(c);
            }
        }
        string cleaned = sb.ToString().Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    private static OrderDto ToDto(Order o) => new(
        o.Id,
        o.Status,
        o.Total,
        o.CreatedAtUtc,
        o.Items.Select(i => new OrderItemDto(
            i.ProductId, i.ProductName, i.UnitPrice, i.Quantity
        )).ToList()
    );

    /// <summary>Whether the buyer is on the mailing list (and hasn't unsubscribed), so their confirmation skips the sign-up ask.</summary>
    private async Task<bool> IsSubscriberAsync(Order order)
    {
        string? email = (order.User?.Email ?? order.GuestEmail)?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(email))
        {
            return false;
        }
        return await subscribers.Query().AnyAsync(s => s.Email.ToLower() == email && !s.Unsubscribed);
    }

    private static AdminOrderDto ToAdminDto(Order o) => new(
        o.Id,
        o.Status,
        o.Total,
        o.CreatedAtUtc,
        o.User?.Email ?? o.GuestEmail ?? "Unknown",
        o.User is not null ? $"{o.User.FirstName} {o.User.LastName}" : null,
        o.Items.Select(i => new OrderItemDto(
            i.ProductId, i.ProductName, i.UnitPrice, i.Quantity
        )).ToList(),
        o.IsGift,
        o.GiftMessage,
        o.GiftTo,
        o.ShipName,
        string.IsNullOrWhiteSpace(o.ShipAddressLine1) && string.IsNullOrWhiteSpace(o.ShipPostcode)
            ? null
            : new OrderAddressDto(o.ShipAddressLine1, o.ShipAddressLine2, o.ShipCity, o.ShipCounty, o.ShipPostcode, o.ShipCountry),
        o.ShippingMethod
    );

    /// <summary>
    /// Copies the shipping details the buyer confirmed in Stripe Checkout onto the order: always the
    /// recipient name (our checkout form doesn't ask guests for one), and the address only when the
    /// order has none, so the address typed on our checkout form is never overwritten.
    /// </summary>
    public static void ApplyStripeShipping(Order order, Session session)
    {
        SessionCollectedInformationShippingDetails? shipping = session.CollectedInformation?.ShippingDetails;
        string? name = shipping?.Name ?? session.CustomerDetails?.Name;
        // The name typed on our checkout wins; Stripe's (often the cardholder's) only fills a gap.
        if (string.IsNullOrWhiteSpace(order.ShipName) && !string.IsNullOrWhiteSpace(name))
        {
            order.ShipName = Fit(name.Trim(), 200);
        }

        Address? address = shipping?.Address;
        if (address is null || !string.IsNullOrWhiteSpace(order.ShipAddressLine1))
        {
            return;
        }
        order.ShipAddressLine1 = Fit(address.Line1, 200);
        order.ShipAddressLine2 = Fit(address.Line2, 200);
        order.ShipCity = Fit(address.City, 100);
        order.ShipCounty = Fit(address.State, 100);
        order.ShipPostcode = Fit(address.PostalCode, 20);
        order.ShipCountry = Fit(address.Country, 100);
    }

    /// <summary>Why a checkout's delivery address can't be used, or null if it can.</summary>
    public static string? ValidateShippingAddress(OrderAddressDto? address)
    {
        if (address is null
            || string.IsNullOrWhiteSpace(address.AddressLine1)
            || string.IsNullOrWhiteSpace(address.City)
            || string.IsNullOrWhiteSpace(address.Postcode)
            || string.IsNullOrWhiteSpace(address.Country))
        {
            return "Please enter your delivery address: first line, town or city, postcode and country.";
        }
        return null;
    }

    private static readonly TimeZoneInfo UkTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    /// <summary>"14:05" for later today (UK time), otherwise "16 December at 14:05".</summary>
    public static string DescribeUkTime(DateTime utc)
    {
        DateTime uk = TimeZoneInfo.ConvertTimeFromUtc(utc, UkTime);
        DateTime today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, UkTime).Date;
        System.Globalization.CultureInfo gb = System.Globalization.CultureInfo.GetCultureInfo("en-GB");
        return uk.Date == today ? uk.ToString("HH:mm", gb) : uk.ToString("d MMMM 'at' HH:mm", gb);
    }

    /// <summary>Admin: keep every piece in this order for its buyer until <paramref name="untilUtc"/>. Only they can buy them meanwhile.</summary>
    public async Task<AdminOrderDto?> HoldForBuyerAsync(Guid orderId, DateTime untilUtc)
    {
        Order? order = await orders.Query().Include(o => o.Items).Include(o => o.User).FirstOrDefaultAsync(o => o.Id == orderId);
        string? email = CheckoutHoldService.Normalise(order?.User?.Email ?? order?.GuestEmail);
        if (order is null || email is null)
        {
            return null;
        }
        DateTime until = DateTime.SpecifyKind(untilUtc.ToUniversalTime(), DateTimeKind.Utc);
        foreach (OrderItem item in order.Items)
        {
            Product? product = await products.GetByIdAsync(item.ProductId);
            if (product is null || product.Status != ProductStatus.Live)
            {
                continue;
            }
            product.HeldForEmail = email;
            product.HeldUntilUtc = until;
            await products.UpdateAsync(product);
        }
        return await ToAdminDtoWithHoldAsync(order);
    }

    /// <summary>Admin: end the hold on this order's pieces for its buyer.</summary>
    public async Task<AdminOrderDto?> ReleaseHoldAsync(Guid orderId)
    {
        Order? order = await orders.Query().Include(o => o.Items).Include(o => o.User).FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null)
        {
            return null;
        }
        string? email = CheckoutHoldService.Normalise(order.User?.Email ?? order.GuestEmail);
        foreach (OrderItem item in order.Items)
        {
            Product? product = await products.GetByIdAsync(item.ProductId);
            if (product is null || product.HeldForEmail is null || product.HeldForEmail != email)
            {
                continue;
            }
            product.HeldForEmail = null;
            product.HeldUntilUtc = null;
            await products.UpdateAsync(product);
        }
        return await ToAdminDtoWithHoldAsync(order);
    }

    private async Task<AdminOrderDto> ToAdminDtoWithHoldAsync(Order order) =>
        (await WithHoldsAsync([order])).Single();

    /// <summary>Admin rows, each with when an admin hold for its buyer ends (if any of its pieces is held for them).</summary>
    private async Task<List<AdminOrderDto>> WithHoldsAsync(List<Order> rows)
    {
        List<Guid> productIds = rows.SelectMany(o => o.Items.Select(i => i.ProductId)).Distinct().ToList();
        DateTime now = DateTime.UtcNow;
        var held = await products.Query()
            .Where(p => productIds.Contains(p.Id) && p.HeldForEmail != null && p.HeldUntilUtc > now)
            .Select(p => new { p.Id, p.HeldForEmail, p.HeldUntilUtc })
            .ToListAsync();
        return rows.Select(o =>
        {
            string? email = CheckoutHoldService.Normalise(o.User?.Email ?? o.GuestEmail);
            DateTime? until = held
                .Where(h => h.HeldForEmail == email && o.Items.Any(i => i.ProductId == h.Id))
                .Select(h => h.HeldUntilUtc)
                .Max();
            return ToAdminDto(o) with { HeldUntilUtc = until };
        }).ToList();
    }

    private static string? Fit(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
