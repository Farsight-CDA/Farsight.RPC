using Farsight.Rpc.Types.Evm;

namespace Farsight.Rpc.Sdk.Client;

public sealed class FarsightRpcOptions
{
    public Uri ApiUrl { get; set; } = new Uri("https://rpc.farsight-cda.de");
    public EvmRpcResiliencyOptions EvmResiliency { get; set; } = EvmRpcResiliencyOptions.Default;

    /// <summary>How often active EVM transports check for configuration changes. Set to null to disable automatic refresh.</summary>
    public TimeSpan? EvmRefreshInterval
    {
        get;
        set {
            if(value is { } interval)
            {
                ArgumentOutOfRangeException.ThrowIfLessThan(interval, TimeSpan.FromMilliseconds(1));
                ArgumentOutOfRangeException.ThrowIfGreaterThan(interval.TotalMilliseconds, UInt32.MaxValue - 1d);
            }

            field = value;
        }
    } = TimeSpan.FromMinutes(1);
}
