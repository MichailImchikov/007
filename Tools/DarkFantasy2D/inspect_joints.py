"""
inspect_joints.py - Saves zoomed grid-annotated inspection images of Inquisitor Run cell 2
and Executioner Run cells 0, 1, 5, 3 so we can place 2D puppet bone pivots with pixel precision!
"""
import os
import bpy
import numpy as np

BRAIN = r"C:\Users\Захар\.gemini\antigravity\brain\a1dd7b2c-198a-4cf1-9fdd-d49d9373925b"
OUT = r"F:\007\Tools\DarkFantasy2D\processed"
os.makedirs(OUT, exist_ok=True)


def load_rgba(path):
    img = bpy.data.images.load(path, check_existing=False)
    w, h = img.size[0], img.size[1]
    arr = np.array(img.pixels[:], dtype=np.float32).reshape((h, w, 4))
    bpy.data.images.remove(img)
    return arr[::-1, :, :].copy()


def save_rgba(arr, path):
    h, w, _ = arr.shape
    bot = np.clip(arr[::-1, :, :], 0.0, 1.0).astype(np.float32)
    img = bpy.data.images.new("_T", width=w, height=h, alpha=True)
    img.pixels.foreach_set(bot.ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def key_green(arr, lo=0.07, hi=0.29):
    r, g, b = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2]
    m = np.maximum(r, b)
    a = 1.0 - np.clip(((g - m) - lo) / max(1e-4, hi - lo), 0.0, 1.0)
    a = np.where(a < 0.05, 0.0, a)
    out = np.zeros_like(arr)
    out[:, :, 0] = r
    out[:, :, 1] = np.minimum(g, m * 0.985)
    out[:, :, 2] = b
    out[:, :, 3] = a
    return out


def draw_grid_overlay(rgba):
    h, w, _ = rgba.shape
    bg = np.zeros((h, w, 4), dtype=np.float32)
    bg[:, :, :3] = (0.12, 0.10, 0.14)
    bg[:, :, 3] = 1.0
    a = rgba[:, :, 3:4]
    out = rgba[:, :, :3] * a + bg[:, :, :3] * (1.0 - a)
    res = np.ones((h, w, 4), dtype=np.float32)
    res[:, :, :3] = out
    # Draw 10% normalized coordinate grid lines (cyan every 10%, yellow every 50%)
    for k in range(1, 10):
        x = int(round(w * k / 10.0))
        y = int(round(h * k / 10.0))
        col = (1.0, 0.9, 0.1) if k == 5 else (0.2, 0.85, 0.95)
        res[:, max(0, x - 1):min(w, x + 1), :3] = col
        res[max(0, y - 1):min(h, y + 1), :, :3] = col
    return res


def crop_cell(sheet, cols, rows, idx):
    h, w, _ = sheet.shape
    cw, ch = w // cols, h // rows
    r, c = idx // cols, idx % cols
    cell = sheet[r * ch:(r + 1) * ch, c * cw:(c + 1) * cw]
    ys, xs = np.where(cell[:, :, 3] > 0.16)
    x0, x1 = max(0, int(xs.min()) - 4), min(cw, int(xs.max()) + 5)
    y0, y1 = max(0, int(ys.min()) - 4), min(ch, int(ys.max()) + 5)
    return cell[y0:y1, x0:x1]


inq = key_green(load_rgba(os.path.join(BRAIN, "inquisitor_sheet_1796877206974.jpg")))
c2 = crop_cell(inq, 4, 2, 2)
c3 = crop_cell(inq, 4, 2, 3)
print("Inquisitor cell 2 crop shape:", c2.shape, "cell 3 crop shape:", c3.shape)
save_rgba(draw_grid_overlay(c2), os.path.join(OUT, "debug_inq_run2_grid.png"))

exe_run = key_green(load_rgba(os.path.join(BRAIN, "executioner_run_6f_1796879035416.jpg")))
e0 = crop_cell(exe_run, 3, 2, 0)
e1 = crop_cell(exe_run, 3, 2, 1)
e5 = crop_cell(exe_run, 3, 2, 5)
e3 = crop_cell(exe_run, 3, 2, 3)
print("Executioner run shapes (0,1,5,3):", e0.shape, e1.shape, e5.shape, e3.shape)
save_rgba(draw_grid_overlay(e1), os.path.join(OUT, "debug_exe_run1_grid.png"))
