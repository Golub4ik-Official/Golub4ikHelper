using System;
using System.IO;
using System.Text.Json;

namespace Golub4ikHelper.Models;

public class AppSettings
{
    public string SelectedServer { get; set; } = "Memphis";
    public string HotkeyKey { get; set; } = "F2";
    public uint HotkeyModifiers { get; set; } = 0; // 0=None, 1=Alt, 2=Ctrl, 4=Shift, 8=Win
    public double OverlayWidth { get; set; } = 920;
    public double OverlayHeight { get; set; } = 680;
    public double OverlayLeft { get; set; } = -1;
    public double OverlayTop { get; set; } = -1;
    public double OverlayOpacity { get; set; } = 0.96;

    public string GeminiApiKey { get; set; } = string.Empty;
    public string GeminiAccessToken { get; set; } = string.Empty;
    public string GeminiRefreshToken { get; set; } = string.Empty;
    public DateTime GeminiTokenExpiry { get; set; } = DateTime.MinValue;
    public string GeminiUserEmail { get; set; } = string.Empty;
    public string AssistantMode { get; set; } = "Default"; // "Default", "Advocate", "Prosecutor"

    public bool IsGeminiAuthenticated => !string.IsNullOrWhiteSpace(GeminiApiKey) ||
                                         !string.IsNullOrWhiteSpace(GeminiRefreshToken) || 
                                         (!string.IsNullOrWhiteSpace(GeminiAccessToken) && GeminiTokenExpiry > DateTime.UtcNow);

    private static readonly string SettingsFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Golub4ikHelper",
        "settings.json"
    );

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = File.ReadAllText(SettingsFilePath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json);
                if (settings != null) return settings;
            }
        }
        catch { }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsFilePath, json);
        }
        catch { }
    }
}
