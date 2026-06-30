using System.Text.Json;
using System.Text.Json.Serialization;

namespace RemoteAccess.Common.Relay;

/// <summary>Configuração lida de um <c>relay.json</c> ao lado do executável.</summary>
public sealed class RelayConfig
{
    [JsonPropertyName("relayUrl")]
    public string RelayUrl { get; set; } = "";

    /// <summary>Caminho padrão: relay.json no diretório do executável.</summary>
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "relay.json");

    public static RelayConfig Load(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path))
            throw new FileNotFoundException($"Arquivo de configuração do relay não encontrado: {path}", path);

        var json = File.ReadAllText(path);
        var cfg = JsonSerializer.Deserialize<RelayConfig>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        return cfg ?? new RelayConfig();
    }
}
