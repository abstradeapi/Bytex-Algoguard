# Technical Challenges & Learnings

A candid look at the hard parts of building Bytex AlgoGuard — the problems, the
diagnosis, and the fix.

## 1. Deterministic time in an event-driven engine

**Problem.** Using `System.Threading.Timer` or `DateTime.UtcNow` for TWAP slicing makes
backtests irreproducible: the slice schedule depends on wall-clock jitter rather than
historical tick timestamps.

**Fix.** Every algorithm reads time exclusively from `IStrategyContext.Clock`
(`IClock`). In backtests `ManualClock` advances with tick timestamps; live it tracks wall
time. The engine has zero access to system timers, so identical tick sequences yield
identical sub-order schedules — proven by `TwapDeterminismTests`
(1,000 ticks across 10 minutes → exactly 10 slices at t = 0..9 min).

## 2. Slippage benchmark needs an arrival price that may not exist yet

**Problem.** When a parent order is submitted before the first market tick arrives, there
is no mid price to pin the arrival benchmark to, so realized slippage stays 0 and the
circuit breaker never trips.

**Fix.** The engine pins the arrival price on the first tick it observes if it was not
available at submission time (`AlgoGuardEngine.OnTick`). Slippage is then measured
correctly from the first tradable price.

## 3. Exchange-side constraints discovered only through live testing

Live testing against Binance Spot testnet surfaced three constraints that unit tests
cannot:

- **Client order ID length.** Binance caps `newClientOrderId` at 36 chars
  (`^[a-zA-Z0-9-_]{1,36}$`). Our 32-char GUID + suffix was 39 chars and returned HTTP 400
  with `-1100`. Fixed by shortening `AlgoId` to 8 chars (`fe28278b_twap_0`).
- **Minimum notional.** Spot `minNotional` is 5 USDT, so per-slice quantity must clear
  that at the traded price. Cancel-test orders below it were rejected.
- **Fill reporting race.** Polling an order immediately after placement can return `NEW`
  before the exchange reports the match. Added a short poll-retry loop in
  `LiveStrategyContext` so fills reliably flow back to the risk guard.

## 4. Passive pricing vs. fills in a short window

**Problem.** Passive TWAP sub-orders rest at the bid and don't fill until price trades
through them — correct behaviour, but invisible in a 12-second demo.

**Fix.** Added `AlgoGuardConfig.AggressivePricing` so sub-orders cross the spread
(buy at ask / sell at bid) when guaranteed fills are wanted. Verified live: 5/5 slices
filled, realized slippage `-0.29 bps`.

## 5. Slice count off-by-one

**Problem.** `SliceCount` uses floor division (`Duration / Interval`), so a duration of
`interval * (slices - 1)` produced one fewer slice than requested.

**Fix.** Compute duration as `interval * slices`. Covered by the determinism tests.

## 6. Risk guard must block *new* orders, not just react to fills

**Problem.** A naive breaker only checks slippage after fills, letting stale sub-orders
continue dispatching.

**Fix.** Two-layer gating: `CheckPreTrade` rejects any sub-order whose projected slippage
exceeds the limit (and trips the breaker), and `TrySend` refuses dispatch entirely while
halted. `HaltAll` cancels every resting order across adapters.

## What we'd do next

- WebSocket user-data stream for push fills instead of REST polling.
- Per-symbol plus portfolio-level exposure accounting tied to live positions.
- Orderbook-depth-aware slice sizing (participation-rate cap) rather than equal slices.
- Post-trade TCA report (arrival, VWAP, implementation shortfall).
