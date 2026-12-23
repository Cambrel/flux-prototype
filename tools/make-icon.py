"""Draws the FLUX PROTOTYPE icon, everything from math: a fist coming at you, half red, half blue, split by the golden wire, in front of the tunnel.
Usage: make-icon.py out.png [size]"""
import math, random, sys
import numpy as np
from PIL import Image, ImageDraw
S = int(sys.argv[2]) if len(sys.argv) > 2 else 1024; K = 1.5 if S >= 1024 else 1; N = int(S * K); U = N / 1024          # U: pixels per icon unit (1024 across)
RED, CYAN, GOLD = np.array([1, .10, .25], np.float32), np.array([.04, .68, 1], np.float32), np.array([1, .62, .03], np.float32)
yy, xx = np.mgrid[0:N, 0:N].astype(np.float32) / U; xx += .5 / U; yy += .5 / U

# ---- the fist, seen from the front: +x right, +y up, +z towards you ----
def cap(p, a, b, ra, rb):
    a, b = np.array(a, np.float32), np.array(b, np.float32); ab = b - a; t = np.clip(((p - a) @ ab) / (ab @ ab), 0, 1); return np.linalg.norm(p - a - t[:, None] * ab, axis=1) - (ra + (rb - ra) * t)
def box(p, c, h, r): q = np.abs(p - np.array(c, np.float32)) - (np.array(h, np.float32) - r); return np.linalg.norm(np.maximum(q, 0), axis=1) + np.minimum(q.max(1), 0) - r
def join(a, b, k): h = np.clip(.5 + .5 * (b - a) / k, 0, 1); return b * (1 - h) + a * h - k * h * (1 - h)
FING = [(-1.38, .02, .50), (-.44, .16, .53), (.50, .08, .51), (1.36, -.12, .45)]                                             # x, height, thickness
def sdf(p):
    d = join(box(p, (-.02, .22, -1.35), (1.80, .92, 1.25), .60), cap(p, (0, .05, -2.2), (.1, -.35, -5.5), 1.15, 1.25), .5)      # back of the hand, arm
    fs = None
    for x, h, r in FING:
        f = join(cap(p, (x * .97, .72 + h, -.10), (x, -.42 + h * .6, .50), r * 1.04, r * .98), cap(p, (x, -.42 + h * .6, .50), (x * .95, -.62 + h * .4, -.7), r * .98, r * .9), .10); fs = f if fs is None else join(fs, f, .07)
    d = join(d, fs, .22)
    t = join(cap(p, (-1.75, .0, -1.2), (-1.62, -.98, -.02), .52, .52), cap(p, (-1.62, -.98, -.02), (.02, -1.18, .82), .52, .44), .16); return join(d, t, .06)
def rot(yaw, pitch, roll):
    cy, sy, cp, sp, cr, sr = math.cos(yaw), math.sin(yaw), math.cos(pitch), math.sin(pitch), math.cos(roll), math.sin(roll)
    return (np.array([[cr, -sr, 0], [sr, cr, 0], [0, 0, 1]]) @ np.array([[1, 0, 0], [0, cp, -sp], [0, sp, cp]]) @ np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])).astype(np.float32)
R = rot(math.radians(17), math.radians(13), math.radians(7)); SCALE, CX, CY, EYE = 163, 520, 492, 9.0                          # icon units per hand unit, middle, camera distance
def trace():
    x, y = (xx - CX) / SCALE, -(yy - CY) / SCALE; d = np.stack([x / EYE, y / EYE, -np.ones_like(x)], -1).reshape(-1, 3); d /= np.linalg.norm(d, axis=1)[:, None]
    o = np.array([0, 0, EYE], np.float32); t = np.full(N * N, EYE - 3.2, np.float32); live = np.nonzero((np.hypot(x, y) < 3.5).ravel())[0]; hit = np.zeros(N * N, bool)
    for _ in range(90):
        if not len(live): break
        s = sdf((o + d[live] * t[live, None]) @ R); near = s < .002; hit[live[near]] = True; t[live] += s * (~near) * .92; live = live[~near & (t[live] < EYE + 5)]
    i = np.nonzero(hit)[0]; p = (o + d[i] * t[i, None]) @ R; e = .004; g = np.stack([sdf(p + v) - sdf(p - v) for v in np.eye(3, dtype=np.float32) * e], 1); g /= np.linalg.norm(g, axis=1)[:, None]
    P, G = np.zeros((N * N, 3), np.float32), np.zeros((N * N, 3), np.float32); P[i] = p; G[i] = g @ R.T; return hit.reshape(N, N), P.reshape(N, N, 3), G.reshape(N, N, 3)

def blur(a, sigma):
    q = max(1, int(sigma * U / 3)); n = -(-N // q); b = np.pad(a, ((0, n * q - N), (0, n * q - N), (0, 0)), mode='edge').reshape(n, q, n, q, -1).mean((1, 3)); s = sigma * U / q; r = int(s * 3) + 1; k = np.exp(-np.arange(-r, r + 1) ** 2 / (2 * s * s)).astype(np.float32); k /= k.sum()
    for ax in (0, 1): w = [(0, 0)] * 3; w[ax] = (r, r); c = np.pad(b, w); b = sum(np.take(c, np.arange(n) + i, ax) * k[i] for i in range(2 * r + 1))
    return np.clip(np.stack([np.asarray(Image.fromarray(b[..., c]).resize((n * q, n * q), Image.BICUBIC)) for c in range(b.shape[2])], -1)[:N, :N], 0, None)
def smooth(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

# ---- the golden wire: a crack from top to bottom, everything left of it is red ----
rnd = random.Random(21); CRACK = [(604, 60), (560, 196), (604, 262), (496, 404), (556, 470), (452, 622), (512, 690), (430, 830), (462, 964)]
def dist(pts):
    d = np.full((N, N), 1e9, np.float32)
    for (ax, ay), (bx, by) in zip(pts, pts[1:]): t = np.clip(((xx - ax) * (bx - ax) + (yy - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2), 0, 1); d = np.minimum(d, np.hypot(xx - ax - t * (bx - ax), yy - ay - t * (by - ay)))
    return d
edge = np.interp(yy[:, 0], [p[1] for p in CRACK], [p[0] for p in CRACK]).astype(np.float32)[:, None]; side = smooth(-3, 3, xx - edge)[..., None]          # 0 red, 1 blue
crack = dist(CRACK); col = RED * (1 - side) + CYAN * side

# ---- tunnel ----
light = np.zeros((N, N, 3), np.float32); rad = np.hypot(xx - 512, yy - 512); ang = np.arctan2(xx - 512, -(yy - 512)) / (2 * math.pi) % 1
for k, (r0, r1, n) in enumerate(((416, 456, 48), (364, 394, 48), (322, 346, 44), (288, 307, 40), (260, 274, 36))):
    seg = ang * n; f = np.abs(seg % 1 - .5); m = smooth(0, 1.6, (.5 - f) * 2 * math.pi * rad / n - 5) * smooth(0, 1.6, rad - r0) * smooth(0, 1.6, r1 - rad); u = (np.floor(seg) / n)
    c = np.array([1, .60, .03], np.float32) * .92 if k == 0 else (np.array([.22, .16, .95], np.float32) * (1 - (np.abs(u - .5) * 2)[..., None]) + np.array([.62, .10, .85], np.float32) * (np.abs(u - .5) * 2)[..., None]) * (.56 - .10 * k)
    light += m[..., None] * c
light += blur(light, 9) * .32 + blur(light, 34) * .45

# ---- fist ----
hit, P, G = trace(); m = hit[..., None].astype(np.float32); soft = blur(m, 1.0)
light *= 1 - np.clip(blur(m, 13) * 1.75, 0, 1) * .96
h = P[..., 2] * .80 + P[..., 1] * .42; gy, gx = np.gradient(h); slope = np.hypot(gx, gy) * U + 1e-5                               # height lines, run over the knuckles
def lines(step, width): f = np.abs((h / step + .5) % 1 - .5) * step / slope; return np.clip(width - f + .5, 0, 1) * smooth(1.2, 3.2, step / slope) * smooth(70, 34, step / slope)
face = np.clip(G[..., 2], 0, 1); rim = (1 - face) ** 2.6; key = np.clip(G @ np.array([-.35, .72, .60], np.float32), 0, 1)
ink = np.maximum(lines(.42, 2.6) * 1.0, lines(.105, 1.25) * .62) * (.45 + .75 * key)
fist = col * (.05 + .30 * key[..., None] ** 1.8 + 1.05 * rim[..., None]) + (col * .82 + .18) * ink[..., None] + key[..., None] ** 14 * (col * .4 + .6) * .35
fist += GOLD * np.exp(-crack / 34)[..., None] * .55 * (.3 + ink[..., None]); fist *= m
light = light * (1 - soft) + fist * soft; light += blur(fist, 6) * .30 + blur(fist, 30) * .55

# ---- the wire on top ----
branch = [[(604, 262), (676, 300), (664, 346), (742, 392)], [(452, 622), (380, 640), (372, 690), (300, 712)], [(496, 404), (428, 386), (410, 340)], [(512, 690), (580, 716), (596, 770)]]
ends = smooth(40, 200, yy) * smooth(984, 840, yy); wide = 13.5 * (.35 + .65 * ends); w = np.clip((wide - crack) + .5, 0, 1); core = np.clip(wide * .52 - crack + .5, 0, 1)
thin = np.zeros((N, N), np.float32)
for b in branch: a0 = np.array(b[0]); L = math.dist(b[0], b[-1]); fade = 1 - np.clip(np.hypot(xx - a0[0], yy - a0[1]) / L, 0, 1) * .75; thin = np.maximum(thin, np.clip(4.6 * fade - dist(b) + .5, 0, 1))
wire = np.maximum(w, thin)[..., None] * GOLD; dark = np.clip(1 - (wide + 9 - crack) / 5, 0, 1)[..., None]; light *= np.where(hit[..., None], .25 + .75 * dark, 1)
light = light * (1 - np.maximum(w, thin)[..., None]) + wire + core[..., None] * np.array([1, .95, .80], np.float32); light += blur(wire, 7) * .45 + blur(wire, 36) * 1.1

over = np.clip(light.max(-1, keepdims=True) - 1, 0, 1.2); out = np.clip(light / np.maximum(light.max(-1, keepdims=True), 1), 0, 1); out = out + (1 - out) * over * .34
bg = np.array([.020, .018, .045], np.float32) + np.exp(-(rad / 330) ** 2)[..., None] * np.array([.03, .015, .07], np.float32); out = out + bg * (1 - out)
q = np.hypot(np.maximum(np.abs(xx - 512) - 287, 0), np.maximum(np.abs(yy - 512) - 287, 0)) - 225; alpha = np.clip(.5 - q * U, 0, 1)
im = Image.fromarray((np.dstack([np.clip(out, 0, 1), alpha]) * 255).astype(np.uint8), 'RGBA'); im.resize((S, S), Image.LANCZOS).save(sys.argv[1])
