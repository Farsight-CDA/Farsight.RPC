using Farsight.Chains;
using Farsight.Common.Startup;
using Farsight.Rpc.Api.Common.Extensions;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api;

public partial class Startup : FarsightStartup
{
    public override Task StartingAsync(CancellationToken cancellationToken)
        => SetupServicesAsync(cancellationToken);

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await MigrateDatabaseAsync(cancellationToken);
        await InitializeServicesAsync(cancellationToken);
    }

    public override Task StartedAsync(CancellationToken cancellationToken)
        => RunServicesAsync(_lifetime.ApplicationStopping);

    private async Task MigrateDatabaseAsync(CancellationToken cancellationToken)
    {
        await using var scope = _provider.CreateAsyncScope();
        var encryption = scope.ServiceProvider.GetRequiredService<WalletMnemonicEncryption>();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.MigrateAsync(cancellationToken);
        await EncryptExistingWalletMnemonicsAsync(dbContext, encryption, cancellationToken);
        await CleanupDeprecatedChainsAsync(dbContext, cancellationToken);
    }

    private static async Task EncryptExistingWalletMnemonicsAsync(
        AppDbContext dbContext,
        WalletMnemonicEncryption encryption,
        CancellationToken cancellationToken
    )
    {
        bool legacyColumnExists = await dbContext.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS (
                SELECT 1 FROM pg_catalog.pg_attribute
                WHERE attrelid = '"Wallets"'::regclass AND attname = 'Mnemonic' AND NOT attisdropped
            ) AS "Value"
            """).SingleAsync(cancellationToken);
        if(!legacyColumnExists)
        {
            return;
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var wallets = await dbContext.Database
            .SqlQueryRaw<LegacyWallet>("""SELECT "Id", "Mnemonic" FROM "Wallets" """)
            .ToArrayAsync(cancellationToken);
        foreach(var wallet in wallets)
        {
            byte[] encrypted = encryption.Encrypt(wallet.Mnemonic);
            await dbContext.Database.ExecuteSqlAsync(
                $"""UPDATE "Wallets" SET "EncryptedMnemonic" = {encrypted} WHERE "Id" = {wallet.Id}""",
                cancellationToken);
        }

        await dbContext.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Wallets"
                ALTER COLUMN "EncryptedMnemonic" SET NOT NULL,
                DROP COLUMN "Mnemonic"
            """, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task CleanupDeprecatedChainsAsync(AppDbContext dbContext, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        string[] registeredChains = [
            .. EvmChainRegistry.Chains.Select(chain => chain.Name.ToLowerInvariant()),
            .. SvmChainRegistry.Chains.Select(chain => chain.Name.ToLowerInvariant()),
        ];

        int deletedRpcs = await dbContext.Rpcs
            .Where(rpc => !registeredChains.Contains(rpc.Chain.ToLower()))
            .ExecuteDeleteAsync(cancellationToken);

        var environments = await dbContext.ApplicationEnvironments.ToArrayAsync(cancellationToken);

        foreach(var environment in environments)
        {
            string[] chains = [.. environment.Chains.Where(chain => EvmChainRegistry.IsRegisteredChain(chain) || SvmChainRegistry.IsRegisteredChain(chain))];

            if(chains.Length != environment.Chains.Length)
            {
                environment.Chains = chains;
            }
        }

        int updatedConfigurations = await dbContext.SaveChangesAsync(cancellationToken);
        if(deletedRpcs > 0 || updatedConfigurations > 0)
        {
            await dbContext.IncrementRpcConfigurationVersionAsync(applicationId: null, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        _logger.Application.DeprecatedChainsCleanedUp(deletedRpcs, updatedConfigurations);
    }

    private sealed record LegacyWallet(Guid Id, string Mnemonic);
}
