#!/usr/bin/env bash
# One-shot verification: build, unit tests, deterministic backtest, live-quote paper run.
set -euo pipefail
cd "$(dirname "$0")/.."

echo "==> build"
dotnet build Bytex.AlgoGuard.sln

echo "==> unit tests"
dotnet test Bytex.AlgoGuard.sln

echo "==> deterministic backtest (circuit breaker trips on 2% price spike)"
dotnet run --project samples/Bytex.AlgoGuard.Cli --no-build -- backtest

echo "==> paper TWAP over live testnet quotes (no keys required)"
dotnet run --project samples/Bytex.AlgoGuard.Cli --no-build -- paper binance BTCUSDT 0.01 5 2
