using Xunit;

namespace Farsight.Chains.Tests;

public sealed class EvmChainRegistryTests
{
    [Fact]
    public void GetAllChains_ShouldReturnChains()
        => Assert.NotEmpty(EvmChainRegistry.Chains);

    [Fact]
    public void GetAllChains_ShouldHaveDefinedFinality()
        => Assert.All(EvmChainRegistry.Chains, chain => Assert.True(Enum.IsDefined(chain.Finality), chain.Name));

    [Fact]
    public void GetAllChains_ShouldHaveTransactionGasLimit()
        => Assert.All(EvmChainRegistry.Chains, chain => Assert.True(chain.TransactionGasLimit > 0, chain.Name));

    [Fact]
    public void GetAllChains_NativeCurrencyWithoutBalance_ShouldHaveNoTokens()
        => Assert.All(
            EvmChainRegistry.Chains.Where(chain => !chain.NativeCurrency.HasBalance),
            chain => Assert.True(chain.NativeCurrency is { WrappedTokenAddress: null, NativeTokenAddress: null }, chain.Name)
        );
}
