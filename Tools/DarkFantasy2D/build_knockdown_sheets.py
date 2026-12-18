"""
build_knockdown_sheets.py - Packs 4-frame hand-drawn Knockdown/Launch/Getup sprite sheets (2048x512, 4x1)
for all 11 Dark Fantasy 2D Smash fighters:
  Frame 0: Air-Launched / Juggled Tumble (centered in cell for mid-air combat)
  Frame 1: Floor Impact / Hard Slam (anchored to FEET_Y stone floor baseline)
  Frame 2: Lying Flat Knocked Down / KO (anchored to FEET_Y stone floor baseline)
  Frame 3: Rising / Push-Up Getup (anchored to FEET_Y stone floor baseline)

Usage:
  python build_knockdown_sheets.py --hero Ronin --input path/to/raw.png
  python build_knockdown_sheets.py --all
"""
import argparse
import glob
import os
import sys
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from img_io import load_rgba, save_rgba
from build_multiframe_sheets import (
    CELL,
    FEET_Y,
    OUT_DIR,
    QA_DIR,
    alpha_composite,
    chroma_key_despill,
    remove_corner_specks,
    resize_rgba,
    slice_cells,
    trim_alpha,
)

RAW_DIR = r"F:\007\Tools\DarkFantasy2D\raw"
os.makedirs(RAW_DIR, exist_ok=True)
os.makedirs(OUT_DIR, exist_ok=True)
os.makedirs(QA_DIR, exist_ok=True)

HERO_TARGET_H = {
    "Ronin": 366.0,
    "Titan": 376.0,
    "Spark": 352.0,
    "Arcanus": 368.0,
    "Phantom": 374.0,
    "Valkyrie": 372.0,
    "Pyro": 370.0,
    "Frost": 376.0,
    "Vector": 366.0,
    "Chronos": 368.0,
    "Berserk": 376.0,
}


def clean_green_fringe(rgba: np.ndarray) -> np.ndarray:
    """Chroma-key + strong edge despill tuned for dark-fantasy gothic ink sprites on #00FF00."""
    out = chroma_key_despill(rgba, lo=0.05, hi=0.23)
    # Softly suppress any residual bright green halo on semi-transparent boundary pixels
    a = out[:, :, 3]
    r, g, b = out[:, :, 0], out[:, :, 1], out[:, :, 2]
    edge = (a > 0.01) & (a < 0.85)
    out[:, :, 1] = np.where(edge, np.minimum(g, np.maximum(r, b) * 0.90), g)
    return out


def slice_4_smart(keyed: np.ndarray) -> list:
    """Slice a 4x1 horizontal strip cleanly without clipping weapons that slightly cross a 1/4 X boundary.
    First tries connected-component grouping into the 4 quarter-slots (so an overhanging handle stays with
    its fighter instead of bleeding into the neighbor cell); falls back to vertical valley slicing if two
    fighters physically touch."""
    h, w = keyed.shape[:2]
    mask = keyed[:, :, 3] > 0.10
    # 2x downsampled BFS connected components for speed (<25ms)
    dm = mask[::2, ::2]
    dh, dw = dm.shape
    labels = np.zeros((dh, dw), dtype=np.int32)
    cur_label = 0
    comps = []  # (label, pixel_count, cx_norm, min_x, max_x)
    ys, xs = np.where(dm)
    for sy, sx in zip(ys.tolist(), xs.tolist()):
        if labels[sy, sx] != 0:
            continue
        cur_label += 1
        stack = [(sy, sx)]
        labels[sy, sx] = cur_label
        cnt = 0
        sum_x = 0
        mn_x = sx
        mx_x = sx
        while stack:
            cy, cx = stack.pop()
            cnt += 1
            sum_x += cx
            if cx < mn_x:
                mn_x = cx
            if cx > mx_x:
                mx_x = cx
            for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
                if 0 <= ny < dh and 0 <= nx < dw and dm[ny, nx] and labels[ny, nx] == 0:
                    labels[ny, nx] = cur_label
                    stack.append((ny, nx))
        comps.append((cur_label, cnt, (sum_x / max(1, cnt)) / float(dw), mn_x / float(dw), mx_x / float(dw)))

    # Check if no single major component spans > 0.36 of total width (meaning the 4 fighters don't touch)
    wide_merged = any(cnt > 250 and (mx - mn) > 0.36 for _, cnt, _, mn, mx in comps)
    if not wide_merged and comps:
        # Assign each component to the closest of the 4 slot centers (0.125, 0.375, 0.625, 0.875)
        slot_centers = [0.125, 0.375, 0.625, 0.875]
        slot_labels = {0: set(), 1: set(), 2: set(), 3: set()}
        for lbl, cnt, cx_n, _, _ in comps:
            if cnt < 12:
                continue
            slot = int(np.argmin([abs(cx_n - sc) for sc in slot_centers]))
            slot_labels[slot].add(lbl)
        if all(len(slot_labels[i]) > 0 for i in range(4)):
            # Upsample label map back to full resolution
            full_lbl = np.repeat(np.repeat(labels, 2, axis=0), 2, axis=1)[:h, :w]
            crops = []
            for i in range(4):
                sel = np.isin(full_lbl, list(slot_labels[i]))
                # Dilate selection by 2px to preserve soft anti-aliased edges around the fighter
                sel_d = sel.copy()
                sel_d[1:, :] |= sel[:-1, :]
                sel_d[:-1, :] |= sel[1:, :]
                sel_d[:, 1:] |= sel[:, :-1]
                sel_d[:, :-1] |= sel[:, 1:]
                cell = np.where(sel_d[:, :, None], keyed, 0.0)
                crops.append(trim_alpha(cell, pad=4))
            return crops

    # Fallback: vertical minimum-alpha valley slicing near each 1/4 boundary
    col_alpha = (keyed[:, :, 3] > 0.14).sum(axis=0)
    splits = [0]
    for i in range(1, 4):
        nom = int(round(w * (i / 4.0)))
        lo = max(splits[-1] + w // 10, nom - int(w * 0.08))
        hi = min(w - (4 - i) * (w // 10), nom + int(w * 0.08))
        seg = col_alpha[lo:hi + 1]
        min_val = int(seg.min())
        cands = np.where(seg == min_val)[0] + lo
        best_x = int(cands[np.argmin(np.abs(cands - nom))])
        splits.append(best_x)
    splits.append(w)

    crops = []
    for i in range(4):
        cell = keyed[:, splits[i]:splits[i + 1], :].copy()
        cell = remove_corner_specks(cell)
        crops.append(trim_alpha(cell, pad=4))
    return crops


def pack_knockdown_sheet(hero_id: str, raw_path: str) -> str:
    target_h = HERO_TARGET_H.get(hero_id, 366.0)
    raw = load_rgba(raw_path)
    keyed = clean_green_fringe(raw)
    crops = slice_4_smart(keyed)
    if len(crops) != 4:
        raise RuntimeError(f"Expected 4 cells for {hero_id}, got {len(crops)}")

    # Compute a unified scale across all 4 poses so head/torso size stays 100% consistent!
    w0, h0 = crops[0].shape[1], crops[0].shape[0]
    w1, h1 = crops[1].shape[1], crops[1].shape[0]
    w2, h2 = crops[2].shape[1], crops[2].shape[0]
    w3, h3 = crops[3].shape[1], crops[3].shape[0]

    # Lying poses (frames 1 & 2) span ~character length horizontally; kneeling rise (frame 3) is ~0.72x height
    ref_len = max(float(w2), float(w1) * 0.96, float(max(w0, h0)) * 0.92, float(h3) * 1.25, 1.0)
    base_scale = (target_h * 1.14) / ref_len

    sheet = np.zeros((CELL, CELL * 4, 4), dtype=np.float32)

    for idx, cr in enumerate(crops):
        eff_scale = base_scale
        max_w = CELL - 18
        max_h = CELL - 26
        if cr.shape[1] * eff_scale > max_w:
            eff_scale = min(eff_scale, max_w / max(1.0, float(cr.shape[1])))
        if cr.shape[0] * eff_scale > max_h:
            eff_scale = min(eff_scale, max_h / max(1.0, float(cr.shape[0])))

        nh = max(1, int(round(cr.shape[0] * eff_scale)))
        nw = max(1, int(round(cr.shape[1] * eff_scale)))
        resized = resize_rgba(cr, nw, nh)

        ys, xs = np.where(resized[:, :, 3] > 0.16)
        cx = int(round(float(np.median(xs)))) if len(xs) > 10 else nw // 2
        cy = int(round(float(np.median(ys)))) if len(ys) > 10 else nh // 2

        if idx == 0:
            # Frame 0: Air-Launched / Juggled Tumble — centered neatly in the cell
            px = idx * CELL + (CELL // 2 - cx)
            py = int(CELL * 0.50) - cy
        else:
            # Frames 1, 2, 3: Grounded Slam, Lying Flat, Rising Getup — resting cleanly on stone floor baseline!
            px = idx * CELL + (CELL // 2 - cx)
            py = FEET_Y - nh

        px = max(idx * CELL + 6, min((idx + 1) * CELL - nw - 6, px))
        py = max(6, min(CELL - nh - 6, py))
        alpha_composite(sheet, resized, px, py)

    out_path = os.path.join(OUT_DIR, f"{hero_id}_Knockdown.png")
    save_rgba(sheet, out_path)
    print(f"[Knockdown] Saved {out_path} ({sheet.shape[1]}x{sheet.shape[0]}, scale={base_scale:.3f})")

    # Save QA strip on dark cathedral charcoal with red floor baseline for visual inspection
    qa = np.zeros((CELL, CELL * 4, 4), dtype=np.float32)
    qa[:, :, :3] = (0.11, 0.09, 0.10)
    qa[:, :, 3] = 1.0
    for c in range(1, 4):
        qa[:, c * CELL - 1:c * CELL + 1, :3] = (0.28, 0.22, 0.24)
    qa[FEET_Y:FEET_Y + 2, :, :3] = (0.78, 0.18, 0.16)
    alpha_composite(qa, sheet, 0, 0)
    qa_path = os.path.join(QA_DIR, f"qa_knockdown_{hero_id.lower()}.png")
    save_rgba(qa, qa_path)
    print(f"[QA] Saved {qa_path}")
    return out_path


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--hero", type=str, help="Hero FighterId (e.g. Ronin, Phantom, Chronos)")
    ap.add_argument("--input", type=str, help="Path to raw 4x1 chroma-key green image")
    ap.add_argument("--all", action="store_true", help="Process all *_knockdown* files in Tools/DarkFantasy2D/raw")
    args = ap.parse_args()

    if args.hero and args.input:
        pack_knockdown_sheet(args.hero, args.input)
        return

    if args.all:
        found = 0
        for hero in HERO_TARGET_H:
            matches = sorted(glob.glob(os.path.join(RAW_DIR, f"{hero}_knockdown*.*")))
            if matches:
                pack_knockdown_sheet(hero, matches[-1])
                found += 1
        print(f"[Done] Processed {found}/{len(HERO_TARGET_H)} heroes.")
        return

    ap.print_help()


if __name__ == "__main__":
    main()
