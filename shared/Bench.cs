using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace MemTest;

public sealed record Row(string From, string Subject, string Date);

/// Polls cmd.txt ("seq verb arg...") and answers in ack.txt ("seq info").
public static class Bench
{
    public static string Dir = "";
    public static void Init(string[] args) => Dir = args.Length > 0 ? args[0] : AppContext.BaseDirectory;
    public static List<Row> LoadList() =>
        File.ReadLines(Path.Combine(Dir, "list.tsv")).Select(l => l.Split('\t')).Select(p => new Row(p[0], p[1], p[2])).ToList();
    public static byte[] Mail(int n) => File.ReadAllBytes(Path.Combine(Dir, "mail", $"{n:000}.html"));

    /// Things worth knowing about afterwards. No paths or names go in here.
    public static void Note(string t) => File.AppendAllText(Path.Combine(Dir, "events.txt"), $"{DateTime.Now:HH:mm:ss.fff} {t.ReplaceLineEndings(" ")}\n");
    public static string Describe(Exception ex) =>
        $"{ex.GetType().Name} 0x{ex.HResult:X8} {ex.Message} / inner {ex.InnerException?.GetType().Name} 0x{ex.InnerException?.HResult:X8} / at "
        + string.Join(" < ", (ex.StackTrace ?? "").Split('\n').Take(5).Select(l => l.Trim().Split('(')[0].Replace("at ", "")));

    /// Runs forever on the UI thread.
    public static async Task Loop(Func<string, int, int, Task<string>> run, Action quit)
    {
        string cmdFile = Path.Combine(Dir, "cmd.txt"), ackFile = Path.Combine(Dir, "ack.txt"), last = "";
        File.WriteAllText(ackFile, "0 ready");
        while (true)
        {
            await Task.Delay(100);
            string c;
            try { c = File.ReadAllText(cmdFile).Trim(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            var p = c.Split(' ');
            if (p.Length < 2 || p[0] == last) continue;
            last = p[0];
            string info;
            try
            {
                info = p[1] == "quit" ? "ok" : await run(p[1], p.Length > 2 ? int.Parse(p[2]) : 0, p.Length > 3 ? int.Parse(p[3]) : 0);
            }
            catch (Exception ex) { info = "ERROR " + ex.GetType().Name + " " + ex.Message.ReplaceLineEndings(" "); }
            File.WriteAllText(ackFile + ".tmp", $"{last} {info}");
            // The script may be reading the old answer at this very moment, so try again rather than fail.
            for (int t = 0; ; t++)
            {
                try { File.Move(ackFile + ".tmp", ackFile, true); break; }
                catch (Exception e) when (t < 100 && (e is IOException || e is UnauthorizedAccessException)) { await Task.Delay(20); }
            }
            if (p[1] == "quit") { quit(); return; }
        }
    }

    /// At most five emails a second, like someone clicking down a list.
    public static async Task Paced(Func<int, Task> open, int a, int b)
    {
        for (int i = a; i < a + b; i++) await Task.WhenAll(open(i % 100), Task.Delay(200));
    }

    public static void Collect()
    {
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
    }
}

/// The locked-down email view, the same for both .NET apps.
public sealed class SafeView
{
    readonly CoreWebView2 core;
    TaskCompletionSource<bool>? pending;
    byte[] body = [];
    // One fixed address, answered from memory: pages do not pile up in the history the way NavigateToString pages do.
    const string Page = "https://mail.invalid/";
    const string Policy = "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nContent-Security-Policy: default-src 'none'; img-src data:; style-src 'unsafe-inline'; sandbox";
    bool ours;
    public static int Blocked;

    public static Task<CoreWebView2Environment> Env() =>
        CoreWebView2Environment.CreateAsync(null, Path.Combine(Bench.Dir, "webview"), new CoreWebView2EnvironmentOptions());

    public SafeView(CoreWebView2 c)
    {
        core = c;
        var s = c.Settings;
        s.IsScriptEnabled = false;
        s.AreHostObjectsAllowed = false;
        s.IsWebMessageEnabled = false;
        s.AreDevToolsEnabled = false;
        s.AreDefaultContextMenusEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsStatusBarEnabled = false;
        c.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        c.WebResourceRequested += OnRequest;
        c.NavigationStarting += OnStarting;
        c.NavigationCompleted += OnCompleted;
        c.NewWindowRequested += OnNewWindow;
    }

    void OnRequest(object? o, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (e.Request.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return;
        if (e.Request.Uri == Page && e.ResourceContext == CoreWebView2WebResourceContext.Document)
        {
            e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(body), 200, "OK", Policy);
            return;
        }
        Blocked++;
        e.Response = core.Environment.CreateWebResourceResponse(null, 403, "Blocked", "");
    }
    void OnStarting(object? o, CoreWebView2NavigationStartingEventArgs e) { if (!ours) e.Cancel = true; ours = false; }
    void OnCompleted(object? o, CoreWebView2NavigationCompletedEventArgs e) => pending?.TrySetResult(e.IsSuccess);
    void OnNewWindow(object? o, CoreWebView2NewWindowRequestedEventArgs e) => e.Handled = true;

    public async Task Show(byte[] html)
    {
        pending = new TaskCompletionSource<bool>();
        ours = true;
        body = html;
        core.Navigate(Page);
        if (!await pending.Task.WaitAsync(TimeSpan.FromSeconds(20))) throw new InvalidOperationException("email did not load");
    }
    public bool Low { set => core.MemoryUsageTargetLevel = value ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal; }
    public Task<bool> Suspend() => core.TrySuspendAsync();
    public void Resume() => core.Resume();

    public void Detach()
    {
        core.WebResourceRequested -= OnRequest;
        core.NavigationStarting -= OnStarting;
        core.NavigationCompleted -= OnCompleted;
        core.NewWindowRequested -= OnNewWindow;
    }
}
