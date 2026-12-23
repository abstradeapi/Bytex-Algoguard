using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Execution.Interfaces;

/// <summary>
/// Narrow sink used by execution algorithms to dispatch sub-orders. The engine
/// implements this to apply pre-trade risk checks and halt gating.
/// </summary>
public interface IOrderGateway
{
    bool TrySend(OrderRequest request);
    bool Cancel(string clientOrderId);
}
