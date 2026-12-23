# Sponsor / BYTEX Integration Notes

Bytex AlgoGuard is built **as an external library** against the BYTEX strategy surface.
It does not modify BYTEX core source.

## Where BYTEX interfaces are used

| BYTEX surface | Used in | How |
| :--- | :--- | :--- |
| `IStrategyContext` | `src/Bytex.AlgoGuard/AlgoGuardEngine.cs`, `Execution/*` | Receives parent orders, sends/cancels sub-orders, reads clock and ticks. |
| `IClock` / `Strategy.CurrentTime` | `Execution/TwapExecutionAlgo.cs` | Deterministic slice timing — no system timers. |
| `IVenueAdapter` | `Adapters/*TestnetAdapter.cs`, `LiveStrategyContext.cs` | Exchange adapter contract implemented for Binance Spot/Futures and Bybit testnets. |
| `OrderRequest` / `OrderFillEvent` | `src/Bytex.AlgoGuard/Execution/*`, `Risk/*` | Sub-order dispatch and fill-driven slippage evaluation. |

## Two-line integration

```csharp
var engine = new AlgoGuardEngine(context, new AlgoGuardConfig { MaxSlippageBps = 50m });
engine.ExecuteTwap(new ParentOrderRequest { /* ... */ });
```

## Developer feedback on the SDK surface

- **Determinism is easy to preserve** when `IStrategyContext.Clock` is the single time
  source. Suggest documenting that extension authors must never use `DateTime.UtcNow`.
- **Client order ID constraints** differ per venue (Binance: ≤ 36 chars). A helper on the
  SDK to sanitize/allocate `ClientOrderId` would prevent venue-specific 400s.
- **Fill back-pressure:** an `IStrategyContext` callback for order-status updates (rather
  than only fills) would let adapters avoid polling loops and make the immediate
  availability of `CurrentTick` explicit.
- **Adapter contract:** exposing partial-fill events with cumulative quantity and average
  price would simplify slippage accounting.
