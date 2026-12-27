using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoRoom.Contracts;

/// <summary>伺服器、機器人與測試共用的 JSON 設定：camelCase，列舉以字串表示。</summary>
public static class GoRoomJson
{
    public static void Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.PropertyNameCaseInsensitive = true;
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    }

    public static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions();
        Configure(options);
        return options;
    }
}
