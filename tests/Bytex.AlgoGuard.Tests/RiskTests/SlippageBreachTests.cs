using Bytex.AlgoGuard;
using Bytex.AlgoGuard.Configuration;
using Bytex.AlgoGuard.Risk;
using Bytex.Sdk.Models;
using Bytex.Sdk.Testing;
using Xunit;

namespace Bytex.AlgoGuard.Tests.RiskTests;

public class SlippageBreachTests
{
    [Fact]
    public void SlippageMonitor_Flags_Breach_When_Over_Limit()
    {
        var monitor = new SlippageMonitor(new AlgoGuardConfig { MaxSlippageBps = 50m });
        monitor.SetArrivalPrice(100m);
        monitor.SetSide(true);

        var breached = monitor.RecordExecution(fillPrice: 101m, fillQty: 1m, isBuy: true);

        Assert.True(breached);
        Assert.Equal(100m, monitor.RealizedSlippageBps, 3);
        Assert.True(monitor.IsBreached);
    }

    [Fact]
    public void Engine_Halts_And_Cancels_On_Slippage_Breach()
    {
        var clock = new ManualClock(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var mock = new MockStrategyContext(clock);
        mock.SetTick(new TickEvent
        {
            Symbol = "BTCUSDT",
            Timestamp = clock.CurrentTime,
            BestBid = 50_000m,
            BestAsk = 50_010m
        });

        var engine = new AlgoGuardEngine(mock, new AlgoGuardConfig
        {
            MaxSlippageBps = 50m,
            EnableJitter = false,
            EmergencyHaltOnBreach = true
        });

        engine.ExecuteTwap(new ParentOrderRequest
        {
            Symbol = "BTCUSDT",
            Side = OrderSide.Buy,
            TotalQuantity = 10m,
            Duration = TimeSpan.FromMinutes(10),
            SliceInterval = TimeSpan.FromMinutes(1)
        });

        engine.OnTick(new TickEvent
        {
            Symbol = "BTCUSDT",
            Timestamp = clock.CurrentTime,
            BestBid = 50_000m,
            BestAsk = 50_010m
        });

        Assert.Single(mock.OpenOrders);

        // Fill the resting order at a price 1% above arrival (100 bps > 50 bps limit).
        var order = mock.OpenOrders[0];
        mock.FillOrder(order, order.Remaining, order.Price * 1.01m);

        Assert.True(engine.IsHalted);
        Assert.Empty(mock.OpenOrders);
    }
}
