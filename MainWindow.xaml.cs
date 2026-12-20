using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;
using Windows.UI;

namespace NeonWeb;

public sealed partial class MainWindow : Window
{
    private readonly Dictionary<string, string> _engines = new()
    {
        ["google"]     = "https://www.google.com/search?q=",
        ["yandex"]     = "https://yandex.ru/search/?text=",
        ["duckduckgo"] = "https://duckduckgo.com/?q="
    };

    private string _currentEngine = "google";
    private readonly string _settingsPath;
    private readonly string _homepagePath;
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

        _settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NeonWeb", "settings.json");

        _homepagePath = Path.Combine(
            AppContext.BaseDirectory, "Assets", "homepage.html");

        LoadSettings();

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

            foreach (var el in new FrameworkElement[] { BackBtn, ForwardBtn, RefreshBtn, HomeBtn, AddressBar, MenuBtn })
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

    private void LoadSettings()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(_settingsPath));
                if (doc.RootElement.TryGetProperty("engine", out var e) &&
                    e.GetString() is { } val && _engines.ContainsKey(val))
                {
                    _currentEngine = val;
                }
            }
        }
        catch { }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
            File.WriteAllText(_settingsPath,
                JsonSerializer.Serialize(new { engine = _currentEngine }));
        }
        catch { }
    }

    private string BuildHomepage()
    {
        try
        {
            if (!File.Exists(_homepagePath))
                return FallbackHomepage();

            var html = File.ReadAllText(_homepagePath);
            return html.Replace("let currentEngine = 'google';",
                                $"let currentEngine = '{_currentEngine}';");
        }
        catch
        {
            return FallbackHomepage();
        }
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
                    _currentEngine = engine;
                    SaveSettings();
                }
            };

            page.SourceChanged += s =>
            {
                if (ReferenceEquals(page, CurrentPage))
                    AddressBar.Text = s;
            };

            page.DocumentTitleChanged += t =>
            {
                var item = TabView.TabItems.OfType<TabViewItem>()
                    .FirstOrDefault(i => ReferenceEquals(i.Content, page));
                if (item != null)
                    item.Header = string.IsNullOrWhiteSpace(t) ? "Новая вкладка" : t;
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

            if (!string.IsNullOrEmpty(url))
                await page.InitAsync(url: url);
            else
                await page.InitAsync(html: BuildHomepage());
        }
        catch { }
    }

    private void TabView_AddTabButtonClick(TabView sender, object args)
        => CreateTab(goHome: true);

    private void TabView_TabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (args.Tab is TabViewItem item)
            sender.TabItems.Remove(item);

        if (sender.TabItems.Count == 0)
            Close();
    }

    private void BackBtn_Click(object sender, RoutedEventArgs e) => CurrentPage?.GoBack();
    private void ForwardBtn_Click(object sender, RoutedEventArgs e) => CurrentPage?.GoForward();
    private void RefreshBtn_Click(object sender, RoutedEventArgs e) => CurrentPage?.Reload();

    private void HomeBtn_Click(object sender, RoutedEventArgs e)
    {
        var page = CurrentPage;
        if (page == null) return;
        AddressBar.Text = "";
        page.NavigateHtml(BuildHomepage());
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
            page.Navigate(_engines[_currentEngine] + Uri.EscapeDataString(input));
        }
        else
        {
            page.Navigate("https://" + input);
        }
    }

    private void MenuBtn_Click(object sender, RoutedEventArgs e)
    {
        var flyout = new MenuFlyout();

        var home = new MenuFlyoutItem { Text = "Домашняя страница" };
        home.Click += (_, _) => CurrentPage?.NavigateHtml(BuildHomepage());
        flyout.Items.Add(home);

        flyout.Items.Add(new MenuFlyoutSeparator());

        foreach (var kv in _engines)
        {
            var eng = new MenuFlyoutItem
            {
                Text = "Поиск: " + char.ToUpper(kv.Key[0]) + kv.Key[1..],
                Icon = new FontIcon
                {
                    Glyph = kv.Key == _currentEngine ? "\uE73E" : "\uE739"
                }
            };
            var key = kv.Key;
            eng.Click += (_, _) =>
            {
                _currentEngine = key;
                SaveSettings();
            };
            flyout.Items.Add(eng);
        }

        flyout.Items.Add(new MenuFlyoutSeparator());

        var dev = new MenuFlyoutItem { Text = "Инструменты разработчика" };
        dev.Click += (_, _) => CurrentPage?.View.CoreWebView2?.OpenDevToolsWindow();
        flyout.Items.Add(dev);

        var about = new MenuFlyoutItem { Text = "О NeonWeb" };
        about.Click += async (_, _) =>
        {
            var dlg = new ContentDialog
            {
                Title = "NeonWeb 1.0",
                Content = "Браузер на базе Chromium (WebView2)\nFluent Design · Mica",
                CloseButtonText = "OK",
                XamlRoot = Content.XamlRoot
            };
            await dlg.ShowAsync();
        };
        flyout.Items.Add(about);

        flyout.ShowAt(MenuBtn);
    }
}
