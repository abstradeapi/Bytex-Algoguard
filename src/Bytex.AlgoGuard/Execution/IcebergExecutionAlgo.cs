using Bytex.AlgoGuard.Configuration;
using Bytex.AlgoGuard.Execution.Interfaces;
using Bytex.Sdk.Interfaces;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Execution;

/// <summary>
/// Iceberg execution: displays a fraction of the parent quantity as a resting
/// limit order and refreshes the visible slice as fills arrive.
/// </summary>
public sealed class IcebergExecutionAlgo : IExecutionAlgo
{
    private readonly IStrategyContext _context;
    private readonly IOrderGateway _gateway;
    private readonly AlgoGuardConfig _config;
    private readonly decimal _visibleFraction;

    private ParentOrderRequest? _parentOrder;
    private decimal _remainingVisibleCapacity;
    private decimal _displayedQuantity;
    private string? _activeClientOrderId;

    public IcebergExecutionAlgo(
        IStrategyContext context,
        IOrderGateway gateway,
        AlgoGuardConfig config,
        decimal visibleFraction = 0.2m)
    {
        _context = context;
        _gateway = gateway;
        _config = config;
        _visibleFraction = Math.Clamp(visibleFraction, 0.01m, 1m);
    }

    public string AlgoId { get; } = Guid.NewGuid().ToString("N")[..8];
    public bool IsActive { get; private set; }

    public void StartParentOrder(ParentOrderRequest parentOrder)
    {
        _parentOrder = parentOrder;
        _remainingVisibleCapacity = parentOrder.TotalQuantity;
        IsActive = true;
        RefreshVisibleSlice(_context.CurrentTick(parentOrder.Symbol));
    }

    public void OnTick(TickEvent tick)
    {
        if (!IsActive || _parentOrder is null || tick.Symbol != _parentOrder.Symbol)
        {
            return;
        }

        if (_activeClientOrderId is null && _remainingVisibleCapacity > 0m)
        {
            RefreshVisibleSlice(tick);
        }
    }

    public void OnOrderFill(OrderFillEvent fill)
    {
        if (!IsActive || _parentOrder is null || fill.Symbol != _parentOrder.Symbol)
        {
            return;
        }

        if (fill.ClientOrderId != _activeClientOrderId)
        {
            return;
        }

        _remainingVisibleCapacity -= fill.Quantity;
        _displayedQuantity -= fill.Quantity;
        _activeClientOrderId = null;

        if (_remainingVisibleCapacity <= 0m)
        {
            IsActive = false;
            return;
        }

        RefreshVisibleSlice(_context.CurrentTick(_parentOrder.Symbol));
    }

    public void Cancel()
    {
        if (_activeClientOrderId is not null)
        {
            _gateway.Cancel(_activeClientOrderId);
            _activeClientOrderId = null;
        }

        IsActive = false;
    }

    private void RefreshVisibleSlice(TickEvent? tick)
    {
        if (_parentOrder is null || _remainingVisibleCapacity <= 0m)
        {
            return;
        }

        var qty = Math.Min(_parentOrder.TotalQuantity * _visibleFraction, _remainingVisibleCapacity);
        if (qty <= 0m)
        {
            return;
        }

        var price = _parentOrder.LimitPrice
                    ?? (tick is not null
                        ? AdaptivePricer.CalculateLimitPrice(tick, _parentOrder.Side, _config)
                        : 0m);

        var request = new OrderRequest
        {
            Symbol = _parentOrder.Symbol,
            Side = _parentOrder.Side,
            Quantity = qty,
            Price = price,
            OrderType = OrderType.Limit,
            ClientOrderId = $"{AlgoId}_ice_{Guid.NewGuid().ToString("N")[..8]}"
        };

        if (!_gateway.TrySend(request))
        {
            IsActive = false;
            return;
        }

        _displayedQuantity = qty;
        _activeClientOrderId = request.ClientOrderId;
    }
}
