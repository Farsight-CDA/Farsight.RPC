using Farsight.Common;

namespace Farsight.Rpc.Api.Configuration;

[ConfigOption(SectionName = "PublicRpcs")]
public sealed class PublicRpcsConfiguration
{
    public bool Enabled { get; init; } = true;
    public TimeSpan RefreshInterval { get; init; } = TimeSpan.FromMinutes(30);
    public int ValidationConcurrency { get; init; } = 16;
    public TimeSpan ValidationTimeout { get; init; } = TimeSpan.FromSeconds(8);
}
