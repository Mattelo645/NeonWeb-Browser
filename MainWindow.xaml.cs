using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;
using Windows.UI;

namespace NeonWeb;

public sealed class AppSettings
{
    public string Engine { get; set; } = "google";
    public string Homepage { get; set; } = "";
    public double Zoom { get; set; } = 1.0;
    public bool BlockAds { get; set; } = true;
    public bool ForceDark { get; set; } = false;
    public bool JavaScript { get; set; } = true;
    public bool ContextMenu { get; set; } = true;
    public bool DevTools { get; set; } = true;
}

public sealed class HistoryItem
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime Time { get; set; } = DateTime.Now;
}

public sealed class BookmarkItem
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime Time { get; set; } = DateTime.Now;
}

public sealed class DownloadItem
{
    public string FileName { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTime Time { get; set; } = DateTime.Now;
}

public sealed partial class MainWindow : Window
{
    private static readonly HttpClient _http = new();

    private readonly Dictionary<string, string> _engines = new()
    {
        ["google"]     = "https://www.google.com/search?q=",
        ["yandex"]     = "https://yandex.ru/search/?text=",
        ["duckduckgo"] = "https://duckduckgo.com/?q="
    };

    private AppSettings _settings = new();
    private List<HistoryItem> _history = new();
    private List<BookmarkItem> _bookmarks = new();
    private List<DownloadItem> _downloads = new();

    private readonly string _dataDir;
    private readonly string _settingsPath;
    private readonly string _historyPath;
    private readonly string _bookmarksPath;
    private readonly string _downloadsPath;
    private readonly string _homepagePath;
    private readonly string _extensionsDir;
    private bool _firstTabCreated;

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        try { SystemBackdrop = new MicaBackdrop(); } catch { }

        try
        {
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
            AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
            AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
            AppWindow.TitleBar.ButtonHoverBackgroundColor = Color.FromArgb(30, 255, 255, 255);
            AppWindow.TitleBar.ButtonPressedBackgroundColor = Color.FromArgb(60, 255, 255, 255);
        }
        catch { }

        AppWindow.Resize(new SizeInt32(1300, 820));
        Title = "NeonWeb";

        _dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NeonWeb");
        Directory.CreateDirectory(_dataDir);

        _extensionsDir = Path.Combine(_dataDir, "Extensions");
        Directory.CreateDirectory(_extensionsDir);

        _settingsPath  = Path.Combine(_dataDir, "settings.json");
        _historyPath   = Path.Combine(_dataDir, "history.json");
        _bookmarksPath = Path.Combine(_dataDir, "bookmarks.json");
        _downloadsPath = Path.Combine(_dataDir, "downloads.json");
        _homepagePath  = Path.Combine(AppContext.BaseDirectory, "Assets", "homepage.html");

        LoadAllData();

        RootGrid.LayoutUpdated += (_, _) =>
        {
            UpdateTitleBarLayout();
            UpdateTitleBarRegions();
        };

        TabView.Loaded += (_, _) =>
        {
            if (!_firstTabCreated)
            {
                _firstTabCreated = true;
                CreateTab(goHome: true);
            }
        };
    }

    // ---------- Данные ----------
    private void LoadAllData()
    {
        try
        {
            if (File.Exists(_settingsPath))
                _settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsPath)) ?? new();
        }
        catch { }

        try
        {
            if (File.Exists(_historyPath))
                _history = JsonSerializer.Deserialize<List<HistoryItem>>(File.ReadAllText(_historyPath)) ?? new();
        }
        catch { }

        try
        {
            if (File.Exists(_bookmarksPath))
                _bookmarks = JsonSerializer.Deserialize<List<BookmarkItem>>(File.ReadAllText(_bookmarksPath)) ?? new();
        }
        catch { }

        try
        {
            if (File.Exists(_downloadsPath))
                _downloads = JsonSerializer.Deserialize<List<DownloadItem>>(File.ReadAllText(_downloadsPath)) ?? new();
        }
        catch { }
    }

    private void SaveSettings() => SaveJson(_settingsPath, _settings);
    private void SaveHistory()  => SaveJson(_historyPath, _history);
    private void SaveBookmarks()=> SaveJson(_bookmarksPath, _bookmarks);
    private void SaveDownloads()=> SaveJson(_downloadsPath, _downloads);

    private static void SaveJson<T>(string path, T obj)
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(obj, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    // ---------- Титлбар ----------
    private void UpdateTitleBarLayout()
    {
        try
        {
            if (AppTitleBar.XamlRoot is null) return;
            var tb = AppWindow.TitleBar;
            if (tb is null) return;

            var scale = AppTitleBar.XamlRoot.RasterizationScale;
            var inset = tb.RightInset;
            var insetDip = inset > 0 ? inset / scale : 138;
            var newWidth = new GridLength(insetDip + 8);
            if (Math.Abs(CaptionSpacerCol.Width.Value - newWidth.Value) > 0.5)
                CaptionSpacerCol.Width = newWidth;
        }
        catch { }
    }

    private void UpdateTitleBarRegions()
    {
        try
        {
            if (AppTitleBar.XamlRoot is null) return;

            var input = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
            var rects = new List<RectInt32>();

            foreach (var el in new FrameworkElement[] { BackBtn, ForwardBtn, RefreshBtn, HomeBtn, AddressBar, BookmarkBtn, MenuBtn })
            {
                var r = GetRect(el);
                if (r.Width > 0 && r.Height > 0)
                    rects.Add(r);
            }

            if (rects.Count > 0)
                input.SetRegionRects(NonClientRegionKind.Passthrough, rects.ToArray());
        }
        catch { }
    }

    private RectInt32 GetRect(FrameworkElement element)
    {
        if (RootGrid.XamlRoot is null || element.ActualWidth <= 0 || element.ActualHeight <= 0)
            return new RectInt32(0, 0, 0, 0);

        var scale = RootGrid.XamlRoot.RasterizationScale;
        var bounds = element.TransformToVisual(RootGrid)
            .TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

        return new RectInt32(
            (int)Math.Round(bounds.X * scale),
            (int)Math.Round(bounds.Y * scale),
            (int)Math.Round(bounds.Width * scale),
            (int)Math.Round(bounds.Height * scale));
    }

    // ---------- Главная ----------
    private string BuildHomepageHtml()
    {
        try
        {
            if (!File.Exists(_homepagePath))
                return FallbackHomepage();

            var html = File.ReadAllText(_homepagePath);
            return html.Replace("let currentEngine = 'google';",
                                $"let currentEngine = '{_settings.Engine}';");
        }
        catch
        {
            return FallbackHomepage();
        }
    }

    private void NavigateToHome(WebPage page)
    {
        var home = _settings.Homepage?.Trim() ?? "";

        if (string.IsNullOrWhiteSpace(home) || home.Equals("neonweb://home", StringComparison.OrdinalIgnoreCase))
        {
            page.NavigateHtml(BuildHomepageHtml());
            return;
        }

        if (!home.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !home.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            home = "https://" + home;
        }

        page.Navigate(home);
    }

    private static string FallbackHomepage() => """
<!DOCTYPE html>
<html lang="ru">
<head>
<meta charset="utf-8">
<title>NeonWeb</title>
<style>
  html,body{height:100%;margin:0;background:linear-gradient(135deg,#0f0c29,#302b63,#24243e);
  color:#fff;font-family:'Segoe UI',sans-serif;display:flex;align-items:center;justify-content:center}
  .box{text-align:center;width:100%;max-width:640px;padding:24px}
  h1{font-size:64px;margin:0 0 24px;background:linear-gradient(90deg,#00d2ff,#9b59ff);
  -webkit-background-clip:text;-webkit-text-fill-color:transparent}
  .row{display:flex;gap:8px}
  input{flex:1;padding:14px;border-radius:12px;border:0;font-size:16px}
  button{padding:0 24px;border-radius:12px;border:0;background:#00d2ff;color:#000;font-weight:600;cursor:pointer}
  .eng{display:flex;gap:10px;justify-content:center;margin-top:16px}
  .eng button{background:rgba(255,255,255,.1);color:#fff}
</style>
</head>
<body>
<div class="box">
  <h1>NeonWeb</h1>
  <div class="row">
    <input id="q" placeholder="Поиск..." autofocus>
    <button onclick="go()">Найти</button>
  </div>
  <div class="eng">
    <button onclick="setEng('google')">Google</button>
    <button onclick="setEng('yandex')">Яндекс</button>
    <button onclick="setEng('duckduckgo')">DuckDuckGo</button>
  </div>
</div>
<script>
const urls={google:'https://www.google.com/search?q=',yandex:'https://yandex.ru/search/?text=',duckduckgo:'https://duckduckgo.com/?q='};
let currentEngine='google';
function setEng(e){currentEngine=e;}
function go(){const q=document.getElementById('q').value.trim();if(q)location.href=urls[currentEngine]+encodeURIComponent(q);}
document.getElementById('q').addEventListener('keydown',e=>{if(e.key==='Enter')go();});
</script>
</body>
</html>
""";

    // ---------- Вкладки ----------
    private WebPage? CurrentPage =>
        (TabView.SelectedItem as TabViewItem)?.Content as WebPage;

    private async void CreateTab(string? url = null, bool goHome = false)
    {
        try
        {
            var page = new WebPage();

            page.EngineSelected += engine =>
            {
                if (_engines.ContainsKey(engine))
                {
                    _settings.Engine = engine;
                    SaveSettings();
                }
            };

            page.SourceChanged += s =>
            {
                if (ReferenceEquals(page, CurrentPage))
                {
                    AddressBar.Text = s;
                    UpdateBookmarkButtonState(page);
                }
            };

            page.DocumentTitleChanged += t =>
            {
                var item = TabView.TabItems.OfType<TabViewItem>()
                    .FirstOrDefault(i => ReferenceEquals(i.Content, page));
                if (item != null)
                    item.Header = string.IsNullOrWhiteSpace(t) ? "Новая вкладка" : t;
            };

            page.NavigationCompleted += (navUrl, navTitle) =>
            {
                RecordHistory(navUrl, navTitle);
                if (ReferenceEquals(page, CurrentPage))
                    UpdateBookmarkButtonState(page);
            };

            page.DownloadStarted += (filePath, url) =>
            {
                var d = new DownloadItem
                {
                    FileName = Path.GetFileName(filePath),
                    FilePath = filePath,
                    Url = url,
                    Time = DateTime.Now
                };
                _downloads.Insert(0, d);
                if (_downloads.Count > 200) _downloads.RemoveRange(200, _downloads.Count - 200);
                SaveDownloads();

                DownloadBar.Severity = InfoBarSeverity.Informational;
                DownloadBar.Title = "Файл загружается";
                DownloadBar.Message = d.FileName;
                DownloadBar.IsOpen = true;
            };

            page.DownloadFinished += async (path, ok, msg) =>
            {
                DispatcherQueue.TryEnqueue(async () =>
                {
                    if (ok && path.EndsWith(".crx", StringComparison.OrdinalIgnoreCase))
                    {
                        await InstallCrxFileAsync(path, page);
                        return;
                    }

                    DownloadBar.Severity = ok ? InfoBarSeverity.Success : InfoBarSeverity.Error;
                    DownloadBar.Title = ok ? "Загрузка завершена" : "Ошибка загрузки";
                    DownloadBar.Message = Path.GetFileName(path) + " — " + msg;
                    DownloadBar.IsOpen = true;
                });
            };

            var item = new TabViewItem
            {
                Header = "Новая вкладка",
                Content = page,
                IsClosable = true,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch
            };

            TabView.TabItems.Add(item);
            TabView.SelectedItem = item;

            ApplySettingsToPage(page);
            UpdateBookmarkButtonState(page);

            if (!string.IsNullOrEmpty(url))
                await page.InitAsync(url: url);
            else
                NavigateToHome(page);
        }
        catch { }
    }

    private void TabView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var page = CurrentPage;
        if (page != null)
        {
            AddressBar.Text = page.Source;
            UpdateBookmarkButtonState(page);
        }
    }

    private void ApplySettingsToPage(WebPage page)
    {
        page.AdBlockEnabled = _settings.BlockAds;
        page.ForceDarkEnabled = _settings.ForceDark;
        page.ZoomFactor = _settings.Zoom;

        try
        {
            var core = page.View.CoreWebView2;
            if (core != null)
            {
                core.Settings.IsScriptEnabled = _settings.JavaScript;
                core.Settings.AreDefaultContextMenusEnabled = _settings.ContextMenu;
                core.Settings.AreDevToolsEnabled = _settings.DevTools;
            }
        }
        catch { }
    }

    private void ApplySettingsToAllPages()
    {
        foreach (var item in TabView.TabItems.OfType<TabViewItem>())
        {
            if (item.Content is WebPage page)
                ApplySettingsToPage(page);
        }
    }

    private void RecordHistory(string url, string title)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!(url.StartsWith("http://") || url.StartsWith("https://"))) return;

        if (_history.Count > 0 &&
            _history[0].Url == url &&
            (DateTime.Now - _history[0].Time).TotalSeconds < 5)
        {
            return;
        }

        _history.Insert(0, new HistoryItem
        {
            Url = url,
            Title = string.IsNullOrWhiteSpace(title) ? url : title,
            Time = DateTime.Now
        });

        if (_history.Count > 500)
            _history.RemoveRange(500, _history.Count - 500);

        SaveHistory();
    }

    private void TabView_AddTabButtonClick(TabView sender, object args)
        => CreateTab(goHome: true);

    private void TabView_TabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (args.Tab is TabViewItem item)
        {
            if (item.Content is WebPage wp)
            {
                try { wp.View.Close(); } catch { }
            }
            sender.TabItems.Remove(item);
        }

        if (sender.TabItems.Count == 0)
            Close();
    }

    // ---------- Навигация ----------
    private void BackBtn_Click(object sender, RoutedEventArgs e) => CurrentPage?.GoBack();
    private void ForwardBtn_Click(object sender, RoutedEventArgs e) => CurrentPage?.GoForward();
    private void RefreshBtn_Click(object sender, RoutedEventArgs e) => CurrentPage?.Reload();

    private void HomeBtn_Click(object sender, RoutedEventArgs e)
    {
        var page = CurrentPage;
        if (page == null) return;
        AddressBar.Text = "";
        NavigateToHome(page);
    }

    private void AddressBar_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
            NavigateFromAddressBar(AddressBar.Text);
    }

    private void NavigateFromAddressBar(string input)
    {
        input = input.Trim();
        if (string.IsNullOrEmpty(input)) return;

        var page = CurrentPage;
        if (page == null) return;

        if (Uri.TryCreate(input, UriKind.Absolute, out var uri) &&
            (uri.Scheme == "http" || uri.Scheme == "https"))
        {
            page.Navigate(input);
        }
        else if (input.Contains(' ') || !input.Contains('.'))
        {
            page.Navigate(_engines[_settings.Engine] + Uri.EscapeDataString(input));
        }
        else
        {
            page.Navigate("https://" + input);
        }
    }

    // ---------- Закладки ----------
    private string GetCurrentBookmarkUrl(WebPage? page)
    {
        if (page == null) return "";
        var src = page.Source;
        if (string.IsNullOrWhiteSpace(src) || src.Equals("about:blank", StringComparison.OrdinalIgnoreCase))
            return "neonweb://home";
        return src;
    }

    private void UpdateBookmarkButtonState(WebPage? page)
    {
        try
        {
            var url = GetCurrentBookmarkUrl(page);
            var exists = !string.IsNullOrEmpty(url) && _bookmarks.Any(b => b.Url == url);
            BookmarkBtnIcon.Glyph = exists ? "\uE735" : "\uE734";
            ToolTipService.SetToolTip(BookmarkBtn, exists ? "Удалить из закладок" : "Добавить в закладки");
        }
        catch { }
    }

    private void BookmarkBtn_Click(object sender, RoutedEventArgs e)
        => ToggleCurrentBookmark();

    private void ToggleCurrentBookmark()
    {
        var page = CurrentPage;
        if (page == null) return;

        var url = GetCurrentBookmarkUrl(page);
        if (string.IsNullOrWhiteSpace(url)) return;

        if (!url.StartsWith("http://") && !url.StartsWith("https://") && url != "neonweb://home")
            return;

        var existing = _bookmarks.FirstOrDefault(b => b.Url == url);
        if (existing != null)
        {
            _bookmarks.Remove(existing);
            SaveBookmarks();
            UpdateBookmarkButtonState(page);
            DownloadBar.Severity = InfoBarSeverity.Informational;
            DownloadBar.Title = "Закладка удалена";
            DownloadBar.Message = existing.Title;
            DownloadBar.IsOpen = true;
            return;
        }

        var title = url == "neonweb://home"
            ? "Домашняя страница NeonWeb"
            : (string.IsNullOrWhiteSpace(page.CurrentTitle) ? url : page.CurrentTitle);

        _bookmarks.Insert(0, new BookmarkItem
        {
            Url = url,
            Title = title,
            Time = DateTime.Now
        });
        SaveBookmarks();
        UpdateBookmarkButtonState(page);

        DownloadBar.Severity = InfoBarSeverity.Success;
        DownloadBar.Title = "Закладка добавлена";
        DownloadBar.Message = title;
        DownloadBar.IsOpen = true;
    }

    private void OpenBookmarksPanel()
    {
        var panel = new StackPanel { Spacing = 10 };

        if (_bookmarks.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "Закладок пока нет. Нажмите ★ вверху окна или кнопку ниже.",
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap
            });
        }
        else
        {
            foreach (var b in _bookmarks.ToList())
            {
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel { Spacing = 2 };
                info.Children.Add(new TextBlock { Text = b.Title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                info.Children.Add(new TextBlock { Text = b.Url, FontSize = 11, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis });

                var openBtn = new Button { Content = "Открыть" };
                var bookmarkItem = b;
                openBtn.Click += (_, _) =>
                {
                    OverlayRoot.Visibility = Visibility.Collapsed;
                    var page = CurrentPage;
                    if (page == null) return;

                    if (bookmarkItem.Url == "neonweb://home")
                        NavigateToHome(page);
                    else
                        page.Navigate(bookmarkItem.Url);
                };

                var delBtn = new Button { Content = "✕" };
                delBtn.Click += (_, _) =>
                {
                    _bookmarks.Remove(bookmarkItem);
                    SaveBookmarks();
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        UpdateBookmarkButtonState(CurrentPage);
                        OpenBookmarksPanel();
                    });
                };

                Grid.SetColumn(info, 0);
                Grid.SetColumn(openBtn, 1);
                Grid.SetColumn(delBtn, 2);
                row.Children.Add(info);
                row.Children.Add(openBtn);
                row.Children.Add(delBtn);

                panel.Children.Add(Card(row));
            }
        }

        ShowOverlay("Закладки", "\uE734", panel,
            ("Добавить / убрать текущую", () =>
            {
                ToggleCurrentBookmark();
                DispatcherQueue.TryEnqueue(() => OpenBookmarksPanel());
            }),
            ("Закрыть", () => OverlayRoot.Visibility = Visibility.Collapsed));
    }

    // ---------- Меню "..." ----------
    private void MenuBtn_Click(object sender, RoutedEventArgs e)
    {
        var flyout = new MenuFlyout();

        var newTab = new MenuFlyoutItem { Text = "Новая вкладка", Icon = new FontIcon { Glyph = "\uE710" } };
        newTab.Click += (_, _) => CreateTab(goHome: true);
        flyout.Items.Add(newTab);

        var home = new MenuFlyoutItem { Text = "Домашняя страница", Icon = new FontIcon { Glyph = "\uE80F" } };
        home.Click += (_, _) => HomeBtn_Click(sender, e);
        flyout.Items.Add(home);

        flyout.Items.Add(new MenuFlyoutSeparator());

        var downloads = new MenuFlyoutItem { Text = "Загрузки", Icon = new FontIcon { Glyph = "\uE896" } };
        downloads.Click += (_, _) => OpenDownloadsPanel();
        flyout.Items.Add(downloads);

        var history = new MenuFlyoutItem { Text = "История", Icon = new FontIcon { Glyph = "\uE81C" } };
        history.Click += (_, _) => OpenHistoryPanel();
        flyout.Items.Add(history);

        var bookmarks = new MenuFlyoutItem { Text = "Закладки", Icon = new FontIcon { Glyph = "\uE734" } };
        bookmarks.Click += (_, _) => OpenBookmarksPanel();
        flyout.Items.Add(bookmarks);

        var addBookmark = new MenuFlyoutItem { Text = "Добавить / убрать закладку", Icon = new FontIcon { Glyph = "\uE735" } };
        addBookmark.Click += (_, _) => ToggleCurrentBookmark();
        flyout.Items.Add(addBookmark);

        var extensions = new MenuFlyoutItem { Text = "Расширения", Icon = new FontIcon { Glyph = "\uE74C" } };
        extensions.Click += (_, _) => OpenExtensionsPanel();
        flyout.Items.Add(extensions);

        flyout.Items.Add(new MenuFlyoutSeparator());

        var print = new MenuFlyoutItem { Text = "Печать...", Icon = new FontIcon { Glyph = "\uE749" } };
        print.Click += async (_, _) => { if (CurrentPage != null) await CurrentPage.PrintAsync(); };
        flyout.Items.Add(print);

        flyout.Items.Add(new MenuFlyoutSeparator());

        foreach (var kv in _engines)
        {
            var eng = new MenuFlyoutItem
            {
                Text = "Поиск: " + char.ToUpper(kv.Key[0]) + kv.Key[1..],
                Icon = new FontIcon { Glyph = kv.Key == _settings.Engine ? "\uE73E" : "\uE739" }
            };
            var key = kv.Key;
            eng.Click += (_, _) =>
            {
                _settings.Engine = key;
                SaveSettings();
            };
            flyout.Items.Add(eng);
        }

        flyout.Items.Add(new MenuFlyoutSeparator());

        var settings = new MenuFlyoutItem { Text = "Настройки", Icon = new FontIcon { Glyph = "\uE713" } };
        settings.Click += (_, _) => OpenSettingsPanel();
        flyout.Items.Add(settings);

        var dev = new MenuFlyoutItem { Text = "Инструменты разработчика", Icon = new FontIcon { Glyph = "\uE943" } };
        dev.Click += (_, _) => CurrentPage?.View.CoreWebView2?.OpenDevToolsWindow();
        flyout.Items.Add(dev);

        var about = new MenuFlyoutItem { Text = "О NeonWeb", Icon = new FontIcon { Glyph = "\uE946" } };
        about.Click += (_, _) => ShowAbout();
        flyout.Items.Add(about);

        flyout.ShowAt(MenuBtn);
    }

    // ---------- Оверлей ----------
    private void OverlayClose_Click(object sender, RoutedEventArgs e)
        => OverlayRoot.Visibility = Visibility.Collapsed;

    private void ShowOverlay(string title, string glyph, UIElement content, params (string Text, Action Action)[] footerButtons)
    {
        OverlayTitle.Text = title;
        OverlayIcon.Glyph = glyph;
        OverlayBody.Children.Clear();
        OverlayBody.Children.Add(content);

        OverlayFooter.Children.Clear();
        foreach (var fb in footerButtons)
        {
            var btn = new Button { Content = fb.Text };
            btn.Click += (_, _) => fb.Action();
            OverlayFooter.Children.Add(btn);
        }

        OverlayRoot.Visibility = Visibility.Visible;
    }

    private static Border Card(UIElement child) => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(12),
        Child = child
    };

    private static StackPanel Row(string title, string? subtitle, FrameworkElement control)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var texts = new StackPanel { Spacing = 2 };
        texts.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        if (!string.IsNullOrEmpty(subtitle))
            texts.Children.Add(new TextBlock { Text = subtitle, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });

        Grid.SetColumn(texts, 0);
        Grid.SetColumn(control, 1);
        grid.Children.Add(texts);
        grid.Children.Add(control);

        var sp = new StackPanel();
        sp.Children.Add(grid);
        return sp;
    }

    // ---------- Загрузки ----------
    private void OpenDownloadsPanel()
    {
        var panel = new StackPanel { Spacing = 10 };

        if (_downloads.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = "Пока нет загрузок. Файлы сохраняются в Downloads\\NeonWeb.", Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
        }
        else
        {
            foreach (var d in _downloads)
            {
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel { Spacing = 2 };
                info.Children.Add(new TextBlock { Text = d.FileName, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                info.Children.Add(new TextBlock { Text = $"{d.Time:dd.MM.yyyy HH:mm} · {d.Url}", FontSize = 11, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis });

                var openBtn = new Button { Content = "Открыть", IsEnabled = File.Exists(d.FilePath) };
                openBtn.Click += (_, _) =>
                {
                    if (File.Exists(d.FilePath))
                        Process.Start(new ProcessStartInfo(d.FilePath) { UseShellExecute = true });
                };

                var folderBtn = new Button { Content = "Папка" };
                folderBtn.Click += (_, _) =>
                {
                    var dir = Path.GetDirectoryName(d.FilePath);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        Process.Start("explorer.exe", dir);
                };

                Grid.SetColumn(info, 0);
                Grid.SetColumn(openBtn, 1);
                Grid.SetColumn(folderBtn, 2);
                row.Children.Add(info);
                row.Children.Add(openBtn);
                row.Children.Add(folderBtn);

                panel.Children.Add(Card(row));
            }
        }

        ShowOverlay("Загрузки", "\uE896", panel,
            ("Открыть папку", () =>
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "NeonWeb");
                Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", dir);
            }),
            ("Очистить список", () =>
            {
                _downloads.Clear();
                SaveDownloads();
                DispatcherQueue.TryEnqueue(() => OpenDownloadsPanel());
            }),
            ("Закрыть", () => OverlayRoot.Visibility = Visibility.Collapsed));
    }

    // ---------- История ----------
    private void OpenHistoryPanel()
    {
        var root = new StackPanel { Spacing = 10 };

        var searchBox = new TextBox { PlaceholderText = "Поиск по истории..." };
        var listPanel = new StackPanel { Spacing = 8 };
        root.Children.Add(searchBox);
        root.Children.Add(listPanel);

        void Render(string filter)
        {
            listPanel.Children.Clear();
            var items = _history
                .Where(h => string.IsNullOrWhiteSpace(filter) ||
                            h.Url.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                            h.Title.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .Take(150)
                .ToList();

            if (items.Count == 0)
            {
                listPanel.Children.Add(new TextBlock { Text = "Записей не найдено.", Opacity = 0.7 });
                return;
            }

            foreach (var h in items)
            {
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel { Spacing = 2 };
                info.Children.Add(new TextBlock { Text = h.Title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                info.Children.Add(new TextBlock { Text = $"{h.Time:dd.MM.yyyy HH:mm} · {h.Url}", FontSize = 11, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis });

                var openBtn = new Button { Content = "Открыть" };
                var historyItem = h;
                openBtn.Click += (_, _) =>
                {
                    OverlayRoot.Visibility = Visibility.Collapsed;
                    CurrentPage?.Navigate(historyItem.Url);
                };

                var delBtn = new Button { Content = "✕" };
                delBtn.Click += (_, _) =>
                {
                    _history.Remove(historyItem);
                    SaveHistory();
                    Render(searchBox.Text);
                };

                Grid.SetColumn(info, 0);
                Grid.SetColumn(openBtn, 1);
                Grid.SetColumn(delBtn, 2);
                row.Children.Add(info);
                row.Children.Add(openBtn);
                row.Children.Add(delBtn);

                listPanel.Children.Add(Card(row));
            }
        }

        searchBox.TextChanged += (_, _) => Render(searchBox.Text);
        Render("");

        ShowOverlay("История", "\uE81C", root,
            ("Очистить историю", () =>
            {
                _history.Clear();
                SaveHistory();
                Render(searchBox.Text);
            }),
            ("Закрыть", () => OverlayRoot.Visibility = Visibility.Collapsed));
    }

    // ---------- Расширения ----------
    private static async Task<object?> AwaitWinRtAsync(object? op)
    {
        if (op == null) return null;
        if (op is Task t)
        {
            await t.ConfigureAwait(false);
            return t.GetType().GetProperty("Result")?.GetValue(t);
        }

        var opType = op.GetType();
        var iasync = opType.GetInterfaces().FirstOrDefault(i =>
            i.IsGenericType && i.GetGenericTypeDefinition().FullName == "Windows.Foundation.IAsyncOperation`1");

        if (iasync != null)
        {
            var resultType = iasync.GetGenericArguments()[0];
            var asTaskGen = typeof(System.WindowsRuntimeSystemExtensions)
                .GetMethods()
                .FirstOrDefault(m => m.Name == "AsTask" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);
            if (asTaskGen != null)
            {
                var asTask = asTaskGen.MakeGenericMethod(resultType);
                var taskObj = (Task)asTask.Invoke(null, new[] { op })!;
                await taskObj.ConfigureAwait(false);
                return taskObj.GetType().GetProperty("Result")?.GetValue(taskObj);
            }
        }

        var asTaskAction = typeof(System.WindowsRuntimeSystemExtensions)
            .GetMethods()
            .FirstOrDefault(m => m.Name == "AsTask" && !m.IsGenericMethodDefinition && m.GetParameters().Length == 1);
        if (asTaskAction != null)
        {
            var taskObj = (Task)asTaskAction.Invoke(null, new[] { op })!;
            await taskObj.ConfigureAwait(false);
        }
        return null;
    }

    private static string ExtractCrxToFolder(string crxPath, string extractRoot)
    {
        var bytes = File.ReadAllBytes(crxPath);
        if (bytes.Length < 16)
            throw new Exception("Файл слишком мал для CRX");

        int zipOffset = -1;

        if (bytes[0] == 'C' && bytes[1] == 'r' && bytes[2] == '2' && bytes[3] == '4')
        {
            uint version = BitConverter.ToUInt32(bytes, 4);
            if (version == 3)
            {
                uint headerSize = BitConverter.ToUInt32(bytes, 8);
                zipOffset = 12 + (int)headerSize;
            }
            else if (version == 2)
            {
                uint pubKeyLen = BitConverter.ToUInt32(bytes, 8);
                uint sigLen = BitConverter.ToUInt32(bytes, 12);
                zipOffset = 16 + (int)pubKeyLen + (int)sigLen;
            }
        }

        if (zipOffset < 0 || zipOffset >= bytes.Length - 4)
        {
            for (int i = 0; i < Math.Min(bytes.Length - 4, 4096); i++)
            {
                if (bytes[i] == 0x50 && bytes[i + 1] == 0x4B && bytes[i + 2] == 0x03 && bytes[i + 3] == 0x04)
                {
                    zipOffset = i;
                    break;
                }
            }
        }

        if (zipOffset < 0 || zipOffset >= bytes.Length - 4)
            throw new Exception("Не найден ZIP внутри CRX");

        if (Directory.Exists(extractRoot))
            Directory.Delete(extractRoot, true);
        Directory.CreateDirectory(extractRoot);

        using var ms = new MemoryStream(bytes, zipOffset, bytes.Length - zipOffset);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);

        foreach (var entry in zip.Entries)
        {
            var full = Path.GetFullPath(Path.Combine(extractRoot, entry.FullName));
            if (!full.StartsWith(extractRoot, StringComparison.OrdinalIgnoreCase))
                continue;

            if (string.IsNullOrEmpty(entry.Name))
                Directory.CreateDirectory(full);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                entry.ExtractToFile(full, true);
            }
        }

        if (!File.Exists(Path.Combine(extractRoot, "manifest.json")))
            throw new Exception("Внутри CRX нет manifest.json");

        return extractRoot;
    }

    private async Task InstallCrxFileAsync(string crxPath, WebPage? page, StackPanel? statusPanel = null)
    {
        try
        {
            var folderName = Path.GetFileNameWithoutExtension(crxPath);
            var extractRoot = Path.Combine(_extensionsDir, folderName);
            ExtractCrxToFolder(crxPath, extractRoot);

            var core = page?.View.CoreWebView2 ?? CurrentPage?.View.CoreWebView2;
            if (core == null)
                throw new Exception("Нет активной вкладки WebView2");

            var ext = await core.Profile.AddBrowserExtensionAsync(extractRoot);
            try { await ext.EnableAsync(true); } catch { }
            try { core.Reload(); } catch { }

            var msg = $"Расширение установлено: {ext.Name} (ID: {ext.Id}). Вкладка перезагружена.";
            DownloadBar.Severity = InfoBarSeverity.Success;
            DownloadBar.Title = "Расширение установлено";
            DownloadBar.Message = ext.Name;
            DownloadBar.IsOpen = true;

            if (statusPanel != null)
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    statusPanel.Children.Add(new TextBlock { Text = msg, TextWrapping = TextWrapping.Wrap });
                });
            }
        }
        catch (Exception ex)
        {
            DownloadBar.Severity = InfoBarSeverity.Error;
            DownloadBar.Title = "Ошибка установки расширения";
            DownloadBar.Message = ex.Message;
            DownloadBar.IsOpen = true;

            if (statusPanel != null)
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    statusPanel.Children.Add(new TextBlock { Text = "Ошибка: " + ex.Message, TextWrapping = TextWrapping.Wrap });
                });
            }
        }
    }

    private async Task InstallExtensionFromInputAsync(string rawInput, StackPanel statusPanel)
    {
        try
        {
            var input = rawInput.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(input))
                throw new Exception("Вставьте ссылку Chrome Web Store, ID расширения или путь к .crx");

            if (File.Exists(input) && input.EndsWith(".crx", StringComparison.OrdinalIgnoreCase))
            {
                await InstallCrxFileAsync(input, CurrentPage, statusPanel);
                return;
            }

            if (Directory.Exists(input))
            {
                if (!File.Exists(Path.Combine(input, "manifest.json")))
                    throw new Exception("В папке нет manifest.json");

                var core = CurrentPage?.View.CoreWebView2 ?? throw new Exception("Нет активной вкладки");
                var ext = await core.Profile.AddBrowserExtensionAsync(input);
                try { await ext.EnableAsync(true); } catch { }
                try { core.Reload(); } catch { }

                statusPanel.Children.Add(new TextBlock { Text = $"Расширение установлено: {ext.Name}", TextWrapping = TextWrapping.Wrap });
                return;
            }

            var m = Regex.Match(input, @"([a-p]{32})", RegexOptions.IgnoreCase);
            if (!m.Success)
                throw new Exception("Не удалось найти 32-символьный ID расширения");

            var extId = m.Groups[1].Value.ToLowerInvariant();
            statusPanel.Children.Add(new TextBlock { Text = "Скачивание CRX из Chrome Web Store...", TextWrapping = TextWrapping.Wrap });

            var crxUrl = $"https://clients2.google.com/service/update2/crx?response=redirect&prodversion=126.0&acceptformat=crx2,crx3&x=id%3D{extId}%26uc";
            var bytes = await _http.GetByteArrayAsync(crxUrl);

            var crxPath = Path.Combine(_extensionsDir, $"{extId}.crx");
            await File.WriteAllBytesAsync(crxPath, bytes);

            await InstallCrxFileAsync(crxPath, CurrentPage, statusPanel);
        }
        catch (Exception ex)
        {
            statusPanel.Children.Add(new TextBlock { Text = "Ошибка: " + ex.Message, TextWrapping = TextWrapping.Wrap });
        }
    }

    private void OpenExtensionsPanel()
    {
        var panel = new StackPanel { Spacing = 10 };

        panel.Children.Add(new TextBlock
        {
            Text = "В Chrome Web Store нажмите «Установить» — браузер сам скачает .crx, распакует и подключит расширение. Либо вставьте ссылку/ID или путь к .crx ниже.",
            Opacity = 0.78,
            TextWrapping = TextWrapping.Wrap
        });

        var extPathBox = new TextBox
        {
            PlaceholderText = "Ссылка Chrome Web Store, ID расширения или путь к .crx"
        };
        var extStatus = new StackPanel { Spacing = 4 };
        var extInstallBtn = new Button { Content = "Установить расширение" };
        extInstallBtn.Click += async (_, _) => await InstallExtensionFromInputAsync(extPathBox.Text, extStatus);

        var extInstallBox = new StackPanel { Spacing = 8 };
        extInstallBox.Children.Add(extPathBox);
        extInstallBox.Children.Add(extInstallBtn);
        extInstallBox.Children.Add(extStatus);
        panel.Children.Add(Card(extInstallBox));

        var installedPanel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Card(installedPanel));

                async Task RefreshInstalledAsync()
        {
            installedPanel.Children.Clear();
            installedPanel.Children.Add(new TextBlock { Text = "Установленные расширения:", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });

            if (!Directory.Exists(_extensionsDir))
            {
                installedPanel.Children.Add(new TextBlock { Text = "Пока нет установленных расширений.", Opacity = 0.7 });
                return;
            }

            var dirs = Directory.GetDirectories(_extensionsDir)
                .Where(d => File.Exists(Path.Combine(d, "manifest.json")))
                .ToList();

            if (dirs.Count == 0)
            {
                installedPanel.Children.Add(new TextBlock { Text = "Пока нет установленных расширений.", Opacity = 0.7 });
                return;
            }

            foreach (var d in dirs)
            {
                var name = Path.GetFileName(d);
                string id = name;

                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel { Spacing = 2 };
                info.Children.Add(new TextBlock { Text = name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                info.Children.Add(new TextBlock { Text = $"Папка: {d}", FontSize = 11, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis });

                var delBtn = new Button { Content = "Удалить из папки" };
                delBtn.Click += (_, _) =>
                {
                    try { Directory.Delete(d, true); } catch { }
                    _ = RefreshInstalledAsync();
                };

                Grid.SetColumn(info, 0);
                Grid.SetColumn(delBtn, 1);
                row.Children.Add(info);
                row.Children.Add(delBtn);
                installedPanel.Children.Add(Card(row));
            }

            await Task.CompletedTask;
        }


        var refreshBtn = new Button { Content = "Обновить список установленных" };
        refreshBtn.Click += async (_, _) => await RefreshInstalledAsync();
        installedPanel.Children.Add(refreshBtn);

        _ = RefreshInstalledAsync();

        var adToggle = new ToggleSwitch { IsOn = _settings.BlockAds, OnContent = "Вкл", OffContent = "Выкл" };
        adToggle.Toggled += (_, _) =>
        {
            _settings.BlockAds = adToggle.IsOn;
            SaveSettings();
            ApplySettingsToAllPages();
        };
        panel.Children.Add(Card(Row("Neon AdBlock", "Встроенное скрытие рекламных баннеров", adToggle)));

        var darkToggle = new ToggleSwitch { IsOn = _settings.ForceDark, OnContent = "Вкл", OffContent = "Выкл" };
        darkToggle.Toggled += (_, _) =>
        {
            _settings.ForceDark = darkToggle.IsOn;
            SaveSettings();
            ApplySettingsToAllPages();
            CurrentPage?.ApplySiteEnhancementsAsync();
        };
        panel.Children.Add(Card(Row("Force Dark Mode", "Принудительная тёмная тема сайтов", darkToggle)));

        var jsToggle = new ToggleSwitch { IsOn = _settings.JavaScript, OnContent = "Вкл", OffContent = "Выкл" };
        jsToggle.Toggled += (_, _) =>
        {
            _settings.JavaScript = jsToggle.IsOn;
            SaveSettings();
            ApplySettingsToAllPages();
        };
        panel.Children.Add(Card(Row("JavaScript", "Разрешить выполнение скриптов", jsToggle)));

        ShowOverlay("Расширения", "\uE74C", panel,
            ("Готово", () => OverlayRoot.Visibility = Visibility.Collapsed));
    }

    // ---------- Настройки ----------
    private void OpenSettingsPanel()
    {
        var panel = new StackPanel { Spacing = 10 };

        var engineBox = new ComboBox { Width = 180 };
        engineBox.Items.Add("Google");
        engineBox.Items.Add("Яндекс");
        engineBox.Items.Add("DuckDuckGo");
        engineBox.SelectedIndex = _settings.Engine switch
        {
            "yandex" => 1,
            "duckduckgo" => 2,
            _ => 0
        };
        engineBox.SelectionChanged += (_, _) =>
        {
            _settings.Engine = engineBox.SelectedIndex switch
            {
                1 => "yandex",
                2 => "duckduckgo",
                _ => "google"
            };
            SaveSettings();
        };
        panel.Children.Add(Card(Row("Поисковая система", "Используется в адресной строке и на встроенной главной", engineBox)));

        var homeBox = new TextBox
        {
            Text = _settings.Homepage,
            PlaceholderText = "Пусто = встроенная страница NeonWeb (или вставьте URL)",
            Width = 360
        };
        homeBox.TextChanged += (_, _) =>
        {
            _settings.Homepage = homeBox.Text.Trim();
            SaveSettings();
        };

        var homeQuick = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 6, 0, 0) };
        var builtinBtn = new Button { Content = "Встроенная NeonWeb" };
        builtinBtn.Click += (_, _) =>
        {
            _settings.Homepage = "";
            homeBox.Text = "";
            SaveSettings();
        };
        var googleHomeBtn = new Button { Content = "Google" };
        googleHomeBtn.Click += (_, _) =>
        {
            _settings.Homepage = "https://www.google.com/";
            homeBox.Text = _settings.Homepage;
            SaveSettings();
        };
        var yandexHomeBtn = new Button { Content = "Яндекс" };
        yandexHomeBtn.Click += (_, _) =>
        {
            _settings.Homepage = "https://ya.ru/";
            homeBox.Text = _settings.Homepage;
            SaveSettings();
        };
        homeQuick.Children.Add(builtinBtn);
        homeQuick.Children.Add(googleHomeBtn);
        homeQuick.Children.Add(yandexHomeBtn);

        var homeStack = new StackPanel { Spacing = 4 };
        homeStack.Children.Add(homeBox);
        homeStack.Children.Add(homeQuick);
        panel.Children.Add(Card(Row("Домашняя страница", "Кнопка «Домой» и новые вкладки", homeStack)));

        var zoomBox = new ComboBox { Width = 180 };
        double[] zoomValues = { 0.8, 0.9, 1.0, 1.1, 1.25, 1.5 };
        foreach (var z in zoomValues) zoomBox.Items.Add($"{(int)(z * 100)}%");
        var currentZoomIdx = Array.IndexOf(zoomValues, _settings.Zoom);
        zoomBox.SelectedIndex = currentZoomIdx >= 0 ? currentZoomIdx : 2;
        zoomBox.SelectionChanged += (_, _) =>
        {
            if (zoomBox.SelectedIndex >= 0 && zoomBox.SelectedIndex < zoomValues.Length)
            {
                _settings.Zoom = zoomValues[zoomBox.SelectedIndex];
                SaveSettings();
                ApplySettingsToAllPages();
            }
        };
        panel.Children.Add(Card(Row("Масштаб страниц", "Применяется ко всем вкладкам", zoomBox)));

        var ads = new ToggleSwitch { IsOn = _settings.BlockAds, OnContent = "Вкл", OffContent = "Выкл" };
        ads.Toggled += (_, _) => { _settings.BlockAds = ads.IsOn; SaveSettings(); ApplySettingsToAllPages(); };
        panel.Children.Add(Card(Row("Блокировать рекламу", "Скрывать баннеры и трекеры", ads)));

        var dark = new ToggleSwitch { IsOn = _settings.ForceDark, OnContent = "Вкл", OffContent = "Выкл" };
        dark.Toggled += (_, _) => { _settings.ForceDark = dark.IsOn; SaveSettings(); ApplySettingsToAllPages(); };
        panel.Children.Add(Card(Row("Тёмная тема сайтов", "Инверсия цветов светлых сайтов", dark)));

        var ctx = new ToggleSwitch { IsOn = _settings.ContextMenu, OnContent = "Вкл", OffContent = "Выкл" };
        ctx.Toggled += (_, _) => { _settings.ContextMenu = ctx.IsOn; SaveSettings(); ApplySettingsToAllPages(); };
        panel.Children.Add(Card(Row("Контекстное меню", "ПКМ на странице", ctx)));

        var devs = new ToggleSwitch { IsOn = _settings.DevTools, OnContent = "Вкл", OffContent = "Выкл" };
        devs.Toggled += (_, _) => { _settings.DevTools = devs.IsOn; SaveSettings(); ApplySettingsToAllPages(); };
        panel.Children.Add(Card(Row("Инструменты разработчика", "Разрешить DevTools", devs)));

        var clearPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var clearCacheBtn = new Button { Content = "Очистить кэш и cookies" };
        clearCacheBtn.Click += async (_, _) =>
        {
            try
            {
                var core = CurrentPage?.View.CoreWebView2;
                if (core != null)
                    await core.Profile.ClearBrowsingDataAsync();

                DownloadBar.Severity = InfoBarSeverity.Success;
                DownloadBar.Title = "Готово";
                DownloadBar.Message = "Кэш и cookies очищены";
                DownloadBar.IsOpen = true;
            }
            catch { }
        };

        var clearHistBtn = new Button { Content = "Очистить историю" };
        clearHistBtn.Click += (_, _) =>
        {
            _history.Clear();
            SaveHistory();
            DownloadBar.Severity = InfoBarSeverity.Success;
            DownloadBar.Title = "История очищена";
            DownloadBar.Message = "";
            DownloadBar.IsOpen = true;
        };

        clearPanel.Children.Add(clearCacheBtn);
        clearPanel.Children.Add(clearHistBtn);
        panel.Children.Add(Card(clearPanel));

        ShowOverlay("Настройки", "\uE713", panel,
            ("Готово", () => OverlayRoot.Visibility = Visibility.Collapsed));
    }

    private async void ShowAbout()
    {
        var dlg = new ContentDialog
        {
            Title = "NeonWeb 1.0",
            Content = "Браузер на базе Chromium (WebView2)\nFluent Design · Mica · Вкладки · История · Закладки · Загрузки · Расширения (CRX3) · Печать",
            CloseButtonText = "OK",
            XamlRoot = Content.XamlRoot
        };
        await dlg.ShowAsync();
    }
}

