using Bytex.AlgoGuard;
using Bytex.AlgoGuard.Adapters;
using Bytex.AlgoGuard.Configuration;
using Bytex.AlgoGuard.Control;
using Bytex.Sdk.Interfaces;
using Bytex.Sdk.Models;
using Bytex.Sdk.Testing;

// Entry point for the AlgoGuard CLI.
//   dotnet run --project samples/Bytex.AlgoGuard.Cli -- backtest
//   dotnet run --project samples/Bytex.AlgoGuard.Cli -- halt "spike detected"
//   dotnet run --project samples/Bytex.AlgoGuard.Cli -- status
//   dotnet run --project samples/Bytex.AlgoGuard.Cli -- twap BTCUSDT buy 10 900 60 50000

if (args.Length == 0 || args[0].Equals("backtest", StringComparison.OrdinalIgnoreCase))
{
    RunBacktest();
    return;
}

if (args[0].Equals("livetwap", StringComparison.OrdinalIgnoreCase))
{
    var symbol = args.Length > 1 ? args[1] : "BTCUSDT";
    var qty = args.Length > 2 ? decimal.Parse(args[2]) : 0.001m;
    var slices = args.Length > 3 ? int.Parse(args[3]) : 5;
    var intervalSec = args.Length > 4 ? int.Parse(args[4]) : 3;
    await Bytex.AlgoGuard.Cli.SpotTwapRunner.RunAsync(symbol, qty, slices, intervalSec);
    return;
}

if (args[0].Equals("live", StringComparison.OrdinalIgnoreCase))
{
    var symbol = args.Length > 1 ? args[1] : "BTCUSDT";
    var qty = args.Length > 2 ? decimal.Parse(args[2]) : 0.0002m;
    await Bytex.AlgoGuard.Cli.SpotTestnetRunner.RunAsync(symbol, qty);
    return;
}

if (args[0].Equals("testnet", StringComparison.OrdinalIgnoreCase))
{
    RunTestnetSmoke(args.Skip(1).ToArray());
    return;
}

if (args[0].Equals("paper", StringComparison.OrdinalIgnoreCase))
{
    // paper [venue] [symbol] [qty] [slices] [intervalSec] [maxSlippageBps]
    var venue = args.Length > 1 ? args[1] : "binance";
    var symbol = args.Length > 2 ? args[2] : "BTCUSDT";
    var qty = args.Length > 3 ? decimal.Parse(args[3]) : 0.01m;
    var slices = args.Length > 4 ? int.Parse(args[4]) : 5;
    var intervalSec = args.Length > 5 ? double.Parse(args[5]) : 5;
    var maxBps = args.Length > 6 ? decimal.Parse(args[6]) : 50m;

    await Bytex.AlgoGuard.Cli.PaperRunner.RunAsync(
        venue, symbol, qty, slices, TimeSpan.FromSeconds(intervalSec), maxBps);
    return;
}

if (args[0].Equals("sign", StringComparison.OrdinalIgnoreCase))
{
    // Signing helper so the HMAC implementation is exercisable without network access.
    if (args.Length < 3)
    {
        Console.Error.WriteLine("usage: sign <secret> <payload>");
        return;
    }

    Console.WriteLine(TestnetSigner.HexHmacSha256(args[1], args[2]));
    return;
}

RunControlCommand(args);

static void RunControlCommand(string[] argv)
{
    var clock = new ManualClock(DateTime.UtcNow);
    var mock = new MockStrategyContext(clock);
    mock.SetTick(new TickEvent
    {
        Symbol = "BTCUSDT",
        Timestamp = clock.CurrentTime,
        BestBid = 50_000m,
        BestAsk = 50_010m,
        Last = 50_005m
    });

    var engine = new AlgoGuardEngine(mock, new AlgoGuardConfig { MaxSlippageBps = 50m, EnableJitter = false });
    engine.Log += Console.WriteLine;

    var controller = new AlgoGuardController(engine, new LiveStrategyContext(new InertAdapter()));

    // Seed one resting TWAP sub-order so halt has something to cancel.
    engine.ExecuteTwap("BTCUSDT", OrderSide.Buy, 10m, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(1));
    clock.AdvanceTime(TimeSpan.FromMinutes(1));
    controller.Context.UpdateTick(new TickEvent
    {
        Symbol = "BTCUSDT",
        Timestamp = clock.CurrentTime,
        BestBid = 50_000m,
        BestAsk = 50_010m
    });

    var command = AlgoGuardCommand.Parse(argv);
    Console.WriteLine(controller.Execute(command));
}

static void RunBacktest()
{
    var start = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    var clock = new ManualClock(start);
    var mock = new MockStrategyContext(clock);

    var engine = new AlgoGuardEngine(mock, new AlgoGuardConfig
    {
        MaxSlippageBps = 50m,
        EnableJitter = true,
        AdaptiveLimitPricing = true
    });
    engine.Log += Console.WriteLine;

    engine.ExecuteTwap("BTCUSDT", OrderSide.Buy, 10m, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(1));

    var price = 50_000m;
    for (var i = 0; i < 600; i++)
    {
        clock.SetTime(start.AddSeconds(i));
        price = i == 300 ? price * 1.02m : price + (i % 3 - 1) * 0.5m;

        var tick = new TickEvent
        {
            Symbol = "BTCUSDT",
            Timestamp = clock.CurrentTime,
            BestBid = price - 5m,
            BestAsk = price + 5m,
            Last = price
        };
        mock.SetTick(tick);
        mock.MatchRestingOrders(tick);

        engine.OnTick(tick);
    }

    var twap = engine.Algorithms.OfType<Bytex.AlgoGuard.Execution.TwapExecutionAlgo>().First();
    Console.WriteLine($"Halted={engine.IsHalted} Slippage={engine.Risk.RealizedSlippageBps:F2}bps " +
                      $"Slices={twap.SubmittedSlices}/{twap.TotalSlices}");
}

static void RunTestnetSmoke(string[] args)
{
    var apiKey = Environment.GetEnvironmentVariable("BYTEX_TESTNET_API_KEY");
    var apiSecret = Environment.GetEnvironmentVariable("BYTEX_TESTNET_API_SECRET");

    if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiSecret))
    {
        Console.WriteLine("Set BYTEX_TESTNET_API_KEY / BYTEX_TESTNET_API_SECRET to run a live testnet smoke test.");
        Console.WriteLine("Dry run: adapter classes are wired and ready (BinanceFuturesTestnetAdapter, BybitTestnetAdapter).");
        return;
    }

    var venue = args.Length > 0 ? args[0] : "binance";
    var credentials = new TestnetCredentials { ApiKey = apiKey, ApiSecret = apiSecret };

    using var adapter = venue == "bybit"
        ? (IDisposable)new BybitTestnetAdapter(credentials)
        : new BinanceFuturesTestnetAdapter(credentials);
    var venueAdapter = (IVenueAdapter)adapter;

    var context = new LiveStrategyContext(venueAdapter);
    var engine = new AlgoGuardEngine(context, new AlgoGuardConfig { MaxSlippageBps = 50m });
    engine.Log += Console.WriteLine;

    context.UpdateTick(new TickEvent
    {
        Symbol = "BTCUSDT",
        Timestamp = DateTime.UtcNow,
        BestBid = 50_000m,
        BestAsk = 50_010m
    });

    engine.ExecuteTwap(new ParentOrderRequest
    {
        Symbol = "BTCUSDT",
        Side = OrderSide.Buy,
        TotalQuantity = 0.001m,
        Duration = TimeSpan.FromMinutes(1),
        SliceInterval = TimeSpan.FromSeconds(30)
    });

    Console.WriteLine($"Submitted smoke TWAP to {venueAdapter.Name}; open orders: {context.OpenOrders.Count}");
}

sealed class InertAdapter : Bytex.Sdk.Interfaces.IVenueAdapter
{
    public string Name => "Inert";
    public bool CancelOrder(string clientOrderId) => true;
    public IReadOnlyCollection<Order> OpenOrders => Array.Empty<Order>();
    public event Action<OrderFillEvent>? FillReceived { add { } remove { } }
}
