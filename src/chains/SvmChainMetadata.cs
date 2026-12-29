namespace Farsight.Chains;

/// <summary>
/// Metadata describing an SVM blockchain.
/// </summary>
/// <param name="Name">The human-readable name of the chain.</param>
public sealed record SvmChainMetadata(
    string Name
);
