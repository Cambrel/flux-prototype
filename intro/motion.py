"""The timing of the intro, shared by the preview video and later the game. Seconds, metres; the words hang about 4 m in front of the player."""
import math, random
LEN = 3.7; IN = .42; SNAP = .78; DROP = .86; STEP = .075; FALL = .30; OUT = 3.05
BIG, SMALL = .118, .046            # metres per letter grid unit
HANG = 1.42                        # height of the bottom of MADE BY above the landing line
ORDER = [3, 2, 4, 1, 5, 0, 6]      # B first, then outwards
def ease(x): x = min(max(x, 0), 1); return x * x * (3 - 2 * x)
def back(x): x = min(max(x, 0), 1) - 1; return 1 + 2.2 * x ** 3 + 1.2 * x ** 2      # overshoots a little
def land(i): return DROP + STEP * ORDER.index(i) + FALL
def big(i, t):
    """Letter i of CAMBREL: height, turn (degrees), size, flash."""
    t1 = land(i); t0 = t1 - FALL; rnd = random.Random(i * 7 + 2)
    if t < t0: return HANG, 0, 0, 0
    f = (t - t0) / FALL; tilt = rnd.uniform(-34, 34)
    if f < 1: return HANG * (1 - f * f), tilt * math.sin(f * math.pi * .5) * (1 - f ** 4), .32 + .68 * ease(f * 1.6), 0
    s = t - t1; hop = max(0, .11 * math.sin(min(s / .20, 1) * math.pi)) + (max(0, .025 * math.sin(min((s - .20) / .11, 1) * math.pi)) if s > .2 else 0)
    return hop, tilt * .10 * math.exp(-s * 9) * math.cos(s * 34), 1, math.exp(-s * 5.5)
def spread(i, t):
    """Sideways place while falling: letters leave from inside MADE BY and fan out to their own spot."""
    f = min(max((t - land(i) + FALL) / FALL, 0), 1); return .33 + .67 * ease(f ** .75)
def small(t):
    """MADE BY: distance (0 = in place, 1 = far in the tunnel), height kick, size."""
    f = back(t / IN); kick = 0
    for i in range(7): s = t - (land(i) - FALL); kick += .030 * math.exp(-s * 11) if s > 0 else 0        # it jumps up a bit with every letter it lets go
    return 1 - f, kick, 1
def leave(t): return ease((t - OUT) / (LEN - OUT)) ** 2
