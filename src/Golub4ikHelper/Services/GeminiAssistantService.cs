using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Golub4ikHelper.Models;

namespace Golub4ikHelper.Services;

public class GeminiAssistantService
{
    private readonly GeminiOAuthService _oauthService;
    private readonly SearchEngine _searchEngine;
    private static readonly HttpClient HttpClient = new();

    public GeminiAssistantService(GeminiOAuthService oauthService, SearchEngine searchEngine)
    {
        _oauthService = oauthService;
        _searchEngine = searchEngine;
    }

    public async Task<string> AskQuestionAsync(AppSettings settings, string userQuestion, List<Article> allArticles)
    {
        bool hasApiKey = !string.IsNullOrWhiteSpace(settings.GeminiApiKey);
        string? oauthToken = null;

        if (!hasApiKey)
        {
            oauthToken = await _oauthService.GetValidAccessTokenAsync(settings);
            if (string.IsNullOrEmpty(oauthToken))
            {
                return "❌ Авторизация в Google/Gemini не выполнена.\nПожалуйста, введите бесплатный API-ключ Gemini или выполните вход через Google OAuth в Главном меню приложения.";
            }
        }

        // Поиск наиболее релевантных статей по вопросу для RAG-контекста
        var relevantArticles = _searchEngine.Search("", "Все", userQuestion).Take(6).ToList();
        var contextBuilder = new StringBuilder();

        if (relevantArticles.Count > 0)
        {
            contextBuilder.AppendLine("Справочная законодательная база и правила сервера Memphis:");
            foreach (var art in relevantArticles)
            {
                contextBuilder.AppendLine($"--- [{art.Subcategory}] {art.Header}: {art.Title} ---");
                if (art.Subblocks != null && art.Subblocks.Count > 0)
                {
                    foreach (var sb in art.Subblocks)
                    {
                        contextBuilder.AppendLine($"  {sb.Prefix} {sb.Content}");
                    }
                }
                if (art.Sanctions != null && art.Sanctions.Count > 0)
                {
                    contextBuilder.AppendLine($"  Наказание: {string.Join("; ", art.Sanctions)}");
                }
                if (art.Notes != null && art.Notes.Count > 0)
                {
                    foreach (var n in art.Notes) contextBuilder.AppendLine($"  {n.Prefix}: {n.Content}");
                }
                if (art.Explanations != null && art.Explanations.Count > 0)
                {
                    foreach (var exp in art.Explanations) contextBuilder.AppendLine($"  {exp.Prefix}: {exp.Content}");
                }
                if (art.Exceptions != null && art.Exceptions.Count > 0)
                {
                    foreach (var exc in art.Exceptions) contextBuilder.AppendLine($"  {exc.Prefix}: {exc.Content}");
                }
                contextBuilder.AppendLine();
            }
        }

        string systemInstruction = 
            "Ты — профессиональный юридический ИИ-помощник и инструктор для государственных служащих (LSPD, FIB, LSCSD, GOV, SANG, EMS) на RP-сервере Memphis (Majestic RP).\n" +
            "Твоя задача — давать четкие, точные и структурированные ответы со ссылками на конкретные статьи кодексов (УК, ПК, АК, ДК, Конституция) и пункты правил (ОПП, ПГС, правила зон).\n" +
            "ВАЖНОЕ ПРАВИЛО ФОРМАТИРОВАНИЯ:\n" +
            "- НЕ используй markdown-символы выделения (такие как двойные звездочки **, решетки ###, подчеркивания). Пиши чистый текст без звездочек.\n" +
            "- Для списков используй символ '• '.\n" +
            "- Разделяй логические блоки пустыми строками и понятными заголовками (например: 'Квалификация:', 'Статья и наказание:', 'Порядок процессуальных действий:').\n" +
            "Отвечай кратко, строго по фактам и на русском языке.";

        var requestBody = new
        {
            system_instruction = new
            {
                parts = new object[]
                {
                    new { text = systemInstruction }
                }
            },
            contents = new object[]
            {
                new
                {
                    role = "user",
                    parts = new object[]
                    {
                        new { text = $"Контекст из базы данных:\n{contextBuilder}\n\nВопрос государственного служащего:\n{userQuestion}" }
                    }
                }
            },
            generationConfig = new
            {
                temperature = 0.2,
                maxOutputTokens = 1200
            }
        };

        string jsonPayload = JsonSerializer.Serialize(requestBody);
        var modelsToTry = new[] { "gemini-flash-latest", "gemini-flash-lite-latest", "gemini-3-flash-preview", "gemini-2.5-flash" };

        foreach (var model in modelsToTry)
        {
            try
            {
                string endpoint = hasApiKey
                    ? $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={Uri.EscapeDataString(settings.GeminiApiKey.Trim())}"
                    : $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";

                var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
                {
                    Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json")
                };

                if (!hasApiKey && !string.IsNullOrEmpty(oauthToken))
                {
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", oauthToken);
                }

                var response = await HttpClient.SendAsync(request);
                var responseJson = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(responseJson);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0)
                    {
                        var first = candidates[0];
                        if (first.TryGetProperty("content", out var content) &&
                            content.TryGetProperty("parts", out var parts) &&
                            parts.GetArrayLength() > 0)
                        {
                            var text = parts[0].GetProperty("text").GetString();
                            return text ?? "Ответ получен, но текст пуст.";
                        }
                    }
                }
            }
            catch { }
        }

        return "⚠️ Не удалось получить ответ от Gemini API. Проверьте правильность API ключа или интернет-соединение.";
    }
}
