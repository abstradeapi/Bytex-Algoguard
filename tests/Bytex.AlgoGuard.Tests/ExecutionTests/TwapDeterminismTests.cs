using Bytex.AlgoGuard.Configuration;
using Bytex.AlgoGuard.Execution;
using Bytex.AlgoGuard.Execution.Interfaces;
using Bytex.Sdk.Models;
using Bytex.Sdk.Testing;
using Xunit;

namespace Bytex.AlgoGuard.Tests.ExecutionTests;

public class TwapDeterminismTests
{
    private sealed class ForwardingGateway : IOrderGateway
    {
        private readonly MockStrategyContext _context;
        public ForwardingGateway(MockStrategyContext context) => _context = context;
        public bool TrySend(OrderRequest request)
        {
            _context.SendOrder(request);
            return true;
        }

        public bool Cancel(string clientOrderId) => _context.CancelOrder(clientOrderId);
    }

    [Fact]
    public void Twap_Generates_Exact_Slice_Count_In_Backtest()
    {
        var mockContext = new MockStrategyContext();
        mockContext.SetTick(new TickEvent
        {
            Symbol = "BTCUSDT",
            Timestamp = mockContext.Clock.CurrentTime,
            BestBid = 50_000m,
            BestAsk = 50_010m
        });

        var config = new AlgoGuardConfig { EnableJitter = false };
        var twap = new TwapExecutionAlgo(mockContext, new ForwardingGateway(mockContext), config);

        var parentOrder = new ParentOrderRequest
        {
            Symbol = "BTCUSDT",
            Side = OrderSide.Buy,
            TotalQuantity = 10.0m,
            Duration = TimeSpan.FromMinutes(10),
            SliceInterval = TimeSpan.FromMinutes(1)
        };

        twap.StartParentOrder(parentOrder);

        for (var i = 0; i <= 10; i++)
        {
            var tick = new TickEvent
            {
                Symbol = "BTCUSDT",
                Timestamp = mockContext.Clock.CurrentTime,
                BestBid = 50_000m,
                BestAsk = 50_010m
            };
            twap.OnTick(tick);
            mockContext.ManualClock.AdvanceTime(TimeSpan.FromMinutes(1));
        }

        Assert.Equal(10, mockContext.SentOrders.Count);
        Assert.All(mockContext.SentOrders, order => Assert.Equal(1.0m, order.Quantity));
        Assert.False(twap.IsActive);
    }

    [Fact]
    public void Twap_Slices_Are_At_Historical_Timestamps()
    {
        var mockContext = new MockStrategyContext(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var start = mockContext.Clock.CurrentTime;
        var config = new AlgoGuardConfig { EnableJitter = false };
        var twap = new TwapExecutionAlgo(mockContext, new ForwardingGateway(mockContext), config);

        twap.StartParentOrder(new ParentOrderRequest
        {
            Symbol = "BTCUSDT",
            Side = OrderSide.Buy,
            TotalQuantity = 10m,
            Duration = TimeSpan.FromMinutes(10),
            SliceInterval = TimeSpan.FromMinutes(1)
        });

        var emittedAt = new List<DateTime>();
        for (var i = 0; i < 1000; i++)
        {
            mockContext.ManualClock.SetTime(start.AddSeconds(i * 600.0 / 1000));
            var tick = new TickEvent
            {
                Symbol = "BTCUSDT",
                Timestamp = mockContext.Clock.CurrentTime,
                BestBid = 50_000m,
                BestAsk = 50_010m
            };
            var before = mockContext.SentOrders.Count;
            twap.OnTick(tick);
            if (mockContext.SentOrders.Count > before)
            {
                emittedAt.Add(mockContext.Clock.CurrentTime);
            }
        }

        Assert.Equal(10, emittedAt.Count);
        for (var i = 0; i < emittedAt.Count; i++)
        {
            Assert.Equal(TimeSpan.FromMinutes(i), emittedAt[i] - start);
        }
    }

    [Fact]
    public void Twap_With_Jitter_Is_Reproducible_For_Fixed_Seed()
    {
        static List<decimal> Run(int seed)
        {
            var mock = new MockStrategyContext();
            mock.SetTick(new TickEvent { Symbol = "BTCUSDT", Timestamp = mock.Clock.CurrentTime, BestBid = 50_000m, BestAsk = 50_010m });
            var cfg = new AlgoGuardConfig { EnableJitter = true, RandomSeed = seed };
            var twap = new TwapExecutionAlgo(mock, new ForwardingGateway(mock), cfg);
            twap.StartParentOrder(new ParentOrderRequest
            {
                Symbol = "BTCUSDT",
                Side = OrderSide.Buy,
                TotalQuantity = 10m,
                Duration = TimeSpan.FromMinutes(10),
                SliceInterval = TimeSpan.FromMinutes(1)
            });
            for (var i = 0; i < 60; i++)
            {
                twap.OnTick(new TickEvent { Symbol = "BTCUSDT", Timestamp = mock.Clock.CurrentTime, BestBid = 50_000m, BestAsk = 50_010m });
                mock.ManualClock.AdvanceTime(TimeSpan.FromMinutes(1));
            }

            return mock.SentOrders.Select(o => o.Quantity).ToList();
        }

        Assert.Equal(Run(7), Run(7));
    }
}
