"""
מתרגם מסך ל-Windows – English ⇢ עברית

Press Ctrl+Alt+H (or click the tray icon): the screen is captured, the English
text is read with offline OCR, translated to Hebrew, and an overlay is drawn
over the original text, word over word: each English word in small grey letters
with its Hebrew translation directly underneath. Click anywhere / press Esc / press the hotkey
again to close the overlay. "Live mode" keeps refreshing the translation.

Test without a screen:  python screen_translator.py --image shot.png --out result.png
"""
from __future__ import annotations

import argparse
import ctypes
import json
import re
import sys
import threading
import time
import urllib.parse
import urllib.request
from dataclasses import dataclass

import numpy as np
from PySide6.QtCore import (QAbstractNativeEventFilter, QObject, QPoint, QRect, Qt,
                            QThread, QTimer, Signal)
from PySide6.QtGui import (QAction, QColor, QFont, QFontMetrics, QGuiApplication, QIcon,
                           QImage, QPainter, QPen, QPixmap, QCursor, QTextOption)
from PySide6.QtWidgets import QApplication, QMenu, QSystemTrayIcon, QWidget

APP_NAME = "מתרגם מסך"
HOTKEY_TEXT = "Ctrl+Alt+H"
IS_WINDOWS = sys.platform == "win32"
HAS_ENGLISH = re.compile(r"[A-Za-z]{2,}")


# --------------------------------------------------------------------------- OCR
@dataclass
class Word:
    rect: QRect          # position on the captured image (physical pixels)
    text: str
    hebrew: str = ""


@dataclass
class Line:
    rect: QRect
    words: list[Word]


def word_key(text: str) -> str:
    """The part of a word we translate: without surrounding punctuation."""
    return text.strip(".,:;!?\"'“”‘’()[]{}<>-–—…*•|/\\")


class Ocr:
    """Windows' built-in OCR (exact word boxes) when available, otherwise RapidOCR (offline)."""
    _rapid = None
    _win = None
    _lock = threading.Lock()
    name = "?"

    @classmethod
    def warm_up(cls):
        with cls._lock:
            if cls._win is None and IS_WINDOWS:
                try:
                    from winrt.windows.media.ocr import OcrEngine
                    from winrt.windows.globalization import Language
                    eng = None
                    for tag in ("en-US", "en-GB", "en"):
                        try:
                            eng = OcrEngine.try_create_from_language(Language(tag))
                        except Exception:
                            eng = None
                        if eng:
                            break
                    cls._win = eng or False
                except Exception as e:
                    print("Windows OCR unavailable:", e, file=sys.stderr)
                    cls._win = False
            if not cls._win and cls._rapid is None:
                from rapidocr_onnxruntime import RapidOCR
                cls._rapid = RapidOCR()
            cls.name = "windows" if cls._win else "rapidocr"

    @classmethod
    def read(cls, img: QImage) -> list[Line]:
        cls.warm_up()
        lines = cls._read_windows(img) if cls._win else cls._read_rapid(img)
        out = []
        for line in lines:
            words = [w for w in line.words if w.text.strip()]
            if any(HAS_ENGLISH.search(w.text) for w in words):
                out.append(Line(line.rect, words))
        return out

    @classmethod
    def _read_windows(cls, img: QImage) -> list[Line]:
        import asyncio
        from winrt.windows.graphics.imaging import SoftwareBitmap, BitmapPixelFormat, BitmapAlphaMode
        img = img.convertToFormat(QImage.Format.Format_ARGB32)   # = BGRA in memory
        w, h = img.width(), img.height()
        data = bytes(img.constBits())[: w * h * 4] if img.bytesPerLine() == w * 4 else b"".join(
            bytes(img.constScanLine(y))[: w * 4] for y in range(h))
        bmp = SoftwareBitmap.create_copy_from_buffer(data, BitmapPixelFormat.BGRA8, w, h, BitmapAlphaMode.PREMULTIPLIED)

        async def run():
            return await cls._win.recognize_async(bmp)
        result = asyncio.run(run())
        lines = []
        for ln in result.lines:
            words = []
            for wd in ln.words:
                r = wd.bounding_rect
                words.append(Word(QRect(int(r.x), int(r.y), max(1, int(r.width)), max(1, int(r.height))), wd.text))
            if words:
                rect = words[0].rect
                for wd in words[1:]:
                    rect = rect.united(wd.rect)
                lines.append(Line(rect, words))
        return lines

    @classmethod
    def _read_rapid(cls, img: QImage) -> list[Line]:
        result, _ = cls._rapid(qimage_to_rgb(img))
        lines = []
        for box, text, score in result or []:
            text = text.strip()
            if float(score) < 0.5 or not HAS_ENGLISH.search(text):
                continue
            xs = [p[0] for p in box]
            ys = [p[1] for p in box]
            r = QRect(int(min(xs)), int(min(ys)), int(max(xs) - min(xs)), int(max(ys) - min(ys)))
            lines.append(Line(r, split_words(text, r)))
        return lines


def split_words(text: str, r: QRect) -> list[Word]:
    """RapidOCR only gives line boxes: estimate each word's box from its share of the text width."""
    f = QFont("Arial"); f.setPixelSize(max(8, r.height()))
    fm = QFontMetrics(f)
    total = max(1, fm.horizontalAdvance(text))
    words = []
    for m in re.finditer(r"\S+", text):
        x0 = r.x() + r.width() * fm.horizontalAdvance(text[: m.start()]) / total
        x1 = r.x() + r.width() * fm.horizontalAdvance(text[: m.end()]) / total
        words.append(Word(QRect(int(x0), r.y(), max(1, int(x1 - x0)), r.height()), m.group()))
    return words


# --------------------------------------------------------------------- translate
class Translator:
    API = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=en&tl=iw&dt=t&q="
    cache: dict[str, str] = {}

    @classmethod
    def _request(cls, text: str) -> str:
        req = urllib.request.Request(cls.API + urllib.parse.quote(text),
                                     headers={"User-Agent": "Mozilla/5.0"})
        with urllib.request.urlopen(req, timeout=15) as resp:
            data = json.loads(resp.read().decode("utf-8"))
        return "".join(part[0] for part in (data[0] or []) if part and part[0])

    @classmethod
    def translate(cls, texts: list[str]) -> list[str]:
        missing = list(dict.fromkeys(t for t in texts if t not in cls.cache))
        batch: list[str] = []
        size = 0

        def flush():
            nonlocal batch, size
            if not batch:
                return
            try:
                out = cls._request("\n".join(batch)).split("\n")
                if len(out) != len(batch):
                    out = [cls._request(t) for t in batch]
                for src, dst in zip(batch, out):
                    cls.cache[src] = dst.strip()
            except Exception as e:  # network problems: leave untranslated
                print("translation error:", e, file=sys.stderr)
            batch, size = [], 0

        for t in missing:
            if batch and size + len(t) > 1800:
                flush()
            batch.append(t)
            size += len(t) + 1
        flush()
        return [cls.cache.get(t, "") for t in texts]


def qimage_to_rgb(img: QImage) -> np.ndarray:
    img = img.convertToFormat(QImage.Format.Format_RGB888)
    w, h, bpl = img.width(), img.height(), img.bytesPerLine()
    arr = np.frombuffer(img.constBits(), dtype=np.uint8, count=bpl * h).reshape(h, bpl)
    return arr[:, : w * 3].reshape(h, w, 3).copy()


def run_pipeline(img: QImage) -> list[Line]:
    lines = Ocr.read(img)
    keys = sorted({word_key(w.text) for l in lines for w in l.words if HAS_ENGLISH.search(w.text)})
    dictionary = dict(zip(keys, Translator.translate(keys)))
    for line in lines:
        for w in line.words:
            he = dictionary.get(word_key(w.text), "")
            w.hebrew = he if he and he.lower() != word_key(w.text).lower() else ""
    return [l for l in lines if any(w.hebrew for w in l.words)]


# ----------------------------------------------------------------------- drawing
def paint_translations(p: QPainter, lines: list[Line], scale: float, bounds: QRect):
    """Word over word: each English word (small, grey) directly above its Hebrew translation."""
    p.setRenderHint(QPainter.RenderHint.Antialiasing)
    p.setRenderHint(QPainter.RenderHint.TextAntialiasing)
    he_opt = QTextOption(Qt.AlignmentFlag.AlignHCenter | Qt.AlignmentFlag.AlignVCenter)
    he_opt.setTextDirection(Qt.LayoutDirection.RightToLeft)
    he_opt.setWrapMode(QTextOption.WrapMode.NoWrap)
    en_opt = QTextOption(Qt.AlignmentFlag.AlignHCenter | Qt.AlignmentFlag.AlignVCenter)
    en_opt.setWrapMode(QTextOption.WrapMode.NoWrap)

    def sc(r: QRect) -> QRect:
        return QRect(int(r.x() / scale), int(r.y() / scale), max(1, int(r.width() / scale)), max(1, int(r.height() / scale)))

    for line in sorted(lines, key=lambda l: l.rect.top()):
        lr = sc(line.rect)
        he_px = max(11, min(40, int(lr.height() * 0.75)))
        en_px = max(9, min(18, int(lr.height() * 0.45)))
        he_font = QFont("Segoe UI", 10); he_font.setPixelSize(he_px)
        en_font = QFont("Segoe UI", 10); en_font.setPixelSize(en_px)
        he_fm, en_fm = QFontMetrics(he_font), QFontMetrics(en_font)
        gap = max(7, he_px // 2)

        # lay out word columns left to right, each centred over its original word
        cols = []
        cursor = bounds.left()
        for w in sorted(line.words, key=lambda w: w.rect.x()):
            wr = sc(w.rect)
            col_w = max(wr.width(), en_fm.horizontalAdvance(w.text), he_fm.horizontalAdvance(w.hebrew or w.text))
            x = max(wr.center().x() - col_w // 2, cursor)
            cols.append((x, col_w, w))
            cursor = x + col_w + gap
        if not cols:
            continue
        overflow = cols[-1][0] + cols[-1][1] - bounds.right()
        if overflow > 0:  # shift the whole line back onto the screen
            cols = [(max(bounds.left(), x - overflow), cw, w) for x, cw, w in cols]

        en_h, he_h = en_fm.height(), he_fm.height()
        height = en_h + he_h + 2
        y = max(bounds.top(), lr.bottom() + 2 - height)  # Hebrew row sits on the original text
        box = QRect(cols[0][0] - 3, y, cols[-1][0] + cols[-1][1] - cols[0][0] + 6, height)
        p.setPen(QPen(QColor(0, 0, 0, 40), 1))
        p.setBrush(QColor(255, 255, 250))
        p.drawRoundedRect(box, 4, 4)

        for x, cw, w in cols:
            p.setFont(en_font)
            p.setPen(QColor(110, 110, 110))
            p.drawText(QRect(x, y, cw, en_h).toRectF(), w.text, en_opt)
            p.setFont(he_font)
            p.setPen(QColor(15, 15, 15) if w.hebrew else QColor(150, 150, 150))
            p.drawText(QRect(x, y + en_h, cw, he_h).toRectF(), w.hebrew or w.text,
                       he_opt if w.hebrew else en_opt)


class Overlay(QWidget):
    closed = Signal()

    def __init__(self):
        super().__init__(None, Qt.WindowType.FramelessWindowHint | Qt.WindowType.WindowStaysOnTopHint
                         | Qt.WindowType.Tool)
        self.setAttribute(Qt.WidgetAttribute.WA_TranslucentBackground)
        self.setAttribute(Qt.WidgetAttribute.WA_ShowWithoutActivating)
        self.lines: list[Line] = []
        self.scale = 1.0
        self.live = False

    def set_live(self, live: bool):
        self.live = live
        self.setWindowFlag(Qt.WindowType.WindowTransparentForInput, live)  # clicks pass through

    def show_on(self, screen, lines, scale):
        self.lines, self.scale = lines, scale
        self.setGeometry(screen.geometry())
        if not self.isVisible():
            self.show()
            exclude_from_capture(self)
        if not self.live:
            self.activateWindow()
            self.setFocus()
        self.update()

    def paintEvent(self, _):
        p = QPainter(self)
        p.fillRect(self.rect(), QColor(0, 0, 0, 1))  # 1-alpha so clicks are caught everywhere
        paint_translations(p, self.lines, self.scale, self.rect())
        p.end()

    def mousePressEvent(self, _):
        self.hide(); self.closed.emit()

    def keyPressEvent(self, e):
        if e.key() == Qt.Key.Key_Escape:
            self.hide(); self.closed.emit()


def exclude_from_capture(widget: QWidget):
    """Windows 10 2004+: keep the overlay out of our own screenshots (needed for live mode)."""
    if IS_WINDOWS:
        try:
            ctypes.windll.user32.SetWindowDisplayAffinity(int(widget.winId()), 0x11)
        except Exception:
            pass


# ------------------------------------------------------------------ hotkey (Win)
class HotkeyFilter(QAbstractNativeEventFilter):
    WM_HOTKEY = 0x0312

    def __init__(self, callback):
        super().__init__()
        self.callback = callback

    def nativeEventFilter(self, event_type, message):
        if event_type == b"windows_generic_MSG":
            from ctypes import wintypes
            msg = wintypes.MSG.from_address(int(message))
            if msg.message == self.WM_HOTKEY and msg.wParam == 1:
                QTimer.singleShot(0, self.callback)
                return True, 0
        return False, 0


def register_hotkey() -> bool:
    if not IS_WINDOWS:
        return False
    MOD_ALT, MOD_CONTROL, MOD_NOREPEAT = 0x1, 0x2, 0x4000
    return bool(ctypes.windll.user32.RegisterHotKey(None, 1, MOD_ALT | MOD_CONTROL | MOD_NOREPEAT, ord("H")))


# ---------------------------------------------------------------------- the app
class Worker(QThread):
    done = Signal(object, object, float)

    def __init__(self, image: QImage, screen, scale: float):
        super().__init__()
        self.image, self.screen, self.scale = image, screen, scale

    def run(self):
        try:
            lines = run_pipeline(self.image)
        except Exception as e:
            print("pipeline error:", e, file=sys.stderr)
            lines = []
        self.done.emit(lines, self.screen, self.scale)


def make_icon() -> QIcon:
    pm = QPixmap(64, 64)
    pm.fill(Qt.GlobalColor.transparent)
    p = QPainter(pm)
    p.setRenderHint(QPainter.RenderHint.Antialiasing)
    p.setBrush(QColor(26, 115, 232)); p.setPen(Qt.PenStyle.NoPen)
    p.drawRoundedRect(2, 2, 60, 60, 14, 14)
    f = QFont("Arial", 10, QFont.Weight.Bold); f.setPixelSize(26)
    p.setFont(f); p.setPen(QColor("white"))
    p.drawText(QRect(0, 4, 64, 28), int(Qt.AlignmentFlag.AlignCenter), "En")
    p.drawText(QRect(0, 30, 64, 30), int(Qt.AlignmentFlag.AlignCenter), "עב")
    p.end()
    return QIcon(pm)


class App(QObject):
    def __init__(self, qapp: QApplication):
        super().__init__()
        self.qapp = qapp
        self.overlay = Overlay()
        self.overlay.closed.connect(self.on_overlay_closed)
        self.worker: Worker | None = None
        self.live_timer = QTimer(self)
        self.live_timer.setInterval(2500)
        self.live_timer.timeout.connect(self.capture)

        self.tray = QSystemTrayIcon(make_icon(), qapp)
        self.tray.setToolTip(f"{APP_NAME} – {HOTKEY_TEXT}")
        menu = QMenu()
        act = QAction(f"תרגם את המסך  ({HOTKEY_TEXT})", menu); act.triggered.connect(self.toggle)
        self.live_act = QAction("מצב חי (מתעדכן כל כמה שניות)", menu, checkable=True)
        self.live_act.toggled.connect(self.set_live)
        quit_act = QAction("יציאה", menu); quit_act.triggered.connect(qapp.quit)
        menu.addAction(act); menu.addAction(self.live_act); menu.addSeparator(); menu.addAction(quit_act)
        menu.setLayoutDirection(Qt.LayoutDirection.RightToLeft)
        self.menu = menu
        self.tray.setContextMenu(menu)
        self.tray.activated.connect(lambda reason: reason == QSystemTrayIcon.ActivationReason.Trigger and self.toggle())
        self.tray.show()

        self.hotkey_filter = HotkeyFilter(self.toggle)
        qapp.installNativeEventFilter(self.hotkey_filter)
        ok = register_hotkey()
        msg = f"לחץ {HOTKEY_TEXT} כדי לתרגם את המסך" if ok else "לחץ על האייקון כדי לתרגם את המסך"
        self.tray.showMessage(APP_NAME, msg, make_icon(), 4000)
        threading.Thread(target=Ocr.warm_up, daemon=True).start()  # warm up OCR model

    # -- actions
    def toggle(self):
        if self.live_act.isChecked():
            self.live_act.setChecked(False)
            return
        if self.overlay.isVisible():
            self.overlay.hide()
            return
        self.capture()

    def set_live(self, on: bool):
        self.overlay.hide()
        self.overlay.set_live(on)
        if on:
            self.capture(); self.live_timer.start()
        else:
            self.live_timer.stop()

    def capture(self):
        if self.worker and self.worker.isRunning():
            return
        screen = QGuiApplication.screenAt(QCursor.pos()) or QGuiApplication.primaryScreen()
        if not IS_WINDOWS and self.overlay.isVisible():
            self.overlay.hide(); self.qapp.processEvents(); time.sleep(0.15)
        pix = screen.grabWindow(0)
        scale = pix.devicePixelRatio() or 1.0
        if not self.live_act.isChecked():
            self.tray.setToolTip(f"{APP_NAME} – מתרגם...")
        self.worker = Worker(pix.toImage(), screen, scale)
        self.worker.done.connect(self.on_done)
        self.worker.start()

    def on_done(self, lines, screen, scale):
        self.tray.setToolTip(f"{APP_NAME} – {HOTKEY_TEXT}")
        if self.live_act.isChecked() or lines:
            self.overlay.show_on(screen, lines, scale)
        else:
            self.tray.showMessage(APP_NAME, "לא נמצא טקסט באנגלית על המסך", make_icon(), 2500)

    def on_overlay_closed(self):
        pass


def render_to_file(image_path: str, out_path: str):
    """Offline test: run OCR+translation on an image and save the overlay result."""
    img = QImage(image_path)
    lines = run_pipeline(img)
    report = ["OCR engine: " + Ocr.name]
    report += ["  ".join(f"{w.text}={w.hebrew}" for w in l.words) for l in lines]
    print("\n".join(report))
    with open(out_path + ".txt", "w", encoding="utf-8") as f:  # readable even from the windowed .exe
        f.write("\n".join(report) + "\n")
    out = QImage(img.size(), QImage.Format.Format_ARGB32)
    p = QPainter(out)
    p.drawImage(0, 0, img)
    paint_translations(p, lines, 1.0, out.rect())
    p.end()
    out.save(out_path)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--image")
    ap.add_argument("--out", default="translated.png")
    args = ap.parse_args()
    if IS_WINDOWS:
        try:  # make the taskbar/tray treat us as our own app
            ctypes.windll.shell32.SetCurrentProcessExplicitAppUserModelID("ScreenTranslator.EnHe")
        except Exception:
            pass
    qapp = QApplication(sys.argv)
    qapp.setApplicationName(APP_NAME)
    if args.image:
        render_to_file(args.image, args.out)
        return
    qapp.setQuitOnLastWindowClosed(False)
    _app = App(qapp)
    sys.exit(qapp.exec())


if __name__ == "__main__":
    main()
