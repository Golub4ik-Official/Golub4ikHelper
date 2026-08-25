using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Golub4ikHelper.Models;

public class Article : INotifyPropertyChanged
{
    private bool _isBookmarked;
    private string _userNote = string.Empty;
    private bool _isEditingNote;
    private string _tempNoteText = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;

    [JsonPropertyName("subcategory")]
    public string Subcategory { get; set; } = string.Empty;

    [JsonPropertyName("short")]
    public string Short { get; set; } = string.Empty;

    [JsonPropertyName("section")]
    public string Section { get; set; } = string.Empty;

    [JsonPropertyName("chapter")]
    public string Chapter { get; set; } = string.Empty;

    [JsonPropertyName("number")]
    public string Number { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("header")]
    public string Header { get; set; } = string.Empty;

    [JsonPropertyName("subblocks")]
    public List<ArticleSubblock> Subblocks { get; set; } = new();

    [JsonPropertyName("sanctions")]
    public List<string> Sanctions { get; set; } = new();

    [JsonPropertyName("notes")]
    public List<ArticleCallout> Notes { get; set; } = new();

    [JsonPropertyName("explanations")]
    public List<ArticleCallout> Explanations { get; set; } = new();

    [JsonPropertyName("exceptions")]
    public List<ArticleCallout> Exceptions { get; set; } = new();

    [JsonPropertyName("raw_text")]
    public string RawText { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonIgnore]
    public bool IsBookmarked
    {
        get => _isBookmarked;
        set
        {
            if (_isBookmarked != value)
            {
                _isBookmarked = value;
                OnPropertyChanged();
            }
        }
    }

    [JsonIgnore]
    public string UserNote
    {
        get => _userNote;
        set
        {
            if (_userNote != value)
            {
                _userNote = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasUserNote));
            }
        }
    }

    [JsonIgnore]
    public bool HasUserNote => !string.IsNullOrWhiteSpace(_userNote);

    [JsonIgnore]
    public bool IsEditingNote
    {
        get => _isEditingNote;
        set
        {
            if (_isEditingNote != value)
            {
                _isEditingNote = value;
                OnPropertyChanged();
            }
        }
    }

    [JsonIgnore]
    public string TempNoteText
    {
        get => _tempNoteText;
        set
        {
            if (_tempNoteText != value)
            {
                _tempNoteText = value;
                OnPropertyChanged();
            }
        }
    }

    [JsonIgnore]
    public bool HasSanctions => Sanctions != null && Sanctions.Count > 0;

    [JsonIgnore]
    public bool HasNotes => Notes != null && Notes.Count > 0;

    [JsonIgnore]
    public bool HasExplanations => Explanations != null && Explanations.Count > 0;

    [JsonIgnore]
    public bool HasExceptions => Exceptions != null && Exceptions.Count > 0;

    [JsonIgnore]
    public bool HasSubblocks => Subblocks != null && Subblocks.Count > 0;

    [JsonIgnore]
    public bool HasSectionOrChapter => !string.IsNullOrWhiteSpace(Section) || !string.IsNullOrWhiteSpace(Chapter);

    [JsonIgnore]
    public string Breadcrumb
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Section) && !string.IsNullOrWhiteSpace(Chapter))
                return $"{Section} • {Chapter}";
            if (!string.IsNullOrWhiteSpace(Chapter))
                return Chapter;
            if (!string.IsNullOrWhiteSpace(Section))
                return Section;
            return Subcategory;
        }
    }
}
