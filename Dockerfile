<FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Bytex.AlgoGuard.sln ./
COPY src/Bytex.Sdk/Bytex.Sdk.csproj src/Bytex.Sdk/
COPY src/Bytex.AlgoGuard/Bytex.AlgoGuard.csproj src/Bytex.AlgoGuard/
COPY tests/Bytex.AlgoGuard.Tests/Bytex.AlgoGuard.Tests.csproj tests/Bytex.AlgoGuard.Tests/
COPY samples/Bytex.AlgoGuard.Cli/Bytex.AlgoGuard.Cli.csproj samples/Bytex.AlgoGuard.Cli/
COPY samples/Bytex.AlgoGuard.SampleStrategy/Bytex.AlgoGuard.SampleStrategy.csproj samples/Bytex.AlgoGuard.SampleStrategy/

RUN dotnet restore Bytex.AlgoGuard.sln

COPY . .
RUN dotnet build Bytex.AlgoGuard.sln -c Release --no-restore
RUN dotnet test Bytex.AlgoGuard.sln -c Release --no-build

WORKDIR /src/samples/Bytex.AlgoGuard.Cli
ENTRYPOINT ["dotnet", "run", "--no-build", "-c", "Release", "--"]
