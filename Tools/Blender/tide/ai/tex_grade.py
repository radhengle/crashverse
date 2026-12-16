# Grades a TRELLIS baked texture toward the goal image's palette: Lab a/b mean/std transfer (lightness: contrast lift, 25% toward the goal mean) from the (background-removed) goal
# crop onto the texels the mesh actually uses (UV coverage mask), a small chroma/contrast lift, then edge dilation so the
# atlas charts don't bleed dark seams under bilinear filtering / mip-maps.
# Usage: python3 tex_grade.py <mesh.glb with UVs> <texture.png in/out> <reference crop RGBA.png> [chroma=1.15] [contrast=1.1]
import sys, numpy as np, trimesh, cv2
from PIL import Image, ImageDraw
glb, tex, ref = sys.argv[1:4]
chroma = float(sys.argv[4]) if len(sys.argv) > 4 else 1.15
contrast = float(sys.argv[5]) if len(sys.argv) > 5 else 1.1
im = np.asarray(Image.open(tex).convert('RGB')).astype(np.float32) / 255.0
H, W = im.shape[:2]
s = trimesh.load(glb); m = list(s.geometry.values())[0]
uv = m.visual.uv; mask = Image.new('L', (W, H), 0); d = ImageDraw.Draw(mask)
for f in m.faces:
    pts = [(uv[i][0] * W, (1 - uv[i][1]) * H) for i in f]
    d.polygon(pts, fill=255)
mask = np.asarray(mask) > 0
r = np.asarray(Image.open(ref).convert('RGBA')).astype(np.float32) / 255.0
rm = r[..., 3] > 0.6
def lab(x): return cv2.cvtColor(x.astype(np.float32), cv2.COLOR_RGB2LAB)
def rgb(x): return np.clip(cv2.cvtColor(x.astype(np.float32), cv2.COLOR_LAB2RGB), 0, 1)
L = lab(im); R = lab(r[..., :3])
src = L[mask]; dst = R[rm]
ms, ss = src.mean(0), src.std(0) + 1e-4; md, sd = dst.mean(0), dst.std(0) + 1e-4
out = L.copy()
# hue/chroma follow the goal crop; lightness keeps the bake's mean (the game's sun and grading already lift it) with more contrast
out[..., 1:] = ((L[..., 1:] - ms[1:]) / ss[1:] * sd[1:] + md[1:]) * chroma
out[..., 0] = (L[..., 0] - ms[0]) * contrast + ms[0] + 0.25 * (md[0] - ms[0])
res = rgb(out)
res[~mask] = 0
# dilate the charts outward (16 px) so seams sample real colour
m8 = mask.astype(np.uint8)
acc = res.copy(); cur = m8.copy()
k = np.ones((3, 3), np.uint8)
for _ in range(16):
    grown = cv2.dilate(cur, k)
    ring = (grown > 0) & (cur == 0)
    if not ring.any(): break
    s3 = cv2.blur(acc * cur[..., None], (3, 3)); c3 = cv2.blur(cur.astype(np.float32), (3, 3))
    acc[ring] = (s3[ring] / np.maximum(c3[ring], 1e-4)[:, None])
    cur = grown
Image.fromarray((np.clip(acc, 0, 1) * 255).astype(np.uint8)).save(tex)
print('graded', tex, 'texels', int(mask.sum()), 'src L/a/b', ms.round(1), '-> ref', md.round(1))
