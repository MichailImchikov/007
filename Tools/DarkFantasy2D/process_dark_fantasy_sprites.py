"""
process_dark_fantasy_sprites.py - Chroma-key alpha matting, green-spill suppression,
feet-aligned uniform 4x2 sprite sheet packing, and VFX/Arena slicing for Unity 2D!
Runs cleanly inside Blender's built-in Python (bpy + numpy, zero external deps).
"""
import os
import bpy
import numpy as np

BRAIN = r"C:\Users\Захар\.gemini\antigravity\brain\a1dd7b2c-198a-4cf1-9fdd-d49d9373925b"
OUT_ROOT = r"F:\007\Assets\_Game\Resources\Smash\DarkFantasy2D"
QA_DIR = r"F:\007\Tools\DarkFantasy2D\processed"

os.makedirs(os.path.join(OUT_ROOT, "Fighters"), exist_ok=True)
os.makedirs(os.path.join(OUT_ROOT, "Arena"), exist_ok=True)
os.makedirs(os.path.join(OUT_ROOT, "VFX"), exist_ok=True)
os.makedirs(QA_DIR, exist_ok=True)


def load_rgba_topdown(path: str) -> np.ndarray:
    """Loads an image via bpy as top-down float32 RGBA array [0..1], shape (H, W, 4)."""
    img = bpy.data.images.load(path, check_existing=False)
    w, h = img.size[0], img.size[1]
    arr = np.array(img.pixels[:], dtype=np.float32).reshape((h, w, 4))
    bpy.data.images.remove(img)
    return arr[::-1, :, :].copy()  # flip from Blender bottom-up to top-down


def save_rgba_topdown(arr: np.ndarray, out_path: str):
    """Saves top-down float32 RGBA array [0..1] to PNG via bpy."""
    h, w, _ = arr.shape
    bot_up = np.clip(arr[::-1, :, :], 0.0, 1.0).astype(np.float32)
    img = bpy.data.images.new("_TmpOut", width=w, height=h, alpha=True)
    img.pixels.foreach_set(bot_up.ravel())
    img.filepath_raw = out_path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def resize_rgba(arr: np.ndarray, nw: int, nh: int) -> np.ndarray:
    """High-quality bilinear/box resize using numpy vectorized coordinates."""
    sh, sw, _ = arr.shape
    if sh == nh and sw == nw:
        return arr.copy()
    # Clean vectorized bilinear interpolation (fast & smooth on RGBA!)
    ys = np.linspace(0, sh - 1, nh, dtype=np.float32)
    xs = np.linspace(0, sw - 1, nw, dtype=np.float32)
    y0 = np.floor(ys).astype(np.int32)
    x0 = np.floor(xs).astype(np.int32)
    y1 = np.minimum(y0 + 1, sh - 1)
    x1 = np.minimum(x0 + 1, sw - 1)
    wy = (ys - y0)[:, None, None]
    wx = (xs - x0)[None, :, None]

    # Premultiply alpha before interpolation to avoid dark fringes, then unpremultiply!
    pm = arr.copy()
    pm[:, :, :3] *= pm[:, :, 3:4]
    top = pm[y0][:, x0] * (1.0 - wx) + pm[y0][:, x1] * wx
    bot = pm[y1][:, x0] * (1.0 - wx) + pm[y1][:, x1] * wx
    res = top * (1.0 - wy) + bot * wy
    a = res[:, :, 3:4]
    safe_a = np.where(a > 1e-4, a, 1.0)
    res[:, :, :3] = np.where(a > 1e-4, res[:, :, :3] / safe_a, 0.0)
    return np.clip(res, 0.0, 1.0)


def alpha_composite(dst: np.ndarray, src: np.ndarray, x: int, y: int):
    """Composites top-down RGBA `src` onto `dst` at (x, y)."""
    dh, dw, _ = dst.shape
    sh, sw, _ = src.shape
    x0, y0 = max(0, x), max(0, y)
    x1, y1 = min(dw, x + sw), min(dh, y + sh)
    if x0 >= x1 or y0 >= y1:
        return
    sx0, sy0 = x0 - x, y0 - y
    sx1, sy1 = sx0 + (x1 - x0), sy0 + (y1 - y0)

    s_patch = src[sy0:sy1, sx0:sx1]
    d_patch = dst[y0:y1, x0:x1]
    sa = s_patch[:, :, 3:4]
    da = d_patch[:, :, 3:4]
    out_a = sa + da * (1.0 - sa)
    safe_a = np.where(out_a > 1e-5, out_a, 1.0)
    out_rgb = (s_patch[:, :, :3] * sa + d_patch[:, :, :3] * da * (1.0 - sa)) / safe_a
    dst[y0:y1, x0:x1, :3] = np.where(out_a > 1e-5, out_rgb, 0.0)
    dst[y0:y1, x0:x1, 3:4] = out_a


def chroma_key_despill(arr: np.ndarray, lo=0.07, hi=0.29) -> np.ndarray:
    """
    Removes bright chroma-key green (#00FF00) cleanly with smooth anti-aliased alpha
    and full green-spill suppression (ZERO neon green fringe on Darkest Dungeon black ink!).
    """
    r, g, b = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2]
    max_rb = np.maximum(r, b)
    green_excess = g - max_rb

    alpha = 1.0 - np.clip((green_excess - lo) / max(1e-4, hi - lo), 0.0, 1.0)
    alpha = np.where(alpha < 0.05, 0.0, alpha)

    # Despill: Darkest Dungeon art has iron, crimson blood, parchment, leather, amber — ZERO bright green!
    g_clean = np.minimum(g, max_rb * 0.985)
    out = np.zeros_like(arr)
    out[:, :, 0] = r
    out[:, :, 1] = g_clean
    out[:, :, 2] = b
    out[:, :, 3] = alpha
    return out


def process_fighter_sheet(src_path: str, dst_path: str, cell_size=512, cols=4, rows=2) -> np.ndarray:
    raw = load_rgba_topdown(src_path)
    rgba = chroma_key_despill(raw)
    h, w, _ = rgba.shape
    cw, ch = w // cols, h // rows

    crops, bboxes = [], []
    for r in range(rows):
        for c in range(cols):
            cell = rgba[r * ch:(r + 1) * ch, c * cw:(c + 1) * cw]
            ys, xs = np.where(cell[:, :, 3] > 0.16)
            if len(xs) == 0:
                crops.append(cell)
                bboxes.append((0, 0, cw, ch))
                continue
            x0, x1 = max(0, int(xs.min()) - 2), min(cw, int(xs.max()) + 3)
            y0, y1 = max(0, int(ys.min()) - 2), min(ch, int(ys.max()) + 3)
            crops.append(cell[y0:y1, x0:x1])
            bboxes.append((x0, y0, x1, y1))

    stand_heights = [b[3] - b[1] for b in bboxes[:4]]
    ref_h = float(np.median(stand_heights))
    scale = (cell_size * 0.78) / max(1.0, ref_h)

    max_dim = max(max(cr.shape[1], cr.shape[0]) for cr in crops)
    if max_dim * scale > cell_size - 16:
        scale = (cell_size - 16) / max(1.0, max_dim)

    sheet = np.zeros((cell_size * rows, cell_size * cols, 4), dtype=np.float32)
    feet_y = cell_size - 20

    for idx, cr in enumerate(crops):
        r, c = idx // cols, idx % cols
        nh = max(1, int(round(cr.shape[0] * scale)))
        nw = max(1, int(round(cr.shape[1] * scale)))
        resized = resize_rgba(cr, nw, nh)

        # Anchor horizontally by lower torso/legs median X so attacks lunge forward naturally!
        low_band = resized[int(nh * 0.45):, :, 3]
        _, lxs = np.where(low_band > 0.18)
        anchor_x = int(round(float(np.median(lxs)))) if len(lxs) > 10 else (nw // 2)

        px = c * cell_size + (cell_size // 2 - anchor_x)
        px = max(c * cell_size + 4, min((c + 1) * cell_size - nw - 4, px))
        py = r * cell_size + (feet_y - nh - (18 if idx == 4 else 0))
        py = max(r * cell_size + 4, min((r + 1) * cell_size - nh - 4, py))

        alpha_composite(sheet, resized, px, py)

    save_rgba_topdown(sheet, dst_path)
    print(f"[Sprites] Saved normalized 4x2 sheet: {dst_path} ({sheet.shape[1]}x{sheet.shape[0]}, scale={scale:.3f})")
    return sheet


def process_portrait(src_path: str, dst_path: str, size=512):
    arr = load_rgba_topdown(src_path)
    arr[:, :, 3] = 1.0
    res = resize_rgba(arr, size, size)
    save_rgba_topdown(res, dst_path)
    print(f"[Sprites] Saved portrait: {dst_path}")
    return res


def process_stone_platform(src_path: str, dst_path: str):
    raw = load_rgba_topdown(src_path)
    rgba = chroma_key_despill(raw, lo=0.06, hi=0.27)
    ys, xs = np.where(rgba[:, :, 3] > 0.16)
    y0, y1 = max(0, int(ys.min()) - 2), min(rgba.shape[0], int(ys.max()) + 3)
    x0, x1 = max(0, int(xs.min())), min(rgba.shape[1], int(xs.max()) + 1)
    crop = rgba[y0:y1, x0:x1]
    save_rgba_topdown(crop, dst_path)
    print(f"[Sprites] Saved stone platform: {dst_path} ({crop.shape[1]}x{crop.shape[0]})")
    return crop


def process_vfx_sheet(src_path: str, out_dir: str, size=512):
    raw = load_rgba_topdown(src_path)
    rgba = chroma_key_despill(raw, lo=0.06, hi=0.27)
    h, w, _ = rgba.shape
    hh, hw = h // 2, w // 2
    specs = [
        ("VFX_BloodSplash.png",      (0,  0,  hw, hh)),
        ("VFX_InkSlash.png",         (hw, 0,  w,  hh)),
        ("VFX_BloodPool.png",        (0,  hh, hw, h)),
        ("VFX_InquisitionCross.png", (hw, hh, w,  h)),
    ]
    outs = []
    for fname, (bx0, by0, bx1, by1) in specs:
        cell = rgba[by0:by1, bx0:bx1]
        ys, xs = np.where(cell[:, :, 3] > 0.14)
        if len(xs) > 0:
            x0, x1 = max(0, int(xs.min()) - 4), min(cell.shape[1], int(xs.max()) + 5)
            y0, y1 = max(0, int(ys.min()) - 4), min(cell.shape[0], int(ys.max()) + 5)
            crop = cell[y0:y1, x0:x1]
        else:
            crop = cell
        sc = (size - 32) / max(1.0, max(crop.shape[1], crop.shape[0]))
        nw, nh = max(1, int(round(crop.shape[1] * sc))), max(1, int(round(crop.shape[0] * sc)))
        res = resize_rgba(crop, nw, nh)
        canvas = np.zeros((size, size, 4), dtype=np.float32)
        alpha_composite(canvas, res, (size - nw) // 2, (size - nh) // 2)
        dst = os.path.join(out_dir, fname)
        save_rgba_topdown(canvas, dst)
        print(f"[Sprites] Saved VFX: {dst}")
        outs.append(canvas)
    return outs


def main():
    inq_sheet = process_fighter_sheet(
        os.path.join(BRAIN, "inquisitor_sheet_1796877206974.jpg"),
        os.path.join(OUT_ROOT, "Fighters", "Ronin_Sheet.png"),
    )
    exe_sheet = process_fighter_sheet(
        os.path.join(BRAIN, "executioner_sheet_1796877116310.jpg"),
        os.path.join(OUT_ROOT, "Fighters", "Titan_Sheet.png"),
    )
    process_portrait(
        os.path.join(BRAIN, "inquisitor_portrait_1796877239612.jpg"),
        os.path.join(OUT_ROOT, "Fighters", "Ronin_Portrait.png"),
    )
    process_portrait(
        os.path.join(BRAIN, "executioner_portrait_1796877088533.jpg"),
        os.path.join(OUT_ROOT, "Fighters", "Titan_Portrait.png"),
    )
    bg = load_rgba_topdown(os.path.join(BRAIN, "arena_cathedral_bg_1796877076631.jpg"))
    bg[:, :, 3] = 1.0
    bg_dst = os.path.join(OUT_ROOT, "Arena", "Cathedral_BG.png")
    save_rgba_topdown(bg, bg_dst)
    print(f"[Sprites] Saved cathedral BG: {bg_dst} ({bg.shape[1]}x{bg.shape[0]})")

    plat = process_stone_platform(
        os.path.join(BRAIN, "arena_platform_stone_1796877147336.jpg"),
        os.path.join(OUT_ROOT, "Arena", "Stone_Platform.png"),
    )
    vfx_imgs = process_vfx_sheet(
        os.path.join(BRAIN, "vfx_blood_sheet_1796877106148.jpg"),
        os.path.join(OUT_ROOT, "VFX"),
    )

    # Dark-backdrop QA composite to visually verify ZERO green fringe!
    qa = np.zeros((900, 1600, 4), dtype=np.float32)
    qa[:, :, :3] = (0.08, 0.06, 0.07)
    qa[:, :, 3] = 1.0
    alpha_composite(qa, resize_rgba(inq_sheet, 780, 390), 10, 10)
    alpha_composite(qa, resize_rgba(exe_sheet, 780, 390), 810, 10)
    alpha_composite(qa, resize_rgba(plat, 900, 180), 10, 420)
    for i, vi in enumerate(vfx_imgs):
        alpha_composite(qa, resize_rgba(vi, 220, 220), 10 + i * 240, 640)
    qa_path = os.path.join(QA_DIR, "qa_alpha_check.png")
    save_rgba_topdown(qa, qa_path)
    print(f"[Sprites] Saved QA alpha check: {qa_path}")


if __name__ == "__main__":
    main()
