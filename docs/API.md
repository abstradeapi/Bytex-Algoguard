# AlgoGuard API Reference

Two surfaces: the **C# library API** (embedded in a BYTEX strategy) and the **CLI**
(samples/Bytex.AlgoGuard.Cli).

## C# API

### `AlgoGuardEngine`

```csharp
var engine = new AlgoGuardEngine(IStrategyContext context, AlgoGuardConfig config);
```

| Member | Description |
| :--- | :--- |
| `ExecuteTwap(ParentOrderRequest)` | Start a TWAP; returns `TwapExecutionAlgo`. |
| `ExecuteIceberg(ParentOrderRequest, decimal visibleFraction = 0.2m)` | Start an iceberg; returns `IcebergExecutionAlgo`. |
| `OnTick(TickEvent)` | Feed a market tick to all running algorithms. |
| `TrySend(OrderRequest)` | Pre-trade risk gate + dispatch a sub-order. |
| `HaltAll(string reason = "Manual halt")` | Emergency kill-switch: cancels open orders, blocks new ones. |
| `Resume()` | Clear halt state. |
| `Risk` | `IRiskGuard` — realized slippage + pre-trade checks. |
| `Breaker` | `CircuitBreaker` — halt state and reason. |
| `IsHalted` | Current halt flag. |
| `SubOrderSubmitted` | Event fired for each dispatched sub-order. |
| `RiskBreached` | Event fired when a risk limit trips. |
| `Log` | Diagnostic log event. |

### `AlgoGuardConfig`

| Property | Default | Meaning |
| :--- | :--- | :--- |
| `MaxSlippageBps` | `50` | Realized slippage limit (bps) before the breaker trips. |
| `EnableJitter` | `true` | Anti-front-running quantity/time jitter. |
| `QuantityJitterPct` | `0.10` | ± fraction on slice quantity. |
| `TimeJitterPct` | `0.15` | ± fraction on slice interval. |
| `MaxTotalExposureUsdt` | `100_000` | Exposure ceiling. |
| `EmergencyHaltOnBreach` | `true` | Halt automatically on a breach. |
| `AutoCancelOpenOrdersOnHalt` | `true` | Cancel resting orders when halted. |
| `FlattenPositionsOnHalt` | `false` | Flatten on halt (where supported). |
| `AdaptiveLimitPricing` | `true` | Price sub-orders from top of book. |
| `AggressivePricing` | `false` | Cross the spread (buy at ask / sell at bid). |
| `PassiveOffsetTicks` | `0` | Tick offset applied to the limit price. |
| `RandomSeed` | `42` | Reproducible jitter. |

### Interfaces

- `IExecutionAlgo` — `AlgoId`, `IsActive`, `StartParentOrder`, `OnTick`, `OnOrderFill`, `Cancel`.
- `IRiskGuard` — `RealizedSlippageBps`, `IsBreached`, `SetArrivalPrice`, `RecordExecution`,
  `CheckPreTrade`, `Reset`.
- `IVenueAdapter` — `Name`, `CancelOrder`, `OpenOrders`, `FillReceived`.
- `IStrategyContext` — `Clock`, `CurrentTick`, `SendOrder`, `CancelOrder`, `CancelAllOrders`,
  `OpenOrders`, `FillReceived`.

### Testnet adapters

| Adapter | Endpoint | Signing |
| :--- | :--- | :--- |
| `BinanceSpotTestnetAdapter` | `testnet.binance.vision/api/v3` | HMAC-SHA256 query signature, `X-MBX-APIKEY` |
| `BinanceFuturesTestnetAdapter` | `testnet.binancefuture.com/fapi/v1` | HMAC-SHA256 query signature, `X-MBX-APIKEY` |
| `BybitTestnetAdapter` | `api-testnet.bybit.com/v5` | HMAC-SHA256 `X-BAPI-SIGN` headers |

`TestnetSigner.HexHmacSha256(secret, payload)` is shared by all three.

## CLI

```
dotnet run --project samples/Bytex.AlgoGuard.Cli -- <command> [args]
```

| Command | Arguments | Description |
| :--- | :--- | :--- |
| `backtest` | — | Deterministic in-memory TWAP; trips breaker on a 2% spike. |
| `paper` | `venue symbol qty slices intervalSec [maxBps]` | TWAP over live testnet quotes, no keys. |
| `live` | `symbol qty` | Real spot testnet order + cancel + kill-switch (needs keys). |
| `livetwap` | `symbol qty slices intervalSec` | Real multi-slice TWAP crossing the spread (needs keys). |
| `halt` | `[reason]` | Kill-switch demo. |
| `resume` | — | Clear halt. |
| `status` | — | Print halt state, slippage, open orders. |
| `sign` | `secret payload` | Print HMAC-SHA256 hex (signing helper). |
| `testnet` | `[binance\|bybit]` | Live smoke test or dry run. |
