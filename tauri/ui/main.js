const invoke = window.__TAURI__.core.invoke, H = 44;
const list = document.getElementById('list'), fill = document.getElementById('fill'), pane = document.getElementById('pane');
let seq = 0;
async function draw() {
  const me = ++seq, start = Math.floor(list.scrollTop / H), count = Math.ceil(list.clientHeight / H) + 2;
  const rows = await invoke('rows', { start, count });
  if (me !== seq) return;
  fill.replaceChildren(...rows.map(([from, subject, date], i) => {
    const d = document.createElement('div'), b = document.createElement('b'), t = document.createElement('i'), s = document.createElement('span');
    d.className = 'r'; d.style.top = (start + i) * H + 'px'; b.textContent = from; t.textContent = date; s.textContent = subject;
    d.append(b, t, s); return d;
  }));
}
list.addEventListener('scroll', draw);
window.openMail = async n => {
  list.scrollTop = n * 7 * H;
  const html = await invoke('mail', { n });
  let f = pane.firstElementChild;
  if (f) { f.srcdoc = html; return; }
  f = document.createElement('iframe');
  f.setAttribute('sandbox', '');           // no scripts, no same-origin; inherits this page's no-network policy
  f.srcdoc = html;
  f.onload = () => invoke('loaded');
  pane.replaceChildren(f);
};
(async () => { fill.style.height = await invoke('total') * H + 'px'; await draw(); await invoke('loaded'); })();
