using Bytex.AlgoGuard.Configuration;
using Bytex.AlgoGuard.Execution;
using Bytex.AlgoGuard.Execution.Interfaces;
using Bytex.AlgoGuard.Risk;
using Bytex.AlgoGuard.Risk.Interfaces;
using Bytex.Sdk.Interfaces;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard;

/// <summary>
/// Main facade: routes parent orders through TWAP/Iceberg slicing, applies
/// pre-trade risk gating to every sub-order, tracks realized slippage against
/// the arrival price, and enforces a global circuit breaker.
/// </summary>
public sealed class AlgoGuardEngine : IOrderGateway
{
    private readonly IStrategyContext _context;
    private readonly AlgoGuardConfig _config;
    private readonly RiskGuard _risk;
    private readonly CircuitBreaker _breaker;
    private readonly List<IExecutionAlgo> _algos = new();
    private readonly Dictionary<string, decimal> _arrivalPrices = new();

    public AlgoGuardEngine(IStrategyContext context, AlgoGuardConfig config)
    {
        _context = context;
        _config = config;
        _risk = new RiskGuard(config);
        _breaker = new CircuitBreaker(context, config);

        _context.FillReceived += OnFill;
        _breaker.Halted += _ => { foreach (var algo in _algos) algo.Cancel(); };
    }

    public IRiskGuard Risk => _risk;
    public CircuitBreaker Breaker => _breaker;
    public AlgoGuardConfig Config => _config;
    public bool IsHalted => _breaker.IsHalted;
    public IReadOnlyList<IExecutionAlgo> Algorithms => _algos;

    public event Action<OrderRequest>? SubOrderSubmitted;
    public event Action<string>? RiskBreached;
    public event Action<string>? Log;

    public TwapExecutionAlgo ExecuteTwap(ParentOrderRequest request)
    {
        var twap = new TwapExecutionAlgo(_context, this, _config);
        _algos.Add(twap);
        RegisterArrival(request);
        twap.StartParentOrder(request);
        Log?.Invoke($"TWAP started {request.Symbol} {request.Side} {request.TotalQuantity} in {request.SliceCount} slices");
        return twap;
    }

    public TwapExecutionAlgo ExecuteTwap(
        string symbol, OrderSide side, decimal totalQuantity, TimeSpan duration, TimeSpan sliceInterval)
        => ExecuteTwap(new ParentOrderRequest
        {
            Symbol = symbol,
            Side = side,
            TotalQuantity = totalQuantity,
            Duration = duration,
            SliceInterval = sliceInterval
        });

    public IcebergExecutionAlgo ExecuteIceberg(
        ParentOrderRequest request, decimal visibleFraction = 0.2m)
    {
        var iceberg = new IcebergExecutionAlgo(_context, this, _config, visibleFraction);
        _algos.Add(iceberg);
        RegisterArrival(request);
        iceberg.StartParentOrder(request);
        Log?.Invoke($"Iceberg started {request.Symbol} {request.Side} {request.TotalQuantity} visible {visibleFraction:P0}");
        return iceberg;
    }

    /// <summary>Feeds a market tick to all running execution algorithms.</summary>
    public void OnTick(TickEvent tick)
    {
        if (_breaker.IsHalted)
        {
            return;
        }

        // If a parent order started before the first tick arrived, pin the arrival
        // benchmark to the first observed mid so slippage is measured from there.
        if (!_arrivalPrices.ContainsKey(tick.Symbol) && tick.Mid > 0m)
        {
            _arrivalPrices[tick.Symbol] = tick.Mid;
            _risk.SetArrivalPrice(tick.Mid, true);
        }

        foreach (var algo in _algos.ToArray())
        {
            algo.OnTick(tick);
        }
    }

    public bool TrySend(OrderRequest request)
    {
        if (_breaker.IsHalted)
        {
            return false;
        }

        var reference = ReferencePriceFor(request);
        if (!_risk.CheckPreTrade(request, reference, out var reason))
        {
            Log?.Invoke($"Pre-trade rejected: {reason}");
            if (_config.EmergencyHaltOnBreach)
            {
                Breach(reason ?? "Pre-trade risk breach");
            }

            return false;
        }

        _context.SendOrder(request);
        SubOrderSubmitted?.Invoke(request);
        return true;
    }

    public bool Cancel(string clientOrderId) => _context.CancelOrder(clientOrderId);

    public void HaltAll(string reason = "Manual halt")
    {
        _breaker.Halt(reason);
        Log?.Invoke($"HALT: {reason}");
    }

    public void Resume() => _breaker.Resume();

    private void OnFill(OrderFillEvent fill)
    {
        var breached = _risk.RecordExecution(fill.Price, fill.Quantity, fill.Side == OrderSide.Buy);
        foreach (var algo in _algos)
        {
            algo.OnOrderFill(fill);
        }

        if (breached && !_breaker.IsHalted)
        {
            Breach($"Slippage breach: {_risk.RealizedSlippageBps:F2} bps > limit {_config.MaxSlippageBps} bps");
        }
    }

    private void Breach(string reason)
    {
        RiskBreached?.Invoke(reason);
        Log?.Invoke($"RISK BREACH: {reason}");
        if (_config.EmergencyHaltOnBreach)
        {
            _breaker.Halt(reason);
        }
    }

    private void RegisterArrival(ParentOrderRequest request)
    {
        var tick = _context.CurrentTick(request.Symbol);
        var arrival = request.LimitPrice ?? tick?.Mid ?? 0m;
        if (arrival > 0m)
        {
            _arrivalPrices[request.Symbol] = arrival;
            _risk.SetArrivalPrice(arrival, request.Side == OrderSide.Buy);
        }
    }

    private decimal ReferencePriceFor(OrderRequest request)
    {
        if (_arrivalPrices.TryGetValue(request.Symbol, out var arrival))
        {
            return arrival;
        }

        return _context.CurrentTick(request.Symbol)?.Mid ?? 0m;
    }
}
