using Farsight.Rpc.Api.Persistence.Entities;
using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Api.Services;
using Microsoft.EntityFrameworkCore;
using System.Collections.Immutable;

namespace Farsight.Rpc.Api.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public const string NAME_CASE_INSENSITIVE_COLLATION = "name_case_insensitive";

    public DbSet<ApplicationEnvironment> ApplicationEnvironments => Set<ApplicationEnvironment>();
    public DbSet<ConsumerApplication> ConsumerApplications => Set<ConsumerApplication>();
    public DbSet<ConsumerApiKey> ConsumerApiKeys => Set<ConsumerApiKey>();
    public DbSet<RpcErrorGroup> RpcErrorGroups => Set<RpcErrorGroup>();
    public DbSet<RpcProvider> RpcProviders => Set<RpcProvider>();
    public DbSet<SecurityKeyChallenge> SecurityKeyChallenges => Set<SecurityKeyChallenge>();
    public DbSet<SecurityKeyChallenge.Login> SecurityKeyLoginChallenges => Set<SecurityKeyChallenge.Login>();
    public DbSet<SecurityKeyChallenge.Registration> SecurityKeyRegistrationChallenges => Set<SecurityKeyChallenge.Registration>();
    public DbSet<UserSecurityKey> UserSecurityKeys => Set<UserSecurityKey>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<WalletApiKey> WalletApiKeys => Set<WalletApiKey>();
    public DbSet<WalletPrivateKey> WalletPrivateKeys => Set<WalletPrivateKey>();
    public DbSet<WalletPrivateKeyGroup> WalletPrivateKeyGroups => Set<WalletPrivateKeyGroup>();

    public DbSet<RpcEndpoint> Rpcs => Set<RpcEndpoint>();
    public DbSet<RpcProbe> RpcProbes => Set<RpcProbe>();
    public DbSet<RpcTag> RpcTags => Set<RpcTag>();
    public DbSet<RpcTagCondition> RpcTagConditions => Set<RpcTagCondition>();
    public DbSet<RpcTagAssignment> RpcTagAssignments => Set<RpcTagAssignment>();
    public DbSet<RpcCheck> RpcChecks => Set<RpcCheck>();
    public DbSet<RpcCheckRequirement> RpcCheckRequirements => Set<RpcCheckRequirement>();

    // Call once per configuration change in the same transaction. A null ID updates all applications.
    public Task IncrementRpcConfigurationVersionAsync(Guid? applicationId, CancellationToken ct)
        => ConsumerApplications
            .Where(application => applicationId == null || application.Id == applicationId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.RpcConfigurationVersion, x => x.RpcConfigurationVersion + 1), ct);

    public async Task<bool> AllTagsExistAsync(Guid applicationId, ImmutableArray<Guid> tagIds, CancellationToken ct)
    {
        int existingTagCount = await RpcTags
            .CountAsync(tag => tag.ApplicationId == applicationId && tagIds.Contains(tag.Id), ct);

        return existingTagCount == tagIds.Length;
    }

    public async Task<bool> AllProvidersExistAsync(Guid applicationId, ImmutableArray<Guid> providerIds, CancellationToken ct)
    {
        var customProviderIds = providerIds.Remove(RpcProviderMatcher.PublicFallback.Id);

        if(customProviderIds.Length == 0)
        {
            return true;
        }

        int existingCount = await RpcProviders
            .CountAsync(provider => provider.ApplicationId == applicationId && customProviderIds.Contains(provider.Id), ct);

        return existingCount == customProviderIds.Length;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasCollation(
            NAME_CASE_INSENSITIVE_COLLATION,
            locale: "und-u-ks-level2",
            provider: "icu",
            deterministic: false);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
