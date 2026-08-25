using System.Collections.Generic;

namespace Golub4ikHelper.Models;

public class AiResponseModel
{
    public string AnswerText { get; set; } = string.Empty;
    public List<Article> ReferencedArticles { get; set; } = new();
}
