using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Golub4ikHelper.Models;

namespace Golub4ikHelper.Services;

public class GeminiOAuthService
{
    private const string DefaultSecretsPath = @"C:\Golub4ikHelper\client_secret_451763944932-cr5gqj4fe93djhg96gnif93d736l9n9v.apps.googleusercontent.com.json";
    private const int CallbackPort = 54321;
    private const string RedirectUri = "http://127.0.0.1:54321/auth/callback/";
    private const string Scopes = "openid email profile https://www.googleapis.com/auth/generative-language";

    private string _clientId = string.Empty;
    private string _clientSecret = string.Empty;
    private string _tokenUri = "https://oauth2.googleapis.com/token";
    private string _authUri = "https://accounts.google.com/o/oauth2/auth";

    private static readonly HttpClient HttpClient = new();

    public GeminiOAuthService()
    {
        LoadSecrets();
    }

    private void LoadSecrets()
    {
        try
        {
            string path = DefaultSecretsPath;
            if (!File.Exists(path))
            {
                var localSecrets = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "client_secret.json");
                if (File.Exists(localSecrets)) path = localSecrets;
            }

            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("installed", out var installed))
                {
                    _clientId = installed.GetProperty("client_id").GetString() ?? "";
                    _clientSecret = installed.GetProperty("client_secret").GetString() ?? "";
                    if (installed.TryGetProperty("auth_uri", out var au)) _authUri = au.GetString() ?? _authUri;
                    if (installed.TryGetProperty("token_uri", out var tu)) _tokenUri = tu.GetString() ?? _tokenUri;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[OAuth] Failed to load secrets: {ex.Message}");
        }
    }

    public async Task<bool> StartLoginAsync(AppSettings settings)
    {
        if (string.IsNullOrEmpty(_clientId) || string.IsNullOrEmpty(_clientSecret))
        {
            LoadSecrets();
            if (string.IsNullOrEmpty(_clientId) || string.IsNullOrEmpty(_clientSecret))
            {
                throw new InvalidOperationException("Файл client_secret не найден или повреждён.");
            }
        }

        using var listener = new HttpListener();
        listener.Prefixes.Add(RedirectUri);
        try
        {
            listener.Start();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Не удалось запустить локальный HTTP-сервер для авторизации: {ex.Message}");
        }

        string state = Guid.NewGuid().ToString("N");
        string authUrl = $"{_authUri}?client_id={Uri.EscapeDataString(_clientId)}" +
                         $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
                         $"&response_type=code" +
                         $"&scope={Uri.EscapeDataString(Scopes)}" +
                         $"&state={state}" +
                         $"&access_type=offline" +
                         $"&prompt=consent";

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = authUrl,
                UseShellExecute = true
            });
        }
        catch
        {
            // Fallback for some systems
            Process.Start("explorer", authUrl);
        }

        // Wait for browser callback (up to 2 minutes)
        var contextTask = listener.GetContextAsync();
        var timeoutTask = Task.Delay(TimeSpan.FromMinutes(2));

        var completedTask = await Task.WhenAny(contextTask, timeoutTask);
        if (completedTask == timeoutTask)
        {
            listener.Stop();
            throw new TimeoutException("Время ожидания авторизации в браузере истекло.");
        }

        var context = await contextTask;
        var request = context.Request;
        var query = request.QueryString;
        string? code = query["code"];
        string? error = query["error"];

        // Response HTML for user
        using (var response = context.Response)
        {
            string responseString = @"
<!DOCTYPE html>
<html>
<head><meta charset='utf-8'><title>Golub4ikHelper - Успешная авторизация</title></head>
<body style='font-family: Segoe UI, sans-serif; background: #121316; color: #f3f4f6; display: flex; align-items: center; justify-content: center; height: 90vh; margin: 0;'>
  <div style='background: #1e2029; padding: 40px; border-radius: 16px; box-shadow: 0 10px 30px rgba(0,0,0,0.5); text-align: center; border: 1px solid #374151; max-width: 450px;'>
    <div style='font-size: 48px; margin-bottom: 16px;'>✨</div>
    <h2 style='margin: 0 0 12px; color: #818cf8;'>Авторизация успешна!</h2>
    <p style='color: #9ca3af; line-height: 1.5;'>Аккаунт Google подключен к приложению «Памятка для государственных служащих». Теперь ИИ-помощник активен.<br><br>Вы можете закрыть эту вкладку и вернуться в приложение.</p>
  </div>
</body>
</html>";
            byte[] buffer = Encoding.UTF8.GetBytes(responseString);
            response.ContentLength64 = buffer.Length;
            response.ContentType = "text/html; charset=utf-8";
            await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
            response.OutputStream.Close();
        }

        listener.Stop();

        if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code))
        {
            throw new InvalidOperationException($"Ошибка авторизации: {error ?? "Код авторизации не получен"}");
        }

        // Exchange code for tokens
        var tokenParams = new Dictionary<string, string>
        {
            { "code", code },
            { "client_id", _clientId },
            { "client_secret", _clientSecret },
            { "redirect_uri", RedirectUri },
            { "grant_type", "authorization_code" }
        };

        var tokenResponse = await HttpClient.PostAsync(_tokenUri, new FormUrlEncodedContent(tokenParams));
        var tokenJson = await tokenResponse.Content.ReadAsStringAsync();

        if (!tokenResponse.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Не удалось обменять код на токен: {tokenJson}");
        }

        using var tokenDoc = JsonDocument.Parse(tokenJson);
        var root = tokenDoc.RootElement;

        settings.GeminiAccessToken = root.GetProperty("access_token").GetString() ?? "";
        if (root.TryGetProperty("refresh_token", out var rt))
        {
            settings.GeminiRefreshToken = rt.GetString() ?? settings.GeminiRefreshToken;
        }

        int expiresIn = root.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 3600;
        settings.GeminiTokenExpiry = DateTime.UtcNow.AddSeconds(expiresIn - 60);

        // Fetch user email
        try
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/oauth2/v3/userinfo");
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", settings.GeminiAccessToken);
            var userInfoResp = await HttpClient.SendAsync(req);
            if (userInfoResp.IsSuccessStatusCode)
            {
                var userJson = await userInfoResp.Content.ReadAsStringAsync();
                using var uDoc = JsonDocument.Parse(userJson);
                if (uDoc.RootElement.TryGetProperty("email", out var emailProp))
                {
                    settings.GeminiUserEmail = emailProp.GetString() ?? "";
                }
            }
        }
        catch { }

        settings.Save();
        return true;
    }

    public async Task<string?> GetValidAccessTokenAsync(AppSettings settings)
    {
        if (string.IsNullOrEmpty(settings.GeminiRefreshToken) && string.IsNullOrEmpty(settings.GeminiAccessToken))
        {
            return null;
        }

        if (!string.IsNullOrEmpty(settings.GeminiAccessToken) && settings.GeminiTokenExpiry > DateTime.UtcNow)
        {
            return settings.GeminiAccessToken;
        }

        if (string.IsNullOrEmpty(settings.GeminiRefreshToken))
        {
            return null;
        }

        // Refresh token
        try
        {
            if (string.IsNullOrEmpty(_clientId) || string.IsNullOrEmpty(_clientSecret))
            {
                LoadSecrets();
            }

            var refreshParams = new Dictionary<string, string>
            {
                { "client_id", _clientId },
                { "client_secret", _clientSecret },
                { "refresh_token", settings.GeminiRefreshToken },
                { "grant_type", "refresh_token" }
            };

            var response = await HttpClient.PostAsync(_tokenUri, new FormUrlEncodedContent(refreshParams));
            if (response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                settings.GeminiAccessToken = root.GetProperty("access_token").GetString() ?? "";
                int expiresIn = root.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 3600;
                settings.GeminiTokenExpiry = DateTime.UtcNow.AddSeconds(expiresIn - 60);
                settings.Save();
                return settings.GeminiAccessToken;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[OAuth] Refresh error: {ex.Message}");
        }

        return null;
    }

    public void Logout(AppSettings settings)
    {
        settings.GeminiAccessToken = string.Empty;
        settings.GeminiRefreshToken = string.Empty;
        settings.GeminiTokenExpiry = DateTime.MinValue;
        settings.GeminiUserEmail = string.Empty;
        settings.Save();
    }
}
