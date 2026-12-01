using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Api.Common.Logging;

public sealed partial class AuthLogger(ILogger logger)
{
    private readonly ILogger _logger = logger;

    // Security key registration
    [LoggerMessage(LogLevel.Warning, "Security key registration verification failed for user {Username} and challenge {ChallengeId}")]
    public partial void SecurityKeyRegistrationVerificationFailed(Exception exception, string username, Guid challengeId);

    [LoggerMessage(LogLevel.Warning, "Security key registration response was invalid for user {Username} and challenge {ChallengeId}")]
    public partial void SecurityKeyRegistrationResponseInvalid(Exception exception, string username, Guid challengeId);

    // Security key login
    [LoggerMessage(LogLevel.Warning, "Security key login verification failed for user {Username} and challenge {ChallengeId}")]
    public partial void SecurityKeyLoginVerificationFailed(Exception exception, string username, Guid challengeId);

    [LoggerMessage(LogLevel.Warning, "Security key login response was invalid for user {Username} and challenge {ChallengeId}")]
    public partial void SecurityKeyLoginResponseInvalid(Exception exception, string username, Guid challengeId);
}
