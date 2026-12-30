using System;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Wpf;

namespace MemTest;

public partial class MainWindow : Window
{
    WebView2? web;
    SafeView? view;

    public MainWindow()
    {
        InitializeComponent();
        List.ItemsSource = Bench.LoadList();
        Loaded += async (_, _) => await Bench.Loop(Run, () => Application.Current.Shutdown());
    }

    async Task Open(int n)
    {
        if (web == null)
        {
            web = new WebView2();
            Pane.Child = web;
            await web.EnsureCoreWebView2Async(await SafeView.Env());
            view = new SafeView(web.CoreWebView2);
        }
        List.SelectedIndex = n * 7;
        List.ScrollIntoView(List.SelectedItem);
        await view!.Show(Bench.Mail(n));
    }

    void Release()
    {
        view?.Detach();
        view = null;
        Pane.Child = null;
        web?.Dispose();
        web = null;
        Bench.Collect();
    }

    async Task<string> Run(string verb, int a, int b)
    {
        switch (verb)
        {
            case "open": await Open(a); break;
            case "burst": for (int i = a; i < a + b; i++) await Open(i % 100); break;
            case "paced": await Bench.Paced(Open, a, b); break;
            case "min": if (view != null) view.Low = true; WindowState = WindowState.Minimized; break;
            case "hidekeep":
                Hide();
                if (view != null) { web!.Visibility = Visibility.Hidden; return "suspended=" + await view.Suspend(); }
                break;
            case "tray": Hide(); Release(); break;
            case "show":
                if (web != null) { web.Visibility = Visibility.Visible; view!.Resume(); view.Low = false; }
                Show(); WindowState = WindowState.Normal; break;
            default: return "ERROR unknown";
        }
        return "ok blocked=" + SafeView.Blocked;
    }
}

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Bench.Init(args);
        new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }.Run(new MainWindow());
    }
}
