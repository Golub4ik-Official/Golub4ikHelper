using System;
using System.Linq;
using Golub4ikHelper.Services;

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("==================================================");
Console.WriteLine("  Тестирование поискового движка Golub4ikHelper  ");
Console.WriteLine("==================================================");

var dbService = new DatabaseService();
bool loaded = dbService.LoadServer("Memphis");

if (!loaded || dbService.Articles.Count == 0)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"[FAIL] Не удалось загрузить базу данных memphis.json! Загружено статей: {dbService.Articles.Count}");
    Console.ResetColor();
    return 1;
}

Console.ForegroundColor = ConsoleColor.Green;
Console.WriteLine($"[PASS] Успешно загружена база данных Memphis. Всего статей: {dbService.Articles.Count}");
Console.ResetColor();

var searchEngine = new SearchEngine();
searchEngine.IndexArticles(dbService.Articles);
Console.WriteLine($"[PASS] Индексация завершена.\n");

int passed = 0;
int total = 0;

void RunTest(string testName, string category, string subcategory, string query, Func<System.Collections.Generic.List<Golub4ikHelper.Models.Article>, bool> assertion)
{
    total++;
    Console.Write($"Тест {total}: {testName} [Запрос: \"{query}\"]... ");
    var results = searchEngine.Search(category, subcategory, query);
    if (assertion(results))
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"PASS (Найдено: {results.Count}, Топ: {results.FirstOrDefault()?.Header} {results.FirstOrDefault()?.Title})");
        passed++;
    }
    else
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"FAIL (Найдено: {results.Count}, Топ: {results.FirstOrDefault()?.Header} {results.FirstOrDefault()?.Title})");
    }
    Console.ResetColor();
}

// 1. Поиск по опечатке раскладки: jhe;bt -> оружие (Статья 12.8 УК)
RunTest("Раскладка 'jhe;bt' -> Статья 12.8 УК", "Законодательная база", "Все", "jhe;bt", results =>
    results.Any(a => a.Number.Contains("12.8")));

// 2. Морфология 'оружия' -> Статья 12.8 УК
RunTest("Морфология 'оружия' -> Статья 12.8 УК", "Законодательная база", "Все", "оружия", results =>
    results.Any(a => a.Number.Contains("12.8")));

// 3. Поиск по номеру 'ук 17.1' -> Посягательство на жизнь сотрудника
RunTest("Поиск по номеру 'ук 17.1' -> 17.1 УК", "Законодательная база", "Все", "ук 17.1", results =>
    results.FirstOrDefault()?.Number.Contains("17.1") == true);

// 4. Поиск по номеру в раскладке: 'er 12.8' -> УК 12.8
RunTest("Поиск 'er 12.8' в английской раскладке", "Законодательная база", "Все", "er 12.8", results =>
    results.FirstOrDefault()?.Number.Contains("12.8") == true);

// 5. Поиск по правилам проекта: '5.8' -> Пункт 5.8 MG
RunTest("Правила '5.8' -> Пункт 5.8 MG", "Правила", "Все", "5.8", results =>
    results.Any(a => a.Number == "5.8" && a.Title.Contains("MG")));

// 6. Поиск по ключевому слову 'взятка' -> ПГС
RunTest("Поиск 'взятка' -> Пункты 1.1.3/1.1.4 ПГС", "Правила", "Все", "взятка", results =>
    results.Any(a => a.Subcategory == "ПГС" && a.RawText.Contains("взятк", StringComparison.OrdinalIgnoreCase)));

// 7. Поиск 'адвокат' -> ПК и ПГС
RunTest("Поиск 'адвокат' -> ПК и ПГС", "", "Все", "адвокат", results =>
    results.Any(a => a.Subcategory == "ПК") && results.Any(a => a.Subcategory == "ПГС"));

// 8. Фильтрация по подкатегории УК
RunTest("Фильтр подкатегории УК", "Законодательная база", "УК", "", results =>
    results.All(a => a.Subcategory == "УК") && results.Count > 100);

// 9. Фильтрация по подкатегории ПГС
RunTest("Фильтр подкатегории ПГС", "Правила", "ПГС", "", results =>
    results.All(a => a.Subcategory == "ПГС") && results.Count > 50);

Console.WriteLine("\n--------------------------------------------------");
Console.WriteLine($"Результаты тестирования: {passed}/{total} тестов пройдено.");
Console.WriteLine("--------------------------------------------------");

return passed == total ? 0 : 1;
