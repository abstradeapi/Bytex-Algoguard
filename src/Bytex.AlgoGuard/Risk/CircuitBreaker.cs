using Bytex.AlgoGuard.Configuration;
using Bytex.AlgoGuard.Execution.Interfaces;
using Bytex.AlgoGuard.Risk.Interfaces;
using Bytex.Sdk.Interfaces;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Risk;

public sealed class CircuitBreaker
{
    private readonly IStrategyContext _context;
    private readonly AlgoGuardConfig _config;

    public CircuitBreaker(IStrategyContext context, AlgoGuardConfig config)
    {
        _context = context;
        _config = config;
    }

    public bool IsHalted { get; private set; }
    public string? HaltReason { get; private set; }

    public event Action<string>? Halted;

    public void Halt(string reason)
    {
        if (IsHalted)
        {
            return;
        }

        IsHalted = true;
        HaltReason = reason;

        if (_config.AutoCancelOpenOrdersOnHalt)
        {
            _context.CancelAllOrders();
        }

        if (_config.FlattenPositionsOnHalt)
        {
            Flatten();
        }

        Halted?.Invoke(reason);
    }

    public void Resume()
    {
        IsHalted = false;
        HaltReason = null;
    }

    private void Flatten()
    {
        foreach (var order in _context.OpenOrders.ToArray())
        {
            _context.CancelOrder(order.ClientOrderId);
        }
    }
}

public sealed class RiskGuard : IRiskGuard
{
    private readonly AlgoGuardConfig _config;
    private readonly SlippageMonitor _slippage;

    public RiskGuard(AlgoGuardConfig config)
    {
        _config = config;
        _slippage = new SlippageMonitor(config);
    }

    public decimal RealizedSlippageBps => _slippage.RealizedSlippageBps;
    public bool IsBreached => _slippage.IsBreached;
    public SlippageMonitor Slippage => _slippage;

    public void SetArrivalPrice(decimal arrivalPrice, bool isBuy)
    {
        _slippage.SetArrivalPrice(arrivalPrice);
        _slippage.SetSide(isBuy);
    }

    public bool RecordExecution(decimal fillPrice, decimal fillQty, bool isBuy)
        => _slippage.RecordExecution(fillPrice, fillQty, isBuy);

    public bool CheckPreTrade(OrderRequest order, decimal referencePrice, out string? reason)
    {
        reason = null;

        if (IsBreached)
        {
            reason = $"Risk guard already breached ({RealizedSlippageBps:F2} bps > {_config.MaxSlippageBps} bps)";
            return false;
        }

        if (referencePrice > 0m && order.Price > 0m)
        {
            var signed = order.Side == OrderSide.Buy
                ? order.Price - referencePrice
                : referencePrice - order.Price;
            var projectedBps = signed / referencePrice * 10_000m;

            if (projectedBps > _config.MaxSlippageBps)
            {
                reason = $"Projected slippage {projectedBps:F2} bps exceeds limit {_config.MaxSlippageBps} bps";
                return false;
            }
        }

        return true;
    }

    public void Reset() => _slippage.Reset();
}
