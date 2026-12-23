using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Risk.Interfaces;

public interface IRiskGuard
{
    decimal RealizedSlippageBps { get; }
    bool IsBreached { get; }

    void SetArrivalPrice(decimal arrivalPrice, bool isBuy);
    bool RecordExecution(decimal fillPrice, decimal fillQty, bool isBuy);
    bool CheckPreTrade(OrderRequest order, decimal referencePrice, out string? reason);
    void Reset();
}
