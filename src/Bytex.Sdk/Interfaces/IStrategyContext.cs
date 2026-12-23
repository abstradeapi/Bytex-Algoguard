using Bytex.Sdk.Models;

namespace Bytex.Sdk.Interfaces;

/// <summary>
/// Engine surface exposed to strategies and extensions. In live mode this is
/// backed by the venue adapters; in backtest/unit tests by an in-memory mock.
/// </summary>
public interface IStrategyContext
{
    IClock Clock { get; }

    /// <summary>Latest known tick for a symbol, used to price sub-orders.</summary>
    TickEvent? CurrentTick(string symbol);

    void SendOrder(OrderRequest request);

    bool CancelOrder(string clientOrderId);

    int CancelAllOrders();

    IReadOnlyList<Order> OpenOrders { get; }

    event Action<OrderFillEvent>? FillReceived;
}

public interface IVenueAdapter
{
    string Name { get; }
    bool CancelOrder(string clientOrderId);
    IReadOnlyCollection<Order> OpenOrders { get; }
    event Action<OrderFillEvent>? FillReceived;
}
