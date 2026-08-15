using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Golub4ikHelper.Models;

public class CategoryInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("subcategories")]
    public List<string> Subcategories { get; set; } = new();
}

public class ServerConfig
{
    [JsonPropertyName("server")]
    public string Server { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("last_updated")]
    public string LastUpdated { get; set; } = string.Empty;

    [JsonPropertyName("categories")]
    public List<CategoryInfo> Categories { get; set; } = new();

    [JsonPropertyName("articles")]
    public List<Article> Articles { get; set; } = new();
}
