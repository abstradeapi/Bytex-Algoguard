#!/usr/bin/env bash
# Live order smoke test against Binance Spot testnet.
# Requires BYTEX_TESTNET_API_KEY and BYTEX_TESTNET_API_SECRET (testnet.binance.vision).
set -euo pipefail
cd "$(dirname "$0")/.."

if [[ -z "${BYTEX_TESTNET_API_KEY:-}" || -z "${BYTEX_TESTNET_API_SECRET:-}" ]]; then
  echo "Set BYTEX_TESTNET_API_KEY / BYTEX_TESTNET_API_SECRET first (see .env.example)." >&2
  exit 1
fi

echo "==> live single order + cancel + kill-switch"
dotnet run --project samples/Bytex.AlgoGuard.Cli -- live BTCUSDT 0.0002

echo "==> live 5-slice TWAP crossing the spread"
dotnet run --project samples/Bytex.AlgoGuard.Cli -- livetwap BTCUSDT 0.001 5 3
