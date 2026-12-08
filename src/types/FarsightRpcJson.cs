using EtherSharp.Common.Converters.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Farsight.Rpc.Types;

public static class FarsightRpcJson
{
    public static JsonSerializerOptions ConfigureJsonConverters(JsonSerializerOptions options)
    {
        options.PropertyNameCaseInsensitive = true;
        options.Converters.Add(new JsonStringEnumConverter<RpcCapability>());
        options.Converters.Add(new JsonStringEnumConverter<RpcErrorAction>());
        options.Converters.Add(new JsonStringEnumConverter<RpcCheckSeverity>());
        options.Converters.Add(new JsonStringEnumConverter<RpcTagType>());
        options.Converters.Add(new JsonStringEnumConverter<RpcTagSelection>());
        options.Converters.Add(new JsonStringEnumConverter<RpcTagConditionMode>());
        options.Converters.Add(new JsonStringEnumConverter<RpcTagProviderFilterMode>());
        options.Converters.Add(new JsonStringEnumConverter<PublicRpcsStatus>());
        options.Converters.Add(HexStringByteArrayConverter.Instance);
        return options;
    }
}
