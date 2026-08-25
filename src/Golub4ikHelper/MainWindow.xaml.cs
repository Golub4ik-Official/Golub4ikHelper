using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Golub4ikHelper.Models;
using Golub4ikHelper.Services;

namespace Golub4ikHelper;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly DatabaseService _dbService;
    private readonly SearchEngine _searchEngine;
    private readonly HotkeyService _hotkeyService;
    private readonly GeminiAssistantService _geminiService;
    private readonly UserNotesService _userNotesService;
    private OverlayWindow? _overlayWindow;

    private bool _isRecordingHotkey;
    private bool _isInitialized;

    public MainWindow()
    {
        _settings = AppSettings.Load();

        _dbService = new DatabaseService();
        _searchEngine = new SearchEngine();
        _hotkeyService = new HotkeyService();
        _geminiService = new GeminiAssistantService(new GeminiOAuthService(), _searchEngine);
        _userNotesService = new UserNotesService();

        InitializeComponent();
        _isInitialized = true;

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            LoadServerData(_settings.SelectedServer);
            _overlayWindow = new OverlayWindow(_settings, _dbService, _searchEngine, _geminiService, _userNotesService);

            _hotkeyService.Initialize(this);
            _hotkeyService.HotkeyPressed += OnHotkeyPressed;
            RegisterCurrentHotkey();

            ApiKeyTextBox.Text = _settings.GeminiApiKey;
            UpdateHotkeyUI();
            UpdateAuthUI();

            int currentPercent = (int)Math.Round((_settings.OverlayOpacity >= 0.2 ? _settings.OverlayOpacity : 0.96) * 100);
            if (OpacitySlider != null) OpacitySlider.Value = currentPercent;
            if (OpacityPercentText != null) OpacityPercentText.Text = $"{currentPercent}%";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка инициализации окна: {ex.Message}\n{ex.StackTrace}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LoadServerData(string serverName)
    {
        bool loaded = _dbService.LoadServer(serverName);
        if (loaded)
        {
            _userNotesService.ApplyUserDataToArticles(serverName, _dbService.Articles);
            _searchEngine.IndexArticles(_dbService.Articles);
            if (DatabaseStatsText != null)
            {
                DatabaseStatsText.Text = $"База {serverName}: {_dbService.Articles.Count} статей загружено";
            }
        }
        else
        {
            if (DatabaseStatsText != null)
            {
                DatabaseStatsText.Text = $"⚠️ Не удалось загрузить базу {serverName}";
            }
        }
    }

    private void OnHotkeyPressed()
    {
        Dispatcher.Invoke(() =>
        {
            _overlayWindow?.ToggleOverlay();
        });
    }

    private void RegisterCurrentHotkey()
    {
        if (Enum.TryParse<Key>(_settings.HotkeyKey, out var key))
        {
            bool success = _hotkeyService.Register(key, _settings.HotkeyModifiers);
            if (HotkeyStatusText != null)
            {
                if (success)
                {
                    HotkeyStatusText.Text = "Статус: Хоткей активен и готов к работе в GTA 5";
                    HotkeyStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
                }
                else
                {
                    HotkeyStatusText.Text = "⚠️ Не удалось зарегистрировать хоткей (возможно занят другим приложением)";
                    HotkeyStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
                }
            }
        }
    }

    private void UpdateHotkeyUI()
    {
        if (HotkeyPickerButton == null) return;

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
        HotkeyPickerButton.Content = $"Горячая клавиша: {mod}{_settings.HotkeyKey}";
        _overlayWindow?.UpdateHotkeyBadge();
    }

    private void UpdateAuthUI()
    {
        if (AuthStatusIndicator == null || AuthStatusTitle == null || AuthStatusSub == null)
            return;

        if (!string.IsNullOrWhiteSpace(_settings.GeminiApiKey))
        {
            AuthStatusIndicator.Background = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
            AuthStatusTitle.Text = "Статус: Активен (API-ключ подключен)";
            AuthStatusSub.Text = "ИИ-помощник Gemini активен в оверлее и готов отвечать на вопросы.";
        }
        else
        {
            AuthStatusIndicator.Background = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
            AuthStatusTitle.Text = "Статус: API-ключ не задан";
            AuthStatusSub.Text = "ИИ-помощник отключен. База законов и правил доступна офлайн.";
        }
    }

    private void SaveApiKey_Click(object sender, RoutedEventArgs e)
    {
        _settings.GeminiApiKey = ApiKeyTextBox.Text.Trim();
        _settings.Save();
        UpdateAuthUI();
        MessageBox.Show("API ключ сохранен и активирован!", "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void TestApiKey_Click(object sender, RoutedEventArgs e)
    {
        string key = ApiKeyTextBox.Text.Trim();
        if (string.IsNullOrEmpty(key))
        {
            MessageBox.Show("Сначала введите API-ключ в поле выше.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        TestApiKeyButton.IsEnabled = false;
        TestApiKeyButton.Content = "⏳ Проверка...";

        try
        {
            var tempSettings = new AppSettings { GeminiApiKey = key };
            var response = await _geminiService.AskQuestionAsync(tempSettings, "Какая статья за хранение оружия?", _dbService.Articles);
            string answer = response.AnswerText;

            if (answer.StartsWith("⚠️") || answer.StartsWith("❌"))
            {
                MessageBox.Show($"Ошибка проверки ключа:\n{answer}", "Ошибка связи", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                MessageBox.Show($" Ссылка на Gemini API успешно проверена!\n\nТестовый ответ ИИ:\n{answer.Substring(0, Math.Min(200, answer.Length))}...", "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
                _settings.GeminiApiKey = key;
                _settings.Save();
                UpdateAuthUI();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ошибка: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            TestApiKeyButton.IsEnabled = true;
            TestApiKeyButton.Content = "🔍 Проверить связь";
        }
    }

    private void ClearApiKey_Click(object sender, RoutedEventArgs e)
    {
        _settings.GeminiApiKey = string.Empty;
        _settings.Save();
        ApiKeyTextBox.Text = string.Empty;
        UpdateAuthUI();
        MessageBox.Show("API ключ очищен. ИИ-помощник отключен.", "Информация", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Hyperlink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = e.Uri.AbsoluteUri,
                UseShellExecute = true
            });
            e.Handled = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось открыть браузер: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CopyLink_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string url)
        {
            try
            {
                Clipboard.SetText(url);
                MessageBox.Show($"Ссылка скопирована в буфер обмена:\n{url}", "Скопировано", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось скопировать: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void HotkeyPickerButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isRecordingHotkey)
        {
            StopRecordingHotkey();
            return;
        }

        _isRecordingHotkey = true;
        HotkeyPickerButton.Content = "👉 Нажмите любую клавишу...";
        HotkeyPickerButton.Background = new SolidColorBrush(Color.FromRgb(0x43, 0x38, 0xCA));
        PreviewKeyDown += MainWindow_PreviewKeyDown;
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_isRecordingHotkey) return;

        Key key = (e.Key == Key.System ? e.SystemKey : e.Key);

        if (key == Key.LeftCtrl || key == Key.RightCtrl ||
            key == Key.LeftAlt || key == Key.RightAlt ||
            key == Key.LeftShift || key == Key.RightShift ||
            key == Key.LWin || key == Key.RWin)
        {
            return;
        }

        uint modifiers = 0;
        if ((Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt) modifiers |= HotkeyService.MOD_ALT;
        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control) modifiers |= HotkeyService.MOD_CONTROL;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift) modifiers |= HotkeyService.MOD_SHIFT;
        if ((Keyboard.Modifiers & ModifierKeys.Windows) == ModifierKeys.Windows) modifiers |= HotkeyService.MOD_WIN;

        _settings.HotkeyKey = key.ToString();
        _settings.HotkeyModifiers = modifiers;
        _settings.Save();

        StopRecordingHotkey();
        RegisterCurrentHotkey();
        UpdateHotkeyUI();

        e.Handled = true;
    }

    private void StopRecordingHotkey()
    {
        _isRecordingHotkey = false;
        PreviewKeyDown -= MainWindow_PreviewKeyDown;
        if (HotkeyPickerButton != null)
        {
            HotkeyPickerButton.Background = new SolidColorBrush(Color.FromRgb(0x20, 0x24, 0x36));
        }
        UpdateHotkeyUI();
    }

    private void ResetHotkey_Click(object sender, RoutedEventArgs e)
    {
        _settings.HotkeyKey = "F2";
        _settings.HotkeyModifiers = 0;
        _settings.Save();
        RegisterCurrentHotkey();
        UpdateHotkeyUI();
    }

    private void ServerComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || _settings == null) return;

        if (ServerComboBox?.SelectedItem is ComboBoxItem item && item.Tag is string serverName)
        {
            _settings.SelectedServer = serverName;
            _settings.Save();
            LoadServerData(serverName);
            _overlayWindow?.RefreshData();
        }
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_isInitialized || _settings == null) return;

        int percent = (int)Math.Round(e.NewValue);
        if (OpacityPercentText != null)
        {
            OpacityPercentText.Text = $"{percent}%";
        }

        double opacity = percent / 100.0;
        _settings.OverlayOpacity = opacity;
        _settings.Save();

        _overlayWindow?.SetOverlayOpacity(opacity);
    }

    private void PreviewOverlay_Click(object sender, RoutedEventArgs e)
    {
        _overlayWindow?.ToggleOverlay();
    }

    private void OpenOverlay_Click(object sender, RoutedEventArgs e)
    {
        _overlayWindow?.ShowOverlay();
    }

    private void ReloadDatabase_Click(object sender, RoutedEventArgs e)
    {
        LoadServerData(_settings.SelectedServer);
        _overlayWindow?.RefreshData();
        MessageBox.Show($"База данных успешно перезагружена! Загружено статей: {_dbService.Articles.Count}", "Синхронизация", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void RunForumParser_Click(object sender, RoutedEventArgs e)
    {
        string batPath = @"C:\Golub4ikHelper\parser\run_parser.bat";
        if (File.Exists(batPath))
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = batPath,
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(batPath)
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось запустить парсер: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        else
        {
            MessageBox.Show($"Файл run_parser.bat не найден по пути: {batPath}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void MinimizeToTray_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    private void ExitApp_Click(object sender, RoutedEventArgs e)
    {
        ExitApplication();
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        ExitApplication();
    }

    private void ExitApplication()
    {
        try
        {
            _hotkeyService.Dispose();
            _overlayWindow?.Close();
        }
        catch { }
        finally
        {
            Application.Current.Shutdown();
        }
    }
}