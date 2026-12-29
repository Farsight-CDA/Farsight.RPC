using EtherSharp.Client;
using Farsight.Chains;
using Microsoft.Extensions.Logging;
using System.Diagnostics.Metrics;

namespace Farsight.Rpc.Sdk.Evm;

/// <summary>
/// Configures EtherSharp clients from Farsight chain metadata.
/// </summary>
public static class EtherClientBuilderExtensions
{
    extension(EtherClientBuilder builder)
    {
        /// <summary>
        /// Applies the logging, chain ID, <c>eth_call</c> gas limit and metric settings shared by all clients of the chain.
        /// </summary>
        public EtherClientBuilder WithFarsightChain(EvmChainMetadata chain, ILoggerFactory loggerFactory, IMeterFactory meterFactory)
        {
            ArgumentNullException.ThrowIfNull(chain);
            ArgumentNullException.ThrowIfNull(loggerFactory);
            ArgumentNullException.ThrowIfNull(meterFactory);

            builder
                .WithLoggerFactory(loggerFactory, chain.Name)
                .WithChainId(chain.ChainId, ChainIdMode.Verify)
                .WithInstrumentation(meterFactory, new Dictionary<string, object?>()
                {
                    ["chain"] = chain.Name
                });

            if(chain.EthCallGasLimitM is ulong ethCallGasLimitM)
            {
                builder.WithEthCallGasLimit(ethCallGasLimitM * 1_000_000);
            }

            return builder;
        }
    }
}
