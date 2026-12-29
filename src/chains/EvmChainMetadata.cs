using EtherSharp.Types;

namespace Farsight.Chains;

/// <summary>
/// Metadata describing the capabilities and configuration of an EVM blockchain.
/// </summary>
/// <param name="Name">The human-readable name of the chain.</param>
/// <param name="ChainId">The EVM chain identifier.</param>
/// <param name="Finality">How quickly blocks on the chain become irreversible.</param>
/// <param name="SupportsPriorityFees">Whether the chain supports priority fees.</param>
/// <param name="SupportsGasRefunds">Whether the chain supports gas refunds.</param>
/// <param name="TransactionGasLimit">The highest gas limit a transaction can use. Chains without a dedicated limit use what fits into a block.</param>
/// <param name="EthCallGasLimitM">Optional <c>eth_call</c> gas limit in millions for chains whose RPCs default to less gas than they accept.</param>
/// <param name="NativeCurrency">The native currency of the chain.</param>
/// <param name="FlashCallerAddress">The address authorized for flash loan calls.</param>
/// <param name="StablecoinAddresses">Addresses of trusted stablecoins on the chain.</param>
/// <param name="Api3">Optional API3 oracle configuration.</param>
/// <param name="Pyth">Optional Pyth oracle configuration.</param>
public sealed record EvmChainMetadata(
    string Name,
    ulong ChainId,
    FinalityType Finality,
    bool SupportsPriorityFees,
    bool SupportsGasRefunds,
    ulong TransactionGasLimit,
    ulong? EthCallGasLimitM,

    NativeCurrency NativeCurrency,

    Address FlashCallerAddress,
    ReadOnlyMemory<Address> StablecoinAddresses,

    Api3Config? Api3,
    PythConfig? Pyth
);
