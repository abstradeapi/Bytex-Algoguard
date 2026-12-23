<div align="center">
  <img src="./docs/banner.svg" alt="Bytex AlgoGuard Banner" width="100%" />

  <h1>Bytex AlgoGuard</h1>
  <p><strong>Deterministic algorithmic execution + real-time risk circuit breaker for BYTEX strategies.</strong></p>

  <p>
    <img src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white" alt=".NET 10" />
    <img src="https://img.shields.io/badge/C%23-12-239120?style=flat-square&logo=csharp&logoColor=white" alt="C#" />
    <img src="https://img.shields.io/badge/Tests-16%20passing-2ea043?style=flat-square&logo=xunit&logoColor=white" alt="Tests" />
    <img src="https://img.shields.io/badge/License-MIT-blue?style=flat-square" alt="MIT License" />
    <img src="https://img.shields.io/badge/BYTEX-Hackathon-f59e0b?style=flat-square" alt="BYTEX Hackathon" />
  </p>

  <p>
    <a href="#system-architecture">Architecture</a> •
    <a href="#getting-started-local-setup">Getting Started</a> •
    <a href="#benchmarks--verification">Benchmarks</a> •
    <a href="docs/API.md">API Docs</a> •
    <a href="CHALLENGES.md">Challenges</a> •
    <a href="SPONSOR_INTEGRATION.md">Sponsor Integration</a>
  </p>
</div>

---

## The Problem

Large orders placed in one shot get punished by the market:

- **Market impact** — a 100k USDT market buy walks the book and fills well above mid.
- **Adversarial detection** — uniform, predictable order schedules get front-run.
- **Runaway losses** — a strategy that keeps slicing after a price gap can liquidate
  an account before a human can react.

## Our Solution

AlgoGuard sits between a BYTEX strategy and your venue adapters. It splits large parent
orders into TWAP/Iceberg sub-orders and continuously enforces slippage, exposure, and
emergency halt limits — without touching BYTEX core source.

- **TWAP / Iceberg slicing** from an `IClock`-driven scheduler (identical in backtest and live).
- **Anti-front-running jitter** on both quantity and interval.
- **Real-time slippage monitor** (VWAP vs arrival price in bps) with an automatic
  **circuit breaker** that cancels everything and blocks new orders on breach.
- **One-command kill-switch** (`HaltAll()`) and a CLI control surface.

**Track:** BYTEX Hackathon — execution & risk middleware for the BYTEX ecosystem.
**Built against:** the `Bytex.Sdk` strategy surface (`IStrategyContext`, `IClock`,
`IVenueAdapter`) without modifying engine source — see [SPONSOR_INTEGRATION.md](SPONSOR_INTEGRATION.md).

---

## Key Features

| Feature | Why it matters |
| :--- | :--- |
| Deterministic TWAP slicer | Reads only `IStrategyContext.Clock`; identical tick sequences → identical sub-orders. |
| Iceberg execution | Displays a fraction of the order and refreshes the visible slice on fill. |
| Gaussian/uniform jitter | Configurable ± quantity and interval randomisation defeats pattern detection. |
| Adaptive limit pricer | Tracks top-of-book; passive by default, crosses the spread when `AggressivePricing = true`. |
| Slippage monitor | Volume-weighted execution price vs arrival benchmark in basis points. |
| Pre-trade gate | Rejects any sub-order whose projected slippage would breach the limit. |
| Circuit breaker / `HaltAll()` | Cancels all open sub-orders across adapters and blocks new ones instantly. |
| Testnet adapters | Binance Spot, Binance Futures, Bybit V5 — HMAC-SHA256 signed. **Verified live.** |
| CLI control surface | `halt` / `resume` / `status` / `twap` / `iceberg` / `live` / `livetwap` / `paper`. |

*Planned:* WebSocket user-data fill stream, depth-aware sizing, post-trade TCA.

---

## System Architecture

```mermaid
flowchart LR
    S["BYTEX Strategy"] -->|"ParentOrderRequest"| A["AlgoGuard Engine"]
    A --> E["Execution Engine<br/>TWAP · Iceberg · Jitter · Pricer"]
    E -->|"sub-orders"| R["Risk Guard<br/>Slippage · Pre-trade · CircuitBreaker"]
    R -->|"approved"| V["Venue Adapters<br/>Binance Spot/Futures · Bybit"]
    V -->|"fills"| R
    S -->|"ticks"| A
    A -->|"ticks"| E
    R -.->|"breach → HaltAll"| V
```

**Data flow:** strategy emits a `ParentOrderRequest` → engine pins the arrival price →
execution engine emits sub-orders on `IClock` ticks → pre-trade risk gate validates each
sub-order → venue adapter signs and submits → fills return through `IStrategyContext.FillReceived`
→ slippage monitor updates and the breaker halts on breach.

### Execution & Risk Flow

```mermaid
sequenceDiagram
    participant S as BYTEX Strategy
    participant E as AlgoGuardEngine
    participant X as Execution Algo
    participant R as RiskGuard / Breaker
    participant V as Venue Adapter

    S->>E: ParentOrderRequest
    E->>R: pin arrival price
    loop each IClock slice
        E->>X: OnTick(market tick)
        X->>R: CheckPreTrade(sub-order)
        alt approved
            R-->>X: ok
            X->>E: TrySend(OrderRequest)
            E->>V: signed REST order
            V-->>E: OrderFillEvent
            E->>R: RecordExecution(price, qty)
        else projected slippage breach
            R-->>E: RiskBreached → HaltAll()
            E->>V: cancel open sub-orders
        end
    end
```

Full-resolution diagram: ![Architecture](docs/architecture.png)

![CLI output](docs/demo-screenshots/cli-output.png)

---

## Tech Stack

| Layer | Technology | Purpose |
| :--- | :--- | :--- |
| Core library | C# / .NET 10 | Deterministic execution + risk engine |
| SDK abstraction | `Bytex.Sdk` (net10.0) | `IStrategyContext`, `IClock`, venue interfaces |
| Venue adapters | REST + HMAC-SHA256 | Binance Spot, Binance Futures, Bybit V5 testnets |
| CLI | .NET console | Backtest, paper, live testnet, kill-switch |
| Testing | xUnit | 16 deterministic + adapter tests |
| Packaging | Docker, Makefile | One-command build/test/run |

---

## Getting Started (Local Setup)

**Prerequisites:** .NET 10 SDK (`dotnet --version` ≥ 10.0.100). Docker optional.

```bash
# 1. build
dotnet build Bytex.AlgoGuard.sln

# 2. tests (16)
dotnet test Bytex.AlgoGuard.sln

# 3. deterministic backtest — breaker trips on a 2% price spike
dotnet run --project samples/Bytex.AlgoGuard.Cli -- backtest

# 4. paper TWAP over real testnet quotes — no account or keys needed
dotnet run --project samples/Bytex.AlgoGuard.Cli -- paper binance BTCUSDT 0.01 5 3
```

One-command verification: `bash scripts/verify.sh` or `make test backtest paper`.

### Docker

```bash
docker compose up --build          # runs the backtest
docker compose run --rm tests      # runs the unit test suite
```

### Live testnet run (optional)

Binance Spot testnet is free and needs no KYC (GitHub login at
[testnet.binance.vision](https://testnet.binance.vision)).

```bash
cp .env.example .env            # fill in BYTEX_TESTNET_API_KEY / _SECRET
set -a && . ./.env && set +a
bash scripts/live_smoke.sh      # real order + cancel + kill-switch + 5-slice TWAP
```

<details>
<summary><strong>Expected backtest output</strong></summary>

```text
$ dotnet run --project samples/Bytex.AlgoGuard.Cli -- backtest
TWAP started BTCUSDT Buy 10 in 10 slices
Pre-trade rejected: Projected slippage 199.20 bps exceeds limit 50 bps
RISK BREACH: Projected slippage 199.20 bps exceeds limit 50 bps
Halted=True Slippage=-1.00bps Slices=6/10
```

</details>

---

## Benchmarks & Verification

Measured on the live Binance Spot testnet (BTCUSDT) and the deterministic backtest:

| Check | Result |
| :--- | :--- |
| Unit tests | 16 / 16 passing |
| Backtest determinism | 1,000 ticks → 10 slices at t = 0..9 min |
| Backtest circuit breaker | 2% price spike → halted at slice 6/10 |
| Live single order | filled `0.0002 BTC @ 47249.85` |
| Live cancel | PASS |
| Live kill-switch | `Halted=True`, open orders = 0 |
| Live 5-slice TWAP | 5/5 filled, `0.001 BTC`, slippage `-0.29 bps` |
| Paper (live quotes) | Binance `-0.41 bps`, Bybit `-27.74 bps` |

---

## Live Testing (Binance Spot Testnet)

<p align="center">
  <img src="./docs/live-testing-terminal.svg" alt="Binance Spot Testnet Live Testing Log & 5-Slice TWAP Replay" width="100%" />
</p>

<p align="center">
  <img src="./docs/live-bugs-fixed.svg" alt="6 Bugs Found Only Through Live Testing — All Fixed" width="100%" />
</p>

---

## API & Usage

```csharp
var engine = new AlgoGuardEngine(context, new AlgoGuardConfig
{
    MaxSlippageBps = 50m,
    EnableJitter = true,
    EmergencyHaltOnBreach = true
});

engine.ExecuteTwap(new ParentOrderRequest
{
    Symbol = "BTCUSDT",
    Side = OrderSide.Buy,
    TotalQuantity = 10m,
    Duration = TimeSpan.FromMinutes(15),
    SliceInterval = TimeSpan.FromMinutes(1)
});
```

Full reference: [docs/API.md](docs/API.md).

---

## Repository Layout

```text
bytex-algoguard/
├── src/
│   ├── Bytex.Sdk/                  # BYTEX SDK abstraction + test harness
│   │   ├── Interfaces/             # IClock, IStrategyContext, IVenueAdapter
│   │   ├── Models/                 # TickEvent, OrderRequest, OrderFillEvent, ParentOrderRequest
│   │   └── Testing/                # ManualClock, MockStrategyContext
│   └── Bytex.AlgoGuard/            # Core library
│       ├── Configuration/          # AlgoGuardConfig, JitterConfig
│       ├── Execution/              # TwapExecutionAlgo, IcebergExecutionAlgo, AdaptivePricer
│       ├── Risk/                   # SlippageMonitor, RiskGuard, CircuitBreaker
│       ├── Adapters/               # Binance Spot/Futures, Bybit V5, LiveStrategyContext, TestnetSigner
│       ├── Control/                # AlgoGuardCommand + AlgoGuardController (CLI kill-switch)
│       └── AlgoGuardEngine.cs      # Main facade
├── tests/
│   └── Bytex.AlgoGuard.Tests/      # xUnit: execution, risk, adapter tests
├── samples/
│   ├── Bytex.AlgoGuard.SampleStrategy/   # SampleQuantStrategy + appsettings.json
│   └── Bytex.AlgoGuard.Cli/              # backtest | paper | live | livetwap | halt | status
├── docs/
│   ├── banner.svg                  # README banner
│   ├── architecture.png            # System architecture diagram
│   ├── API.md                      # C# API + CLI reference
│   └── demo-screenshots/           # CLI output capture
├── scripts/
│   ├── verify.sh                   # build + test + backtest + paper
│   ├── live_smoke.sh               # live testnet smoke (needs keys)
│   └── make_architecture.py        # regenerate architecture.png
├── .github/workflows/ci.yml        # CI: build + test on push
├── Dockerfile / docker-compose.yml # One-command local run
├── Makefile
├── .env.example
├── CHALLENGES.md                   # Technical deep dive
└── SPONSOR_INTEGRATION.md          # BYTEX interface usage + feedback
```

---

## Challenges We Solved

See [CHALLENGES.md](CHALLENGES.md) for the full write-up. Highlights:

- **Deterministic time** — no system timers anywhere; all timing from `IClock`.
- **Arrival-price pinning** — benchmark the first observed mid when no tick exists at submit.
- **Live-only constraints** — Binance's 36-char client order ID cap, 5 USDT min notional,
  and the fill-reporting race — all found and fixed during real testnet runs.

---

## Security & Edge Cases

- **Secrets** — keys are read from environment variables (`BYTEX_TESTNET_API_KEY/_SECRET`);
  `.env` is git-ignored and `.env.example` ships empty. Testnet keys only.
- **Order IDs** — sanitized to Binance's 36-char `[a-zA-Z0-9-_]` range.
- **Risk fail-safe** — a halted engine refuses to dispatch; `EmergencyHaltOnBreach` cancels
  open orders automatically.
- **Deterministic replay** — fixed jitter seed makes backtests reproducible.
- **Input validation** — quantity/price must be positive; non-positive mid prices are ignored.

---

## What's Next

1. WebSocket user-data stream for push fills (replace REST polling).
2. Portfolio-level exposure accounting wired to live positions.
3. Participation-rate-capped sizing from order-book depth.
4. Post-trade TCA report (arrival, VWAP, implementation shortfall).

---

## Team

| Name | Role | Built |
| :--- | :--- | :--- |
| Byte x AlgoGuard | Engineering | Engine, risk guard, adapters, CLI, tests |

---

## License

MIT — see [LICENSE](LICENSE).

## Acknowledgments

Built on the BYTEX strategy surface. Thanks to the Binance and Bybit public testnet APIs
for documentation and free test environments.
