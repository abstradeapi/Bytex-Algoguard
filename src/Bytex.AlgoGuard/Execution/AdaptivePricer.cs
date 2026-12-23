using Bytex.AlgoGuard.Configuration;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Execution;

public static class AdaptivePricer
{
    /// <summary>
    /// Joins the top of book (buy at bid, sell at ask) with an optional passive
    /// offset expressed in ticks. Falls back to the mid when pricing is disabled.
    /// </summary>
    public static decimal CalculateLimitPrice(TickEvent tick, OrderSide side, AlgoGuardConfig config)
    {
        if (!config.AdaptiveLimitPricing)
        {
            return tick.Mid;
        }

        var offset = config.DefaultTickSize * config.PassiveOffsetTicks;
        if (config.AggressivePricing)
        {
            return side == OrderSide.Buy
                ? tick.BestAsk + offset
                : Math.Max(0m, tick.BestBid - offset);
        }

        return side == OrderSide.Buy
            ? Math.Max(0m, tick.BestBid - offset)
            : tick.BestAsk + offset;
    }
}
