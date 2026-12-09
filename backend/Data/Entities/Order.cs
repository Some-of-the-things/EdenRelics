namespace Eden_Relics_BE.Data.Entities;

public class Order : BaseEntity
{
    public Guid? UserId { get; set; }
    public User? User { get; set; }
    public string? GuestEmail { get; set; }
    public string Status { get; set; } = "Pending";
    public decimal Total { get; set; }
    public string? StripeSessionId { get; set; }

    /// <summary>When Stripe's payment page for this order closes. Until then its pieces are held (see CheckoutHoldService).</summary>
    public DateTime? CheckoutExpiresAtUtc { get; set; }
    public List<OrderItem> Items { get; set; } = [];

    // Shipping
    public string? ShippingMethod { get; set; }
    public decimal ShippingCost { get; set; }

    // Shipping address
    /// <summary>Recipient name, typed on our checkout (older orders: from Stripe Checkout, if at all).</summary>
    public string? ShipName { get; set; }
    public string? ShipAddressLine1 { get; set; }
    public string? ShipAddressLine2 { get; set; }
    public string? ShipCity { get; set; }
    public string? ShipCounty { get; set; }
    public string? ShipPostcode { get; set; }
    public string? ShipCountry { get; set; }

    // Billing address
    public string? BillAddressLine1 { get; set; }
    public string? BillAddressLine2 { get; set; }
    public string? BillCity { get; set; }
    public string? BillCounty { get; set; }
    public string? BillPostcode { get; set; }
    public string? BillCountry { get; set; }

    public DateTime? ReviewRequestSentAtUtc { get; set; }

    /// <summary>When the one gentle reminder to review went out, if it did.</summary>
    public DateTime? ReviewReminderSentAtUtc { get; set; }

    /// <summary>The sign-up discount code used on this order, if any (see <see cref="DiscountCode"/>).</summary>
    public string? DiscountCode { get; set; }

    /// <summary>Money taken off the items by <see cref="DiscountCode"/>. <see cref="Total"/> is already net of it.</summary>
    public decimal DiscountAmount { get; set; }

    /// <summary>When the order was first marked Shipped (or Delivered). The review request goes out a set number of days later.</summary>
    public DateTime? DispatchedAtUtc { get; set; }

    /// <summary>Secret in the review link emailed to the buyer, so they can review without signing in.</summary>
    public string? ReviewToken { get; set; }

    // Gift option (website checkout only). Both text fields are buyer-typed and untrusted:
    // HTML-encode them wherever they're rendered and never put them in a URL.
    public bool IsGift { get; set; }
    /// <summary>Printed on the back of the gift card. Plain text, at most <see cref="GiftMessageMaxLength"/> characters.</summary>
    public string? GiftMessage { get; set; }
    /// <summary>The recipient's first name, at most <see cref="GiftToMaxLength"/> characters.</summary>
    public string? GiftTo { get; set; }

    public const int GiftMessageMaxLength = 200;
    public const int GiftToMaxLength = 40;
}

public class OrderItem
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    /// <summary>The seller of this line item, snapshotted at checkout. An order can span multiple
    /// sellers, so per-seller subtotals, payout transfers and notifications are computed from this.</summary>
    public Guid SellerId { get; set; }

    public string ProductName { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
}
