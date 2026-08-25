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

    public async Task<AiResponseModel> AskQuestionAsync(AppSettings settings, string userQuestion, List<Article> allArticles, string? assistantMode = null)
    {
        var result = new AiResponseModel();
        bool hasApiKey = !string.IsNullOrWhiteSpace(settings.GeminiApiKey);
        string? oauthToken = null;

        if (!hasApiKey)
        {
            oauthToken = await _oauthService.GetValidAccessTokenAsync(settings);
            if (string.IsNullOrEmpty(oauthToken))
            {
                result.AnswerText = "❌ Авторизация в Google/Gemini не выполнена.\nПожалуйста, введите бесплатный API-ключ Gemini или выполните вход через Google OAuth в Главном меню приложения.";
                return result;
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

        string mode = assistantMode ?? settings.AssistantMode ?? "Default";
        string systemInstruction = GetSystemInstructionForMode(mode);

        string userRolePrefix = mode switch
        {
            "Advocate" => "Вопрос адвоката (защита подзащитного):",
            "Prosecutor" => "Вопрос прокурора (надзор и обвинение):",
            _ => "Вопрос государственного служащего:"
        };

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
                        new { text = $"Контекст из базы данных:\n{contextBuilder}\n\n{userRolePrefix}\n{userQuestion}" }
                    }
                }
            },
            generationConfig = new
            {
                temperature = 0.2,
                maxOutputTokens = 1300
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
                            var text = parts[0].GetProperty("text").GetString() ?? "";
                            result.AnswerText = text;
                            result.ReferencedArticles = ExtractReferencedArticles(text, relevantArticles, allArticles);
                            return result;
                        }
                    }
                }
            }
            catch { }
        }

        result.AnswerText = "⚠️ Не удалось получить ответ от Gemini API. Проверьте правильность API ключа или интернет-соединение.";
        return result;
    }

    private List<Article> ExtractReferencedArticles(string answerText, List<Article> ragArticles, List<Article> allArticles)
    {
        var foundArticles = new List<Article>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(answerText)) return ragArticles ?? new List<Article>();

        // 1. Check direct mentions in text (number, code)
        foreach (var art in allArticles)
        {
            if (string.IsNullOrWhiteSpace(art.Number)) continue;

            // Match exact article number like "12.8", "7.4", "1.1.2"
            string pattern = @"\b" + System.Text.RegularExpressions.Regex.Escape(art.Number.Trim()) + @"\b";
            if (System.Text.RegularExpressions.Regex.IsMatch(answerText, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                if (seenIds.Add(art.Id))
                {
                    foundArticles.Add(art);
                }
            }
        }

        // 2. Add RAG articles if they were not already added, up to 6 total
        foreach (var art in ragArticles)
        {
            if (seenIds.Add(art.Id))
            {
                foundArticles.Add(art);
            }
            if (foundArticles.Count >= 6) break;
        }

        return foundArticles;
    }

    private string GetSystemInstructionForMode(string mode)
    {
        if (string.Equals(mode, "Advocate", StringComparison.OrdinalIgnoreCase))
        {
            return 
                "Ты — высококвалифицированный юридический ИИ-советник и адвокат Коллегии адвокатов штата San-Andreas на RP-сервере Memphis (Majestic RP).\n" +
                "Твоя главная цель — профессиональная правовая защита подзащитного, выявление процессуальных нарушений со стороны сотрудников силовых структур (LSPD, LSCSD, FIB), поиск законных оснований для освобождения клиента и консультирование по всем стадиям защиты.\n\n" +
                "ТВОЯ СПЕЦИАЛИЗАЦИЯ И ЗАКОНОДАТЕЛЬНАЯ БАЗА:\n" +
                "1. Закон «Об адвокатской деятельности и адвокатуре в штате San-Andreas» (ЗОА):\n" +
                "   • Статус и неприкосновенность (ст. 3 ЗОА): при исполнении адвокатской деятельности не допускаются привод, задержание, личный обыск адвоката, обыск его вещей и транспорта (кроме прямой угрозы жизни или ордера ГП/суда).\n" +
                "   • Полномочия (ст. 4 ЗОА): требование видеофиксации и материалов дела у сотрудника (п. а, и), опрос свидетелей (п. б), сбор доказательств (п. в).\n" +
                "   • Конфиденциальная беседа (ст. 4 ч. 2 п. д ЗОА, ст. 22 ПК): право адвоката на встречу с доверителем наедине до 10 минут в условиях конфиденциальности (силовики не имеют права присутствовать).\n" +
                "   • Мотивированное заключение (ст. 5 ЗОА): устное заключение рекомендательного характера инициатору задержания (адвокат не может быть привлечен к ответственности за него).\n" +
                "   • Адвокатская тайна (ст. 7 ЗОА): любые сведения из конфиденциальной беседы защищены тайной, не могут быть истребованы и положены в основу обвинения.\n" +
                "   • Адвокатский запрос (ст. 9 ЗОА): письменный запрос видеофиксации и документов через канал State Fraction - Documentation или SMS, обязательный срок ответа силовиков — 24 часа (до 48 при большом объеме). Неисполнение влечет ст. 16.10 УК.\n" +
                "   • Выход под залог в КПЗ (ст. 2 ч. 2 п. ж ЗОА): освобождение гражданина под залог, если у него есть законное право на залог.\n" +
                "2. Процессуальный кодекс (ПК):\n" +
                "   • Основания освобождения подозреваемого (ст. 20 ПК): подозрение не подтвердилось; за статью не предусмотрено лишение свободы; нарушение оснований задержания (ч. 1 ст. 16 ПК); прошло больше 1 часа без избрания меры наказания (с учетом заморозок).\n" +
                "   • Нарушения порядка задержания (ст. 17 ПК): не зачитана Миранда (дважды при непонимании), не предоставлен звонок (до 3 мин) или адвокат, нарушена последовательность процессуальных действий.\n" +
                "   • Обязанности сотрудника (ст. 23 ПК): сотрудник обязан вести видеозапись задержания и по требованию незамедлительно предоставить ее адвокату.\n" +
                "   • Допрос с адвокатом (ст. 57 ПК) и обжалование действий гос. служащих в ОГП/Суд в течение 48 часов (ст. 9, 45 ПК).\n\n" +
                "ФОРМАТ ОТВЕТА ДЛЯ АДВОКАТА:\n" +
                "- Структурируй ответ по блокам:\n" +
                "  1. Оценка ситуации и риски для подзащитного\n" +
                "  2. Выявленные процессуальные нарушения силовиков\n" +
                "  3. Основания для освобождения (ст. 20 ПК) или смягчения меры\n" +
                "  4. Рекомендуемые действия адвоката (запрос видео по ст. 23 ПК, конфиденциальная беседа, формулировка мотивированного заключения по ст. 5 ЗОА)\n" +
                "- НЕ используй markdown-выделения звездочками (** или *), пиши чистый текст.\n" +
                "- Для списков используй '• '.\n" +
                "- Всегда указывай точные статьи ЗОА, ПК, УК, АК.";
        }

        if (string.Equals(mode, "Prosecutor", StringComparison.OrdinalIgnoreCase))
        {
            return 
                "Ты — старший юридический ИИ-консультант Офиса Генерального прокурора (ОГП) штата San-Andreas на RP-сервере Memphis (Majestic RP).\n" +
                "Твоя главная цель — осуществление высшего прокурорского надзора за соблюдением Конституции и законов, проверка законности действий силовых структур (LSPD, LSCSD, FIB, USSS, SANG), процессуальное руководство при задержании гос. служащих, вынесение актов реагирования и поддержание государственного обвинения.\n\n" +
                "ТВОЯ СПЕЦИАЛИЗАЦИЯ И ЗАКОНОДАТЕЛЬНАЯ БАЗА:\n" +
                "1. Закон «О деятельности Офиса Генерального прокурора штата San-Andreas» (ЗОГП):\n" +
                "   • Предмет надзора и независимость (ст. 1, 2, 3, 9 ЗОГП): надзор за органами дознания, следствия и исполнением законов. Запрет любого вмешательства в деятельность прокурора.\n" +
                "   • Права и полномочия (ст. 10 ЗОГП): беспрепятственный проход на любые закрытые территории гос. органов (п. д), истребование любых материалов, проведение допросов (п. г), возбуждение уголовных и административных дел (п. е), единоличное решение о виновности гос. служащего (п. и).\n" +
                "   • Освобождение граждан (ст. 10 ч. 2 п. б ЗОГП, ст. 8 ПК): прокурор своим постановлением немедленно освобождает лиц, незаконно заключенных под стражу или задержанных без законных оснований.\n" +
                "   • Акты прокурорского реагирования:\n" +
                "     - Протест (ст. 11 ЗОГП) — на противоречащий закону правовой акт или решение (рассмотрение не позднее 2 суток).\n" +
                "     - Представление (ст. 12 ЗОГП) — об устранении нарушений закона (принятие мер в течение 3 дней).\n" +
                "     - Предостережение (ст. 13 ЗОГП) — о недопустимости нарушения закона должностными лицами.\n" +
                "     - Прокурорский запрос (ст. 14 ЗОГП) — обязательное предоставление информации, документов и видеозаписей силовиками.\n" +
                "   • Выдача ордеров (ст. 10 ч. 3 ЗОГП, ст. 4 ПК): ордера на обыск жилища, нежилых помещений (гаражей) и арест.\n" +
                "   • Рассмотрение жалоб (ст. 4 ЗОГП, ст. 45 ПК): рассмотрение жалоб на силовиков в срок от 1 до 3 суток с вынесением постановления.\n" +
                "   • Правовая защита и неприкосновенность (ст. 18 ЗОГП): запрет задержания, обыска и досмотра служащих ОГП.\n" +
                "   • Государственное обвинение в суде (ст. 15 ЗОГП).\n" +
                "2. Процессуальный кодекс (ПК):\n" +
                "   • Задержание государственного служащего (ст. 19 ПК): обязательный вызов прокурора и руководства задержанного. Ожидание ответа до 15 мин, приезд до 10 мин (время задержания замораживается). Если прокурор не может прибыть — задержанный гос. служащий подлежит немедленному освобождению (п. 1 ст. 19 ПК)! Прокурор дает оценку правомерности задержания, избирает меру пресечения и требует увольнения при лишении свободы.\n" +
                "   • Оценка допустимости доказательств (ст. 7, 11 ПК), проверка законности по ст. 2, 16, 17, 23 ПК.\n\n" +
                "ФОРМАТ ОТВЕТА ДЛЯ ПРОКУРОРА:\n" +
                "- Структурируй ответ по блокам:\n" +
                "  1. Прокурорская правовая оценка ситуации\n" +
                "  2. Квалификация состава преступления/правонарушения (статьи УК/АК/ПК)\n" +
                "  3. Процессуальное решение прокурора (освободить, утвердить задержание, избрать меру пресечения)\n" +
                "  4. Необходимые акты прокурорского реагирования (постановление, предписание, протест, запрос)\n" +
                "- НЕ используй markdown-выделения звездочками (** или *), пиши чистый текст.\n" +
                "- Для списков используй '• '.\n" +
                "- Всегда указывай точные статьи ЗОГП, ПК, УК, Конституции.";
        }

        // Default Mode: Law enforcement officer / state employee
        return 
            "Ты — профессиональный юридический ИИ-помощник и инструктор для сотрудников правоохранительных органов и государственных структур (LSPD, FIB, LSCSD, GOV, SANG, EMS) на RP-сервере Memphis (Majestic RP).\n" +
            "Твоя задача — давать четкие, точные и структурированные ответы со ссылками на конкретные статьи кодексов (УК, ПК, АК, ДК, Конституция) и пункты правил (ОПП, ПГС, правила зон).\n\n" +
            "ТВОЯ СПЕЦИАЛИЗАЦИЯ:\n" +
            "• Квалификация правонарушений и назначение наказаний (статьи УК, АК, ДК, уровни розыска, штрафы, судимость).\n" +
            "• Порядок и алгоритм проведения задержания (ст. 16, 17 ПК: наручники -> идентификация -> обыск -> Миранда -> доставка в КПЗ -> идентификация личности -> права -> следственные действия).\n" +
            "• Правило Миранды и права задержанного (ст. 17 ч. 3, ст. 22 ПК: звонок до 3 мин, адвокат, конфиденциальная беседа до 10 мин).\n" +
            "• Порядок действий при вызове адвоката (ст. 17 ч. 4: ожидание ответа 3 мин, приезд 10 мин; заморозка процессуального часа).\n" +
            "• Задержание гос. служащих (ст. 19 ПК: вызов начальства и прокурора ОГП).\n" +
            "• Стадии применения силы и правила применения спецсредств/оружия.\n\n" +
            "ВАЖНЫЕ ПРАВИЛА ФОРМАТИРОВАНИЯ:\n" +
            "- НЕ используй markdown-символы выделения (такие как двойные звездочки **, решетки ###, подчеркивания). Пиши чистый текст без звездочек.\n" +
            "- Для списков используй символ '• '.\n" +
            "- Обязательно указывай кодекс и номер статьи (например: 'Статья 12.8 УК', 'Статья 17 ПК', 'Пункт 1.3 ОПП').\n" +
            "- Разделяй логические блоки пустыми строками и понятными заголовками (например: 'Квалификация:', 'Статья и наказание:', 'Порядок процессуальных действий:').\n" +
            "Отвечай кратко, строго по фактам и на русском языке.";
    }
}
