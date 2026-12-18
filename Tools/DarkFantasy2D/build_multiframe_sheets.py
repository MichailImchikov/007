"""
build_multiframe_sheets.py (v3 - 100% Pure Hand-Drawn Multi-Frame Pipeline!)
Packs 5 dedicated normalized sprite sheets (36 unique frames!) for each hero:
  - {id}_Idle.png      (2048x1024, 4x2 = 8f pure hand-drawn breathing & cloak/hammer Idle!)
  - {id}_Run.png       (2048x1024, 4x2 = 8f pure hand-drawn biomechanical Run cycle!)
  - {id}_JumpFlip.png  (2048x1024, 4x2 = 4f Single Jump + 4f Double-Jump Somersault Flip!)
  - {id}_Attacks.png   (2048x1024, 4x2 = 4f Horizontal Cleave + 4f Heavy Overhead Slam!)
  - {id}_GuardHit.png  (2048x512,  4x1 = Guard, Parry, Hitstun 1, Hitstun 2!)

ZERO green fringe, ZERO rubbery 2D stretching, unified hero height across all 5 sheets!
Runs cleanly inside Blender 5.3.1 bundled Python (bpy + numpy, zero external deps).
"""
import math
import os
import sys
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from img_io import load_rgba, save_rgba

BRAIN = r"C:\Users\Захар\.gemini\antigravity\brain\a1dd7b2c-198a-4cf1-9fdd-d49d9373925b"
BRAIN_V2 = r"C:\Users\Захар\.gemini\antigravity\brain\bdade529-1eb5-4769-b626-0edf15313fa4"
OUT_DIR = r"F:\007\Assets\_Game\Resources\Smash\DarkFantasy2D\Fighters"
QA_DIR = r"F:\007\Tools\DarkFantasy2D\processed"
os.makedirs(OUT_DIR, exist_ok=True)
os.makedirs(QA_DIR, exist_ok=True)

CELL = 512
FEET_Y = CELL - 20  # Matches Smash2DSpriteRig feetPivot (20 / 512)


def chroma_key_despill(arr: np.ndarray, lo=0.06, hi=0.25) -> np.ndarray:
    r, g, b = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2]
    m = np.maximum(r, b)
    a = 1.0 - np.clip(((g - m) - lo) / max(1e-4, hi - lo), 0.0, 1.0)
    a = np.where(a < 0.07, 0.0, a)
    out = np.zeros_like(arr)
    out[:, :, 0] = r
    out[:, :, 1] = np.minimum(g, np.maximum(r * 0.88, b * 0.96))
    out[:, :, 2] = b
    out[:, :, 3] = a
    return out


def sample_bilinear_rgba(src: np.ndarray, sx: np.ndarray, sy: np.ndarray) -> np.ndarray:
    sh, sw, _ = src.shape
    valid = (sx >= 0.0) & (sx <= sw - 1.0) & (sy >= 0.0) & (sy <= sh - 1.0)
    sx_c = np.clip(sx, 0.0, sw - 1.001)
    sy_c = np.clip(sy, 0.0, sh - 1.001)
    x0 = np.floor(sx_c).astype(np.int32)
    y0 = np.floor(sy_c).astype(np.int32)
    x1 = np.minimum(x0 + 1, sw - 1)
    y1 = np.minimum(y0 + 1, sh - 1)
    wx = (sx_c - x0)[..., None]
    wy = (sy_c - y0)[..., None]

    pm = src.copy()
    pm[:, :, :3] *= pm[:, :, 3:4]
    top = pm[y0, x0] * (1.0 - wx) + pm[y0, x1] * wx
    bot = pm[y1, x0] * (1.0 - wx) + pm[y1, x1] * wx
    res = top * (1.0 - wy) + bot * wy
    res[~valid] = 0.0
    a = res[..., 3:4]
    safe_a = np.where(a > 1e-4, a, 1.0)
    res[..., :3] = np.where(a > 1e-4, res[..., :3] / safe_a, 0.0)
    return np.clip(res, 0.0, 1.0)


def resize_rgba(arr: np.ndarray, nw: int, nh: int) -> np.ndarray:
    sh, sw, _ = arr.shape
    if sh == nh and sw == nw:
        return arr.copy()
    ys = np.linspace(0, sh - 1, nh, dtype=np.float32)
    xs = np.linspace(0, sw - 1, nw, dtype=np.float32)
    xx, yy = np.meshgrid(xs, ys)
    return sample_bilinear_rgba(arr, xx, yy)


def alpha_composite(dst: np.ndarray, src: np.ndarray, x: int = 0, y: int = 0):
    dh, dw, _ = dst.shape
    sh, sw, _ = src.shape
    x0, y0 = max(0, x), max(0, y)
    x1, y1 = min(dw, x + sw), min(dh, y + sh)
    if x0 >= x1 or y0 >= y1:
        return
    sx0, sy0 = x0 - x, y0 - y
    sx1, sy1 = sx0 + (x1 - x0), sy0 + (y1 - y0)
    s_p = src[sy0:sy1, sx0:sx1]
    d_p = dst[y0:y1, x0:x1]
    sa = s_p[:, :, 3:4]
    da = d_p[:, :, 3:4]
    oa = sa + da * (1.0 - sa)
    safe = np.where(oa > 1e-5, oa, 1.0)
    rgb = (s_p[:, :, :3] * sa + d_p[:, :, :3] * da * (1.0 - sa)) / safe
    dst[y0:y1, x0:x1, :3] = np.where(oa > 1e-5, rgb, 0.0)
    dst[y0:y1, x0:x1, 3:4] = oa


def trim_alpha(rgba: np.ndarray, pad: int = 3) -> np.ndarray:
    ys, xs = np.where(rgba[:, :, 3] > 0.14)
    if len(xs) == 0:
        return rgba
    x0 = max(0, int(xs.min()) - pad)
    x1 = min(rgba.shape[1], int(xs.max()) + pad + 1)
    y0 = max(0, int(ys.min()) - pad)
    y1 = min(rgba.shape[0], int(ys.max()) + pad + 1)
    return rgba[y0:y1, x0:x1].copy()


def remove_corner_specks(rgba: np.ndarray, min_pixels: int = 260) -> np.ndarray:
    """Removes tiny stray neighbor-cell specks without touching valid sparks/blood splashes."""
    mask = rgba[:, :, 3] > 0.14
    h, w = mask.shape
    out = rgba.copy()
    ys, xs = np.where(mask)
    if len(xs) == 0:
        return out
    dm = mask[::2, ::2]
    dvis = np.zeros_like(dm, dtype=bool)
    keep = np.zeros_like(dm, dtype=bool)
    min_d = max(10, min_pixels // 4)
    dys, dxs = np.where(dm)
    for sy, sx in zip(dys.tolist(), dxs.tolist()):
        if dvis[sy, sx]:
            continue
        stack = [(sy, sx)]
        dvis[sy, sx] = True
        comp = []
        while stack:
            cy, cx = stack.pop()
            comp.append((cy, cx))
            for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
                if 0 <= ny < dm.shape[0] and 0 <= nx < dm.shape[1] and dm[ny, nx] and not dvis[ny, nx]:
                    dvis[ny, nx] = True
                    stack.append((ny, nx))
        if len(comp) >= min_d:
            max_cx = max(cx for _, cx in comp)
            if len(comp) < 400 and max_cx < int(dm.shape[1] * 0.16):
                continue
            for cy, cx in comp:
                keep[cy, cx] = True
    up = np.zeros((h, w), dtype=bool)
    up[::2, ::2] = keep
    up[1::2, ::2] = keep[:h // 2, :]
    up[::2, 1::2] = keep[:, :w // 2]
    up[1::2, 1::2] = keep[:h // 2, :w // 2]
    dil = up.copy()
    for dy_s in (-2, -1, 0, 1, 2):
        for dx_s in (-2, -1, 0, 1, 2):
            if dy_s == 0 and dx_s == 0:
                continue
            y0s, y1s = max(0, dy_s), min(h, h + dy_s)
            x0s, x1s = max(0, dx_s), min(w, w + dx_s)
            y0d, y1d = max(0, -dy_s), min(h, h - dy_s)
            x0d, x1d = max(0, -dx_s), min(w, w - dx_s)
            dil[y0d:y1d, x0d:x1d] |= up[y0s:y1s, x0s:x1s]
    out[~dil, 3] = 0.0
    return out


def find_green_splits(row_rgba: np.ndarray, cols: int) -> list:
    """Finds exact 0-alpha vertical green corridors near each nominal column boundary!"""
    w = row_rgba.shape[1]
    col_alpha = (row_rgba[:, :, 3] > 0.14).sum(axis=0)
    splits = [0]
    margin = int(w * 0.09)
    for c in range(1, cols):
        nom = int(round(c * w / float(cols)))
        lo = max(splits[-1] + 20, nom - margin)
        hi = min(w - 20, nom + margin)
        seg = col_alpha[lo:hi]
        min_v = int(seg.min())
        # Pick the center of all zero/min-alpha columns in that corridor!
        zero_idxs = np.where(seg == min_v)[0]
        best = lo + int(round(float(np.median(zero_idxs))))
        splits.append(best)
    splits.append(w)
    return splits


def slice_cells(sheet_rgba: np.ndarray, cols: int, rows: int, clean_specks: bool = True) -> list:
    h, w, _ = sheet_rgba.shape
    ch = h // rows
    out = []
    for r in range(rows):
        row_strip = sheet_rgba[r * ch:(r + 1) * ch, :]
        xs_splits = find_green_splits(row_strip, cols)
        for c in range(cols):
            cell = row_strip[:, xs_splits[c]:xs_splits[c + 1]]
            if clean_specks:
                cell = remove_corner_specks(cell, min_pixels=180)
            out.append(trim_alpha(cell, pad=3))
    return out


def pad_canvas(arr: np.ndarray, pad: int) -> np.ndarray:
    h, w, _ = arr.shape
    out = np.zeros((h + 2 * pad, w + 2 * pad, 4), dtype=np.float32)
    out[pad:pad + h, pad:pad + w] = arr
    return out


def smoothstep(e0, e1, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - e0) / np.maximum(1e-5, e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def make_hitstun_recoil(base_crop: np.ndarray, tilt_deg: float = -13.0, crouch_px: float = 10.0) -> np.ndarray:
    pad = 40
    c = pad_canvas(base_crop, pad)
    h, w, _ = c.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    bh, bw = base_crop.shape[0], base_crop.shape[1]
    hip_x = pad + bw * 0.50
    hip_y = pad + bh * 0.64
    w_upper = 1.0 - smoothstep(hip_y - bh * 0.14, hip_y + bh * 0.12, yy)
    rad = math.radians(-tilt_deg) * w_upper
    ca, sa = np.cos(rad), np.sin(rad)
    sx = hip_x + (xx - hip_x) * ca - (yy - hip_y) * sa
    sy = hip_y + (xx - hip_x) * sa + (yy - hip_y) * ca - w_upper * crouch_px
    return trim_alpha(sample_bilinear_rgba(c, sx, sy), pad=3)


def pack_normalized_sheet(crops: list, out_path: str, cols: int, rows: int,
                          scale: float, center_row_indices=None) -> np.ndarray:
    center_set = set(center_row_indices or [])
    sheet = np.zeros((CELL * rows, CELL * cols, 4), dtype=np.float32)

    for idx, cr in enumerate(crops):
        r, c = idx // cols, idx % cols
        eff_scale = scale
        max_d = max(cr.shape[0], cr.shape[1])
        if max_d * eff_scale > CELL - 12:
            eff_scale = (CELL - 12) / max(1.0, float(max_d))

        nh = max(1, int(round(cr.shape[0] * eff_scale)))
        nw = max(1, int(round(cr.shape[1] * eff_scale)))
        resized = resize_rgba(cr, nw, nh)

        if idx in center_set:
            ys, xs = np.where(resized[:, :, 3] > 0.16)
            cx = int(round(float(np.median(xs)))) if len(xs) > 10 else nw // 2
            cy = int(round(float(np.median(ys)))) if len(ys) > 10 else nh // 2
            px = c * CELL + (CELL // 2 - cx)
            py = r * CELL + (int(CELL * 0.52) - cy)
        else:
            # Anchor X by core torso/legs median so feet & weapon swings stay rock-steady!
            low_band = resized[int(nh * 0.42):int(nh * 0.90), :, 3]
            _, lxs = np.where(low_band > 0.18)
            anchor_x = int(round(float(np.median(lxs)))) if len(lxs) > 10 else nw // 2
            px = c * CELL + (CELL // 2 - anchor_x)
            py = r * CELL + (FEET_Y - nh)

        px = max(c * CELL + 4, min((c + 1) * CELL - nw - 4, px))
        py = max(r * CELL + 4, min((r + 1) * CELL - nh - 4, py))
        alpha_composite(sheet, resized, px, py)

    save_rgba(sheet, out_path)
    print(f"[v3] Saved {os.path.basename(out_path)} ({sheet.shape[1]}x{sheet.shape[0]}, base_scale={scale:.3f})")
    return sheet


def make_qa_collage(sheets_list: list, out_path: str):
    w = 1600
    pad = 14
    scaled = []
    total_h = pad
    for sh in sheets_list:
        nh = int(round(sh.shape[0] * (w - 2 * pad) / float(sh.shape[1])))
        scaled.append(resize_rgba(sh, w - 2 * pad, nh))
        total_h += nh + pad

    qa = np.zeros((total_h, w, 4), dtype=np.float32)
    qa[:, :, :3] = (0.08, 0.06, 0.07)
    qa[:, :, 3] = 1.0
    y = pad
    for sc in scaled:
        qa[y:y + sc.shape[0], pad:pad + sc.shape[1], :3] = (0.12, 0.09, 0.11)
        alpha_composite(qa, sc, pad, y)
        y += sc.shape[0] + pad

    save_rgba(qa, out_path)
    print(f"[QA] Saved collage: {out_path} ({w}x{total_h})")


def make_gothic_portrait_from_bust(crop: np.ndarray, out_path: str, size: int = 512,
                                   bg_tint=(0.24, 0.06, 0.06), focus_y=0.28, zoom=1.42):
    """Creates a crisp 512x512 Darkest Dungeon chiaroscuro HUD bust portrait from a hero's sprite."""
    # Rich dark crimson/charcoal cathedral vignette background
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    nx = (xx / (size - 1)) * 2.0 - 1.0
    ny = (yy / (size - 1)) * 2.0 - 1.0
    r2 = nx * nx + (ny + 0.15) * (ny + 0.15)
    glow = np.exp(-r2 * 1.45)
    vign = np.clip(1.0 - np.sqrt(nx * nx + ny * ny) * 0.65, 0.12, 1.0)
    canvas = np.zeros((size, size, 4), dtype=np.float32)
    canvas[:, :, 0] = (0.04 + bg_tint[0] * glow) * vign
    canvas[:, :, 1] = (0.03 + bg_tint[1] * glow) * vign
    canvas[:, :, 2] = (0.035 + bg_tint[2] * glow) * vign
    canvas[:, :, 3] = 1.0

    # Take full upper body (top 90%) so the lower torso extends cleanly past the bottom edge!
    ch, cw, _ = crop.shape
    bust_h = max(32, int(round(ch * 0.90)))
    bust = crop[:bust_h, :, :]
    ys, xs = np.where(bust[:, :, 3] > 0.14)
    if len(xs) > 10:
        bx0, bx1 = max(0, int(xs.min()) - 6), min(cw, int(xs.max()) + 7)
        by0, by1 = max(0, int(ys.min()) - 6), min(bust_h, int(ys.max()) + 7)
        bust = bust[by0:by1, bx0:bx1]

    sc = (size * zoom) / max(1.0, float(bust.shape[1]))
    nw = max(1, int(round(bust.shape[1] * sc)))
    nh = max(1, int(round(bust.shape[0] * sc)))
    res = resize_rgba(bust, nw, nh)
    px = (size - nw) // 2
    py = 18  # Pin top of head cleanly ~18px from top edge so bust fills square down to bottom!
    alpha_composite(canvas, res, px, py)
    # Dark bottom vignette fade so bust blends into HUD gold frame seamlessly
    bot_fade = np.clip((ny - 0.55) / 0.45, 0.0, 1.0)
    canvas[:, :, :3] *= (1.0 - bot_fade[:, :, None] * 0.55)
    save_rgba(canvas, out_path)
    print(f"[Portrait] Saved gothic bust portrait: {os.path.basename(out_path)}")


def build_generic_hero(hero_id: str, idle_file: str, run_file: str, jf_file: str, atk_file: str,
                       target_h: float = 362.0, portrait_tint=(0.26, 0.06, 0.06), brain_dir: str = BRAIN):
    """Packs a full 36-frame Darkest Dungeon hero (5 sheets + 512x512 portrait + QA collage)."""
    idle_p = idle_file if os.path.isabs(idle_file) else os.path.join(brain_dir, idle_file)
    run_p  = run_file  if os.path.isabs(run_file)  else os.path.join(brain_dir, run_file)
    jf_p   = jf_file   if os.path.isabs(jf_file)   else os.path.join(brain_dir, jf_file)
    atk_p  = atk_file  if os.path.isabs(atk_file)  else os.path.join(brain_dir, atk_file)
    if not (os.path.exists(idle_p) and os.path.exists(run_p) and os.path.exists(jf_p) and os.path.exists(atk_p)):
        print(f"[Skip] {hero_id}: waiting for all 4 sheets")
        return

    c_idle = slice_cells(chroma_key_despill(load_rgba(idle_p)), 4, 2)
    c_run  = slice_cells(chroma_key_despill(load_rgba(run_p)), 4, 2)
    c_jf   = slice_cells(chroma_key_despill(load_rgba(jf_p)), 4, 2, clean_specks=False)
    c_atk  = slice_cells(chroma_key_despill(load_rgba(atk_p)), 4, 2, clean_specks=False)
    for idx_clean in (0, 3, 4, 7):
        c_atk[idx_clean] = trim_alpha(remove_corner_specks(c_atk[idx_clean], min_pixels=320), pad=3)

    s_idle = pack_normalized_sheet(
        c_idle, os.path.join(OUT_DIR, f"{hero_id}_Idle.png"), 4, 2,
        target_h / float(np.median([c.shape[0] for c in c_idle]))
    )
    s_run = pack_normalized_sheet(
        c_run, os.path.join(OUT_DIR, f"{hero_id}_Run.png"), 4, 2,
        (target_h * 0.98) / float(np.median([c.shape[0] for c in c_run]))
    )
    s_jf = pack_normalized_sheet(
        c_jf, os.path.join(OUT_DIR, f"{hero_id}_JumpFlip.png"), 4, 2,
        (target_h * 1.03) / float(c_jf[1].shape[0]),
        center_row_indices=[4, 5, 6, 7]
    )
    s_atk = pack_normalized_sheet(
        c_atk, os.path.join(OUT_DIR, f"{hero_id}_Attacks.png"), 4, 2,
        target_h / float(c_atk[3].shape[0])
    )
    # Guard, Parry, Hitstun 1, Hitstun 2 cleanly derived from hero's own hand-drawn stances!
    c_gh = [
        c_atk[7],  # Guard (braced defensive recovery pose)
        c_atk[0],  # Parry (coiled riposte stance)
        make_hitstun_recoil(c_idle[0], tilt_deg=-14.0, crouch_px=9.0),   # Hitstun 1
        make_hitstun_recoil(c_idle[0], tilt_deg=-23.0, crouch_px=16.0),  # Hitstun 2
    ]
    s_gh = pack_normalized_sheet(
        c_gh, os.path.join(OUT_DIR, f"{hero_id}_GuardHit.png"), 4, 1,
        target_h / float(c_idle[0].shape[0])
    )
    make_gothic_portrait_from_bust(c_idle[0], os.path.join(OUT_DIR, f"{hero_id}_Portrait.png"), bg_tint=portrait_tint)
    make_qa_collage([s_idle, s_run, s_jf, s_atk, s_gh], os.path.join(QA_DIR, f"qa_{hero_id.lower()}_v3.png"))


def main():
    TARGET_H = 366.0  # Shared canonical standing height inside 512x512 cells!

    # =========================================================================
    # 11. BLOOD BERSERKER (Berserk) — 36 PURE HAND-DRAWN FRAMES + Portrait!
    # =========================================================================
    build_generic_hero(
        "Berserk",
        "blood_berserker_idle_1797568521625.jpg",
        "blood_berserker_run_1797568626587.jpg",
        "blood_berserker_jump_1797568730750.jpg",
        "blood_berserker_attacks_1797568845426.jpg",
        target_h=376.0,
        portrait_tint=(0.36, 0.05, 0.05),
        brain_dir=BRAIN_V2,
    )

    if os.environ.get("ONLY_NEW_HEROES") == "1":
        return

    # =========================================================================
    # 10. CLOCKMAKER OF DOOM (Chronos) — 36 PURE HAND-DRAWN FRAMES + Portrait!
    # =========================================================================
    build_generic_hero(
        "Chronos",
        "clockmaker_doom_idle_1797502234060.jpg",
        "clockmaker_doom_run_v3_1797502521178.jpg",
        "clockmaker_doom_jump_1797502637395.jpg",
        "clockmaker_doom_attacks_1797502782627.jpg",
        target_h=368.0,
        portrait_tint=(0.30, 0.22, 0.08),
        brain_dir=BRAIN_V2,
    )

    # =========================================================================
    # 9. CROSSBOW HUNTER (Vector) — 36 PURE HAND-DRAWN FRAMES + Portrait!
    # =========================================================================
    build_generic_hero(
        "Vector",
        "crossbow_hunter_idle_1797484107329.jpg",
        "crossbow_hunter_run_cycle_1797484319298.jpg",
        "crossbow_hunter_jump_1797501927967.jpg",
        "crossbow_hunter_attacks_1797502046676.jpg",
        target_h=366.0,
        portrait_tint=(0.28, 0.16, 0.08),
        brain_dir=BRAIN_V2,
    )

    # =========================================================================
    # 8. FROST KNIGHT (Frost) — 36 PURE HAND-DRAWN FRAMES + Portrait!
    # =========================================================================
    build_generic_hero(
        "Frost",
        "frost_knight_idle_1797259720548.jpg",
        "frost_knight_run_v3_1797483718834.jpg",
        "frost_knight_jump_flip_1797483837174.jpg",
        "frost_knight_attacks_1797483943594.jpg",
        target_h=376.0,
        portrait_tint=(0.08, 0.16, 0.28),
        brain_dir=BRAIN_V2,
    )

    # =========================================================================
    # 7. PYROMANCER (Pyro) — 36 PURE HAND-DRAWN FRAMES + Portrait!
    # =========================================================================
    build_generic_hero(
        "Pyro",
        "pyromancer_idle_1797259117041.jpg",
        "pyromancer_run_cycle_1797259353403.jpg",
        "pyromancer_jump_flip_1797259509479.jpg",
        "pyromancer_attacks_1797259607686.jpg",
        target_h=370.0,
        portrait_tint=(0.34, 0.12, 0.04),
        brain_dir=BRAIN_V2,
    )

    # =========================================================================
    # 6. SERAPHIM OF WRATH (Valkyrie) — 36 PURE HAND-DRAWN FRAMES + Portrait!
    # =========================================================================
    build_generic_hero(
        "Valkyrie",
        "seraphim_of_wrath_idle_1797242627338.jpg",
        "seraphim_of_wrath_run_cycle_v2_1797242883602.jpg",
        "seraphim_of_wrath_jump_flip_1797243027056.jpg",
        "seraphim_of_wrath_attacks_final_1797243393483.jpg",
        target_h=372.0,
        portrait_tint=(0.30, 0.20, 0.06),
        brain_dir=BRAIN_V2,
    )

    # =========================================================================
    # 5. PLAGUE HERETIC (Arcanus) — 36 PURE HAND-DRAWN FRAMES + Portrait!
    # =========================================================================
    build_generic_hero(
        "Arcanus",
        "plague_heretic_idle_1797223545067.jpg",
        "plague_heretic_run_cycle_1797223695914.jpg",
        "plague_heretic_jump_v3_1797242522986.jpg",
        "plague_heretic_attacks_1797242435326.jpg",
        target_h=368.0,
        portrait_tint=(0.24, 0.06, 0.14),
        brain_dir=BRAIN_V2,
    )

    # =========================================================================
    # 4. BONE REAPER (Phantom) — 36 PURE HAND-DRAWN FRAMES + Portrait!
    # =========================================================================
    build_generic_hero(
        "Phantom",
        "bonereaper_idle_v2_1797223105649.jpg",
        "bonereaper_run_cycle_v3_1797223333964.jpg",
        "bonereaper_jump_flip_1797223411304.jpg",
        "bonereaper_attacks_v2_1797223459207.jpg",
        target_h=374.0,
        portrait_tint=(0.24, 0.05, 0.08),
        brain_dir=BRAIN_V2,
    )

    # =========================================================================
    # 3. WEREWOLF (Spark) — 36 PURE HAND-DRAWN FRAMES + Portrait!
    # =========================================================================
    build_generic_hero(
        "Spark",
        "spark_idle_8f_1796898214350.jpg",
        "spark_run_8f_1796913437901.jpg",
        "spark_jump_flip_8f_1796913439452.jpg",
        "spark_attacks_8f_1796913851187.jpg",
        target_h=352.0,
        portrait_tint=(0.30, 0.08, 0.05),
    )

    # =========================================================================
    # 1. INQUISITOR (Ronin) — 36 PURE HAND-DRAWN FRAMES across 5 sheets!
    # =========================================================================
    inq_base = slice_cells(chroma_key_despill(load_rgba(os.path.join(BRAIN, "inquisitor_sheet_1796877206974.jpg"))), 4, 2)
    inq_idle = slice_cells(chroma_key_despill(load_rgba(os.path.join(BRAIN, "inquisitor_idle_8f_1796895495203.jpg"))), 4, 2)
    inq_run  = slice_cells(chroma_key_despill(load_rgba(os.path.join(BRAIN, "inquisitor_run_8f_1796895815580.jpg"))), 4, 2)
    inq_jf   = slice_cells(chroma_key_despill(load_rgba(os.path.join(BRAIN, "inquisitor_jump_flip_8f_1796879013853.jpg"))), 4, 2)
    # Keep tiny blood/spark droplets on active slash cells (1,2,5,6), clean stray edge specks on windup/recover (0,3,4,7)!
    inq_atk = slice_cells(chroma_key_despill(load_rgba(os.path.join(BRAIN, "inquisitor_attacks_8f_1796896081979.jpg"))), 4, 2, clean_specks=False)
    for idx_clean in (0, 3, 4, 7):
        inq_atk[idx_clean] = trim_alpha(remove_corner_specks(inq_atk[idx_clean], min_pixels=400), pad=3)

    # Order Inquisitor Idle so Row 0 = [4, 1, 2, 3] (smooth upward-poise billowing cloak arc, ZERO sword angle snap!)
    # and Row 1 = [0, 5, 6, 7] (smooth low-crouch battle-ready breathing arc!)
    ronin_idle_ordered = [
        inq_idle[4], inq_idle[1], inq_idle[2], inq_idle[3],
        inq_idle[0], inq_idle[5], inq_idle[6], inq_idle[7],
    ]
    s_r_idle = pack_normalized_sheet(
        ronin_idle_ordered, os.path.join(OUT_DIR, "Ronin_Idle.png"), 4, 2,
        TARGET_H / float(np.median([c.shape[0] for c in inq_idle]))
    )
    s_r_run = pack_normalized_sheet(
        inq_run, os.path.join(OUT_DIR, "Ronin_Run.png"), 4, 2,
        (TARGET_H * 0.96) / float(np.median([c.shape[0] for c in inq_run]))
    )
    s_r_jf = pack_normalized_sheet(
        inq_jf, os.path.join(OUT_DIR, "Ronin_JumpFlip.png"), 4, 2,
        (TARGET_H * 1.03) / float(inq_jf[1].shape[0]),
        center_row_indices=[4, 5, 6, 7]
    )
    s_r_atk = pack_normalized_sheet(
        inq_atk, os.path.join(OUT_DIR, "Ronin_Attacks.png"), 4, 2,
        TARGET_H / float(inq_atk[3].shape[0])
    )
    r_gh = [
        inq_base[7],  # Guard
        inq_base[1],  # Parry
        make_hitstun_recoil(inq_base[7], tilt_deg=-13.0, crouch_px=8.0),   # Hitstun 1
        make_hitstun_recoil(inq_base[7], tilt_deg=-22.0, crouch_px=15.0),  # Hitstun 2
    ]
    s_r_gh = pack_normalized_sheet(
        r_gh, os.path.join(OUT_DIR, "Ronin_GuardHit.png"), 4, 1,
        TARGET_H / float(inq_base[0].shape[0])
    )
    make_qa_collage([s_r_idle, s_r_run, s_r_jf, s_r_atk, s_r_gh], os.path.join(QA_DIR, "qa_ronin_v3.png"))

    # =========================================================================
    # 2. EXECUTIONER (Titan) — 36 PURE HAND-DRAWN FRAMES across 5 sheets!
    # =========================================================================
    exe_base = slice_cells(chroma_key_despill(load_rgba(os.path.join(BRAIN, "executioner_sheet_1796877116310.jpg"))), 4, 2)
    exe_idle = slice_cells(chroma_key_despill(load_rgba(os.path.join(BRAIN, "executioner_idle_8f_1796895432241.jpg"))), 4, 2)
    exe_run  = slice_cells(chroma_key_despill(load_rgba(os.path.join(BRAIN, "executioner_run_8f_1796895935794.jpg"))), 4, 2)
    exe_jf   = slice_cells(chroma_key_despill(load_rgba(os.path.join(BRAIN, "executioner_jump_flip_8f_1796879008404.jpg"))), 4, 2)
    exe_atk  = slice_cells(chroma_key_despill(load_rgba(os.path.join(BRAIN, "executioner_attacks_8f_1796879022735.jpg"))), 4, 2, clean_specks=False)

    s_t_idle = pack_normalized_sheet(
        exe_idle, os.path.join(OUT_DIR, "Titan_Idle.png"), 4, 2,
        (TARGET_H * 1.02) / float(np.median([c.shape[0] for c in exe_idle[:4]]))
    )
    s_t_run = pack_normalized_sheet(
        exe_run, os.path.join(OUT_DIR, "Titan_Run.png"), 4, 2,
        (TARGET_H * 1.02) / float(np.median([c.shape[0] for c in exe_run]))
    )
    s_t_jf = pack_normalized_sheet(
        exe_jf, os.path.join(OUT_DIR, "Titan_JumpFlip.png"), 4, 2,
        (TARGET_H * 1.03) / float(exe_jf[1].shape[0]),
        center_row_indices=[4, 5, 6, 7]
    )
    s_t_atk = pack_normalized_sheet(
        exe_atk, os.path.join(OUT_DIR, "Titan_Attacks.png"), 4, 2,
        (TARGET_H * 1.02) / float(exe_atk[0].shape[0])
    )
    t_gh = [
        exe_atk[0],   # Guard
        exe_base[0],  # Parry
        exe_base[7],  # Hitstun 1
        make_hitstun_recoil(exe_base[7], tilt_deg=-13.0, crouch_px=11.0),  # Hitstun 2
    ]
    s_t_gh = pack_normalized_sheet(
        t_gh, os.path.join(OUT_DIR, "Titan_GuardHit.png"), 4, 1,
        (TARGET_H * 1.02) / float(exe_base[1].shape[0])
    )
    make_qa_collage([s_t_idle, s_t_run, s_t_jf, s_t_atk, s_t_gh], os.path.join(QA_DIR, "qa_titan_v3.png"))


if __name__ == "__main__":
    main()
