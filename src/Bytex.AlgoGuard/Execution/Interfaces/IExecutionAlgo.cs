using Bytex.Sdk.Models;

namespace Bytex.AlgoGuard.Execution.Interfaces;

public interface IExecutionAlgo
{
    string AlgoId { get; }
    bool IsActive { get; }

    void StartParentOrder(ParentOrderRequest parentOrder);
    void OnTick(TickEvent tick);
    void OnOrderFill(OrderFillEvent fill);
    void Cancel();
}
