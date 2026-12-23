namespace Bytex.Sdk.Models;

public enum OrderSide
{
    Buy,
    Sell
}

public enum OrderType
{
    Market,
    Limit
}

public enum OrderStatus
{
    Pending,
    Open,
    PartiallyFilled,
    Filled,
    Cancelled,
    Rejected
}

public sealed class TickEvent
{
    public required string Symbol { get; init; }
    public required DateTime Timestamp { get; init; }
    public required decimal BestBid { get; init; }
    public required decimal BestAsk { get; init; }
    public decimal Last { get; init; }

    public decimal Mid => (BestBid + BestAsk) / 2m;
}

public sealed class OrderRequest
{
    public required string Symbol { get; init; }
    public required OrderSide Side { get; init; }
    public required decimal Quantity { get; init; }
    public required decimal Price { get; init; }
    public required OrderType OrderType { get; init; }
    public required string ClientOrderId { get; init; }
}

public sealed class OrderFillEvent
{
    public required string Symbol { get; init; }
    public required OrderSide Side { get; init; }
    public required decimal Price { get; init; }
    public required decimal Quantity { get; init; }
    public required DateTime Timestamp { get; init; }
    public string ClientOrderId { get; init; } = string.Empty;
    public string OrderId { get; init; } = string.Empty;
}

public sealed class ParentOrderRequest
{
    public required string Symbol { get; init; }
    public required OrderSide Side { get; init; }
    public required decimal TotalQuantity { get; init; }
    public required TimeSpan Duration { get; init; }
    public required TimeSpan SliceInterval { get; init; }
    public decimal? LimitPrice { get; init; }

    public int SliceCount => Math.Max(1, (int)Math.Floor(Duration.TotalMilliseconds / Math.Max(1, SliceInterval.TotalMilliseconds)));
}

public sealed class Order
{
    public string OrderId { get; init; } = string.Empty;
    public required string ClientOrderId { get; init; }
    public required string Symbol { get; init; }
    public required OrderSide Side { get; init; }
    public required OrderType Type { get; init; }
    public required decimal Price { get; set; }
    public required decimal Quantity { get; init; }
    public decimal FilledQuantity { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public decimal Remaining => Quantity - FilledQuantity;
}
