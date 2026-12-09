namespace Eden_Relics_BE.DTOs;

public record CreateOrderDto(
    List<CreateOrderItemDto> Items,
    string? GuestEmail,
    OrderAddressDto? ShippingAddress,
    OrderAddressDto? BillingAddress,
    string? ShippingMethod,
    bool IsGift = false,
    string? GiftMessage = null,
    string? GiftTo = null,
    string? DiscountCode = null,
    string? EarlyAccessToken = null
);

public record OrderAddressDto(
    string? AddressLine1,
    string? AddressLine2,
    string? City,
    string? County,
    string? Postcode,
    string? Country,
    string? FullName = null
);

public record CreateOrderItemDto(
    Guid ProductId,
    int Quantity
);

public record OrderDto(
    Guid Id,
    string Status,
    decimal Total,
    DateTime CreatedAtUtc,
    List<OrderItemDto> Items
);

public record OrderItemDto(
    Guid ProductId,
    string ProductName,
    decimal UnitPrice,
    int Quantity
);

public record CheckoutResponseDto(
    Guid OrderId,
    string CheckoutUrl
);

public record AdminOrderDto(
    Guid Id,
    string Status,
    decimal Total,
    DateTime CreatedAtUtc,
    string CustomerEmail,
    string? CustomerName,
    List<OrderItemDto> Items,
    bool IsGift = false,
    string? GiftMessage = null,
    string? GiftTo = null,
    string? ShipName = null,
    OrderAddressDto? ShippingAddress = null,
    string? ShippingMethod = null,
    DateTime? HeldUntilUtc = null
);

/// <summary>Hold an order's pieces for its buyer until this moment (UTC).</summary>
public record HoldOrderRequest(DateTime UntilUtc);

public record UpdateOrderStatusDto(
    string Status
);

public record SendInvoiceRequest(
    string? Platform
);
