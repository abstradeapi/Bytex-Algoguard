using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Bytex.Sdk.Interfaces;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Adapters;

/// <summary>
/// Bybit V5 testnet adapter (https://api-testnet.bybit.com). Uses the V5
/// X-BAPI-* header signature scheme: HMAC_sig(timestamp + apiKey + recvWindow + body).
/// </summary>
public sealed class BybitTestnetAdapter : IVenueAdapter, IDisposable
{
    private readonly HttpClient _http;
    private readonly TestnetCredentials _credentials;
    private readonly string _baseUrl;
    private readonly Dictionary<string, Order> _orders = new();
    private readonly object _sync = new();

    public BybitTestnetAdapter(
        TestnetCredentials credentials,
        HttpClient? http = null,
        string baseUrl = "https://api-testnet.bybit.com")
    {
        _credentials = credentials;
        _http = http ?? new HttpClient();
        _baseUrl = credentials.BaseUrl is { Length: > 0 } custom ? custom : baseUrl;
    }

    public string Name => "BybitTestnet";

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
        var body = JsonSerializer.Serialize(new
        {
            category = "linear",
            symbol = request.Symbol,
            side = request.Side == OrderSide.Buy ? "Buy" : "Sell",
            orderType = request.OrderType == OrderType.Market ? "Market" : "Limit",
            qty = request.Quantity.ToString(CultureInfo.InvariantCulture),
            price = request.OrderType == OrderType.Limit
                ? request.Price.ToString(CultureInfo.InvariantCulture)
                : null,
            orderLinkId = request.ClientOrderId
        });

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        var recvWindow = "5000";
        var signature = TestnetSigner.HexHmacSha256(
            _credentials.ApiSecret, timestamp + _credentials.ApiKey + recvWindow + body);

        using var message = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/v5/order/create");
        message.Content = new StringContent(body, Encoding.UTF8, "application/json");
        message.Headers.Add("X-BAPI-API-KEY", _credentials.ApiKey);
        message.Headers.Add("X-BAPI-TIMESTAMP", timestamp);
        message.Headers.Add("X-BAPI-RECV-WINDOW", recvWindow);
        message.Headers.Add("X-BAPI-SIGN", signature);

        using var response = await _http.SendAsync(message, ct).ConfigureAwait(false);
        var responseBody = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var doc = JsonDocument.Parse(responseBody);
        var orderId = doc.RootElement.TryGetProperty("result", out var result)
                      && result.TryGetProperty("orderId", out var idEl)
            ? idEl.GetString() ?? request.ClientOrderId
            : request.ClientOrderId;

        lock (_sync)
        {
            _orders[orderId] = new Order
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

        var body = JsonSerializer.Serialize(new
        {
            category = "linear",
            symbol = order.Symbol,
            orderLinkId = clientOrderId
        });

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        var recvWindow = "5000";
        var signature = TestnetSigner.HexHmacSha256(
            _credentials.ApiSecret, timestamp + _credentials.ApiKey + recvWindow + body);

        using var message = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/v5/order/cancel");
        message.Content = new StringContent(body, Encoding.UTF8, "application/json");
        message.Headers.Add("X-BAPI-API-KEY", _credentials.ApiKey);
        message.Headers.Add("X-BAPI-TIMESTAMP", timestamp);
        message.Headers.Add("X-BAPI-RECV-WINDOW", recvWindow);
        message.Headers.Add("X-BAPI-SIGN", signature);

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
