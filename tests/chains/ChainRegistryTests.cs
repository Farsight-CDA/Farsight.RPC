using Xunit;

namespace Farsight.Chains.Tests;

public sealed class ChainRegistryTests
{
    [Fact]
    public void GetAllChains_ShouldReturnChains()
        => Assert.NotEmpty(ChainRegistry.Chains);

    [Fact]
    public void GetAllChains_ShouldHaveDefinedFinality()
        => Assert.All(ChainRegistry.Chains, chain => Assert.True(Enum.IsDefined(chain.Finality), chain.Name));
}
