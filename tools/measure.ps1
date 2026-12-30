# Runs one test app through every state and records the memory of the app plus all its child processes.
param([string]$Exe, [string]$Data, [string]$Out, [string]$Name, [int]$Settle = 15, [int]$PacedCount = 400, [switch]$NoScreenshots)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Out | Out-Null
$work = Join-Path ([IO.Path]::GetTempPath()) "memtest-$Name"
if (Test-Path $work) { Remove-Item -Recurse -Force -LiteralPath $work }
Copy-Item -Recurse -LiteralPath $Data -Destination $work

if (-not ('Sampler' -as [type])) { Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Threading;
public class Snap { public long PrivateWS, PrivateBytes, SharedCommit; public int Count; public string Detail = ""; }
public class Sampler {
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct PE { public uint size, usage, pid; public IntPtr heap; public uint module, threads, parent; public int pri; public uint flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string exe; }
  [StructLayout(LayoutKind.Sequential)] struct MC { public uint cb, faults; public UIntPtr peakWs, ws, a, b, c, d, pagefile, peakPagefile, priv, privWs; public ulong sharedCommit; }
  [DllImport("kernel32", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint f, uint p);
  [DllImport("kernel32", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] static extern bool First(IntPtr h, ref PE e);
  [DllImport("kernel32", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] static extern bool Next(IntPtr h, ref PE e);
  [DllImport("kernel32")] static extern IntPtr OpenProcess(uint a, bool i, uint p);
  [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
  [DllImport("kernel32", EntryPoint = "K32GetProcessMemoryInfo", SetLastError = true)] static extern bool Mem(IntPtr h, ref MC m, uint cb);
  readonly uint root; Thread t; volatile bool stop; readonly object gate = new object(); List<Snap> window = new List<Snap>();
  public int Errors; public bool NoPrivateWS; public string LastError = "";
  public Sampler(int pid) { root = (uint)pid; }
  public Snap Take() {
    var all = new List<PE>(); var h = CreateToolhelp32Snapshot(2, 0); var e = new PE(); e.size = (uint)Marshal.SizeOf(typeof(PE));
    if (First(h, ref e)) do all.Add(e); while (Next(h, ref e)); CloseHandle(h);
    var ids = new HashSet<uint> { root }; bool grew = true;
    while (grew) { grew = false; foreach (var p in all) if (p.pid != 0 && ids.Contains(p.parent) && ids.Add(p.pid)) grew = true; }
    var s = new Snap();
    foreach (var p in all) if (ids.Contains(p.pid)) {
      var o = OpenProcess(0x1000, false, p.pid); if (o == IntPtr.Zero) { Errors++; LastError = "open " + p.exe; continue; }
      var m = new MC(); m.cb = (uint)Marshal.SizeOf(typeof(MC));
      bool ok = Mem(o, ref m, m.cb);
      if (!ok) { m.cb = 80; m.privWs = UIntPtr.Zero; m.sharedCommit = 0; ok = Mem(o, ref m, 80); NoPrivateWS = true; } // older Windows 10
      if (ok) { s.Count++; s.PrivateWS += (long)m.privWs; s.PrivateBytes += (long)m.priv; s.SharedCommit += (long)m.sharedCommit; s.Detail += p.exe + ":" + p.pid + "=" + ((long)m.privWs / 1048576) + " "; }
      else { Errors++; LastError = "mem " + Marshal.GetLastWin32Error(); }
      CloseHandle(o);
    }
    return s;
  }
  public void Start() { t = new Thread(() => { while (!stop) { var s = Take(); lock (gate) window.Add(s); Thread.Sleep(100); } }); t.IsBackground = true; t.Start(); }
  public List<Snap> Drain() { lock (gate) { var w = window; window = new List<Snap>(); return w; } }
  public void Stop() { stop = true; t.Join(); }
}
'@ }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Shot($file) {
  if ($NoScreenshots) { return }
  try {
    $b = [Windows.Forms.SystemInformation]::VirtualScreen
    $bmp = New-Object Drawing.Bitmap $b.Width, $b.Height
    $g = [Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($b.X, $b.Y, 0, 0, $bmp.Size); $bmp.Save((Join-Path $Out $file)); $g.Dispose()
    $small = New-Object Drawing.Bitmap $bmp, 800, ([int](800 * $b.Height / $b.Width)); $ms = New-Object IO.MemoryStream; $small.Save($ms, [Drawing.Imaging.ImageFormat]::Jpeg)
    Write-Host "SHOT $file $([Convert]::ToBase64String($ms.ToArray()))"; $small.Dispose(); $bmp.Dispose()
  } catch { Write-Host "no screenshot: $_" }
}
$script:seq = 0
function ReadShared($file) {
  try {
    $s = New-Object IO.FileStream $file, 'Open', 'Read', 'ReadWrite, Delete'
    try { return (New-Object IO.StreamReader $s).ReadToEnd() } finally { $s.Dispose() }
  } catch { return '' }
}
function WaitAck($n, $sec) {
  $end = (Get-Date).AddSeconds($sec)
  while ((Get-Date) -lt $end) {
    $gone = $proc.HasExited
    $a = ReadShared "$work\ack.txt"
    if ($a.StartsWith("$n ")) { if ($a -match 'ERROR') { throw $a }; return $a }
    if ($gone) { throw "app exited early with code $($proc.ExitCode)" }
    Start-Sleep -Milliseconds 20
  }
  throw "no answer to step $n"
}
function Send($cmd) {
  $script:seq++; $sw = [Diagnostics.Stopwatch]::StartNew()
  [IO.File]::WriteAllText("$work\cmd.new", "$script:seq $cmd"); foreach ($t in 1..100) { try { Move-Item -Force "$work\cmd.new" "$work\cmd.txt"; break } catch { if ($t -eq 100) { throw }; Start-Sleep -Milliseconds 20 } }
  $a = WaitAck $script:seq 240
  $script:info = $a.Trim(); $script:ms = $sw.ElapsedMilliseconds
}
$results = @()
function Record($state, $settle) {
  Start-Sleep -Seconds $settle
  $w = $sampler.Drain()
  $tail = @($w | Select-Object -Last 30)
  $mid = @($tail | Sort-Object PrivateWS)[[int]($tail.Count / 2)]
  $r = [pscustomobject]@{ app = $Name; state = $state; in_use_mb = [math]::Round($mid.PrivateWS / 1MB); committed_mb = [math]::Round($mid.PrivateBytes / 1MB)
    peak_in_use_mb = [math]::Round(($w | Measure-Object PrivateWS -Maximum).Maximum / 1MB); shared_commit_sum_mb = [math]::Round($mid.SharedCommit / 1MB)
    processes = $mid.Count; step_ms = $script:ms; info = $script:info; detail = $mid.Detail }
  $script:results += $r
  Write-Host ($r | Select-Object state, in_use_mb, committed_mb, peak_in_use_mb, processes, step_ms, info, detail | ConvertTo-Json -Compress)
}
$sw = [Diagnostics.Stopwatch]::StartNew()
$psi = New-Object Diagnostics.ProcessStartInfo $Exe, "`"$work`""
$psi.UseShellExecute = $false
$proc = [Diagnostics.Process]::Start($psi)
$sampler = New-Object Sampler $proc.Id
$sampler.Start()
try {
  $script:info = WaitAck 0 60; $script:ms = $sw.ElapsedMilliseconds
  Record 'list only' $Settle;                                        Shot 'list.png'
  Send 'open 3';        Record 'email open' $Settle;                 Shot 'email.png'
  # Every WebView2 process that uses this app's folder must be one we are counting.
  $ours = $sampler.Take().Detail
  $strays = @(Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" | Where-Object { $_.CommandLine -like "*memtest-$Name*" -and $ours -notmatch ":$($_.ProcessId)=" })
  Write-Host "webview processes not counted: $($strays.Count)"
  Send 'burst 0 100';   Record 'after 100 emails' $Settle
  Send "paced 0 $PacedCount";   Record 'after more, paced' $Settle
  Send 'min';           Record 'minimized' $Settle
  Send 'show';          Send 'hidekeep';  Record 'hidden, view kept' $Settle
  Send 'show';          Send 'tray';      Record 'tray, view shut down' $Settle
  Send 'show';          Send 'open 5';    Record 'reopened with email' $Settle; Shot 'reopened.png'
  foreach ($i in 1..10) { Send 'tray'; Start-Sleep 1; Send 'show'; Send "open $($i + 10)" }
  Record 'email open after 10 tray trips' $Settle
  Send 'tray';          Record 'tray after 10 trips' $Settle
  if ($Name -eq 'wpf') { Send 'show'; Send 'sabotage'; Send 'open 9'; Record 'email open after a forced failure' $Settle }
  Send 'quit'; Start-Sleep 5
  Write-Host "left running after quit: $($sampler.Take().Count)"
} finally {
  $sampler.Stop()
  $results | Export-Csv -NoTypeInformation (Join-Path $Out "$Name.csv")
  Write-Host "sampling errors: $($sampler.Errors) $($sampler.LastError)"
  if (Test-Path -LiteralPath "$work\events.txt") { Get-Content -LiteralPath "$work\events.txt" | ForEach-Object { Write-Host "EVENT $_" } }
  if ($sampler.NoPrivateWS) { Write-Host 'this Windows does not report in-use memory; use committed_mb' }
  if (-not $proc.HasExited) { $proc.Kill() }
  foreach ($i in 1..10) { try { if (Test-Path -LiteralPath $work) { Remove-Item -Recurse -Force -LiteralPath $work }; break } catch { Start-Sleep 1 } }
}
