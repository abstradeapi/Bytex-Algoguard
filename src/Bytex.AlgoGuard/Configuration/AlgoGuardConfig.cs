namespace Bytex.AlgoGuard.Configuration;

public record AlgoGuardConfig
{
    public TimeSpan DefaultSliceInterval { get; init; } = TimeSpan.FromMinutes(1);

    public bool EnableJitter { get; init; } = true;

    public double QuantityJitterPct { get; init; } = 0.10;

    public double TimeJitterPct { get; init; } = 0.15;

    public decimal MaxSlippageBps { get; init; } = 50m;

    public decimal MaxTotalExposureUsdt { get; init; } = 100_000m;

    public bool EmergencyHaltOnBreach { get; init; } = true;

    public bool AutoCancelOpenOrdersOnHalt { get; init; } = true;

    public bool FlattenPositionsOnHalt { get; init; } = false;

    public bool AdaptiveLimitPricing { get; init; } = true;

    /// <summary>
    /// When true, sub-order limits cross the spread (buy at ask, sell at bid) so they
    /// fill immediately; when false they rest passively at the near side of the book.
    /// </summary>
    public bool AggressivePricing { get; init; } = false;

    public int PassiveOffsetTicks { get; init; } = 0;

    public decimal DefaultTickSize { get; init; } = 0.01m;

    public int RandomSeed { get; init; } = 42;
}

public record JitterConfig
{
    public bool Enabled { get; init; } = true;
    public double QuantityJitterPct { get; init; } = 0.10;
    public double TimeJitterPct { get; init; } = 0.15;
    public int RandomSeed { get; init; } = 42;
}
