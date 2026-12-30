using System;
using System.Drawing;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Themes.Fluent;
using Avalonia.Controls.ApplicationLifetimes;
using Microsoft.Web.WebView2.Core;

namespace MemTest;

/// Hosts the plain WebView2 controller in a native child window.
public sealed class WebHost : NativeControlHost
{
    readonly TaskCompletionSource<IntPtr> handle = new();
    public CoreWebView2Controller? Controller;

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var h = base.CreateNativeControlCore(parent);
        handle.TrySetResult(h.Handle);
        return h;
    }
    public async Task<SafeView> Start()
    {
        var hwnd = await handle.Task;
        Controller = await (await SafeView.Env()).CreateCoreWebView2ControllerAsync(hwnd);
        Fit();
        SizeChanged += (_, _) => Fit();
        return new SafeView(Controller.CoreWebView2);
    }
    void Fit()
    {
        double k = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        if (Controller != null) Controller.Bounds = new Rectangle(0, 0, (int)(Bounds.Width * k), (int)(Bounds.Height * k));
    }
}

public partial class MainWindow : Window
{
    WebHost? web;
    SafeView? view;

    public MainWindow()
    {
        AvaloniaXamlLoader.Load(this);
        List = this.FindControl<ListBox>("List")!;
        Pane = this.FindControl<Border>("Pane")!;
        List.ItemsSource = Bench.LoadList();
    }

    public async Task Open(int n)
    {
        if (web == null)
        {
            web = new WebHost();
            Pane.Child = web;
            view = await web.Start();
        }
        List.SelectedIndex = n * 7;
        List.ScrollIntoView(n * 7);
        await view!.Show(Bench.Mail(n));
    }

    void Release()
    {
        view?.Detach();
        view = null;
        web?.Controller?.Close();
        Pane.Child = null;
        web = null;
        Bench.Collect();
    }

    public async Task<string> Run(string verb, int a, int b)
    {
        switch (verb)
        {
            case "open": await Open(a); break;
            case "burst": for (int i = a; i < a + b; i++) await Open(i % 100); break;
            case "paced": await Bench.Paced(Open, a, b); break;
            case "min": if (view != null) view.Low = true; WindowState = WindowState.Minimized; break;
            case "hidekeep":
                Hide();
                if (view != null) { web!.Controller!.IsVisible = false; return "suspended=" + await view.Suspend(); }
                break;
            case "tray": Hide(); Release(); break;
            case "show":
                if (web != null) { web.Controller!.IsVisible = true; view!.Resume(); view.Low = false; }
                Show(); WindowState = WindowState.Normal; break;
            default: return "ERROR unknown";
        }
        return "ok blocked=" + SafeView.Blocked;
    }
}

public sealed class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        var life = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        life.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var w = new MainWindow();
        life.MainWindow = w;
        bool started = false;
        w.Opened += async (_, _) => { if (started) return; started = true; await Bench.Loop(w.Run, () => life.Shutdown()); };
        base.OnFrameworkInitializationCompleted();
    }
}

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Bench.Init(args);
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }
}
