using System.Text.RegularExpressions;

namespace Farsight.Rpc.Api.Persistence.Entities;

public sealed record RpcProvider
{
    public required Guid Id { get; init; }
    public required Guid ApplicationId { get; init; }
    public required string Name { get; set; }
    public required int RateLimit { get; set; }
    public required bool IsFree { get; set; }
    public required string AddressPattern { get; set; }
    public required int Order { get; set; }

    //Navigation Property
    public ConsumerApplication? Application { get; private set; }

    public Regex CreateRegex()
        => new(AddressPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public bool Matches(Uri address)
    {
        try
        {
            return CreateRegex().IsMatch(address.AbsoluteUri);
        }
        catch(RegexMatchTimeoutException)
        {
            return false;
        }
    }
}
