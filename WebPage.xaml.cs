using System;
using System.IO;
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

    private bool _coreReady;
    private string? _pendingUrl;
    private string? _pendingHtml;

    public WebPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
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

            // WinRT-версия WebView2: используем CreateWithOptionsAsync
            var env = await CoreWebView2Environment.CreateWithOptionsAsync(
                null, userDataFolder, null);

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

            core.SourceChanged += (_, _) =>
                SourceChanged?.Invoke(core.Source ?? "");

            core.DocumentTitleChanged += (_, _) =>
                DocumentTitleChanged?.Invoke(core.DocumentTitle ?? "");

            core.WebMessageReceived += (_, args) =>
            {
                try
                {
                    using var doc = JsonDocument.Parse(args.WebMessageAsJson);
                    if (doc.RootElement.TryGetProperty("type", out var t) &&
                        t.GetString() == "saveEngine")
                    {
                        var eng = doc.RootElement.GetProperty("engine").GetString() ?? "google";
                        EngineSelected?.Invoke(eng);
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

    public bool CanGoBack => WebView.CoreWebView2?.CanGoBack ?? false;
    public bool CanGoForward => WebView.CoreWebView2?.CanGoForward ?? false;
    public void GoBack()    { if (CanGoBack) WebView.CoreWebView2!.GoBack(); }
    public void GoForward() { if (CanGoForward) WebView.CoreWebView2!.GoForward(); }
    public void Reload()    => WebView.CoreWebView2?.Reload();
    public string Source => WebView.CoreWebView2?.Source ?? "";
}