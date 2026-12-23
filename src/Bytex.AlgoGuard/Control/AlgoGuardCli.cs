using Bytex.AlgoGuard.Adapters;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Control;

/// <summary>
/// Parsed kill-switch command line. Supported verbs:
///   halt [reason]      - emergency halt (cancels all open sub-orders)
///   resume             - clear halt state
///   status             - print halt state and slippage
///   twap SYMBOL SIDE QTY DURATION_SEC INTERVAL_SEC [LIMIT]
///   iceberg SYMBOL SIDE QTY VISIBLE_FRACTION [LIMIT]
/// </summary>
public sealed record AlgoGuardCommand(string Verb, string[] Args)
{
    public static AlgoGuardCommand Parse(string[] argv)
    {
        if (argv.Length == 0)
        {
            throw new ArgumentException("No command provided. Try: halt | resume | status | twap | iceberg");
        }

        return new AlgoGuardCommand(argv[0].ToLowerInvariant(), argv.Skip(1).ToArray());
    }

    public string HaltReason => Args.Length > 0 ? string.Join(' ', Args) : "Manual halt";
}

/// <summary>
/// Attaches an <see cref="AlgoGuardEngine"/> to a list of live venue adapters and
/// exposes the halt/resume/status control surface used by the CLI front end.
/// </summary>
public sealed class AlgoGuardController
{
    private readonly AlgoGuardEngine _engine;
    private readonly LiveStrategyContext _context;

    public AlgoGuardController(AlgoGuardEngine engine, LiveStrategyContext context)
    {
        _engine = engine;
        _context = context;
    }

    public AlgoGuardEngine Engine => _engine;
    public LiveStrategyContext Context => _context;
    public bool IsHalted => _engine.IsHalted;

    public string Execute(AlgoGuardCommand command)
    {
        switch (command.Verb)
        {
            case "halt":
                _engine.HaltAll(command.HaltReason);
                return $"HALTED: {command.HaltReason}";

            case "resume":
                _engine.Resume();
                return "RESUMED";

            case "status":
                return $"Halted={_engine.IsHalted} Slippage={_engine.Risk.RealizedSlippageBps:F2}bps " +
                       $"OpenOrders={_context.OpenOrders.Count}";

            case "twap":
                return HandleTwap(command.Args);

            case "iceberg":
                return HandleIceberg(command.Args);

            default:
                throw new ArgumentException($"Unknown command: {command.Verb}");
        }
    }

    private string HandleTwap(string[] args)
    {
        if (args.Length < 5)
        {
            throw new ArgumentException("twap requires SYMBOL SIDE QTY DURATION_SEC INTERVAL_SEC [LIMIT]");
        }

        var symbol = args[0];
        var side = ParseSide(args[1]);
        var qty = decimal.Parse(args[2]);
        var duration = TimeSpan.FromSeconds(double.Parse(args[3]));
        var interval = TimeSpan.FromSeconds(double.Parse(args[4]));
        var limit = args.Length > 5 ? decimal.Parse(args[5]) : (decimal?)null;

        _engine.ExecuteTwap(new ParentOrderRequest
        {
            Symbol = symbol,
            Side = side,
            TotalQuantity = qty,
            Duration = duration,
            SliceInterval = interval,
            LimitPrice = limit
        });

        return "TWAP_STARTED";
    }

    private string HandleIceberg(string[] args)
    {
        if (args.Length < 4)
        {
            throw new ArgumentException("iceberg requires SYMBOL SIDE QTY VISIBLE_FRACTION [LIMIT]");
        }

        var symbol = args[0];
        var side = ParseSide(args[1]);
        var qty = decimal.Parse(args[2]);
        var visible = decimal.Parse(args[3]);
        var limit = args.Length > 4 ? decimal.Parse(args[4]) : (decimal?)null;

        _engine.ExecuteIceberg(new ParentOrderRequest
        {
            Symbol = symbol,
            Side = side,
            TotalQuantity = qty,
            Duration = TimeSpan.Zero,
            SliceInterval = TimeSpan.Zero,
            LimitPrice = limit
        }, visible);

        return "ICEBERG_STARTED";
    }

    private static OrderSide ParseSide(string raw) => raw.ToLowerInvariant() switch
    {
        "buy" or "b" => OrderSide.Buy,
        "sell" or "s" => OrderSide.Sell,
        _ => throw new ArgumentException($"Invalid side: {raw}")
    };
}
