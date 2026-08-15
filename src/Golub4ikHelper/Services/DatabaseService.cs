using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Golub4ikHelper.Models;

namespace Golub4ikHelper.Services;

public class DatabaseService
{
    public ServerConfig? CurrentServerConfig { get; private set; }
    public List<Article> Articles { get; private set; } = new();

    public static string GetDataDirectory()
    {
        var localData = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
        if (Directory.Exists(localData)) return localData;

        var devData = @"C:\Golub4ikHelper\data";
        if (Directory.Exists(devData)) return devData;

        return localData;
    }

    public bool LoadServer(string serverName)
    {
        try
        {
            var dataDir = GetDataDirectory();
            var fileName = serverName.ToLowerInvariant() + ".json";
            var filePath = Path.Combine(dataDir, fileName);

            if (!File.Exists(filePath))
            {
                // Fallback to memphis.json
                filePath = Path.Combine(dataDir, "memphis.json");
            }

            if (File.Exists(filePath))
            {
                var json = File.ReadAllText(filePath);
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var config = JsonSerializer.Deserialize<ServerConfig>(json, options);
                if (config != null)
                {
                    CurrentServerConfig = config;
                    Articles = config.Articles ?? new List<Article>();
                    foreach (var art in Articles)
                    {
                        if (art.Subblocks != null)
                        {
                            foreach (var sb in art.Subblocks)
                            {
                                sb.ParentArticle = art;
                            }
                        }
                    }
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error loading database: {ex}");
        }

        return false;
    }

    public List<string> GetCategories()
    {
        if (CurrentServerConfig?.Categories != null && CurrentServerConfig.Categories.Count > 0)
        {
            return CurrentServerConfig.Categories.Select(c => c.Name).ToList();
        }
        return new List<string> { "Законодательная база", "Правила" };
    }

    public List<string> GetSubcategories(string categoryName)
    {
        var cat = CurrentServerConfig?.Categories?.FirstOrDefault(c => string.Equals(c.Name, categoryName, StringComparison.OrdinalIgnoreCase));
        if (cat != null && cat.Subcategories != null && cat.Subcategories.Count > 0)
        {
            return cat.Subcategories;
        }

        if (string.Equals(categoryName, "Правила", StringComparison.OrdinalIgnoreCase))
        {
            return new List<string> { "Все", "ОПП", "ПГС", "Рейды", "ФЗ / AirDrop", "Ограбления бизнесов", "Ограбления банков", "Кайо-Перико", "Поставки", "Игровые зоны" };
        }

        return new List<string> { "Все", "Конституция", "ПК", "УК", "АК", "ТК", "ЗОТ", "ДК" };
    }
}
