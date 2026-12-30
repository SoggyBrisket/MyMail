"""Makes 100 invented HTML emails and a 15,000-row message list. Same output every time."""
import base64, os, random, struct, sys, zlib
out = sys.argv[1]; R = random.Random(7); os.makedirs(out + "/mail", exist_ok=True)
W = "order invoice update weekly summary travel garden project meeting library ticket parcel music recipe report offer reminder photo season account".split()
def text(n): return " ".join(R.choice(W) for _ in range(n)).capitalize() + "."
def png(w, h):
    a, b, c = (R.randrange(40, 200) for _ in range(3)); rows = bytearray()
    for y in range(h):
        rows.append(0)
        for x in range(w): rows += bytes(((a + x // 4) & 255, (b + y // 3) & 255, (c + ((x ^ y) & 31) + R.randrange(3)) & 255))
    ch = lambda t, d: struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    return base64.b64encode(b"\x89PNG\r\n\x1a\n" + ch(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)) + ch(b"IDAT", zlib.compress(bytes(rows), 6)) + ch(b"IEND", b"")).decode()
for n in range(100):
    k = n % 10; h = f"<!doctype html><html><head><meta charset=utf-8><style>td{{padding:8px}}.c{{background:#f4f4f8}}</style></head><body><h1>{text(4)}</h1>"
    if k < 3: h += "".join(f"<p>{text(R.randrange(20, 80))}</p>" for _ in range(8))
    else:
        h += '<img src="https://images.example.invalid/pixel.gif" width=1 height=1><script>document.body.insertAdjacentHTML("afterbegin","<h1 style=color:red>SCRIPT RAN</h1>")</script><table width=640 align=center>'
        for i in range(12 if k < 8 else 30):
            img = f'<img width=300 src="data:image/png;base64,{png(300, 160)}">' if i < (2 if k < 8 else 5) else ""
            h += f'<tr class=c><td>{img}<h3>{text(3)}</h3><table><tr><td>{text(25)}</td><td><a href="https://shop.example.invalid/{i}">{text(2)}</a></td></tr></table></td></tr>'
        h += "</table>"
    open(f"{out}/mail/{n:03}.html", "w").write(h + "</body></html>")
with open(out + "/list.tsv", "w", newline="\n") as f:
    for i in range(15000): f.write(f"{R.choice(W).title()} {R.choice(W).title()}\t{text(R.randrange(4, 12))}\t{1 + i % 28:02}/{1 + i // 28 % 12:02}\n")
