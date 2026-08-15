using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Golub4ikHelper.Models;

public class ArticleSubblock
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "text";

    [JsonPropertyName("prefix")]
    public string Prefix { get; set; } = string.Empty;

    [JsonPropertyName("content")]
    public string Content { get; set; } = string.Empty;

    [JsonPropertyName("sanctions")]
    public List<string> Sanctions { get; set; } = new();

    [JsonPropertyName("notes")]
    public List<ArticleCallout> Notes { get; set; } = new();

    [JsonPropertyName("explanations")]
    public List<ArticleCallout> Explanations { get; set; } = new();

    [JsonPropertyName("exceptions")]
    public List<ArticleCallout> Exceptions { get; set; } = new();

    [JsonIgnore]
    public Article? ParentArticle { get; set; }

    [JsonIgnore]
    public bool HasSanctions => Sanctions != null && Sanctions.Count > 0;

    [JsonIgnore]
    public bool HasNotes => Notes != null && Notes.Count > 0;

    [JsonIgnore]
    public bool HasExplanations => Explanations != null && Explanations.Count > 0;

    [JsonIgnore]
    public bool HasExceptions => Exceptions != null && Exceptions.Count > 0;
}

public class ArticleCallout
{
    [JsonPropertyName("prefix")]
    public string Prefix { get; set; } = string.Empty;

    [JsonPropertyName("content")]
    public string Content { get; set; } = string.Empty;
}
