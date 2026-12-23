using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Bytex.Sdk.Interfaces;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Adapters;

/// <summary>
/// Binance USDⓈ-M Futures testnet adapter (https://testnet.binancefuture.com).
/// Translates BYTEX orders into signed REST calls and polls order status to
/// emit <see cref="FillReceived"/> events.
/// </summary>
public sealed class BinanceFuturesTestnetAdapter : IVenueAdapter, IDisposable
{
    private readonly HttpClient _http;
    private readonly TestnetCredentials _credentials;
    private readonly string _baseUrl;
    private readonly Dictionary<string, Order> _orders = new();
    private readonly object _sync = new();

    public BinanceFuturesTestnetAdapter(
        TestnetCredentials credentials,
        HttpClient? http = null,
        string baseUrl = "https://testnet.binancefuture.com")
    {
        _credentials = credentials;
        _http = http ?? new HttpClient();
        _baseUrl = credentials.BaseUrl is { Length: > 0 } custom ? custom : baseUrl;
    }

    public string Name => "BinanceFuturesTestnet";

    public event Action<OrderFillEvent>? FillReceived;

    public IReadOnlyCollection<Order> OpenOrders
    {
        get
        {
            lock (_sync)
            {
                return _orders.Values.Where(o => o.Status is OrderStatus.Open or OrderStatus.PartiallyFilled).ToArray();
            }
        }
    }

    public async Task<string> PlaceOrderAsync(OrderRequest request, CancellationToken ct = default)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var side = request.Side == OrderSide.Buy ? "BUY" : "SELL";
        var type = request.OrderType == OrderType.Market ? "MARKET" : "LIMIT";

        var query = $"symbol={request.Symbol}&side={side}&type={type}" +
                    $"&quantity={request.Quantity.ToString(CultureInfo.InvariantCulture)}";
        if (type == "LIMIT")
        {
            query += $"&price={request.Price.ToString(CultureInfo.InvariantCulture)}&timeInForce=GTC";
        }

        query += $"&newClientOrderId={request.ClientOrderId}&timestamp={timestamp}";
        var signature = TestnetSigner.HexHmacSha256(_credentials.ApiSecret, query);
        var url = $"{_baseUrl}/fapi/v1/order?{query}&signature={signature}";

        using var message = new HttpRequestMessage(HttpMethod.Post, url);
        message.Headers.Add("X-MBX-APIKEY", _credentials.ApiKey);
        using var response = await _http.SendAsync(message, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var doc = JsonDocument.Parse(body);
        var orderId = doc.RootElement.TryGetProperty("orderId", out var idEl)
            ? idEl.GetInt64().ToString(CultureInfo.InvariantCulture)
            : request.ClientOrderId;

        lock (_sync)
        {
            var order = new Order
            {
                OrderId = orderId,
                ClientOrderId = request.ClientOrderId,
                Symbol = request.Symbol,
                Side = request.Side,
                Type = request.OrderType,
                Price = request.Price,
                Quantity = request.Quantity,
                Status = OrderStatus.Open
            };
            _orders[orderId] = order;
        }

        return orderId;
    }

    public bool CancelOrder(string clientOrderId)
    {
        Order? order;
        lock (_sync)
        {
            order = _orders.Values.FirstOrDefault(o => o.ClientOrderId == clientOrderId);
            if (order is null)
            {
                return false;
            }
        }

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var query = $"symbol={order.Symbol}&origClientOrderId={clientOrderId}&timestamp={timestamp}";
        var signature = TestnetSigner.HexHmacSha256(_credentials.ApiSecret, query);
        var url = $"{_baseUrl}/fapi/v1/order?{query}&signature={signature}";

        using var message = new HttpRequestMessage(HttpMethod.Delete, url);
        message.Headers.Add("X-MBX-APIKEY", _credentials.ApiKey);

        try
        {
            using var response = _http.Send(message);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }
        }
        catch (HttpRequestException)
        {
            return false;
        }

        lock (_sync)
        {
            order.Status = OrderStatus.Cancelled;
        }

        return true;
    }

    public void ApplyExchangeUpdate(string orderId, OrderStatus status, decimal filledQty, decimal avgPrice)
    {
        Order? order;
        lock (_sync)
        {
            if (!_orders.TryGetValue(orderId, out order))
            {
                return;
            }

            var delta = filledQty - order.FilledQuantity;
            order.FilledQuantity = filledQty;
            order.Status = status;

            if (delta <= 0m)
            {
                return;
            }

            FillReceived?.Invoke(new OrderFillEvent
            {
                Symbol = order.Symbol,
                Side = order.Side,
                Price = avgPrice,
                Quantity = delta,
                Timestamp = DateTime.UtcNow,
                ClientOrderId = order.ClientOrderId,
                OrderId = order.OrderId
            });
        }
    }

    public void Dispose() => _http.Dispose();
}
