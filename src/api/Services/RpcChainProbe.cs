using Farsight.Chains;
using Farsight.Common;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Types;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Services;

public sealed partial class RpcChainProbe : Transient
{
    private static readonly TimeSpan _probeTimeout = TimeSpan.FromSeconds(30);

    [Inject]
    private readonly RpcCapabilityProbe _capabilityProbe;
    [Inject]
    private readonly AppDbContext _dbContext;

    public async Task<RpcChainProbeOutcome> ProbeAsync(Uri address, string chain, CancellationToken ct)
    {
        ulong expectedChainId = EvmChainRegistry.Chains
            .Single(x => x.Name.Equals(chain, StringComparison.OrdinalIgnoreCase))
            .ChainId;

        var errorGroups = await _dbContext.RpcErrorGroups
            .AsNoTracking()
            .Select(group => new RpcErrorGroupDto(group.Id, group.Name, group.Action, group.Errors))
            .ToArrayAsync(ct);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(_probeTimeout);

        RpcProbeResult result;
        try
        {
            result = await _capabilityProbe.ProbeAsync(address, errorGroups, cts.Token);
        }
        catch(OperationCanceledException) when(!ct.IsCancellationRequested)
        {
            return new RpcChainProbeOutcome.Failure("RPC validation timed out.", 504);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            return new RpcChainProbeOutcome.Failure(ex.GetBaseException().Message, 502);
        }

        if(result.ChainId != expectedChainId)
        {
            return new RpcChainProbeOutcome.Failure($"RPC returned chain id {result.ChainId}, expected {expectedChainId} for {chain}.", 400);
        }

        return result;
    }
}
