"""Makes the intro sound from recorded CC0 hits (samples/), timed by motion.py.
Six soft low thuds that grow, a reversed swell, then one heavy slam with a dark echo. No buzz, no clicks.
Usage: sound.py [heavy|soft|clean]   writes intro.wav (48 kHz) and ../assets/intro.wav (32 kHz)"""
import subprocess, sys, wave, numpy as np, motion as M
KIND = sys.argv[1] if len(sys.argv) > 1 else 'heavy'
R = 48000; N = int(M.LEN * R); rng = np.random.default_rng(5); HIT = M.land(6)
dry, wet = np.zeros((N, 2)), np.zeros((N, 2))
def band(x, lo, hi, o=4):
    F = np.fft.rfft(x, axis=0); f = np.fft.rfftfreq(len(x), 1 / R); g = 1 / (1 + (lo / np.maximum(f, 1)) ** o) / (1 + (f / hi) ** o)
    return np.fft.irfft(F * (g if x.ndim == 1 else g[:, None]), len(x), axis=0)
def load(name, speed=1.0, lo=30, hi=16000, pre=.008):
    """One recording, slowed down (deeper), cut to start just before its loudest moment. Returns samples and where the peak is."""
    x = np.frombuffer(subprocess.run(['ffmpeg', '-v', 'error', '-i', f'samples/{name}.ogg', '-ac', '1', '-ar', str(R), '-f', 'f32le', '-'], stdin=subprocess.DEVNULL, capture_output=True, check=True).stdout, np.float32).astype(float)
    x = np.interp(np.arange(0, len(x) - 1, speed), np.arange(len(x)), x); x = band(np.concatenate([x, np.zeros(R // 4)]), lo, hi)
    p = int(np.argmax(np.abs(x))); a = max(0, p - int(pre * R)); x = x[a:].copy(); p -= a
    n = min(max(p, 48), 240); x[:n] *= np.sin(np.linspace(0, np.pi / 2, n)) ** 2; x[-R // 10:] *= np.linspace(1, 0, R // 10)
    return x / np.abs(x).max(), p
def put(s, at, pan=0., g=1., echo=0., peak=0):
    i = int(at * R) - peak; s = s[max(0, -i):]; i = max(i, 0); n = min(len(s), N - i)
    if n <= 0: return
    lr = np.array([np.cos((pan + 1) * np.pi / 4), np.sin((pan + 1) * np.pi / 4)]) * g; y = s[:n, None] * lr if s.ndim == 1 else s[:n] * g
    dry[i:i + n] += y; wet[i:i + n] += y * echo
def whoosh(d, top, f0, f1):
    """Air that rushes by: soft noise in the ears a little differently, its pitch gliding from f0 to f1, loudest at `top` seconds."""
    n = int(d * R); t = np.arange(n) / R; out = np.zeros((n, 2)); c = np.log(f0) + (np.log(f1) - np.log(f0)) * t / d
    for k in np.linspace(np.log(min(f0, f1)) - .5, np.log(max(f0, f1)) + .5, 9): out += band(rng.standard_normal((n, 2)), np.exp(k) * .8, np.exp(k) * 1.25) * np.exp(-((c - k) / .38) ** 2)[:, None]
    e = np.where(t < top, np.sin(np.pi / 2 * t / top) ** 3, np.cos(np.pi / 2 * np.minimum((t - top) / (d - top), 1)) ** 2); out *= e[:, None]
    return out / np.abs(out).max()
def room(d=1.7):
    n = int(d * R); t = np.arange(n) / R; x = rng.standard_normal((n, 2))
    y = sum(band(x, lo, hi) * np.exp(-t * z)[:, None] * g for lo, hi, z, g in ((110, 500, 3.2, 1.), (500, 1800, 4.8, .55), (1800, 5000, 9., .22))); y *= np.minimum(t / .012, 1)[:, None]
    return y / np.sqrt((y ** 2).sum(0))
def deep(f0, f1, z, d=1.2):
    """A low drop with some overtones, so that small headset speakers can play it too."""
    t = np.arange(int(d * R)) / R; s = np.sin(2 * np.pi * (f1 * t + (f0 - f1) * (1 - np.exp(-t * 16)) / 16)) * np.exp(-t * z) * np.minimum(t / .004, 1) * np.minimum((d - t) / .3, 1); return np.tanh(2.6 * s) / np.tanh(2.6)
G = dict(heavy=(1, 1, .8), soft=(.35, .8, 1.4), clean=(.7, 0, .6))[KIND]       # metal, the six small thuds, chord
put(whoosh(.62, .37, 220, 1000), .02, 0, .20, .35)
x, p = load('sfx100v2_wood_hit_01', .80, 50, 1800); put(x, M.IN, 0, .30, .5, p)
for k, i in enumerate(M.ORDER[:6]):
    x, p = load(('sfx100v2_wood_hit_01', 'wood_hit_09', 'sfx100v2_wood_hit_02')[k % 3], (.92, .84, .88, 1.0, .96, .90)[k], 50, 1500); put(x, M.land(i), (i - 3) / 3 * .55, G[1] * (.36 + .05 * k), .35, p)
for name, speed, hi, g, pan in (('slam_02', .72, 5000, .62, 0), ('metal_slam_01', .66, 6500, .42 * G[0], -.25), ('slam_03', .62, 5000, .36 * G[0], .25), ('door_close_03', .60, 2500, .40, 0), ('explosion', .42, 1400, .30, 0), ('gong_02', .42, 1300, .22 * G[0], .1)):
    x, p = load(name, speed, 40, hi); put(x, HIT, pan, g, .55, p)
put(deep(230, 92, 5.0), HIT - .003, 0, .40, .20)
t = np.arange(int(1.9 * R)) / R
for f, pan, g in ((110, -.3, .060), (164.8, .3, .050), (220, 0, .045), (329.6, .5, .022), (440, -.5, .014)):
    put((np.sin(2 * np.pi * f * t) + np.sin(2 * np.pi * f * 1.003 * t + 1)) * np.minimum(t / .05, 1) ** 2 * np.exp(-t * 2.0) * np.minimum((1.9 - t) / .3, 1), HIT, pan, g * G[2], .8)
ir = room(); n = N + len(ir); echo = np.fft.irfft(np.fft.rfft(wet, n, axis=0) * np.fft.rfft(ir, n, axis=0), n, axis=0)
d = .55; m = int(d * R); at = int((HIT + .02) * R); swell = echo[at:at + m][::-1] * (np.linspace(0, 1, m) ** 2.2)[:, None]; i = int(HIT * R) - m; dry[i:i + m] += swell * .55 * np.minimum((m - np.arange(m)) / 400, 1)[:, None]
put(whoosh(M.LEN - M.OUT, .42, 1100, 260), M.OUT, 0, .22, 0)
s = dry + echo[:N] * .85; s = band(s, 62, 13000); a = np.abs(s).max(1)
w = int(.004 * R); env = np.max(np.lib.stride_tricks.sliding_window_view(np.pad(a, (w, w)), 2 * w + 1), 1); g = np.minimum(1, .50 * a.max() / np.maximum(env, 1e-6)); ker = np.hanning(2 * w + 1); g = np.convolve(np.pad(g, w, 'edge'), ker / ker.sum(), 'valid'); s *= g[:, None]     # gentle limiter, no distortion
s *= .84 / np.abs(s).max(); f = R // 50; s[-f:] *= np.linspace(1, 0, f)[:, None]; s[:240] *= np.linspace(0, 1, 240)[:, None]
with wave.open('intro.wav', 'wb') as o: o.setnchannels(2); o.setsampwidth(2); o.setframerate(R); o.writeframes((s * 32767).astype('<i2').tobytes())
subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', 'intro.wav', '-ar', '32000', '-c:a', 'pcm_s16le', '-bitexact', '../assets/intro.wav'], stdin=subprocess.DEVNULL, check=True)
print(KIND, 'intro.wav', round(len(s) / R, 2), 's')
