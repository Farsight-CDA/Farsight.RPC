using Microsoft.Net.Http.Headers;

namespace Farsight.Rpc.Api.Endpoints.Rpcs;

public static class RpcETag
{
    public static bool SetAndMatch(HttpContext context, Guid environmentId, string version)
    {
        var etag = new EntityTagHeaderValue($"\"{environmentId:N}-{version}\"", isWeak: true);
        context.Response.Headers.CacheControl = "no-store";
        context.Response.GetTypedHeaders().ETag = etag;

        return context.Request.GetTypedHeaders().IfNoneMatch
            .Any(candidate => candidate.Equals(EntityTagHeaderValue.Any) || candidate.Compare(etag, useStrongComparison: false));
    }
}
