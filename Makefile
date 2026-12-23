.PHONY: build test backtest paper live-dry clean

build:
	dotnet build Bytex.AlgoGuard.sln

test:
	dotnet test Bytex.AlgoGuard.sln

backtest:
	dotnet run --project samples/Bytex.AlgoGuard.Cli -- backtest

paper:
	dotnet run --project samples/Bytex.AlgoGuard.Cli -- paper binance BTCUSDT 0.01 5 3

live-dry:
	dotnet run --project samples/Bytex.AlgoGuard.Cli -- live BTCUSDT 0.0002

clean:
	find . -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
