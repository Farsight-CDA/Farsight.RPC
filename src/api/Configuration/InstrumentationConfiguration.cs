using Farsight.Common;

namespace Farsight.Rpc.Api.Configuration;

[ConfigOption(SectionName = SECTION_NAME)]
public sealed record InstrumentationConfiguration
{
    public const string SECTION_NAME = "Instrumentation";

    public string? MetricsListenUrl { get; init; }
    public string? LogsOTLPUrl { get; init; }
}
