using System.Net;
using System.Text;
using Bytex.AlgoGuard.Adapters;
using Bytex.Sdk.Models;
using Xunit;

namespace Bytex.AlgoGuard.Tests.Adapters;

public class TestnetAdapterTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly string _response;
        public StubHandler(string response) => _response = response;

        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }
        public string? LastQuery { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastRequest = request;
            LastQuery = request.RequestUri?.Query;
            if (request.Content is not null)
            {
                LastBody = await request.Content.ReadAsStringAsync(ct);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_response, Encoding.UTF8, "application/json")
            };
        }
    }

    [Fact]
    public void HmacSha256_Matches_Known_Vector()
    {
        // RFC 4231 test case 2
        var sig = TestnetSigner.HexHmacSha256("Jefe", "what do ya want for nothing?");
        Assert.Equal("5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843", sig);
    }

    [Fact]
    public async Task Binance_Adapter_Signs_And_Submits_Order()
    {
        var handler = new StubHandler("{\"orderId\": 12345, \"status\": \"NEW\"}");
        using var http = new HttpClient(handler);
        using var adapter = new BinanceFuturesTestnetAdapter(
            new TestnetCredentials { ApiKey = "key", ApiSecret = "secret" }, http);

        var orderId = await adapter.PlaceOrderAsync(new OrderRequest
        {
            Symbol = "BTCUSDT",
            Side = OrderSide.Buy,
            Quantity = 0.01m,
            Price = 50_000m,
            OrderType = OrderType.Limit,
            ClientOrderId = "test-1"
        });

        Assert.Equal("12345", orderId);
        var req = handler.LastRequest!;
        Assert.Equal("key", req.Headers.GetValues("X-MBX-APIKEY").Single());
        Assert.Contains("signature=", handler.LastQuery);
        Assert.Contains("symbol=BTCUSDT", handler.LastQuery);
        Assert.Contains("side=BUY", handler.LastQuery);
        Assert.Single(adapter.OpenOrders);
    }

    [Fact]
    public async Task Bybit_Adapter_Sends_Bapi_Headers()
    {
        var handler = new StubHandler("{\"retCode\":0,\"result\":{\"orderId\":\"abc\"}}");
        using var http = new HttpClient(handler);
        using var adapter = new BybitTestnetAdapter(
            new TestnetCredentials { ApiKey = "bk", ApiSecret = "bs" }, http);

        var orderId = await adapter.PlaceOrderAsync(new OrderRequest
        {
            Symbol = "BTCUSDT",
            Side = OrderSide.Sell,
            Quantity = 0.01m,
            Price = 50_000m,
            OrderType = OrderType.Limit,
            ClientOrderId = "bybit-1"
        });

        Assert.Equal("abc", orderId);
        Assert.NotNull(handler.LastRequest!.Headers.GetValues("X-BAPI-SIGN").SingleOrDefault());
        Assert.Contains("\"orderLinkId\":\"bybit-1\"", handler.LastBody);
        Assert.Contains("\"side\":\"Sell\"", handler.LastBody);
    }

    [Fact]
    public async Task Adapter_Emits_Fill_And_Updates_State()
    {
        var handler = new StubHandler("{\"orderId\": 999, \"status\": \"NEW\"}");
        using var http = new HttpClient(handler);
        using var adapter = new BinanceFuturesTestnetAdapter(
            new TestnetCredentials { ApiKey = "key", ApiSecret = "secret" }, http);

        await adapter.PlaceOrderAsync(new OrderRequest
        {
            Symbol = "BTCUSDT",
            Side = OrderSide.Buy,
            Quantity = 1m,
            Price = 50_000m,
            OrderType = OrderType.Limit,
            ClientOrderId = "fill-1"
        });

        OrderFillEvent? observed = null;
        adapter.FillReceived += f => observed = f;

        adapter.ApplyExchangeUpdate("999", OrderStatus.Filled, filledQty: 1m, avgPrice: 50_005m);

        Assert.NotNull(observed);
        Assert.Equal(1m, observed!.Quantity);
        Assert.Equal(50_005m, observed.Price);
        Assert.Empty(adapter.OpenOrders);
    }
}
