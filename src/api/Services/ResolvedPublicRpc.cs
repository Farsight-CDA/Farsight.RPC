using Farsight.Rpc.Api.Services.Chainlist;
using System.Net;

namespace Farsight.Rpc.Api.Services;

/// <summary>
/// A public RPC candidate together with the addresses its host resolved to.
/// </summary>
public sealed record ResolvedPublicRpc(
    ChainlistPublicRpc Candidate,
    IPAddress[] Addresses
);
