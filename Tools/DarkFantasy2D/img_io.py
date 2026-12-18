"""
img_io.py - Fast zero-dependency RGBA image load/save for Windows Python + numpy.
Loads JPG/PNG/BMP via Windows built-in gdiplus.dll, saves lossless RGBA PNG via zlib.
Runs in ~0.1s with zero Blender GUI overhead!
"""
import ctypes
from ctypes import wintypes
import struct
import zlib
import numpy as np


class _GdiplusStartupInput(ctypes.Structure):
    _fields_ = [
        ("GdiplusVersion", wintypes.UINT),
        ("DebugEventCallback", ctypes.c_void_p),
        ("SuppressBackgroundThread", wintypes.BOOL),
        ("SuppressExternalCodecs", wintypes.BOOL),
    ]


class _Rect(ctypes.Structure):
    _fields_ = [("X", ctypes.c_int), ("Y", ctypes.c_int), ("Width", ctypes.c_int), ("Height", ctypes.c_int)]


class _BitmapData(ctypes.Structure):
    _fields_ = [
        ("Width", wintypes.UINT),
        ("Height", wintypes.UINT),
        ("Stride", ctypes.c_int),
        ("PixelFormat", ctypes.c_int),
        ("Scan0", ctypes.c_void_p),
        ("Reserved", ctypes.c_void_p),
    ]


_gdip = ctypes.windll.gdiplus
_token = ctypes.c_void_p()
_si = _GdiplusStartupInput(1, None, False, False)
_gdip.GdiplusStartup(ctypes.byref(_token), ctypes.byref(_si), None)

_PixelFormat32bppARGB = 0x26200A
_ImageLockModeRead = 1


def load_rgba(path: str) -> np.ndarray:
    """Loads JPG/PNG/BMP into float32 RGBA array shape (H, W, 4), top-to-bottom, range [0..1]."""
    bmp = ctypes.c_void_p()
    st = _gdip.GdipCreateBitmapFromFile(ctypes.c_wchar_p(path), ctypes.byref(bmp))
    if st != 0 or not bmp:
        raise RuntimeError(f"GdipCreateBitmapFromFile failed (status={st}) for {path}")
    try:
        w = wintypes.UINT()
        h = wintypes.UINT()
        _gdip.GdipGetImageWidth(bmp, ctypes.byref(w))
        _gdip.GdipGetImageHeight(bmp, ctypes.byref(h))
        width, height = int(w.value), int(h.value)
        rect = _Rect(0, 0, width, height)
        bdata = _BitmapData()
        st = _gdip.GdipBitmapLockBits(
            bmp, ctypes.byref(rect), _ImageLockModeRead, _PixelFormat32bppARGB, ctypes.byref(bdata)
        )
        if st != 0:
            raise RuntimeError(f"GdipBitmapLockBits failed (status={st})")
        try:
            stride = abs(bdata.Stride)
            buf = (ctypes.c_ubyte * (stride * height))()
            ctypes.memmove(buf, bdata.Scan0, stride * height)
            raw = np.frombuffer(buf, dtype=np.uint8).reshape((height, stride))[:, :width * 4]
            bgra = raw.reshape((height, width, 4))
            rgba = bgra[:, :, [2, 1, 0, 3]].astype(np.float32) / 255.0
            return rgba.copy()
        finally:
            _gdip.GdipBitmapUnlockBits(bmp, ctypes.byref(bdata))
    finally:
        _gdip.GdipDisposeImage(bmp)


def _png_chunk(tag: bytes, data: bytes) -> bytes:
    crc = zlib.crc32(tag + data) & 0xFFFFFFFF
    return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)


def save_rgba(arr: np.ndarray, path: str):
    """Saves float32 RGBA array shape (H, W, 4) in [0..1] as lossless 8-bit RGBA PNG."""
    h, w, _ = arr.shape
    u8 = np.clip(np.rint(arr * 255.0), 0, 255).astype(np.uint8)
    # Prepend filter byte 0 to each scanline
    rows = np.concatenate([np.zeros((h, 1), dtype=np.uint8), u8.reshape((h, w * 4))], axis=1)
    comp = zlib.compress(rows.tobytes(), level=6)
    ihdr = struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)
    png = b"\x89PNG\r\n\x1a\n" + _png_chunk(b"IHDR", ihdr) + _png_chunk(b"IDAT", comp) + _png_chunk(b"IEND", b"")
    with open(path, "wb") as f:
        f.write(png)
