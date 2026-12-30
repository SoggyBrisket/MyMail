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
        Loaded += async (_, _) => await Bench.Loop(Run, () => { quitting = true; Application.Current.Shutdown(); });
        Closing += (_, e) => { if (!quitting) { e.Cancel = true; Bench.Note("someone tried to close the window"); } };
    }

    bool quitting;
    bool sabotage;
    int retries;

    // A real app needs this too: the browser part is a separate program and can stop at any time.
    async Task Open(int n)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { await TryOpen(n); return; }
            catch (Exception ex)
            {
                Bench.Note($"open {n} attempt {attempt} failed in step '{step}' after {clock.ElapsedMilliseconds} ms: {Bench.Describe(ex)}");
                if (attempt == 4) throw;
                retries++;
                try { Release(); } catch (Exception ex2) { Bench.Note("cleanup: " + Bench.Describe(ex2)); view = null; web = null; Pane.Child = null; }
                await Task.Delay(500 * attempt);
            }
        }
    }

    string step = "";
    readonly System.Diagnostics.Stopwatch clock = new();

    async Task TryOpen(int n)
    {
        clock.Restart();
        if (web == null)
        {
            step = "environment";
            var env = await SafeView.Env();
            env.BrowserProcessExited += (_, e) => Bench.Note($"browser process ended: {e.BrowserProcessExitKind}");
            web = new WebView2();
            Pane.Child = web;
            step = "start view";
            await web.EnsureCoreWebView2Async(env);
            web.CoreWebView2.ProcessFailed += (_, e) => Bench.Note($"process failed: {e.ProcessFailedKind} {e.Reason} exit {e.ExitCode}");
            if (sabotage)
            {
                sabotage = false;
                using var p = System.Diagnostics.Process.GetProcessById((int)web.CoreWebView2.BrowserProcessId);
                p.Kill();
                p.WaitForExit();
            }
            step = "lock down";
            view = new SafeView(web.CoreWebView2);
        }
        step = "show email";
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
            case "sabotage": Release(); sabotage = true; break;
            default: return "ERROR unknown";
        }
        return $"ok retries={retries}";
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
