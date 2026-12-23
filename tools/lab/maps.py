"""Writes the rhythm of every custom level (Standard maps, format 2, 3 and 4) as text for the lab. Same grouping as Chart.cs."""
import json, os, sys, glob, re
C = sys.argv[1]; D = ['Easy', 'Normal', 'Hard', 'Expert', 'ExpertPlus']; out = open(sys.argv[2], 'w')
def J(p): return json.load(open(p, encoding='utf-8-sig'))
def st(b):
    f = b % 1; f = 0 if f > .97 else f
    return (1.05 if round(b) % 2 == 0 else 1.0) if f < .03 else .7 if abs(f - .5) < .03 else .42 if abs(f - .25) < .03 or abs(f - .75) < .03 else .3
for d in sorted(os.listdir(C)):
    info = next((os.path.join(C, d, f) for f in os.listdir(os.path.join(C, d)) if f.lower() == 'info.dat'), None)
    if not info: continue
    I = J(info); four = 'audio' in I; bpm = I['audio']['bpm'] if four else I['_beatsPerMinute']
    maps = [(m['difficulty'], m['beatmapDataFilename']) for m in I['difficultyBeatmaps'] if m['characteristic'] == 'Standard'] if four else [(m['_difficulty'], m['_beatmapFilename']) for s in I['_difficultyBeatmapSets'] if s['_beatmapCharacteristicName'] == 'Standard' for m in s['_difficultyBeatmaps']]
    for diff, f in maps:
        M = J(os.path.join(C, d, f))
        if '_notes' in M: N = [(n['_time'], n['_type']) for n in M['_notes'] if n['_type'] in (0, 1)]
        elif 'colorNotesData' in M: N = [(n.get('b', 0), M['colorNotesData'][n.get('i', 0)].get('c', 0)) for n in M['colorNotes']]
        else: N = [(n.get('b', 0), n.get('c', 0)) for n in M['colorNotes']]
        N.sort(); G = []
        for b, c in N:
            t = b * 60 / bpm
            if t < 1.2: continue
            if not G or t - G[-1][0] > .045: G.append([t, b, 0, 0, st(b)])
            G[-1][2 + c] = 1
        if len(G) < 5: continue
        name = re.sub(r'^\w+ \(|\)$', '', d)[:30].replace('|', ' ')
        out.write(f'# {name} {diff}|{D.index(diff)}\n' + ''.join(f'{t:.4f} {b:.4f} {l} {r} {s + (.3 if l and r else 0):.3f}\n' for t, b, l, r, s in G))
