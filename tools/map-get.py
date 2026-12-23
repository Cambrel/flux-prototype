"""map-get.py mapsdir id...: downloads levels from BeatSaver side by side into mapsdir/x/<id>, each in its own folder (level data only, size limits)."""
import sys, os, json, zipfile, subprocess, concurrent.futures as cf
base, ids = sys.argv[1], sys.argv[2:]
def one(i):
    z = f'{base}/zip/{i}.zip'; d = f'{base}/x/{i}'
    try:
        if not os.path.exists(z):
            m = json.loads(subprocess.run(['curl', '-sS', '-m', '20', '-A', 'flux-map-check/1.0', f'https://api.beatsaver.com/maps/id/{i}'], capture_output=True, check=True).stdout); u = m['versions'][0]['downloadURL']
            if not u.startswith('https://') or 'beatsaver.com/' not in u: return f'{i} odd address, skipped'
            r = subprocess.run(['curl', '-sS', '-f', '-m', '45', '--max-filesize', '120000000', '-A', 'flux-map-check/1.0', u, '-o', z + '.part'], capture_output=True, text=True)
            if r.returncode: return f'{i} not downloaded: {r.stderr.strip()[:80]}'
            os.replace(z + '.part', z)
        with zipfile.ZipFile(z) as f:
            inf = [k for k in f.infolist() if not k.is_dir()]
            if sum(k.file_size for k in inf) > 400e6 or len(inf) > 400: return f'{i} too big, skipped'
            os.makedirs(d, exist_ok=True)
            for k in inf:
                n = os.path.basename(k.filename.replace('\\', '/'))
                if n.lower().rsplit('.', 1)[-1] in ('dat', 'egg', 'ogg', 'wav', 'jpg', 'jpeg', 'png', 'json', 'vivify'): open(os.path.join(d, n), 'wb').write(f.read(k))
        return f'{i} ok {sum(os.path.getsize(os.path.join(d, n)) for n in os.listdir(d)) // 1000000} MB, {len(os.listdir(d))} files'
    except Exception as e: return f'{i} ERROR {e}'
with cf.ThreadPoolExecutor(6) as p:
    for r in p.map(one, ids): print(r, flush=True)
