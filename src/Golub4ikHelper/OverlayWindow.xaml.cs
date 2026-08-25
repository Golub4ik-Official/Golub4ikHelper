using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Golub4ikHelper.Models;
using Golub4ikHelper.Services;

namespace Golub4ikHelper;

public partial class OverlayWindow : Window
{
    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

    private readonly AppSettings _settings;
    private readonly DatabaseService _dbService;
    private readonly SearchEngine _searchEngine;
    private readonly GeminiAssistantService _geminiService;
    private readonly UserNotesService _userNotesService;

    public static readonly DependencyProperty SearchQueryProperty =
        DependencyProperty.Register(
            nameof(SearchQuery),
            typeof(string),
            typeof(OverlayWindow),
            new PropertyMetadata(string.Empty));

    public string SearchQuery
    {
        get => (string)GetValue(SearchQueryProperty);
        set => SetValue(SearchQueryProperty, value);
    }

    private string _currentCategory = "Законодательная база";
    private string _currentSubcategory = "Все";
    private DispatcherTimer? _statusTimer;
    private bool _isInitialized;

    public OverlayWindow(AppSettings settings, DatabaseService dbService, SearchEngine searchEngine, GeminiAssistantService geminiService, UserNotesService? userNotesService = null)
    {
        // 1. Assign dependencies FIRST
        _settings = settings ?? new AppSettings();
        _dbService = dbService ?? new DatabaseService();
        _searchEngine = searchEngine ?? new SearchEngine();
        _geminiService = geminiService ?? new GeminiAssistantService(new GeminiOAuthService(), _searchEngine);
        _userNotesService = userNotesService ?? new UserNotesService();

        // 2. Initialize XAML Component
        InitializeComponent();
        _isInitialized = true;

        // 3. Restore window dimensions & opacity
        if (_settings.OverlayWidth > 200) Width = _settings.OverlayWidth;
        if (_settings.OverlayHeight > 200) Height = _settings.OverlayHeight;
        if (_settings.OverlayLeft >= 0) Left = _settings.OverlayLeft;
        if (_settings.OverlayTop >= 0) Top = _settings.OverlayTop;
        Opacity = (_settings.OverlayOpacity >= 0.2 && _settings.OverlayOpacity <= 1.0) ? _settings.OverlayOpacity : 0.96;

        _userNotesService.UserDataChanged += (s, e) =>
        {
            RebuildSubcategoriesRibbon();
        };

        UpdateServerBadge();
        UpdateHotkeyBadge();
        RebuildSubcategoriesRibbon();
        InitAssistantModeUI();
        PerformSearch();

        KeyDown += OverlayWindow_KeyDown;
        LocationChanged += (s, e) => SaveBounds();
        SizeChanged += (s, e) => SaveBounds();
    }

    public void SetOverlayOpacity(double opacity)
    {
        opacity = Math.Clamp(opacity, 0.20, 1.0);
        _settings.OverlayOpacity = opacity;
        Opacity = opacity;
    }

    private void SaveBounds()
    {
        if (_isInitialized && WindowState == WindowState.Normal)
        {
            _settings.OverlayWidth = Width;
            _settings.OverlayHeight = Height;
            _settings.OverlayLeft = Left;
            _settings.OverlayTop = Top;
            _settings.Save();
        }
    }

    public void UpdateServerBadge()
    {
        if (ServerBadgeText != null && _settings != null)
        {
            ServerBadgeText.Text = _settings.SelectedServer;
        }
    }

    public void UpdateHotkeyBadge()
    {
        if (HotkeyHintText == null || _settings == null) return;

        string mod = _settings.HotkeyModifiers switch
        {
            1 => "Alt+",
            2 => "Ctrl+",
            4 => "Shift+",
            8 => "Win+",
            3 => "Ctrl+Alt+",
            6 => "Ctrl+Shift+",
            _ => ""
        };
        HotkeyHintText.Text = $"{mod}{_settings.HotkeyKey}";
    }

    public void RefreshData()
    {
        UpdateServerBadge();
        RebuildSubcategoriesRibbon();
        PerformSearch();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void ResizeGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement elem && elem.Tag is string tag)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int direction = tag switch
            {
                "Left" => HTLEFT,
                "Right" => HTRIGHT,
                "Top" => HTTOP,
                "Bottom" => HTBOTTOM,
                "TopLeft" => HTTOPLEFT,
                "TopRight" => HTTOPRIGHT,
                "BottomLeft" => HTBOTTOMLEFT,
                "BottomRight" => HTBOTTOMRIGHT,
                _ => 0
            };

            if (direction != 0)
            {
                SendMessage(hwnd, WM_NCLBUTTONDOWN, (IntPtr)direction, IntPtr.Zero);
            }
        }
    }

    private void SectionTab_Changed(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _dbService == null) return;

        if (TabLaws?.IsChecked == true)
        {
            _currentCategory = "Законодательная база";
            ShowArticlesView();
        }
        else if (TabRules?.IsChecked == true)
        {
            _currentCategory = "Правила";
            ShowArticlesView();
        }
        else if (TabAi?.IsChecked == true)
        {
            ShowAiView();
            return;
        }

        RebuildSubcategoriesRibbon();
        PerformSearch();
    }

    private void ShowArticlesView()
    {
        if (ArticlesViewGrid != null) ArticlesViewGrid.Visibility = Visibility.Visible;
        if (AiAssistantViewGrid != null) AiAssistantViewGrid.Visibility = Visibility.Collapsed;
        if (SubcategoriesRibbon != null) SubcategoriesRibbon.Visibility = Visibility.Visible;
        if (SearchBarContainer != null) SearchBarContainer.Visibility = Visibility.Visible;
    }

    private void ShowAiView()
    {
        if (ArticlesViewGrid != null) ArticlesViewGrid.Visibility = Visibility.Collapsed;
        if (AiAssistantViewGrid != null) AiAssistantViewGrid.Visibility = Visibility.Visible;
        if (SubcategoriesRibbon != null) SubcategoriesRibbon.Visibility = Visibility.Collapsed;
        if (SearchBarContainer != null) SearchBarContainer.Visibility = Visibility.Collapsed;
        if (ResultsCountText != null) ResultsCountText.Text = "Режим ИИ";
        AiQuestionTextBox?.Focus();
    }

    private void RebuildSubcategoriesRibbon()
    {
        if (SubcategoriesPanel == null || _dbService == null) return;

        SubcategoriesPanel.Children.Clear();
        var rawSubcategories = _dbService.GetSubcategories(_currentCategory);
        var subcategoriesList = new List<string>();

        foreach (var s in rawSubcategories)
        {
            subcategoriesList.Add(s);
            if (string.Equals(s, "Все", StringComparison.OrdinalIgnoreCase))
            {
                subcategoriesList.Add("⭐ Закладки");
            }
        }

        if (!subcategoriesList.Contains("⭐ Закладки"))
        {
            subcategoriesList.Insert(Math.Min(1, subcategoriesList.Count), "⭐ Закладки");
        }

        foreach (var sub in subcategoriesList)
        {
            int count = 0;
            if (string.Equals(sub, "Все", StringComparison.OrdinalIgnoreCase))
            {
                count = _dbService.Articles.Count(a => string.Equals(a.Category, _currentCategory, StringComparison.OrdinalIgnoreCase));
            }
            else if (sub.Contains("Закладки", StringComparison.OrdinalIgnoreCase))
            {
                count = _dbService.Articles.Count(a => string.Equals(a.Category, _currentCategory, StringComparison.OrdinalIgnoreCase) && a.IsBookmarked);
            }
            else
            {
                count = _dbService.Articles.Count(a => 
                    string.Equals(a.Category, _currentCategory, StringComparison.OrdinalIgnoreCase) &&
                    (string.Equals(a.Subcategory, sub, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(a.Short, sub, StringComparison.OrdinalIgnoreCase))
                );
            }

            var rb = new RadioButton
            {
                Content = $"{sub} ({count})",
                Style = (Style)FindResource("FilterChipButton"),
                IsChecked = string.Equals(sub, _currentSubcategory, StringComparison.OrdinalIgnoreCase),
                Tag = sub
            };

            rb.Checked += (s, e) =>
            {
                if (s is RadioButton btn && btn.Tag is string subName)
                {
                    _currentSubcategory = subName;
                    PerformSearch();
                }
            };

            SubcategoriesPanel.Children.Add(rb);
        }
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isInitialized || SearchTextBox == null) return;

        var text = SearchTextBox.Text;
        SearchQuery = text;
        if (SearchPlaceholder != null) SearchPlaceholder.Visibility = string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;
        if (ClearSearchButton != null) ClearSearchButton.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        PerformSearch();
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        if (SearchTextBox != null)
        {
            SearchTextBox.Text = string.Empty;
            SearchTextBox.Focus();
        }
    }

    private void PerformSearch()
    {
        if (!_isInitialized || ArticlesListView == null || _searchEngine == null) return;

        string query = SearchTextBox?.Text?.Trim() ?? "";
        var results = _searchEngine.Search(_currentCategory, _currentSubcategory, query);

        ArticlesListView.ItemsSource = results;
        if (ResultsCountText != null) ResultsCountText.Text = $"Найдено: {results.Count}";

        if (EmptyStatePanel != null)
        {
            EmptyStatePanel.Visibility = results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void CopyArticle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Article art)
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"[{art.Subcategory}] {art.Number} — {art.Title}");

                if (art.Subblocks != null && art.Subblocks.Count > 0)
                {
                    foreach (var block in art.Subblocks)
                    {
                        if (!string.IsNullOrWhiteSpace(block.Prefix))
                            sb.AppendLine($"{block.Prefix} {block.Content}");
                        else
                            sb.AppendLine(block.Content);

                        if (block.Sanctions != null && block.Sanctions.Count > 0)
                        {
                            sb.AppendLine($"Наказание: {string.Join("; ", block.Sanctions)}");
                        }

                        if (block.Notes != null && block.Notes.Count > 0)
                        {
                            foreach (var n in block.Notes) sb.AppendLine($"{n.Prefix}: {n.Content}");
                        }

                        if (block.Explanations != null && block.Explanations.Count > 0)
                        {
                            foreach (var exp in block.Explanations) sb.AppendLine($"{exp.Prefix}: {exp.Content}");
                        }

                        if (block.Exceptions != null && block.Exceptions.Count > 0)
                        {
                            foreach (var exc in block.Exceptions) sb.AppendLine($"{exc.Prefix}: {exc.Content}");
                        }

                        sb.AppendLine();
                    }
                }

                if (art.Sanctions != null && art.Sanctions.Count > 0)
                {
                    sb.AppendLine($"Наказание: {string.Join("; ", art.Sanctions)}");
                }

                if (art.Notes != null && art.Notes.Count > 0)
                {
                    foreach (var n in art.Notes) sb.AppendLine($"{n.Prefix}: {n.Content}");
                }

                if (art.Explanations != null && art.Explanations.Count > 0)
                {
                    foreach (var exp in art.Explanations) sb.AppendLine($"{exp.Prefix}: {exp.Content}");
                }

                if (art.Exceptions != null && art.Exceptions.Count > 0)
                {
                    foreach (var exc in art.Exceptions) sb.AppendLine($"{exc.Prefix}: {exc.Content}");
                }

                string copyText = sb.ToString().Trim();
                if (string.IsNullOrWhiteSpace(copyText)) copyText = art.RawText;

                Clipboard.SetText(copyText);
                ShowToast($" Скопировано: {art.Number} [{art.Subcategory}]");
            }
            catch (Exception ex)
            {
                ShowToast($"⚠️ Ошибка копирования: {ex.Message}");
            }
        }
    }

    private void CopySubblock_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ArticleSubblock sb)
        {
            try
            {
                var textBuilder = new System.Text.StringBuilder();
                var art = sb.ParentArticle;

                if (art != null)
                {
                    textBuilder.AppendLine($"[{art.Subcategory}] {art.Number} {sb.Prefix} — {art.Title}");
                }
                else if (!string.IsNullOrWhiteSpace(sb.Prefix))
                {
                    textBuilder.AppendLine(sb.Prefix);
                }

                textBuilder.AppendLine(sb.Content);

                if (sb.Sanctions != null && sb.Sanctions.Count > 0)
                {
                    textBuilder.AppendLine($"Наказание: {string.Join("; ", sb.Sanctions)}");
                }

                if (sb.Notes != null && sb.Notes.Count > 0)
                {
                    foreach (var n in sb.Notes) textBuilder.AppendLine($"{n.Prefix}: {n.Content}");
                }

                if (sb.Explanations != null && sb.Explanations.Count > 0)
                {
                    foreach (var exp in sb.Explanations) textBuilder.AppendLine($"{exp.Prefix}: {exp.Content}");
                }

                if (sb.Exceptions != null && sb.Exceptions.Count > 0)
                {
                    foreach (var exc in sb.Exceptions) textBuilder.AppendLine($"{exc.Prefix}: {exc.Content}");
                }

                string copyText = textBuilder.ToString().Trim();
                Clipboard.SetText(copyText);

                string partDesc = string.IsNullOrEmpty(sb.Prefix) ? "часть" : sb.Prefix;
                ShowToast($" Скопирована {partDesc} {art?.Number ?? ""} [{art?.Subcategory ?? ""}]");
            }
            catch (Exception ex)
            {
                ShowToast($"⚠️ Ошибка копирования: {ex.Message}");
            }
        }
    }

    private void ShowToast(string message)
    {
        if (StatusMessageText == null) return;

        StatusMessageText.Text = message;
        StatusMessageText.Foreground = (Brush)FindResource("AccentLightBrush");

        _statusTimer?.Stop();
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        _statusTimer.Tick += (s, e) =>
        {
            if (StatusMessageText != null)
            {
                StatusMessageText.Text = "Готово к работе. Для скрытия/открытия оверлея нажмите горячую клавишу.";
                StatusMessageText.Foreground = (Brush)FindResource("TextMutedBrush");
            }
            _statusTimer.Stop();
        };
        _statusTimer.Start();
    }

    private void BookmarkToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Article art)
        {
            bool isBookmarked = _userNotesService.ToggleBookmark(_settings.SelectedServer, art.Id);
            art.IsBookmarked = isBookmarked;
            ShowToast(isBookmarked ? $"⭐ Добавлено в закладки: {art.Number} [{art.Subcategory}]" : $"☆ Удалено из закладок: {art.Number} [{art.Subcategory}]");
            RebuildSubcategoriesRibbon();
            if (_currentSubcategory.Contains("Закладки", StringComparison.OrdinalIgnoreCase))
            {
                PerformSearch();
            }
        }
    }

    private void ToggleEditNote_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Article art)
        {
            art.IsEditingNote = !art.IsEditingNote;
            art.TempNoteText = art.UserNote;
        }
    }

    private void EditNote_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Article art)
        {
            art.IsEditingNote = true;
            art.TempNoteText = art.UserNote;
        }
    }

    private void SaveNote_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Article art)
        {
            art.UserNote = art.TempNoteText?.Trim() ?? string.Empty;
            art.IsEditingNote = false;
            _userNotesService.SaveNote(_settings.SelectedServer, art.Id, art.UserNote);
            _searchEngine.IndexArticles(_dbService.Articles);
            ShowToast($"📝 Заметка сохранена для статьи {art.Number}");
        }
    }

    private void CancelNote_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Article art)
        {
            art.IsEditingNote = false;
            art.TempNoteText = art.UserNote;
        }
    }

    private void DeleteNote_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Article art)
        {
            art.UserNote = string.Empty;
            art.TempNoteText = string.Empty;
            art.IsEditingNote = false;
            _userNotesService.DeleteNote(_settings.SelectedServer, art.Id);
            _searchEngine.IndexArticles(_dbService.Articles);
            ShowToast($"🗑️ Заметка удалена для статьи {art.Number}");
        }
    }

    public void NavigateToArticle(Article article)
    {
        if (article == null) return;

        if (string.Equals(article.Category, "Правила", StringComparison.OrdinalIgnoreCase))
        {
            if (TabRules != null) TabRules.IsChecked = true;
            _currentCategory = "Правила";
        }
        else
        {
            if (TabLaws != null) TabLaws.IsChecked = true;
            _currentCategory = "Законодательная база";
        }

        ShowArticlesView();
        _currentSubcategory = "Все";
        RebuildSubcategoriesRibbon();

        if (SearchTextBox != null)
        {
            SearchTextBox.Text = article.Number;
        }

        PerformSearch();

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (ArticlesListView != null)
            {
                ArticlesListView.SelectedItem = article;
                ArticlesListView.ScrollIntoView(article);
            }
        }));

        ShowToast($"📍 Переход к статье: {article.Number} [{article.Subcategory}]");
    }

    private async void AiSendButton_Click(object sender, RoutedEventArgs e)
    {
        if (AiQuestionTextBox == null || AiSendButton == null || AiChatMessagesPanel == null) return;

        string question = AiQuestionTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(question)) return;

        AiQuestionTextBox.Text = string.Empty;
        AiSendButton.IsEnabled = false;

        // Append User Message to Chat Log
        var userMsgBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x23, 0x27, 0x38)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x43, 0x60)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 8),
            HorizontalAlignment = HorizontalAlignment.Right,
            MaxWidth = 650
        };
        var userMsgStack = new StackPanel();
        userMsgStack.Children.Add(new TextBlock { Text = "Вы:", FontWeight = FontWeights.Bold, FontSize = 11, Foreground = (Brush)FindResource("AccentLightBrush") });
        userMsgStack.Children.Add(new TextBlock { Text = question, FontSize = 12.5, Foreground = (Brush)FindResource("TextPrimaryBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        userMsgBorder.Child = userMsgStack;
        AiChatMessagesPanel.Children.Add(userMsgBorder);

        // Append Thinking placeholder
        var aiMsgBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x18, 0x1A, 0x25)),
            BorderBrush = (Brush)FindResource("AccentBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 10),
            HorizontalAlignment = HorizontalAlignment.Left,
            MaxWidth = 720
        };
        var aiMsgStack = new StackPanel();
        aiMsgStack.Children.Add(new TextBlock { Text = "🤖 Gemini AI:", FontWeight = FontWeights.Bold, FontSize = 11, Foreground = (Brush)FindResource("AccentLightBrush") });
        var aiAnswerTextBlock = new TextBlock { Text = "⏳ Идет анализ базы законов и правил сервера Memphis...", FontSize = 12.5, Foreground = (Brush)FindResource("TextSecondaryBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), LineHeight = 18 };
        aiMsgStack.Children.Add(aiAnswerTextBlock);
        aiMsgBorder.Child = aiMsgStack;
        AiChatMessagesPanel.Children.Add(aiMsgBorder);

        AiChatScrollViewer?.ScrollToEnd();

        string mode = _settings.AssistantMode ?? "Default";
        var aiResponse = await _geminiService.AskQuestionAsync(_settings, question, _dbService.Articles, mode);
        MarkdownFormatter.RenderMarkdownToTextBlock(aiResponse.AnswerText, aiAnswerTextBlock);
        aiAnswerTextBlock.Foreground = (Brush)FindResource("TextPrimaryBrush");

        // Add Interactive Article Reference Chips
        if (aiResponse.ReferencedArticles != null && aiResponse.ReferencedArticles.Count > 0)
        {
            var refContainer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            refContainer.Children.Add(new TextBlock
            {
                Text = "📌 Упомянутые статьи (нажмите для перехода):",
                FontWeight = FontWeights.Bold,
                FontSize = 11.5,
                Foreground = (Brush)FindResource("AccentLightBrush"),
                Margin = new Thickness(0, 0, 0, 6)
            });

            var chipsWrap = new WrapPanel();
            foreach (var art in aiResponse.ReferencedArticles)
            {
                string titleSnippet = art.Title.Length > 28 ? art.Title.Substring(0, 25) + "..." : art.Title;
                var chipBtn = new Button
                {
                    Content = $"⚖️ [{art.Subcategory}] {art.Number} — {titleSnippet}",
                    Style = (Style)FindResource("OutlineButton"),
                    FontSize = 11,
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 0, 6, 6),
                    Tag = art,
                    ToolTip = $"Перейти к полному тексту статьи {art.Number} [{art.Subcategory}] в оверлее"
                };
                chipBtn.Click += (s, ev) =>
                {
                    if (s is Button b && b.Tag is Article targetArt)
                    {
                        NavigateToArticle(targetArt);
                    }
                };
                chipsWrap.Children.Add(chipBtn);
            }
            refContainer.Children.Add(chipsWrap);
            aiMsgStack.Children.Add(refContainer);
        }

        // Add Quick Copy Button for in-game chat
        var copyBtn = new Button
        {
            Content = "📋 Скопировать ответ для игры",
            Style = (Style)FindResource("OutlineButton"),
            FontSize = 11,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        copyBtn.Click += (s, ev) =>
        {
            string cleanText = MarkdownFormatter.StripMarkdownForGameChat(aiResponse.AnswerText);
            Clipboard.SetText(cleanText);
            ShowToast(" Ответ ИИ скопирован в буфер (без символов разметки)");
        };
        aiMsgStack.Children.Add(copyBtn);

        AiSendButton.IsEnabled = true;
        AiChatScrollViewer?.ScrollToEnd();
    }

    private void InitAssistantModeUI()
    {
        string mode = _settings.AssistantMode ?? "Default";
        if (string.Equals(mode, "Advocate", StringComparison.OrdinalIgnoreCase))
        {
            if (AiModeAdvocateRadio != null) AiModeAdvocateRadio.IsChecked = true;
        }
        else if (string.Equals(mode, "Prosecutor", StringComparison.OrdinalIgnoreCase))
        {
            if (AiModeProsecutorRadio != null) AiModeProsecutorRadio.IsChecked = true;
        }
        else
        {
            if (AiModeDefaultRadio != null) AiModeDefaultRadio.IsChecked = true;
        }

        UpdateAssistantModeUI(mode);
    }

    private void AiModeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized) return;
        if (sender is RadioButton rb && rb.Tag is string mode)
        {
            _settings.AssistantMode = mode;
            _settings.Save();
            UpdateAssistantModeUI(mode);
        }
    }

    private void UpdateAssistantModeUI(string mode)
    {
        if (QuickPromptsWrapPanel == null) return;

        QuickPromptsWrapPanel.Children.Clear();
        QuickPromptsWrapPanel.Children.Add(new TextBlock
        {
            Text = "Быстрые вопросы: ",
            Foreground = (Brush)FindResource("TextSecondaryBrush"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 4)
        });

        List<string> prompts;
        if (string.Equals(mode, "Advocate", StringComparison.OrdinalIgnoreCase))
        {
            if (AiWelcomeTitleText != null) AiWelcomeTitleText.Text = "💼 ИИ-Адвокат (Коллегия адвокатов San-Andreas)";
            if (AiWelcomeDescText != null) AiWelcomeDescText.Text = "Специализированный режим защиты подзащитного: выявление нарушений силовиков, основания для освобождения по ст. 20 ПК, запрос видеофиксации (ст. 23 ПК, ст. 4 ЗОА), правила конфиденциальной беседы и составление мотивированного заключения (ст. 5 ЗОА).";
            prompts = new List<string>
            {
                "Основания для освобождения (ст. 20 ПК)",
                "Запрос видеофиксации (ст. 23 ПК, ст. 4 ЗОА)",
                "Правила конфиденциальной беседы (до 10 мин)",
                "Мотивированное заключение (ст. 5 ЗОА)",
                "Адвокатский запрос (ст. 9 ЗОА)",
                "Выход под залог в КПЗ"
            };
        }
        else if (string.Equals(mode, "Prosecutor", StringComparison.OrdinalIgnoreCase))
        {
            if (AiWelcomeTitleText != null) AiWelcomeTitleText.Text = "⚖️ ИИ-Прокурор (Офис Генерального прокурора San-Andreas)";
            if (AiWelcomeDescText != null) AiWelcomeDescText.Text = "Специализированный режим прокурорского надзора: разрешение задержаний гос. служащих (ст. 19 ПК), немедленное освобождение постановлением (ст. 10 ЗОГП), акты реагирования (протест, представление, предостережение) и выдача ордеров.";
            prompts = new List<string>
            {
                "Задержание гос. служащего (ст. 19 ПК)",
                "Освобождение постановлением (ст. 10 ЗОГП)",
                "Акты реагирования: протест и представление",
                "Порядок выдачи ордера (ст. 10 ЗОГП, ст. 4 ПК)",
                "Прокурорский запрос (ст. 14 ЗОГП)",
                "Проверка законности следствия"
            };
        }
        else
        {
            if (AiWelcomeTitleText != null) AiWelcomeTitleText.Text = "👮 Юридический ИИ-помощник гос. служащего (Gemini)";
            if (AiWelcomeDescText != null) AiWelcomeDescText.Text = "Стандартный режим для сотрудников правоохранительных органов (LSPD, FIB, LSCSD, GOV, SANG, EMS): квалификация преступлений, стадии задержания (ст. 16, 17 ПК), Миранда, изъятие нелегала и правила сервера.";
            prompts = new List<string>
            {
                "Оружие без лицензии (12.8 УК)",
                "Порядок задержания ст. 17 ПК",
                "Неприезд адвоката за 10 мин",
                "Неподчинение требованию",
                "Правило Миранды",
                "Стадии применения силы"
            };
        }

        foreach (var prompt in prompts)
        {
            var btn = new Button
            {
                Content = prompt,
                Style = (Style)FindResource("OutlineButton"),
                FontSize = 11,
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 6, 4)
            };
            btn.Click += QuickPrompt_Click;
            QuickPromptsWrapPanel.Children.Add(btn);
        }
    }

    private void AiQuestionTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AiSendButton_Click(sender, e);
            e.Handled = true;
        }
    }

    private void QuickPrompt_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Content is string text)
        {
            if (AiQuestionTextBox != null)
            {
                AiQuestionTextBox.Text = text;
                AiSendButton_Click(sender, e);
            }
        }
    }

    private void SearchTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HideOverlay();
            e.Handled = true;
        }
    }

    private void OverlayWindow_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HideOverlay();
            e.Handled = true;
        }
        else if (e.Key == Key.Tab && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (TabLaws?.IsChecked == true) TabRules.IsChecked = true;
            else if (TabRules?.IsChecked == true) TabAi.IsChecked = true;
            else if (TabLaws != null) TabLaws.IsChecked = true;
            e.Handled = true;
        }
    }

    public void ToggleOverlay()
    {
        if (IsVisible)
        {
            HideOverlay();
        }
        else
        {
            ShowOverlay();
        }
    }

    public void ShowOverlay()
    {
        Show();
        Activate();
        Topmost = true;
        SearchTextBox?.Focus();
        SearchTextBox?.SelectAll();
    }

    public void HideOverlay()
    {
        Hide();
    }

    private void CloseOverlay_Click(object sender, RoutedEventArgs e)
    {
        HideOverlay();
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current.MainWindow != null)
        {
            Application.Current.MainWindow.Show();
            Application.Current.MainWindow.Activate();
            Application.Current.MainWindow.WindowState = WindowState.Normal;
        }
    }
}
