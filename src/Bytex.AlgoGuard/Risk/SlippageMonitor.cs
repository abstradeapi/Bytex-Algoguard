using Bytex.AlgoGuard.Configuration;

namespace Bytex.AlgoGuard.Risk;

public sealed class SlippageMonitor
{
    private readonly AlgoGuardConfig _config;
    private decimal _benchmarkArrivalPrice;
    private decimal _totalExecutedValue;
    private decimal _totalExecutedVolume;
    private bool _isBuy;

    public SlippageMonitor(AlgoGuardConfig config) => _config = config;

    public bool IsBreached { get; private set; }
    public decimal RealizedSlippageBps { get; private set; }
    public decimal AverageExecutionPrice => _totalExecutedVolume > 0m ? _totalExecutedValue / _totalExecutedVolume : 0m;

    public void SetArrivalPrice(decimal arrivalPrice)
    {
        _benchmarkArrivalPrice = arrivalPrice;
        _totalExecutedValue = 0m;
        _totalExecutedVolume = 0m;
        IsBreached = false;
        RealizedSlippageBps = 0m;
    }

    public void SetSide(bool isBuy) => _isBuy = isBuy;

    public bool RecordExecution(decimal fillPrice, decimal fillQty, bool isBuy)
    {
        _isBuy = isBuy;
        _totalExecutedVolume += fillQty;
        _totalExecutedValue += fillPrice * fillQty;

        if (_benchmarkArrivalPrice <= 0m || _totalExecutedVolume <= 0m)
        {
            return IsBreached;
        }

        var vwapExec = _totalExecutedValue / _totalExecutedVolume;
        RealizedSlippageBps = isBuy
            ? (vwapExec - _benchmarkArrivalPrice) / _benchmarkArrivalPrice * 10_000m
            : (_benchmarkArrivalPrice - vwapExec) / _benchmarkArrivalPrice * 10_000m;

        if (RealizedSlippageBps > _config.MaxSlippageBps)
        {
            IsBreached = true;
        }

        return IsBreached;
    }

    public void Reset()
    {
        IsBreached = false;
        RealizedSlippageBps = 0m;
    }
}
