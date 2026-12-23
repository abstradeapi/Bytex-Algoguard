using Bytex.AlgoGuard;
using Bytex.AlgoGuard.Configuration;
using Bytex.AlgoGuard.Execution;
using Bytex.Sdk.Models;
using Bytex.Sdk.Testing;
using Xunit;

namespace Bytex.AlgoGuard.Tests.ExecutionTests;

public class IcebergRefreshTests
{
    [Fact]
    public void Iceberg_Refreshes_Visible_Slice_On_Fill()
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
            EnableJitter = false,
            AdaptiveLimitPricing = true,
            MaxSlippageBps = 50m
        });

        var iceberg = engine.ExecuteIceberg(new ParentOrderRequest
        {
            Symbol = "BTCUSDT",
            Side = OrderSide.Buy,
            TotalQuantity = 10m,
            Duration = TimeSpan.Zero,
            SliceInterval = TimeSpan.Zero
        }, visibleFraction: 0.2m);

        Assert.Single(mock.OpenOrders);
        Assert.Equal(2m, mock.OpenOrders[0].Quantity);

        // Fill the first visible slice.
        var first = mock.OpenOrders[0];
        mock.FillOrder(first, first.Remaining, first.Price);

        // A fresh visible slice should be displayed automatically.
        Assert.Single(mock.OpenOrders);
        Assert.Equal(2m, mock.OpenOrders[0].Quantity);
        Assert.Equal(2, mock.SentOrders.Count);
        Assert.True(iceberg.IsActive);

        // Drain the rest and confirm the algorithm goes inactive.
        for (var i = 0; i < 4; i++)
        {
            if (mock.OpenOrders.Count == 0) break;
            var current = mock.OpenOrders[0];
            mock.FillOrder(current, current.Remaining, current.Price);
        }

        Assert.False(iceberg.IsActive);
        Assert.Equal(10m, mock.SentOrders.Sum(o => o.Quantity));
    }
}
