using Bytex.Sdk.Interfaces;
using Bytex.Sdk.Models;

namespace Bytex.Sdk.Testing;

/// <summary>
/// In-memory IStrategyContext used for deterministic backtests and unit tests.
/// Sub-orders are recorded in <see cref="SentOrders"/>; resting limit orders can be
/// matched against ticks via <see cref="MatchRestingOrders"/> or filled manually.
/// </summary>
public sealed class MockStrategyContext : IStrategyContext
{
    private readonly Dictionary<string, TickEvent> _ticks = new();
    private readonly List<Order> _open = new();
    private readonly List<OrderFillEvent> _fills = new();
    private int _orderIdSeq;

    public MockStrategyContext(ManualClock clock) => Clock = clock;

    public MockStrategyContext(DateTime? start = null)
        : this(new ManualClock(start ?? new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)))
    {
    }

    public ManualClock ManualClock => (ManualClock)Clock;

    public IClock Clock { get; }

    public List<OrderRequest> SentOrders { get; } = new();

    public IReadOnlyList<OrderFillEvent> Fills => _fills;

    public IReadOnlyList<Order> OpenOrders => _open.ToArray();

    public event Action<OrderFillEvent>? FillReceived;

    public TickEvent? CurrentTick(string symbol) => _ticks.TryGetValue(symbol, out var tick) ? tick : null;

    public void SetTick(TickEvent tick) => _ticks[tick.Symbol] = tick;

    public void SendOrder(OrderRequest request)
    {
        SentOrders.Add(request);

        var order = new Order
        {
            OrderId = $"MOCK-{++_orderIdSeq}",
            ClientOrderId = request.ClientOrderId,
            Symbol = request.Symbol,
            Side = request.Side,
            Type = request.OrderType,
            Price = request.Price,
            Quantity = request.Quantity,
            Status = OrderStatus.Open
        };
        _open.Add(order);

        if (request.OrderType == OrderType.Market)
        {
            var tick = CurrentTick(request.Symbol);
            var price = request.Price > 0 ? request.Price : tick?.Mid ?? 0m;
            FillOrder(order, order.Quantity, price);
        }
    }

    public bool CancelOrder(string clientOrderId)
    {
        var order = _open.FirstOrDefault(o => o.ClientOrderId == clientOrderId);
        if (order is null)
        {
            return false;
        }

        _open.Remove(order);
        order.Status = OrderStatus.Cancelled;
        return true;
    }

    public int CancelAllOrders()
    {
        var count = _open.Count;
        foreach (var order in _open)
        {
            order.Status = OrderStatus.Cancelled;
        }

        _open.Clear();
        return count;
    }

    public void FillOrder(Order order, decimal quantity, decimal price)
    {
        var qty = Math.Min(quantity, order.Remaining);
        if (qty <= 0)
        {
            return;
        }

        order.FilledQuantity += qty;
        if (order.Remaining == 0)
        {
            order.Status = OrderStatus.Filled;
            _open.Remove(order);
        }
        else
        {
            order.Status = OrderStatus.PartiallyFilled;
        }

        var fill = new OrderFillEvent
        {
            Symbol = order.Symbol,
            Side = order.Side,
            Price = price,
            Quantity = qty,
            Timestamp = Clock.CurrentTime,
            ClientOrderId = order.ClientOrderId,
            OrderId = order.OrderId
        };

        _fills.Add(fill);
        FillReceived?.Invoke(fill);
    }

    /// <summary>
    /// Fills any resting limit orders crossed by <paramref name="tick"/>.
    /// Buys fill when the bid trades at or below the limit; sells when the ask is at or above.
    /// </summary>
    public int MatchRestingOrders(TickEvent tick)
    {
        var filled = 0;
        foreach (var order in _open.Where(o => o.Symbol == tick.Symbol).ToArray())
        {
            if (order.Type != OrderType.Limit)
            {
                continue;
            }

            // A resting passive order fills once price trades through it:
            // a bid fills when the market trades down to it; an ask when price trades up to it.
            var crossed = order.Side == OrderSide.Buy
                ? tick.BestBid <= order.Price
                : tick.BestAsk >= order.Price;

            if (crossed)
            {
                FillOrder(order, order.Remaining, order.Price);
                filled++;
            }
        }

        return filled;
    }
}
