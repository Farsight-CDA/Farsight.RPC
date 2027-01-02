using EtherSharp.Common.Exceptions;
using EtherSharp.RPC;
using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;

namespace Farsight.Rpc.Types.Evm;

/// <summary>
/// Classifies RPC failures by HTTP status before consulting the configured RPC error groups.
/// </summary>
public sealed class EvmRpcErrorClassifier
{
    private readonly SearchValues<string> _transientMessages;
    private readonly SearchValues<string> _softOverwhelmedMessages;
    private readonly SearchValues<string> _hardOverwhelmedMessages;

    public EvmRpcErrorClassifier(IEnumerable<RpcErrorGroupDto> errorGroups)
    {
        ArgumentNullException.ThrowIfNull(errorGroups);

        _transientMessages = SearchValues.Create(
            [.. errorGroups.Where(static group => group.Action == RpcErrorAction.Transient).SelectMany(static group => group.Errors)],
            StringComparison.OrdinalIgnoreCase
        );
        _softOverwhelmedMessages = SearchValues.Create(
            [.. errorGroups.Where(static group => group.Action == RpcErrorAction.SoftOverwhelmed).SelectMany(static group => group.Errors)],
            StringComparison.OrdinalIgnoreCase
        );
        _hardOverwhelmedMessages = SearchValues.Create(
            [.. errorGroups.Where(static group => group.Action == RpcErrorAction.HardOverwhelmed).SelectMany(static group => group.Errors)],
            StringComparison.OrdinalIgnoreCase
        );
    }

    /// <summary>
    /// Classifies an RPC error response. Returns <see langword="null"/> for errors that should be passed to the caller.
    /// </summary>
    public RpcFailure? Classify<TResult>(RpcResult<TResult>.Error error)
        => ClassifyHttpStatus(error.HttpStatusCode, error.Message) ?? Classify(error.Message);

    /// <summary>
    /// Classifies an exception thrown while sending an RPC request, including its inner exceptions.
    /// Returns <see langword="null"/> for exceptions that should be passed to the caller.
    /// </summary>
    public RpcFailure? Classify(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        for(var current = exception; current is not null; current = current.InnerException)
        {
            var status = current switch
            {
                RpcTransportException transport => transport.HttpStatusCode,
                HttpRequestException request => request.StatusCode,
                _ => null
            };
            if(ClassifyHttpStatus(status, current.Message) is { } failure)
            {
                return failure;
            }
        }

        for(var current = exception; current is not null; current = current.InnerException)
        {
            if(Classify(current.Message) is { } failure)
            {
                return failure;
            }

            if(current is TimeoutException)
            {
                return new RpcFailure(RpcFailureKind.Timeout, current.Message);
            }

            if(current is HttpRequestException { StatusCode: null } or IOException or SocketException or WebSocketException
                or RpcTransportException { HttpStatusCode: null, Message: "The WebSocket is not connected." })
            {
                return new RpcFailure(RpcFailureKind.Transient, current.Message);
            }
        }

        return null;
    }

    private static RpcFailure? ClassifyHttpStatus(HttpStatusCode? status, string message)
        => status switch
        {
            HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable
                => new RpcFailure(RpcFailureKind.Transient, message),
            HttpStatusCode.GatewayTimeout => new RpcFailure(RpcFailureKind.SoftOverwhelmed, message),
            _ => null
        };

    private RpcFailure? Classify(string message)
        => message.AsSpan().ContainsAny(_hardOverwhelmedMessages) ? new RpcFailure(RpcFailureKind.HardOverwhelmed, message)
            : message.AsSpan().ContainsAny(_softOverwhelmedMessages) ? new RpcFailure(RpcFailureKind.SoftOverwhelmed, message)
            : message.AsSpan().ContainsAny(_transientMessages) ? new RpcFailure(RpcFailureKind.Transient, message)
            : null;
}
