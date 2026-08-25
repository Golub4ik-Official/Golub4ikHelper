using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Golub4ikHelper.Models;

namespace Golub4ikHelper.Services;

public class UserArticleRecord
{
    [JsonPropertyName("is_bookmarked")]
    public bool IsBookmarked { get; set; }

    [JsonPropertyName("note")]
    public string Note { get; set; } = string.Empty;

    [JsonPropertyName("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class UserNotesService
{
    private readonly Dictionary<string, UserArticleRecord> _data = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string UserDataFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Golub4ikHelper",
        "user_data.json"
    );

    public event EventHandler? UserDataChanged;

    public UserNotesService()
    {
        Load();
    }

    private static string MakeKey(string server, string articleId)
    {
        string s = string.IsNullOrWhiteSpace(server) ? "default" : server.Trim().ToLowerInvariant();
        return $"{s}:{articleId.Trim()}";
    }

    public void ApplyUserDataToArticles(string server, IEnumerable<Article> articles)
    {
        foreach (var art in articles)
        {
            var key = MakeKey(server, art.Id);
            if (_data.TryGetValue(key, out var record))
            {
                art.IsBookmarked = record.IsBookmarked;
                art.UserNote = record.Note ?? string.Empty;
            }
            else
            {
                art.IsBookmarked = false;
                art.UserNote = string.Empty;
            }
            art.IsEditingNote = false;
            art.TempNoteText = art.UserNote;
        }
    }

    public bool IsBookmarked(string server, string articleId)
    {
        var key = MakeKey(server, articleId);
        return _data.TryGetValue(key, out var record) && record.IsBookmarked;
    }

    public bool ToggleBookmark(string server, string articleId)
    {
        var key = MakeKey(server, articleId);
        if (!_data.TryGetValue(key, out var record))
        {
            record = new UserArticleRecord();
            _data[key] = record;
        }

        record.IsBookmarked = !record.IsBookmarked;
        record.UpdatedAt = DateTime.UtcNow;
        CleanupAndSave();
        UserDataChanged?.Invoke(this, EventArgs.Empty);
        return record.IsBookmarked;
    }

    public string GetNote(string server, string articleId)
    {
        var key = MakeKey(server, articleId);
        return _data.TryGetValue(key, out var record) ? record.Note : string.Empty;
    }

    public void SaveNote(string server, string articleId, string note)
    {
        var key = MakeKey(server, articleId);
        if (!_data.TryGetValue(key, out var record))
        {
            record = new UserArticleRecord();
            _data[key] = record;
        }

        record.Note = note?.Trim() ?? string.Empty;
        record.UpdatedAt = DateTime.UtcNow;
        CleanupAndSave();
        UserDataChanged?.Invoke(this, EventArgs.Empty);
    }

    public void DeleteNote(string server, string articleId)
    {
        var key = MakeKey(server, articleId);
        if (_data.TryGetValue(key, out var record))
        {
            record.Note = string.Empty;
            record.UpdatedAt = DateTime.UtcNow;
            CleanupAndSave();
            UserDataChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public int GetBookmarksCount(string server, IEnumerable<Article> articles)
    {
        return articles.Count(a => IsBookmarked(server, a.Id));
    }

    private void CleanupAndSave()
    {
        var emptyKeys = _data.Where(kv => !kv.Value.IsBookmarked && string.IsNullOrWhiteSpace(kv.Value.Note))
                             .Select(kv => kv.Key)
                             .ToList();
        foreach (var k in emptyKeys)
        {
            _data.Remove(k);
        }

        Save();
    }

    private void Load()
    {
        try
        {
            if (File.Exists(UserDataFilePath))
            {
                var json = File.ReadAllText(UserDataFilePath);
                var dict = JsonSerializer.Deserialize<Dictionary<string, UserArticleRecord>>(json);
                if (dict != null)
                {
                    _data.Clear();
                    foreach (var kvp in dict)
                    {
                        _data[kvp.Key] = kvp.Value;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to load user data: {ex.Message}");
        }
    }

    private void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(UserDataFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            var json = JsonSerializer.Serialize(_data, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(UserDataFilePath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save user data: {ex.Message}");
        }
    }
}
