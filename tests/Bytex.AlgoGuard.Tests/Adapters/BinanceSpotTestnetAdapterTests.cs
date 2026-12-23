using System.Net;
using System.Text;
using Bytex.AlgoGuard.Adapters;
using Bytex.AlgoGuard.Configuration;
using Bytex.AlgoGuard.Execution;
using Bytex.Sdk.Models;
using Xunit;

namespace Bytex.AlgoGuard.Tests.Adapters;

public class BinanceSpotTestnetAdapterTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, string> _respond;
        public StubHandler(Func<HttpRequestMessage, string> respond) => _respond = respond;

        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastQuery { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastRequest = request;
            LastQuery = request.RequestUri?.Query;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_respond(request), Encoding.UTF8, "application/json")
            });
        }
    }

    [Fact]
    public async Task Spot_Adapter_Posts_To_ApiV3_With_Signature()
    {
        var handler = new StubHandler(_ => "{\"orderId\":4242,\"status\":\"NEW\"}");
        using var http = new HttpClient(handler);
        using var adapter = new BinanceSpotTestnetAdapter(
            new TestnetCredentials { ApiKey = "k", ApiSecret = "s" }, http);

        var id = await adapter.PlaceOrderAsync(new OrderRequest
        {
            Symbol = "BTCUSDT",
            Side = OrderSide.Buy,
            Quantity = 0.001m,
            Price = 47000m,
            OrderType = OrderType.Limit,
            ClientOrderId = "abc_twap_0"
        });

        Assert.Equal("4242", id);
        Assert.Contains("/api/v3/order", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.Contains("signature=", handler.LastQuery);
        Assert.Contains("newClientOrderId=abc_twap_0", handler.LastQuery);
        Assert.Equal("k", handler.LastRequest.Headers.GetValues("X-MBX-APIKEY").Single());
    }

    [Fact]
    public async Task Spot_Adapter_Polls_Fill_And_Raises_Event()
    {
        var calls = 0;
        var handler = new StubHandler(_ =>
        {
            calls++;
            return calls == 1
                ? "{\"orderId\":77,\"status\":\"NEW\"}"
                : "{\"orderId\":77,\"status\":\"FILLED\",\"executedQty\":\"0.00100000\",\"cummulativeQuoteQty\":\"47.00000000\"}";
        });
        using var http = new HttpClient(handler);
        using var adapter = new BinanceSpotTestnetAdapter(
            new TestnetCredentials { ApiKey = "k", ApiSecret = "s" }, http);

        OrderFillEvent? fill = null;
        adapter.FillReceived += f => fill = f;

        var id = await adapter.PlaceOrderAsync(new OrderRequest
        {
            Symbol = "BTCUSDT",
            Side = OrderSide.Buy,
            Quantity = 0.001m,
            Price = 47000m,
            OrderType = OrderType.Limit,
            ClientOrderId = "poll_1"
        });
        await adapter.PollOrderAsync(id);

        Assert.NotNull(fill);
        Assert.Equal(0.001m, fill!.Quantity);
        Assert.Equal(47000m, fill.Price);
        Assert.Empty(adapter.OpenOrders);
    }

    [Fact]
    public void AggressivePricing_Crosses_The_Spread()
    {
        var tick = new TickEvent
        {
            Symbol = "BTCUSDT",
            Timestamp = DateTime.UtcNow,
            BestBid = 100m,
            BestAsk = 101m
        };

        var passive = new AlgoGuardConfig { AdaptiveLimitPricing = true, AggressivePricing = false };
        var aggressive = new AlgoGuardConfig { AdaptiveLimitPricing = true, AggressivePricing = true };

        Assert.Equal(100m, AdaptivePricer.CalculateLimitPrice(tick, OrderSide.Buy, passive));
        Assert.Equal(101m, AdaptivePricer.CalculateLimitPrice(tick, OrderSide.Buy, aggressive));
        Assert.Equal(101m, AdaptivePricer.CalculateLimitPrice(tick, OrderSide.Sell, passive));
        Assert.Equal(100m, AdaptivePricer.CalculateLimitPrice(tick, OrderSide.Sell, aggressive));
    }
}
