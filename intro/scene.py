"""Preview of the intro in Blender: blender -b -P scene.py -- outdir width samples [frame,frame,...]"""
import bpy, math, random, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import motion as M, letters as Lt
from mathutils import Euler, Vector
a = sys.argv[sys.argv.index('--') + 1:]; out, W, SPP = a[0], int(a[1]), int(a[2]); only = [int(x) for x in a[3].split(',')] if len(a) > 3 else None; FPS = 60
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene; sc.render.engine = 'BLENDER_EEVEE'
sc.eevee.taa_render_samples = SPP; sc.render.resolution_x, sc.render.resolution_y = W, W * 9 // 16; sc.render.fps = FPS; sc.view_settings.view_transform = 'Standard'; sc.render.image_settings.file_format = 'JPEG'; sc.render.image_settings.quality = 95
wd = bpy.data.worlds.new('w'); sc.world = wd; wd.use_nodes = True; bg = next((n for n in wd.node_tree.nodes if n.type == 'BACKGROUND'), None) or wd.node_tree.nodes.new('ShaderNodeBackground'); bg.inputs[0].default_value = (.0015, .0015, .006, 1); bg.inputs[1].default_value = 1
if not any(l.from_node == bg for l in wd.node_tree.links): wo = next((n for n in wd.node_tree.nodes if n.type == 'OUTPUT_WORLD'), None) or wd.node_tree.nodes.new('ShaderNodeOutputWorld'); wd.node_tree.links.new(bg.outputs[0], wo.inputs[0])
RED, CYAN, GOLD, PINK, WHITE = (1, .035, .12), (.01, .42, 1), (1, .46, .015), (1, .06, .55), (.9, .93, 1)
def mat(n, c, k, metal=False):
    m = bpy.data.materials.new(n); m.use_nodes = True; t = m.node_tree; b = t.nodes.get('Principled BSDF')
    b.inputs['Base Color'].default_value = (*c, 1) if metal else (0, 0, 0, 1); b.inputs['Metallic'].default_value = .85 if metal else 0; b.inputs['Roughness'].default_value = .34; b.inputs['Emission Color'].default_value = (*c, 1); b.inputs['Emission Strength'].default_value = k; return m, b
def glow(b, k): b.inputs['Emission Strength'].default_value = k
def letter(c, size, body, edge):
    """Solid letter with a glowing outline on the front, standing up, origin in the middle of its foot."""
    root = bpy.data.objects.new('L' + c, None); sc.collection.objects.link(root)
    for kind in ('body', 'edge'):
        cu = bpy.data.curves.new(kind, 'CURVE'); cu.dimensions = '2D' if kind == 'body' else '3D'
        for poly in Lt.G[c]:
            s = cu.splines.new('POLY'); s.points.add(len(poly) - 1); s.use_cyclic_u = True
            for p, (x, y) in zip(s.points, poly): p.co = (x - Lt.WIDTH[c] / 2 + y * .10, y, 0, 1)
        if kind == 'body': cu.fill_mode = 'BOTH'; cu.extrude = 1.05; cu.bevel_depth = .10; cu.bevel_resolution = 1; cu.materials.append(body)
        else: cu.bevel_depth = .085; cu.bevel_resolution = 2; cu.materials.append(edge)
        o = bpy.data.objects.new(kind, cu); sc.collection.objects.link(o); o.parent = root; o.rotation_euler = (math.pi / 2, 0, 0); o.location = (0, -1.16 * size if kind == 'edge' else 0, 0); o.scale = (size,) * 3
    return root
# ---- words: C A M red, B gold, R E L blue ----
big = []
for i, (c, x) in enumerate(Lt.layout('CAMBREL')):
    col = RED if i < 3 else GOLD if i == 3 else CYAN; em, eb = mat(f'e{i}', col, 6); bm, bb = mat(f'b{i}', tuple(.55 * v + .03 for v in col), .04, True); big.append((letter(c, M.BIG, bm, em), x * M.BIG, eb, bb, col))
sm, sb = mat('small edge', WHITE, 4); sbody, _ = mat('small body', (.55, .57, .62), .05, True); words = [(letter(c, M.SMALL, sbody, sm), x * M.SMALL) for c, x in Lt.layout('MADE BY')]
# ---- tunnel of ring segments behind ----
def ring(z, r, n, th, m):
    me = bpy.data.meshes.new('r'); v, f = [], []
    for i in range(n):
        a0, a1 = (i + .13) / n * 6.28318, (i + .87) / n * 6.28318; k = len(v)
        for rr, dy in ((r, 0), (r + th, 0), (r, .5), (r + th, .5)): v += [(rr * math.sin(a0), z + dy, rr * math.cos(a0)), (rr * math.sin(a1), z + dy, rr * math.cos(a1))]
        f += [(k, k + 1, k + 3, k + 2), (k, k + 4, k + 5, k + 1)]
    me.from_pydata(v, [], f); me.materials.append(m); o = bpy.data.objects.new('ring', me); sc.collection.objects.link(o); return o
tun = []
for i in range(16):
    c = tuple(a * (1 - i / 15) + b * (i / 15) for a, b in zip((.42, .03, .75), (.05, .05, .85))); m, b = mat(f't{i}', c, 1.2); tun.append((ring(0, 3.05, 44, .30, m), b, i))
gm, gb = mat('gauge', GOLD, 3); gauge = ring(5.0, 2.75, 48, .26, gm)
# ---- golden wire between and under the letters of MADE BY, landing line, sparks ----
def wire(n, th, m, k):
    cu = bpy.data.curves.new('wire', 'CURVE'); cu.dimensions = '3D'; cu.bevel_depth = th; s = cu.splines.new('POLY'); s.points.add(n - 1); cu.materials.append(m); o = bpy.data.objects.new('wire', cu); sc.collection.objects.link(o); return o, s, k
wm, wb = mat('wire', GOLD, 14); hm, hb = mat('hot', (1, .8, .45), 22); wires = [wire(64, .0085, hm, 0), wire(64, .0055, wm, 1), wire(64, .0055, wm, 2)]
fm, fb = mat('floor', GOLD, 0); me = bpy.data.meshes.new('line'); me.from_pydata([(-1, 0, 0), (1, 0, 0), (1, 0, .012), (-1, 0, .012)], [], [(0, 1, 2, 3)]); me.materials.append(fm); line = bpy.data.objects.new('line', me); sc.collection.objects.link(line)
shard = bpy.data.meshes.new('shard'); shard.from_pydata([(0, 0, 1), (.32, 0, 0), (-.32, 0, 0), (0, .32, 0), (0, 0, -1)], [], [(0, 1, 3), (0, 3, 2), (0, 2, 1), (4, 3, 1), (4, 2, 3), (4, 1, 2)]); sparks = []; rnd = random.Random(3); smats = [mat(f's{j}', c, 9) for j, c in enumerate((RED, GOLD, CYAN))]
for i in range(7):
    for j in range(20):
        k = 0 if i < 3 else 1 if i == 3 else 2; k = 1 if rnd.random() < .35 else k; d = shard.copy(); d.materials.append(smats[k][0]); o = bpy.data.objects.new('sp', d); sc.collection.objects.link(o)
        w = Lt.WIDTH['CAMBREL'[i]] * M.BIG; sparks.append((o, M.land(i), big[i][1] + rnd.uniform(-.5, .5) * w, Vector((rnd.uniform(-1.5, 1.5), rnd.uniform(-1.6, .4), rnd.uniform(.9, 3.4))), rnd.uniform(.016, .042), Vector([rnd.uniform(-14, 14) for _ in range(3)]), rnd.uniform(.45, .95)))
for loc, col, e, s in (((-3, -3.4, 3.2), (1, .55, .65), 140, 2), ((3, -3.4, 3.2), (.5, .75, 1), 150, 2), ((0, -2.5, 4.2), (1, 1, 1), 120, 2.5), ((0, 2.5, 1.2), (.55, .3, 1), 160, 2)):
    l = bpy.data.lights.new('l', 'AREA'); l.energy, l.color, l.size = e, col, s; o = bpy.data.objects.new('l', l); sc.collection.objects.link(o); o.location = loc; o.rotation_euler = (Vector((0, 0, .7)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam; cam.data.lens = 26; cam.location = (0, -4.25, 1.05); cam.rotation_euler = (math.radians(89), 0, 0)

FOOT = .12; import mathutils.noise as Nz
def pose(t):
    gone = M.leave(t); far, kick, _ = M.small(t); y_top = FOOT + M.HANG + kick
    for i, (o, x, eb, bb, col) in enumerate(big):
        h, turn, size, flash = M.big(i, t); s = max(size, .0001); dirv = -1 if i < 3 else 0 if i == 3 else 1
        o.location = (x * M.spread(i, t) * (1 + gone * 1.3), -gone * 5.5 - .15 * (1 - size), FOOT + h + gone * (.5 if i % 2 else -.35)); o.rotation_euler = (math.radians(-gone * 60), math.radians(turn), math.radians(dirv * gone * 40)); o.scale = (s, s, s); glow(eb, 5 + 26 * flash); glow(bb, .05 + 1.3 * flash)
    for i, (o, x) in enumerate(words): f = max(far, 0) ** 1.4; o.location = (x * (1 + gone * 1.2), 11 * f - max(-far, 0) * .5 - gone * 5.5, y_top + .02 + gone * 1.1 - .6 * f); o.scale = ((1.0 if t > 0 else .0001),) * 3; o.rotation_euler = (math.radians(gone * 40), 0, 0)
    glow(sb, 3.2 + 9 * math.exp(-max(t - M.IN, 0) * 7) * (t > M.IN * .8))
    for o, b, i in tun:
        o.location.y = 4.2 + ((i * 1.7 - t * 3.4) % 27.2); o.rotation_euler.y = .06 * i + t * .12; fade = min(max((31 - o.location.y) / 12, 0), 1) * min((o.location.y - 4.2) / 1.5, 1); glow(b, (.34 + .5 * math.exp(-max(t - M.land(3), 0) * 3) * (t > M.land(3))) * fade * M.ease(t / .5))
    full = M.ease((t - M.DROP) / (M.land(6) - M.DROP)); glow(gb, (.25 + 2.6 * full + 5 * math.exp(-max(t - M.land(6), 0) * 4) * (t > M.land(6))) * M.ease(t / .4)); gauge.rotation_euler.y = t * .10; gauge.scale = (1 + gone * .9,) * 3
    on = M.ease((t - .50) / .12) * (1 - M.ease((t - M.land(6) + .02) / .35)); half = .92 * M.ease((t - .46) / .28)
    for o, s, k in wires:
        o.hide_render = on < .02
        for j, p in enumerate(s.points):
            u = j / 63; e = math.sin(math.pi * u) ** .6; n = Nz.noise((u * 7 + k * 9, t * 9, k * 3.1)) + .5 * Nz.noise((u * 19, t * 17 + k * 5, 1)); p.co = ((u * 2 - 1) * half, -.06, y_top - .055 + e * n * .085 * on * (1 + .3 * k), 1)
    L = M.ease((t - M.land(3)) / .5) * 3.1; line.scale = (max(L, .001), 1, 1 - gone); line.location = (0, -.13, FOOT - .02); glow(fb, 9 * (t > M.land(3)) * (.25 + math.exp(-max(t - M.land(6), 0) * 3)) * (1 - gone))
    for o, t1, x, v, r, w, life in sparks:
        s = t - t1; o.hide_render = s < 0 or s > life
        if not o.hide_render: z = v.z * s - 4.2 * s * s; o.location = (x + v.x * s, -.2 + v.y * s, FOOT + abs(z)); k = r * (1 - s / life) ** .7; o.scale = (k, k, k * 2.1); o.rotation_euler = w * s
total = int(M.LEN * FPS)
for f in (only if only is not None else range(total)): pose(f / FPS); sc.render.filepath = f'{out}/f{f:04d}.jpg'; bpy.ops.render.render(write_still=True)
print('DONE', total)
