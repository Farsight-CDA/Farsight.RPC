using Farsight.Rpc.Types.Evm;

namespace Farsight.Rpc.Sdk.Client;

public sealed class FarsightRpcOptions
{
    public Uri ApiUrl { get; set; } = new Uri("https://rpc.farsight-cda.de");
    public EvmRpcResiliencyOptions EvmResiliency { get; set; } = EvmRpcResiliencyOptions.Default;
}
