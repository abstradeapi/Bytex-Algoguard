using Bytex.Sdk.Interfaces;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Adapters;

/// <summary>
/// Live IStrategyContext backed by a testnet venue adapter. The app pushes
/// market ticks via <see cref="UpdateTick"/> and fills flow back from the adapter.
/// </summary>
public sealed class LiveStrategyContext : IStrategyContext
{
    private readonly IVenueAdapter _adapter;
    private readonly Dictionary<string, TickEvent> _ticks = new();
    private readonly Dictionary<string, Order> _orders = new();

    public LiveStrategyContext(IVenueAdapter adapter, IClock? clock = null)
    {
        _adapter = adapter;
        Clock = clock ?? new SystemClock();
        _adapter.FillReceived += OnAdapterFill;
    }

    public IClock Clock { get; }

    public event Action<OrderFillEvent>? FillReceived;

    public IReadOnlyList<Order> OpenOrders => _orders.Values
        .Concat(_adapter.OpenOrders)
        .Where(o => o.Status is OrderStatus.Open or OrderStatus.PartiallyFilled)
        .ToArray();

    public TickEvent? CurrentTick(string symbol) => _ticks.TryGetValue(symbol, out var t) ? t : null;

    public void UpdateTick(TickEvent tick) => _ticks[tick.Symbol] = tick;

    public void SendOrder(OrderRequest request)
    {
        var order = new Order
        {
            OrderId = request.ClientOrderId,
            ClientOrderId = request.ClientOrderId,
            Symbol = request.Symbol,
            Side = request.Side,
            Type = request.OrderType,
            Price = request.Price,
            Quantity = request.Quantity,
            Status = OrderStatus.Open
        };

        _orders[request.ClientOrderId] = order;

        if (_adapter is BinanceSpotTestnetAdapter spot)
        {
            var id = spot.PlaceOrderAsync(request).GetAwaiter().GetResult();
            // Poll briefly: a marketable order can take a moment to report as filled.
            for (var attempt = 0; attempt < 20; attempt++)
            {
                spot.PollOrderAsync(id).GetAwaiter().GetResult();
                var tracked = _orders.TryGetValue(request.ClientOrderId, out var t) ? t : null;
                if (tracked is not null && tracked.Status is not (OrderStatus.Open or OrderStatus.PartiallyFilled))
                {
                    break;
                }

                Thread.Sleep(150);
            }
        }
        else if (_adapter is BinanceFuturesTestnetAdapter binance)
        {
            binance.PlaceOrderAsync(request).GetAwaiter().GetResult();
        }
        else if (_adapter is BybitTestnetAdapter bybit)
        {
            bybit.PlaceOrderAsync(request).GetAwaiter().GetResult();
        }
    }

    public bool CancelOrder(string clientOrderId)
    {
        if (_orders.TryGetValue(clientOrderId, out var order))
        {
            order.Status = OrderStatus.Cancelled;
        }

        return _adapter.CancelOrder(clientOrderId);
    }

    public int CancelAllOrders()
    {
        var count = 0;
        foreach (var order in OpenOrders.ToArray())
        {
            if (_adapter.CancelOrder(order.ClientOrderId))
            {
                count++;
            }

            _orders.TryGetValue(order.ClientOrderId, out var tracked);
            if (tracked is not null)
            {
                tracked.Status = OrderStatus.Cancelled;
            }
        }

        return count;
    }

    private void OnAdapterFill(OrderFillEvent fill)
    {
        if (_orders.TryGetValue(fill.ClientOrderId, out var order))
        {
            order.FilledQuantity += fill.Quantity;
            order.Status = order.Remaining == 0m ? OrderStatus.Filled : OrderStatus.PartiallyFilled;
        }

        FillReceived?.Invoke(fill);
    }
}
