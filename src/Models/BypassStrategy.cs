namespace Beshkan.Models;

public enum KernelDesyncMode
{
    Disabled,
    SimpleSplit,
    MultiSplit,
    FakeDomesticTtlSplit,
    FakeDomesticTtlDisorder,
    FakeBadSumDisorder,
    FakeBadSumWrongSeqSplit,
    FakeBadSumWrongSeqDisorder
}

public sealed record KernelDesyncProfile(
    KernelDesyncMode Mode,
    string FakeSni = "www.arvancloud.ir",
    byte FakeTtl = 5,
    bool DropQuic = true
);

public sealed class BypassStrategy
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string EngineArguments { get; set; } = string.Empty;
    public string ProxyArguments { get; set; } = string.Empty;
    public KernelDesyncProfile KernelProfile { get; set; } = new(KernelDesyncMode.MultiSplit);
}
