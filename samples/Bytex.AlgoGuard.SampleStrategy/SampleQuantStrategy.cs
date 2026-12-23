using Bytex.AlgoGuard;
using Bytex.AlgoGuard.Configuration;
using Bytex.Sdk.Interfaces;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.SampleStrategy;

/// <summary>
/// Reference strategy demonstrating two-line AlgoGuard integration around a
/// BYTEX strategy context.
/// </summary>
public sealed class SampleQuantStrategy
{
    private readonly IStrategyContext _context;
    private readonly AlgoGuardEngine _algoGuard;

    public SampleQuantStrategy(IStrategyContext context, AlgoGuardConfig? config = null)
    {
        _context = context;
        _algoGuard = new AlgoGuardEngine(context, config ?? new AlgoGuardConfig
        {
            MaxSlippageBps = 50m,
            EnableJitter = true,
            EmergencyHaltOnBreach = true
        });

        _algoGuard.Log += Console.WriteLine;
    }

    public AlgoGuardEngine Engine => _algoGuard;

    public void OnInit()
    {
        Console.WriteLine("SampleQuantStrategy initialized");
    }

    public void OnSignal(SignalEvent signal)
    {
        _algoGuard.ExecuteTwap(new ParentOrderRequest
        {
            Symbol = signal.Symbol,
            Side = signal.Side,
            TotalQuantity = signal.Quantity,
            Duration = TimeSpan.FromMinutes(15),
            SliceInterval = TimeSpan.FromMinutes(1)
        });
    }
}

public sealed record SignalEvent(string Symbol, OrderSide Side, decimal Quantity);
