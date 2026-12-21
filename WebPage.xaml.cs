using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace NeonWeb;

public sealed partial class WebPage : UserControl
{
    public WebView2 View => WebView;

    public event Action<string>? SourceChanged;
    public event Action<string>? DocumentTitleChanged;
    public event Action<string>? EngineSelected;
    public event Action<string, string>? NavigationCompleted;
    public event Action<string, string>? DownloadStarted;
    public event Action<string, bool, string>? DownloadFinished;

    private static bool _extensionsBootstrapped;
    private bool _coreReady;
    private string? _pendingUrl;
    private string? _pendingHtml;

    public bool AdBlockEnabled { get; set; } = true;
    public bool ForceDarkEnabled { get; set; } = false;

    public WebPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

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

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_coreReady) return;
        _coreReady = true;

        try
        {
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NeonWeb", "WebView2");
            Directory.CreateDirectory(userDataFolder);

            var options = new CoreWebView2EnvironmentOptions
            {
                AreBrowserExtensionsEnabled = true
            };

            var env = await CoreWebView2Environment.CreateWithOptionsAsync(null, userDataFolder, options);
            await WebView.EnsureCoreWebView2Async(env);

            var core = WebView.CoreWebView2;
            if (core == null)
            {
                ErrorText.Text = "WebView2 не инициализирован (CoreWebView2 == null).";
                ErrorText.Visibility = Visibility.Visible;
                return;
            }

            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.IsZoomControlEnabled = true;
            core.Settings.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36";

            if (!_extensionsBootstrapped)
            {
                _extensionsBootstrapped = true;
                try
                {
                    var extRoot = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "NeonWeb", "Extensions");
                    if (Directory.Exists(extRoot))
                    {
                        foreach (var dir in Directory.GetDirectories(extRoot))
                        {
                            try
                            {
                                if (!File.Exists(Path.Combine(dir, "manifest.json"))) continue;
                                await core.Profile.AddBrowserExtensionAsync(dir);
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }

            core.SourceChanged += (_, _) =>
                SourceChanged?.Invoke(core.Source ?? "");

            core.DocumentTitleChanged += (_, _) =>
                DocumentTitleChanged?.Invoke(core.DocumentTitle ?? "");

            core.NavigationCompleted += async (_, _) =>
            {
                await ApplySiteEnhancementsAsync();
                NavigationCompleted?.Invoke(core.Source ?? "", core.DocumentTitle ?? "");
            };

            core.DownloadStarting += (_, args) =>
            {
                try
                {
                    var downloadsDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        "Downloads", "NeonWeb");
                    Directory.CreateDirectory(downloadsDir);

                    var op = args.DownloadOperation;
                    var url = op.Uri;

                    var fileName = Path.GetFileName(args.ResultFilePath);
                    if (string.IsNullOrWhiteSpace(fileName))
                        fileName = "file_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");

                    if ((url.Contains("crx", StringComparison.OrdinalIgnoreCase) ||
                         url.Contains("chromewebstore", StringComparison.OrdinalIgnoreCase) ||
                         fileName.EndsWith(".crx", StringComparison.OrdinalIgnoreCase)) &&
                        !fileName.EndsWith(".crx", StringComparison.OrdinalIgnoreCase))
                    {
                        fileName += ".crx";
                    }

                    var target = Path.Combine(downloadsDir, fileName);
                    var name = Path.GetFileNameWithoutExtension(target);
                    var ext = Path.GetExtension(target);
                    var counter = 1;
                    while (File.Exists(target))
                        target = Path.Combine(downloadsDir, $"{name} ({counter++}){ext}");

                    args.ResultFilePath = target;
                    args.Handled = true;

                    DownloadStarted?.Invoke(target, url);

                    op.StateChanged += (_, _) =>
                    {
                        try
                        {
                            if (op.State == CoreWebView2DownloadState.Completed)
                                DownloadFinished?.Invoke(target, true, "Загрузка завершена");
                            else if (op.State == CoreWebView2DownloadState.Interrupted)
                                DownloadFinished?.Invoke(target, false, "Загрузка прервана");
                        }
                        catch { }
                    };
                }
                catch { }
            };

            core.WebMessageReceived += (_, args) =>
            {
                try
                {
                    using var doc = JsonDocument.Parse(args.WebMessageAsJson);
                    if (doc.RootElement.TryGetProperty("type", out var t) &&
                        t.GetString() == "saveEngine" &&
                        doc.RootElement.TryGetProperty("engine", out var e))
                    {
                        EngineSelected?.Invoke(e.GetString() ?? "google");
                    }
                }
                catch { }
            };

            if (_pendingHtml != null)
            {
                var html = _pendingHtml;
                _pendingHtml = null;
                WebView.NavigateToString(html);
            }
            else if (!string.IsNullOrEmpty(_pendingUrl))
            {
                var url = _pendingUrl;
                _pendingUrl = null;
                core.Navigate(url);
            }
        }
        catch (Exception ex)
        {
            ErrorText.Text = "Не удалось запустить WebView2:\n" + ex.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    public async Task ApplySiteEnhancementsAsync()
    {
        if (WebView.CoreWebView2 == null) return;

        try
        {
            if (AdBlockEnabled)
            {
                await WebView.CoreWebView2.ExecuteScriptAsync("""
                (function(){
                  if (window.__neonAdBlocked) return;
                  window.__neonAdBlocked = true;
                  const s = document.createElement('style');
                  s.textContent = '[id*="ad-"], [class*="ad-banner"], [class*="adsbygoogle"], iframe[src*="doubleclick"], iframe[src*="googlesyndication"], [id*="google_ads"], [class*="sponsored"] { display: none !important; }';
                  document.documentElement.appendChild(s);
                })();
                """);
            }

            if (ForceDarkEnabled)
            {
                await WebView.CoreWebView2.ExecuteScriptAsync("""
                (function(){
                  if (window.__neonForceDark) return;
                  window.__neonForceDark = true;
                  const s = document.createElement('style');
                  s.textContent = 'html{filter:invert(1) hue-rotate(180deg)!important;background:#111!important} img,video,picture,canvas,svg,[style*="background-image"]{filter:invert(1) hue-rotate(180deg)!important}';
                  document.documentElement.appendChild(s);
                })();
                """);
            }
        }
        catch { }
    }

    public Task InitAsync(string? url = null, string? html = null)
    {
        if (html != null)
            NavigateHtml(html);
        else if (!string.IsNullOrEmpty(url))
            Navigate(url);
        return Task.CompletedTask;
    }

    public void Navigate(string url)
    {
        if (WebView.CoreWebView2 != null)
            WebView.CoreWebView2.Navigate(url);
        else
            _pendingUrl = url;
    }

    public void NavigateHtml(string html)
    {
        if (WebView.CoreWebView2 != null)
            WebView.NavigateToString(html);
        else
            _pendingHtml = html;
    }

    public async Task PrintAsync()
    {
        if (WebView.CoreWebView2 != null)
            await WebView.CoreWebView2.ExecuteScriptAsync("window.print();");
    }

    public double ZoomFactor
    {
        get => 1.0;
        set
        {
            try
            {
                var v = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                _ = WebView.CoreWebView2?.ExecuteScriptAsync($"document.documentElement.style.zoom='{v}';");
            }
            catch { }
        }
    }

    public bool CanGoBack => WebView.CoreWebView2?.CanGoBack ?? false;
    public bool CanGoForward => WebView.CoreWebView2?.CanGoForward ?? false;
    public void GoBack()    { if (CanGoBack) WebView.CoreWebView2!.GoBack(); }
    public void GoForward() { if (CanGoForward) WebView.CoreWebView2!.GoForward(); }
    public void Reload()    => WebView.CoreWebView2?.Reload();
    public string Source => WebView.CoreWebView2?.Source ?? "";
    public string CurrentTitle => WebView.CoreWebView2?.DocumentTitle ?? "";
}

