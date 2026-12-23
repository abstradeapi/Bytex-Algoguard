using System.Globalization;
using System.Text.Json;
using Bytex.AlgoGuard;
using Bytex.AlgoGuard.Configuration;
using Bytex.Sdk.Models;
using Bytex.Sdk.Testing;

namespace Bytex.AlgoGuard.Cli;

/// <summary>
/// Paper-trading runner: pulls real quotes from the Binance/Bybit testnet public
/// endpoints and drives an AlgoGuard TWAP over them — no API keys required.
/// </summary>
public static class PaperRunner
{
    public static async Task RunAsync(
        string venue,
        string symbol,
        decimal quantity,
        int slices,
        TimeSpan interval,
        decimal maxSlippageBps)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var start = DateTime.UtcNow;
        var clock = new ManualClock(start);
        var context = new MockStrategyContext(clock);

        var engine = new AlgoGuardEngine(context, new AlgoGuardConfig
        {
            MaxSlippageBps = maxSlippageBps,
            EnableJitter = false,
            AdaptiveLimitPricing = true,
            EmergencyHaltOnBreach = true
        });
        engine.Log += Console.WriteLine;

        var duration = TimeSpan.FromTicks(interval.Ticks * slices);
        engine.ExecuteTwap(new ParentOrderRequest
        {
            Symbol = symbol,
            Side = OrderSide.Buy,
            TotalQuantity = quantity,
            Duration = duration,
            SliceInterval = interval
        });

        Console.WriteLine($"Paper TWAP: {venue} {symbol} qty={quantity} slices={slices} interval={interval.TotalSeconds}s");

        for (var i = 0; i < slices; i++)
        {
            var tick = await FetchTickAsync(http, venue, symbol, clock.CurrentTime);
            if (tick is null)
            {
                Console.WriteLine("Failed to fetch quote; aborting.");
                return;
            }

            context.SetTick(tick);
            context.MatchRestingOrders(tick);
            engine.OnTick(tick);

            if (engine.IsHalted)
            {
                break;
            }

            if (i < slices - 1)
            {
                await Task.Delay(interval);
                clock.AdvanceTime(interval);
            }
        }

        var twap = engine.Algorithms.OfType<Bytex.AlgoGuard.Execution.TwapExecutionAlgo>().First();
        Console.WriteLine($"Result: Halted={engine.IsHalted} Slices={twap.SubmittedSlices}/{twap.TotalSlices} " +
                          $"Slippage={engine.Risk.RealizedSlippageBps:F2}bps Filled={context.Fills.Sum(f => f.Quantity)}");
    }

    private static async Task<TickEvent?> FetchTickAsync(HttpClient http, string venue, string symbol, DateTime now)
    {
        if (venue.Equals("bybit", StringComparison.OrdinalIgnoreCase))
        {
            var json = await http.GetStringAsync(
                $"https://api-testnet.bybit.com/v5/market/tickers?category=linear&symbol={symbol}");
            using var doc = JsonDocument.Parse(json);
            var item = doc.RootElement.GetProperty("result").GetProperty("list")[0];
            return new TickEvent
            {
                Symbol = symbol,
                Timestamp = now,
                BestBid = decimal.Parse(item.GetProperty("bid1Price").GetString()!, CultureInfo.InvariantCulture),
                BestAsk = decimal.Parse(item.GetProperty("ask1Price").GetString()!, CultureInfo.InvariantCulture),
                Last = decimal.Parse(item.GetProperty("lastPrice").GetString()!, CultureInfo.InvariantCulture)
            };
        }

        var binanceJson = await http.GetStringAsync(
            $"https://testnet.binancefuture.com/fapi/v1/ticker/bookTicker?symbol={symbol}");
        using var bdoc = JsonDocument.Parse(binanceJson);
        var root = bdoc.RootElement;
        return new TickEvent
        {
            Symbol = symbol,
            Timestamp = now,
            BestBid = decimal.Parse(root.GetProperty("bidPrice").GetString()!, CultureInfo.InvariantCulture),
            BestAsk = decimal.Parse(root.GetProperty("askPrice").GetString()!, CultureInfo.InvariantCulture)
        };
    }
}
