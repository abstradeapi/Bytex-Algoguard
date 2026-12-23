using Bytex.AlgoGuard.Configuration;
using Bytex.AlgoGuard.Execution.Interfaces;
using Bytex.Sdk.Interfaces;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Execution;

/// <summary>
/// Deterministic TWAP slicer. All timing derives from <see cref="IStrategyContext.Clock"/>
/// so identical tick sequences yield identical sub-order schedules in backtest and live.
/// </summary>
public sealed class TwapExecutionAlgo : IExecutionAlgo
{
    private readonly IStrategyContext _context;
    private readonly IOrderGateway _gateway;
    private readonly AlgoGuardConfig _config;
    private readonly Random _rng;

    private ParentOrderRequest? _parentOrder;
    private decimal _remainingQuantity;
    private DateTime _nextSliceTime;
    private int _totalSlices;
    private int _submittedSlices;
    private decimal _baseSliceQuantity;

    public TwapExecutionAlgo(IStrategyContext context, IOrderGateway gateway, AlgoGuardConfig config)
    {
        _context = context;
        _gateway = gateway;
        _config = config;
        _rng = new Random(config.RandomSeed);
    }

    public string AlgoId { get; } = Guid.NewGuid().ToString("N")[..8];
    public bool IsActive { get; private set; }
    public int TotalSlices => _totalSlices;
    public int SubmittedSlices => _submittedSlices;

    public void StartParentOrder(ParentOrderRequest parentOrder)
    {
        _parentOrder = parentOrder;
        _remainingQuantity = parentOrder.TotalQuantity;
        _totalSlices = parentOrder.SliceCount;
        _baseSliceQuantity = parentOrder.TotalQuantity / _totalSlices;
        _submittedSlices = 0;
        _nextSliceTime = _context.Clock.CurrentTime;
        IsActive = true;
    }

    public void OnTick(TickEvent tick)
    {
        if (!IsActive || _parentOrder is null || _remainingQuantity <= 0m)
        {
            return;
        }

        if (tick.Symbol != _parentOrder.Symbol)
        {
            return;
        }

        if (_context.Clock.CurrentTime < _nextSliceTime)
        {
            return;
        }

        EmitNextSlice(tick);
    }

    private void EmitNextSlice(TickEvent tick)
    {
        var isLastSlice = _submittedSlices + 1 >= _totalSlices;
        var qty = isLastSlice
            ? _remainingQuantity
            : Math.Min(CalculateJitteredQuantity(_baseSliceQuantity), _remainingQuantity);

        if (qty <= 0m)
        {
            IsActive = false;
            return;
        }

        var price = _parentOrder!.LimitPrice
                    ?? (tick is not null
                        ? AdaptivePricer.CalculateLimitPrice(tick, _parentOrder.Side, _config)
                        : 0m);

        var order = new OrderRequest
        {
            Symbol = _parentOrder.Symbol,
            Side = _parentOrder.Side,
            Quantity = qty,
            Price = price,
            OrderType = OrderType.Limit,
            ClientOrderId = $"{AlgoId}_twap_{_submittedSlices}"
        };

        if (!_gateway.TrySend(order))
        {
            IsActive = false;
            return;
        }

        _remainingQuantity -= qty;
        _submittedSlices++;

        if (_remainingQuantity <= 0m || _submittedSlices >= _totalSlices)
        {
            IsActive = false;
            return;
        }

        var interval = CalculateJitteredInterval(_parentOrder.SliceInterval);
        _nextSliceTime = _context.Clock.CurrentTime + interval;
    }

    private decimal CalculateJitteredQuantity(decimal baseQty)
    {
        if (!_config.EnableJitter)
        {
            return baseQty;
        }

        var factor = 1.0 + (_rng.NextDouble() * 2 - 1) * _config.QuantityJitterPct;
        return Math.Round(baseQty * (decimal)factor, 6);
    }

    private TimeSpan CalculateJitteredInterval(TimeSpan baseInterval)
    {
        if (!_config.EnableJitter)
        {
            return baseInterval;
        }

        var factor = 1.0 + (_rng.NextDouble() * 2 - 1) * _config.TimeJitterPct;
        return TimeSpan.FromMilliseconds(baseInterval.TotalMilliseconds * Math.Max(0.01, factor));
    }

    public void OnOrderFill(OrderFillEvent fill)
    {
        if (_parentOrder is null || fill.Symbol != _parentOrder.Symbol)
        {
            return;
        }

        if (_remainingQuantity <= 0m && !IsActive)
        {
            return;
        }
    }

    public void Cancel() => IsActive = false;
}
