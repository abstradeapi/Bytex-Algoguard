using System.Globalization;
using System.Text.Json;
using Bytex.Sdk.Interfaces;
using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Adapters;

/// <summary>
/// Binance Spot testnet adapter (https://testnet.binance.vision, /api/v3 endpoints).
/// Signs REST calls with HMAC-SHA256 and tracks order state so fills can be
/// surfaced through <see cref="FillReceived"/>.
/// </summary>
public sealed class BinanceSpotTestnetAdapter : IVenueAdapter, IDisposable
{
    private readonly HttpClient _http;
    private readonly TestnetCredentials _credentials;
    private readonly string _baseUrl;
    private readonly Dictionary<string, Order> _orders = new();
    private readonly object _sync = new();

    public BinanceSpotTestnetAdapter(
        TestnetCredentials credentials,
        HttpClient? http = null,
        string baseUrl = "https://testnet.binance.vision")
    {
        _credentials = credentials;
        _http = http ?? new HttpClient();
        _baseUrl = credentials.BaseUrl is { Length: > 0 } custom ? custom : baseUrl;
    }

    public string Name => "BinanceSpotTestnet";

    public event Action<OrderFillEvent>? FillReceived;

    public IReadOnlyCollection<Order> OpenOrders
    {
        get
        {
            lock (_sync)
            {
                return _orders.Values
                    .Where(o => o.Status is OrderStatus.Open or OrderStatus.PartiallyFilled)
                    .ToArray();
            }
        }
    }

    public async Task<string> PlaceOrderAsync(OrderRequest request, CancellationToken ct = default)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var side = request.Side == OrderSide.Buy ? "BUY" : "SELL";
        var type = request.OrderType == OrderType.Market ? "MARKET" : "LIMIT";

        var query = $"symbol={request.Symbol}&side={side}&type={type}" +
                    $"&quantity={request.Quantity.ToString(CultureInfo.InvariantCulture)}" +
                    $"&newClientOrderId={request.ClientOrderId}";
        if (type == "LIMIT")
        {
            query += $"&price={request.Price.ToString(CultureInfo.InvariantCulture)}&timeInForce=GTC";
        }

        query += $"&timestamp={timestamp}";
        var signature = TestnetSigner.HexHmacSha256(_credentials.ApiSecret, query);
        var url = $"{_baseUrl}/api/v3/order?{query}&signature={signature}";

        using var message = new HttpRequestMessage(HttpMethod.Post, url);
        message.Headers.Add("X-MBX-APIKEY", _credentials.ApiKey);
        using var response = await _http.SendAsync(message, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(body);
        var orderId = doc.RootElement.TryGetProperty("orderId", out var idEl)
            ? idEl.GetInt64().ToString(CultureInfo.InvariantCulture)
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
            order = _orders.Values.FirstOrDefault(o => o.ClientOrderId == clientOrderId)
                    ?? _orders.Values.FirstOrDefault(o => o.OrderId == clientOrderId);
            if (order is null)
            {
                return false;
            }
        }

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var query = $"symbol={order.Symbol}&origClientOrderId={order.ClientOrderId}&timestamp={timestamp}";
        var signature = TestnetSigner.HexHmacSha256(_credentials.ApiSecret, query);
        var url = $"{_baseUrl}/api/v3/order?{query}&signature={signature}";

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

    /// <summary>
    /// Queries the exchange for the order's state and emits any new fill quantity.
    /// Call this after placing an order to learn whether it crossed the book.
    /// </summary>
    public async Task PollOrderAsync(string orderId, CancellationToken ct = default)
    {
        Order? order;
        lock (_sync)
        {
            if (!_orders.TryGetValue(orderId, out order))
            {
                return;
            }
        }

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var query = $"symbol={order.Symbol}&orderId={orderId}&timestamp={timestamp}";
        var signature = TestnetSigner.HexHmacSha256(_credentials.ApiSecret, query);
        var url = $"{_baseUrl}/api/v3/order?{query}&signature={signature}";

        using var message = new HttpRequestMessage(HttpMethod.Get, url);
        message.Headers.Add("X-MBX-APIKEY", _credentials.ApiKey);

        using var response = await _http.SendAsync(message, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        var status = root.GetProperty("status").GetString() ?? "NEW";
        var filledQty = decimal.Parse(root.GetProperty("executedQty").GetString() ?? "0", CultureInfo.InvariantCulture);
        var cumulativeQuote = decimal.Parse(root.GetProperty("cummulativeQuoteQty").GetString() ?? "0", CultureInfo.InvariantCulture);
        var avgPrice = filledQty > 0m ? cumulativeQuote / filledQty : order.Price;

        var newStatus = status switch
        {
            "FILLED" => OrderStatus.Filled,
            "CANCELED" or "EXPIRED" => OrderStatus.Cancelled,
            "PARTIALLY_FILLED" => OrderStatus.PartiallyFilled,
            "REJECTED" => OrderStatus.Rejected,
            _ => OrderStatus.Open
        };

        ApplyExchangeUpdate(orderId, newStatus, filledQty, avgPrice);
    }

    public void ApplyExchangeUpdate(string orderId, OrderStatus status, decimal filledQty, decimal avgPrice)
    {
        lock (_sync)
        {
            if (!_orders.TryGetValue(orderId, out var order))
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
