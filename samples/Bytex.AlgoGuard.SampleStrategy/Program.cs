using Bytex.AlgoGuard.Configuration;
using Bytex.AlgoGuard.SampleStrategy;
using Bytex.Sdk.Models;
using Bytex.Sdk.Testing;

// Runnable backtest using the sample strategy with an in-memory BYTEX context.
var clock = new ManualClock(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
var context = new MockStrategyContext(clock);
context.SetTick(new TickEvent
{
    Symbol = "BTCUSDT",
    Timestamp = clock.CurrentTime,
    BestBid = 50_000m,
    BestAsk = 50_010m
});

var config = new AlgoGuardConfig
{
    MaxSlippageBps = 50m,
    EnableJitter = true,
    QuantityJitterPct = 0.10,
    TimeJitterPct = 0.15,
    EmergencyHaltOnBreach = true
};

var strategy = new SampleQuantStrategy(context, config);
strategy.OnInit();
strategy.OnSignal(new SignalEvent("BTCUSDT", OrderSide.Buy, 10m));

for (var i = 0; i < 600; i++)
{
    clock.SetTime(clock.CurrentTime.AddSeconds(1));
    var price = 50_000m + (i % 3 - 1) * 0.5m;
    var tick = new TickEvent
    {
        Symbol = "BTCUSDT",
        Timestamp = clock.CurrentTime,
        BestBid = price - 5m,
        BestAsk = price + 5m,
        Last = price
    };

    context.SetTick(tick);
    context.MatchRestingOrders(tick);
    strategy.Engine.OnTick(tick);
}

Console.WriteLine($"Sample strategy finished. Halted={strategy.Engine.IsHalted} " +
                  $"Slippage={strategy.Engine.Risk.RealizedSlippageBps:F2}bps " +
                  $"Orders={context.SentOrders.Count}");
