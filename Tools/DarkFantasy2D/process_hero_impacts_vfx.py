"""
process_hero_impacts_vfx.py - Slices the two new unique per-fighter attack/impact VFX sheets
into 12 crisp 512x512 alpha-matted PNGs (zero green halo) in Resources/Smash/DarkFantasy2D/VFX/.
Runs via Blender Python (bpy + numpy).
"""
import os
import sys
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from img_io import load_rgba, save_rgba

BRAIN = r"C:\Users\Захар\.gemini\antigravity\brain\bdade529-1eb5-4769-b626-0edf15313fa4"
VFX_OUT = r"F:\007\Assets\_Game\Resources\Smash\DarkFantasy2D\VFX"
QA_DIR = r"F:\007\Tools\DarkFantasy2D\processed"
os.makedirs(VFX_OUT, exist_ok=True)
os.makedirs(QA_DIR, exist_ok=True)


def key_green(arr, lo=0.05, hi=0.22):
    r, g, b = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2]
    m = np.maximum(r, b)
    a = 1.0 - np.clip(((g - m) - lo) / max(1e-4, hi - lo), 0.0, 1.0)
    a = np.where(a < 0.08, 0.0, a)
    # Clean despill so bright ice/gold/fire never carry any green edge halo!
    g_clean = np.minimum(g, np.maximum(r * 0.90, b * 0.96))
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


def slice_and_save(sheet_path, cols, rows, names, saved_canvases):
    raw = load_rgba(sheet_path)
    rgba = key_green(raw)
    h, w, _ = rgba.shape
    cw, ch = w // cols, h // rows
    size = 512

    for idx, fname in enumerate(names):
        r, c = idx // cols, idx % cols
        cell = rgba[r * ch:(r + 1) * ch, c * cw:(c + 1) * cw]
        ys, xs = np.where(cell[:, :, 3] > 0.14)
        if len(xs) == 0:
            print(f"[WARN] Empty cell for {fname}")
            continue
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
        saved_canvases.append((fname, canvas))
        print(f"[HeroImpacts] Saved {fname}")


def main():
    saved = []
    slice_and_save(
        os.path.join(BRAIN, "hero_impacts_vfx_1_8f_1797222857292.jpg"),
        4, 2,
        [
            "VFX_Impact_Titan.png",
            "VFX_Impact_Spark.png",
            "VFX_Impact_Arcanus.png",
            "VFX_Impact_Phantom.png",
            "VFX_Impact_Valkyrie.png",
            "VFX_Impact_Pyro.png",
            "VFX_Impact_Frost.png",
            "VFX_Impact_Vector.png",
        ],
        saved,
    )
    slice_and_save(
        os.path.join(BRAIN, "vfx_darkfantasy_sheet_2x2_1797222931017.jpg"),
        2, 2,
        [
            "VFX_Impact_Chronos.png",
            "VFX_Impact_Berserk.png",
            "VFX_ClawSwipe.png",
            "VFX_HammerArc.png",
        ],
        saved,
    )

    # 4x3 QA collage on dark cathedral slate so every alpha edge is verified!
    qa = np.zeros((3 * 272 + 16, 4 * 272 + 16, 4), dtype=np.float32)
    qa[:, :, :3] = (0.08, 0.06, 0.07)
    qa[:, :, 3] = 1.0
    for idx, (_, canvas) in enumerate(saved):
        r, c = idx // 4, idx % 4
        alpha_comp(qa, resize_rgba(canvas, 256, 256), 16 + c * 272, 16 + r * 272)
    qa_path = os.path.join(QA_DIR, "qa_hero_impacts_vfx.png")
    save_rgba(qa, qa_path)
    print(f"[HeroImpacts] Saved QA collage: {qa_path}")


if __name__ == "__main__":
    main()
