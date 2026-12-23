using System.Globalization;
using System.Text.Json;
using Bytex.AlgoGuard;
using Bytex.AlgoGuard.Adapters;
using Bytex.AlgoGuard.Configuration;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Cli;

/// <summary>
/// Multi-slice live TWAP on Binance Spot testnet: splits a parent order into
/// marketable limit sub-orders at real time intervals and prints realized slippage.
/// </summary>
public static class SpotTwapRunner
{
    public static async Task RunAsync(string symbol, decimal totalQty, int slices, int intervalSeconds)
    {
        var apiKey = Environment.GetEnvironmentVariable("BYTEX_TESTNET_API_KEY");
        var apiSecret = Environment.GetEnvironmentVariable("BYTEX_TESTNET_API_SECRET");
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiSecret))
        {
            Console.WriteLine("Set BYTEX_TESTNET_API_KEY / BYTEX_TESTNET_API_SECRET first.");
            return;
        }

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        using var adapter = new BinanceSpotTestnetAdapter(
            new TestnetCredentials { ApiKey = apiKey, ApiSecret = apiSecret }, http);

        var context = new LiveStrategyContext(adapter);
        var engine = new AlgoGuardEngine(context, new AlgoGuardConfig
        {
            MaxSlippageBps = 100m,
            EnableJitter = false,
            AdaptiveLimitPricing = true,
            AggressivePricing = true
        });
        engine.Log += Console.WriteLine;

        var fills = new List<OrderFillEvent>();
        context.FillReceived += f =>
        {
            fills.Add(f);
            Console.WriteLine($"  FILL {f.Quantity} @ {f.Price}");
        };

        var interval = TimeSpan.FromSeconds(intervalSeconds);
        var duration = TimeSpan.FromTicks(interval.Ticks * slices);

        engine.ExecuteTwap(new ParentOrderRequest
        {
            Symbol = symbol,
            Side = OrderSide.Buy,
            TotalQuantity = totalQty,
            Duration = duration,
            SliceInterval = interval
        });

        for (var i = 0; i < slices; i++)
        {
            var (bid, ask) = await FetchBookTickerAsync(http, symbol);
            var tick = new TickEvent
            {
                Symbol = symbol,
                Timestamp = DateTime.UtcNow,
                BestBid = bid,
                BestAsk = ask,
                Last = (bid + ask) / 2m
            };
            context.UpdateTick(tick);

            Console.WriteLine($"[slice {i + 1}/{slices}] book {bid}/{ask}");

            // AggressivePricing makes the TWAP buy at the ask, crossing the spread.
            engine.OnTick(tick);

            if (engine.IsHalted)
            {
                break;
            }

            await Task.Delay(interval);
        }

        var twap = engine.Algorithms.OfType<Bytex.AlgoGuard.Execution.TwapExecutionAlgo>().First();
        Console.WriteLine($"Slices submitted={twap.SubmittedSlices}/{twap.TotalSlices} " +
                          $"Fills={fills.Count} Qty={fills.Sum(f => f.Quantity)} " +
                          $"Slippage={engine.Risk.RealizedSlippageBps:F2}bps Halted={engine.IsHalted}");
    }

    private static async Task<(decimal Bid, decimal Ask)> FetchBookTickerAsync(HttpClient http, string symbol)
    {
        var json = await http.GetStringAsync(
            $"https://testnet.binance.vision/api/v3/ticker/bookTicker?symbol={symbol}");
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        return (
            decimal.Parse(root.GetProperty("bidPrice").GetString()!, CultureInfo.InvariantCulture),
            decimal.Parse(root.GetProperty("askPrice").GetString()!, CultureInfo.InvariantCulture));
    }
}
