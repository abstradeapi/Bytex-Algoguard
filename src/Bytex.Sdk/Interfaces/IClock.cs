namespace Bytex.Sdk.Interfaces;

public interface IClock
{
    DateTime CurrentTime { get; }
}

public sealed class SystemClock : IClock
{
    public DateTime CurrentTime => DateTime.UtcNow;
}
