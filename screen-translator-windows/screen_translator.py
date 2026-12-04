"""
מתרגם מסך ל-Windows – English ⇢ עברית

Press Ctrl+Alt+H (or click the tray icon): the screen is captured, the English
text is read with offline OCR, translated to Hebrew, and an overlay is drawn
over the original text: the English line in small grey letters on top, the
Hebrew translation underneath. Click anywhere / press Esc / press the hotkey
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
class Line:
    rect: QRect          # position on the captured image (physical pixels)
    text: str
    hebrew: str = ""


class Ocr:
    _engine = None
    _lock = threading.Lock()

    @classmethod
    def engine(cls):
        with cls._lock:
            if cls._engine is None:
                from rapidocr_onnxruntime import RapidOCR
                cls._engine = RapidOCR()
            return cls._engine

    @classmethod
    def read(cls, rgb: np.ndarray) -> list[Line]:
        result, _ = cls.engine()(rgb)
        lines: list[Line] = []
        for box, text, score in result or []:
            text = text.strip()
            if float(score) < 0.5 or not HAS_ENGLISH.search(text):
                continue
            xs = [p[0] for p in box]
            ys = [p[1] for p in box]
            r = QRect(int(min(xs)), int(min(ys)), int(max(xs) - min(xs)), int(max(ys) - min(ys)))
            lines.append(Line(r, text))
        return lines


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
    lines = Ocr.read(qimage_to_rgb(img))
    for line, he in zip(lines, Translator.translate([l.text for l in lines])):
        line.hebrew = he
    return [l for l in lines if l.hebrew and l.hebrew != l.text]


# ----------------------------------------------------------------------- drawing
def paint_translations(p: QPainter, lines: list[Line], scale: float, bounds: QRect):
    """Draw every line: English (small, grey) above the Hebrew translation."""
    p.setRenderHint(QPainter.RenderHint.Antialiasing)
    p.setRenderHint(QPainter.RenderHint.TextAntialiasing)
    for line in sorted(lines, key=lambda l: l.rect.top()):
        r = QRect(int(line.rect.x() / scale), int(line.rect.y() / scale),
                  max(1, int(line.rect.width() / scale)), max(1, int(line.rect.height() / scale)))
        he_px = max(11, min(44, int(r.height() * 0.8)))
        en_px = max(9, min(18, int(r.height() * 0.45)))
        he_font = QFont("Segoe UI", 10); he_font.setPixelSize(he_px)
        en_font = QFont("Segoe UI", 10); en_font.setPixelSize(en_px)
        he_fm, en_fm = QFontMetrics(he_font), QFontMetrics(en_font)
        pad = 3
        width = max(r.width(), he_fm.horizontalAdvance(line.hebrew), en_fm.horizontalAdvance(line.text)) + 2 * pad
        height = en_fm.height() + he_fm.height() + pad
        x = r.left() - pad
        y = r.bottom() + pad - height          # Hebrew sits on the original line, English above
        x = max(bounds.left(), min(x, bounds.right() - width))
        y = max(bounds.top(), y)
        box = QRect(x, y, width, height)

        p.setPen(QPen(QColor(0, 0, 0, 40), 1))
        p.setBrush(QColor(255, 255, 250))
        p.drawRoundedRect(box, 4, 4)

        p.setFont(en_font)
        p.setPen(QColor(110, 110, 110))
        p.drawText(QRect(x + pad, y + 1, width - 2 * pad, en_fm.height()),
                   int(Qt.AlignmentFlag.AlignLeft | Qt.AlignmentFlag.AlignVCenter), line.text)

        p.setFont(he_font)
        p.setPen(QColor(15, 15, 15))
        opt = QTextOption(Qt.AlignmentFlag.AlignRight | Qt.AlignmentFlag.AlignVCenter)
        opt.setTextDirection(Qt.LayoutDirection.RightToLeft)
        opt.setWrapMode(QTextOption.WrapMode.NoWrap)
        p.drawText(QRect(x + pad, y + en_fm.height(), width - 2 * pad, he_fm.height()).toRectF(),
                   line.hebrew, opt)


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
        threading.Thread(target=Ocr.engine, daemon=True).start()  # warm up OCR model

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
    for l in lines:
        print(f"{l.text}  ->  {l.hebrew}")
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
