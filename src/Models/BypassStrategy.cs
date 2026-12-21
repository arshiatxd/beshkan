namespace Beshkan.Models;

public sealed class BypassStrategy
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string EngineArguments { get; set; } = string.Empty;
    public string ProxyArguments { get; set; } = string.Empty;
}
