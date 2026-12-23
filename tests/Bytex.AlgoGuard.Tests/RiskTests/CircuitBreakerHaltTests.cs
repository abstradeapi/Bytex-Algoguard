using Bytex.AlgoGuard;
using Bytex.AlgoGuard.Configuration;
using Bytex.AlgoGuard.Control;
using Bytex.AlgoGuard.Risk;
using Bytex.Sdk.Models;
using Bytex.Sdk.Testing;
using Xunit;

namespace Bytex.AlgoGuard.Tests.RiskTests;

public class CircuitBreakerHaltTests
{
    [Fact]
    public void CircuitBreaker_Halt_Cancels_All_Open_Orders_And_Blocks_New()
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
            EnableJitter = false
        });

        engine.ExecuteTwap("BTCUSDT", OrderSide.Buy, 10m, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(1));
        engine.OnTick(new TickEvent { Symbol = "BTCUSDT", Timestamp = clock.CurrentTime, BestBid = 50_000m, BestAsk = 50_010m });
        Assert.NotEmpty(mock.OpenOrders);

        engine.HaltAll("test halt");

        Assert.True(engine.IsHalted);
        Assert.Empty(mock.OpenOrders);

        // New sub-orders are rejected while halted.
        var accepted = engine.TrySend(new OrderRequest
        {
            Symbol = "BTCUSDT",
            Side = OrderSide.Buy,
            Quantity = 1m,
            Price = 50_000m,
            OrderType = OrderType.Limit,
            ClientOrderId = "after-halt"
        });

        Assert.False(accepted);
        Assert.Empty(mock.OpenOrders);
    }

    [Fact]
    public void Resume_Clears_Halt_State()
    {
        var breaker = new CircuitBreaker(new MockStrategyContext(), new AlgoGuardConfig());
        breaker.Halt("x");
        Assert.True(breaker.IsHalted);
        breaker.Resume();
        Assert.False(breaker.IsHalted);
    }

    [Fact]
    public void Cli_Controller_Halt_Status_Resume_RoundTrip()
    {
        var clock = new ManualClock(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var mock = new MockStrategyContext(clock);
        mock.SetTick(new TickEvent { Symbol = "BTCUSDT", Timestamp = clock.CurrentTime, BestBid = 50_000m, BestAsk = 50_010m });

        var engine = new AlgoGuardEngine(mock, new AlgoGuardConfig { MaxSlippageBps = 50m, EnableJitter = false });
        engine.ExecuteTwap("BTCUSDT", OrderSide.Buy, 10m, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(1));

        var controller = new AlgoGuardController(engine, new Bytex.AlgoGuard.Adapters.LiveStrategyContext(new NoopAdapter()));

        var haltOut = controller.Execute(AlgoGuardCommand.Parse(new[] { "halt", "spike", "detected" }));
        Assert.Equal("HALTED: spike detected", haltOut);
        Assert.True(controller.IsHalted);

        var statusOut = controller.Execute(AlgoGuardCommand.Parse(new[] { "status" }));
        Assert.Contains("Halted=True", statusOut);

        Assert.Equal("RESUMED", controller.Execute(AlgoGuardCommand.Parse(new[] { "resume" })));
        Assert.False(controller.IsHalted);
    }

    private sealed class NoopAdapter : Bytex.Sdk.Interfaces.IVenueAdapter
    {
        public string Name => "Noop";
        public bool CancelOrder(string clientOrderId) => true;
        public IReadOnlyCollection<Order> OpenOrders => Array.Empty<Order>();
        public event Action<OrderFillEvent>? FillReceived { add { } remove { } }
    }
}
