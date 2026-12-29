using Xunit;

namespace Farsight.Chains.Tests;

public sealed class SvmChainRegistryTests
{
    [Fact]
    public void Chains_ShouldContainSolana()
        => Assert.True(SvmChainRegistry.IsRegisteredChain("Solana"));

    // Farsight.Rpc stores only the chain name, so a name must identify the chain type.
    [Fact]
    public void Chains_ShouldNotShareNamesWithEvmChains()
        => Assert.All(SvmChainRegistry.Chains, chain => Assert.False(EvmChainRegistry.IsRegisteredChain(chain.Name), chain.Name));
}
