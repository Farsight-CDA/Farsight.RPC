using Farsight.Rpc.Api.Persistence.Entities;
using Farsight.Rpc.Types;
using System.Text.RegularExpressions;

namespace Farsight.Rpc.Api.Services;

public sealed class RpcProviderMatcher(IEnumerable<RpcProvider> providers)
{
    public static readonly RpcProviderDto PublicFallback = new(
        new Guid("00000000-0000-0000-0000-000000000001"),
        "Public",
        5,
        isFree: false
    );

    private readonly (RpcProviderDto Provider, Regex Regex)[] _patterns = [.. providers
        .OrderBy(static provider => provider.Order)
        .ThenBy(static provider => provider.Id)
        .Select(static provider => (new RpcProviderDto(provider.Id, provider.Name, provider.RateLimit, provider.IsFree), provider.CreateRegex()))];

    public RpcProviderDto Resolve(Uri address)
    {
        string uri = address.AbsoluteUri;
        foreach(var (provider, regex) in _patterns)
        {
            try
            {
                if(regex.IsMatch(uri))
                {
                    return provider;
                }
            }
            catch(RegexMatchTimeoutException)
            {
                // Skip patterns that time out on this URI rather than failing resolution.
            }
        }

        return PublicFallback;
    }
}
