"""
process_relics_vfx.py - Slices dark_fantasy_relics_vfx_8f into 8 crisp 512x512 alpha-matted PNGs
with ZERO green halo into Resources/Smash/DarkFantasy2D/VFX/.
"""
import os
import bpy
import numpy as np

BRAIN = r"C:\Users\Захар\.gemini\antigravity\brain\a1dd7b2c-198a-4cf1-9fdd-d49d9373925b"
VFX_OUT = r"F:\007\Assets\_Game\Resources\Smash\DarkFantasy2D\VFX"
QA_DIR = r"F:\007\Tools\DarkFantasy2D\processed"
os.makedirs(VFX_OUT, exist_ok=True)
os.makedirs(QA_DIR, exist_ok=True)


def load_rgba(path):
    img = bpy.data.images.load(path, check_existing=False)
    w, h = img.size[0], img.size[1]
    arr = np.array(img.pixels[:], dtype=np.float32).reshape((h, w, 4))
    bpy.data.images.remove(img)
    return arr[::-1, :, :].copy()


def save_rgba(arr, path):
    h, w, _ = arr.shape
    bot = np.clip(arr[::-1, :, :], 0.0, 1.0).astype(np.float32)
    img = bpy.data.images.new("_TmpV", width=w, height=h, alpha=True)
    img.pixels.foreach_set(bot.ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def key_green(arr, lo=0.05, hi=0.22):
    r, g, b = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2]
    m = np.maximum(r, b)
    a = 1.0 - np.clip(((g - m) - lo) / max(1e-4, hi - lo), 0.0, 1.0)
    a = np.where(a < 0.08, 0.0, a)
    # Strong warm despill so fire sparks & smoke edges NEVER carry a yellow-green chroma cast!
    g_clean = np.minimum(g, np.maximum(r * 0.86, b * 0.96))
    out = np.zeros_like(arr)
    out[:, :, 0] = r
    out[:, :, 1] = g_clean
    out[:, :, 2] = b
    out[:, :, 3] = a
    return out


def resize_rgba(arr, nw, nh):
    sh, sw, _ = arr.shape
    ys = np.linspace(0, sh - 1, nh, dtype=np.float32)
    xs = np.linspace(0, sw - 1, nw, dtype=np.float32)
    x0 = np.floor(xs).astype(np.int32)
    y0 = np.floor(ys).astype(np.int32)
    x1 = np.minimum(x0 + 1, sw - 1)
    y1 = np.minimum(y0 + 1, sh - 1)
    wx = (xs - x0)[None, :, None]
    wy = (ys - y0)[:, None, None]
    pm = arr.copy()
    pm[:, :, :3] *= pm[:, :, 3:4]
    top = pm[y0][:, x0] * (1.0 - wx) + pm[y0][:, x1] * wx
    bot = pm[y1][:, x0] * (1.0 - wx) + pm[y1][:, x1] * wx
    res = top * (1.0 - wy) + bot * wy
    a = res[:, :, 3:4]
    safe = np.where(a > 1e-4, a, 1.0)
    res[:, :, :3] = np.where(a > 1e-4, res[:, :, :3] / safe, 0.0)
    return np.clip(res, 0.0, 1.0)


def alpha_comp(dst, src, x, y):
    dh, dw, _ = dst.shape
    sh, sw, _ = src.shape
    x0, y0 = max(0, x), max(0, y)
    x1, y1 = min(dw, x + sw), min(dh, y + sh)
    if x0 >= x1 or y0 >= y1:
        return
    sp = src[y0 - y:y1 - y, x0 - x:x1 - x]
    dp = dst[y0:y1, x0:x1]
    sa, da = sp[:, :, 3:4], dp[:, :, 3:4]
    oa = sa + da * (1.0 - sa)
    safe = np.where(oa > 1e-5, oa, 1.0)
    dst[y0:y1, x0:x1, :3] = np.where(oa > 1e-5, (sp[:, :, :3] * sa + dp[:, :, :3] * da * (1.0 - sa)) / safe, 0.0)
    dst[y0:y1, x0:x1, 3:4] = oa


def main():
    raw = load_rgba(os.path.join(BRAIN, "dark_fantasy_relics_vfx_8f_1796898098445.jpg"))
    rgba = key_green(raw)
    h, w, _ = rgba.shape
    cw, ch = w // 4, h // 2
    names = [
        "Relic_BloodChalice.png",
        "Relic_BurningSkull.png",
        "Relic_RavenVial.png",
        "Relic_ReliquaryCross.png",
        "Relic_AlchemicalBomb.png",
        "VFX_InkSmoke.png",
        "VFX_OccultSigil.png",
        "VFX_CursedBolt.png",
    ]
    qa = np.zeros((560, 1120, 4), dtype=np.float32)
    qa[:, :, :3] = (0.08, 0.06, 0.07)
    qa[:, :, 3] = 1.0
    size = 512

    for idx, fname in enumerate(names):
        r, c = idx // 4, idx % 4
        cell = rgba[r * ch:(r + 1) * ch, c * cw:(c + 1) * cw]
        ys, xs = np.where(cell[:, :, 3] > 0.14)
        x0, x1 = max(0, int(xs.min()) - 4), min(cw, int(xs.max()) + 5)
        y0, y1 = max(0, int(ys.min()) - 4), min(ch, int(ys.max()) + 5)
        crop = cell[y0:y1, x0:x1]
        sc = (size - 28) / max(1.0, float(max(crop.shape[0], crop.shape[1])))
        nw, nh = max(1, int(round(crop.shape[1] * sc))), max(1, int(round(crop.shape[0] * sc)))
        res = resize_rgba(crop, nw, nh)
        canvas = np.zeros((size, size, 4), dtype=np.float32)
        alpha_comp(canvas, res, (size - nw) // 2, (size - nh) // 2)
        dst = os.path.join(VFX_OUT, fname)
        save_rgba(canvas, dst)
        print(f"[RelicsVFX] Saved {fname}")
        alpha_comp(qa, resize_rgba(canvas, 256, 256), 16 + c * 272, 16 + r * 272)

    save_rgba(qa, os.path.join(QA_DIR, "qa_relics_vfx.png"))
    print("[RelicsVFX] Saved QA check!")


if __name__ == "__main__":
    main()
