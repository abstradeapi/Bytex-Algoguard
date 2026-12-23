using Bytex.Sdk.Interfaces;

namespace Bytex.Sdk.Testing;

public sealed class ManualClock : IClock
{
    public ManualClock(DateTime start) => CurrentTime = start;

    public DateTime CurrentTime { get; private set; }

    public void SetTime(DateTime time) => CurrentTime = time;

    public void AdvanceTime(TimeSpan delta) => CurrentTime += delta;
}
