using System.Globalization;
using System.Text.Json;
using Bytex.AlgoGuard;
using Bytex.AlgoGuard.Adapters;
using Bytex.AlgoGuard.Configuration;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Cli;

/// <summary>
/// Real live-order smoke test against Binance Spot testnet.
/// Places a small marketable limit order, polls fill status, then exercises
/// cancel and the kill-switch against real exchange state.
/// </summary>
public static class SpotTestnetRunner
{
    public static async Task RunAsync(string symbol, decimal quantity)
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
            AdaptiveLimitPricing = true
        });
        engine.Log += Console.WriteLine;
        engine.SubOrderSubmitted += o => Console.WriteLine(
            $"SUBMIT {o.Side} {o.Quantity} {o.Symbol} @ {o.Price} (id={o.ClientOrderId})");

        var fills = new List<OrderFillEvent>();
        context.FillReceived += f =>
        {
            fills.Add(f);
            Console.WriteLine($"FILL {f.Side} {f.Quantity} {f.Symbol} @ {f.Price}");
        };

        // Fetch a live quote so the limit price is marketable.
        var (bid, ask) = await FetchBookTickerAsync(http, symbol);
        Console.WriteLine($"Live quote {symbol}: bid={bid} ask={ask}");

        context.UpdateTick(new TickEvent
        {
            Symbol = symbol,
            Timestamp = DateTime.UtcNow,
            BestBid = bid,
            BestAsk = ask,
            Last = (bid + ask) / 2m
        });

        var limitPrice = decimal.Parse(
            Math.Round(ask, 2, MidpointRounding.AwayFromZero).ToString("F2", CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);

        Console.WriteLine($"Placing marketable BUY {quantity} {symbol} @ {limitPrice}");

        // 1) Real order placement + fill polling.
        engine.ExecuteTwap(new ParentOrderRequest
        {
            Symbol = symbol,
            Side = OrderSide.Buy,
            TotalQuantity = quantity,
            Duration = TimeSpan.Zero,
            SliceInterval = TimeSpan.Zero,
            LimitPrice = limitPrice
        });

        // Pump the tick to trigger the first slice emission.
        context.UpdateTick(new TickEvent
        {
            Symbol = symbol,
            Timestamp = DateTime.UtcNow,
            BestBid = bid,
            BestAsk = ask
        });
        engine.OnTick(new TickEvent
        {
            Symbol = symbol,
            Timestamp = DateTime.UtcNow,
            BestBid = bid,
            BestAsk = ask
        });

        await Task.Delay(1500);

        Console.WriteLine($"Fills observed: {fills.Count}, total qty: {fills.Sum(f => f.Quantity)}");

        // 2) Real cancel: place a resting order well below market and cancel it.
        //    Qty must clear the 5 USDT minNotional filter.
        var farPrice = Math.Round(bid * 0.9m, 2, MidpointRounding.AwayFromZero);
        var cancelOk = await PlaceAndCancelAsync(adapter, http, symbol, farPrice, quantity);
        Console.WriteLine($"Cancel test: {(cancelOk ? "PASS" : "FAIL")}");

        // 3) Kill-switch on live context.
        engine.HaltAll("live smoke test halt");
        Console.WriteLine($"Halted={engine.IsHalted}, open orders={context.OpenOrders.Count}");
    }

    private static async Task<bool> PlaceAndCancelAsync(
        BinanceSpotTestnetAdapter adapter, HttpClient http, string symbol, decimal price, decimal quantity)
    {
        var request = new OrderRequest
        {
            Symbol = symbol,
            Side = OrderSide.Buy,
            Quantity = quantity,
            Price = price,
            OrderType = OrderType.Limit,
            ClientOrderId = $"agC-{Guid.NewGuid().ToString("N")[..12]}"
        };

        try
        {
            var id = await adapter.PlaceOrderAsync(request);
            var cancelled = adapter.CancelOrder(request.ClientOrderId);
            return cancelled;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Cancel test error: {ex.Message}");
            return false;
        }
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
