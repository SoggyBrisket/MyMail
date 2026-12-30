#![windows_subsystem = "windows"]
use std::{fs, path::PathBuf, sync::{mpsc, Mutex}, thread, time::Duration};
use tauri::{AppHandle, Manager, RunEvent, State, WebviewUrl, WebviewWindowBuilder};

struct Shared { rows: Vec<[String; 3]>, dir: PathBuf, loaded: Mutex<mpsc::Sender<()>> }

#[tauri::command]
fn rows(s: State<Shared>, start: usize, count: usize) -> Vec<[String; 3]> {
    s.rows.iter().skip(start).take(count).cloned().collect()
}
#[tauri::command]
fn total(s: State<Shared>) -> usize { s.rows.len() }
#[tauri::command]
fn mail(s: State<Shared>, n: usize) -> Result<String, String> {
    fs::read_to_string(s.dir.join("mail").join(format!("{n:03}.html"))).map_err(|e| e.to_string())
}
#[tauri::command]
fn loaded(s: State<Shared>) { let _ = s.loaded.lock().unwrap().send(()); }

type Res = Result<(), String>;
fn err<E: ToString>(e: E) -> String { e.to_string() }

fn create(app: &AppHandle, rx: &mpsc::Receiver<()>) -> Res {
    let data = app.state::<Shared>().dir.join("webview");
    WebviewWindowBuilder::new(app, "main", WebviewUrl::default())
        .title("Memory test: Tauri").inner_size(1200.0, 800.0).data_directory(data).build().map_err(err)?;
    rx.recv_timeout(Duration::from_secs(20)).map_err(err)
}
fn open(app: &AppHandle, rx: &mpsc::Receiver<()>, n: usize) -> Res {
    let w = app.get_webview_window("main").ok_or("no window")?;
    w.eval(&format!("openMail({n})")).map_err(err)?;
    rx.recv_timeout(Duration::from_secs(20)).map_err(err)
}
fn run(app: &AppHandle, rx: &mpsc::Receiver<()>, verb: &str, a: usize, b: usize) -> Res {
    let w = app.get_webview_window("main");
    match verb {
        "open" => open(app, rx, a),
        "burst" => (a..a + b).try_for_each(|i| open(app, rx, i % 100)),
        "paced" => (a..a + b).try_for_each(|i| {
            let t = std::time::Instant::now();
            open(app, rx, i % 100)?;
            thread::sleep(Duration::from_millis(200).saturating_sub(t.elapsed()));
            Ok(())
        }),
        "min" => w.ok_or("no window")?.minimize().map_err(err),
        "hidekeep" => w.ok_or("no window")?.hide().map_err(err),
        "tray" => w.ok_or("no window")?.destroy().map_err(err),
        "show" => match w {
            Some(w) => { w.show().map_err(err)?; w.unminimize().map_err(err) }
            None => create(app, rx),
        },
        _ => Err("unknown".into()),
    }
}

fn main() {
    let dir = PathBuf::from(std::env::args().nth(1).expect("folder"));
    let list = fs::read_to_string(dir.join("list.tsv")).expect("list").lines()
        .map(|l| { let mut p = l.split('\t').map(String::from); [p.next().unwrap(), p.next().unwrap(), p.next().unwrap()] }).collect();
    let (tx, rx) = mpsc::channel();
    let d = dir.clone();
    tauri::Builder::default()
        .manage(Shared { rows: list, dir, loaded: Mutex::new(tx) })
        .invoke_handler(tauri::generate_handler![rows, total, mail, loaded])
        .setup(move |app| {
            let app = app.handle().clone();
            thread::spawn(move || {
                let ack = |s: String| { let t = d.join("ack.tmp"); fs::write(&t, s).unwrap(); fs::rename(&t, d.join("ack.txt")).unwrap(); };
                ack(match create(&app, &rx) { Ok(()) => "0 ready".into(), Err(e) => format!("0 ERROR {e}") });
                let mut last = String::new();
                loop {
                    thread::sleep(Duration::from_millis(100));
                    let Ok(c) = fs::read_to_string(d.join("cmd.txt")) else { continue };
                    let p: Vec<&str> = c.split_whitespace().collect();
                    if p.len() < 2 || p[0] == last { continue; }
                    last = p[0].to_string();
                    if p[1] == "quit" { ack(format!("{last} ok")); app.exit(0); return; }
                    let n = |i: usize| p.get(i).and_then(|x| x.parse().ok()).unwrap_or(0);
                    ack(match run(&app, &rx, p[1], n(2), n(3)) { Ok(()) => format!("{last} ok"), Err(e) => format!("{last} ERROR {e}") });
                }
            });
            Ok(())
        })
        .build(tauri::generate_context!()).expect("build")
        .run(|_, e| if let RunEvent::ExitRequested { api, code, .. } = e { if code.is_none() { api.prevent_exit(); } });
}
