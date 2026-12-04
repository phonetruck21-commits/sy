package com.screentranslator.enhe

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RectF
import android.view.View

/** Draws each translated line: small grey English on top, Hebrew underneath, over the original text. */
@SuppressLint("ViewConstructor")
class OverlayView(
    context: Context,
    private val lines: List<TranslatedLine>,
    private val scale: Float,
) : View(context) {

    private val dp = resources.displayMetrics.density
    private val bg = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(255, 255, 250) }
    private val border = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.STROKE; strokeWidth = dp; color = Color.argb(60, 0, 0, 0)
    }
    private val en = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(110, 110, 110) }
    private val he = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(15, 15, 15); textAlign = Paint.Align.RIGHT }
    private val loc = IntArray(2)

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        canvas.drawColor(Color.argb(25, 0, 0, 0))
        // OCR coordinates are screen coordinates – shift by where this window really starts.
        getLocationOnScreen(loc)
        canvas.save()
        canvas.translate(-loc[0].toFloat(), -loc[1].toFloat())
        val screenW = resources.displayMetrics.widthPixels.toFloat() + loc[0]
        val pad = 3 * dp

        for (l in lines.sortedBy { it.box.top }) {
            val left = l.box.left * scale
            val top = l.box.top * scale
            val w = l.box.width() * scale
            val h = l.box.height() * scale
            he.textSize = (h * 0.8f).coerceIn(12 * dp, 30 * dp)
            en.textSize = (h * 0.45f).coerceIn(9 * dp, 14 * dp)
            val enH = en.fontSpacing
            val heH = he.fontSpacing
            val width = maxOf(w, he.measureText(l.hebrew), en.measureText(l.english)) + 2 * pad
            val height = enH + heH + pad
            var x = left - pad
            if (x + width > screenW) x = (screenW - width).coerceAtLeast(0f)
            val y = (top + h + pad - height).coerceAtLeast(0f)  // Hebrew sits on the original line
            val r = RectF(x, y, x + width, y + height)
            canvas.drawRoundRect(r, 4 * dp, 4 * dp, bg)
            canvas.drawRoundRect(r, 4 * dp, 4 * dp, border)
            canvas.drawText(l.english, x + pad, y + enH - en.descent(), en)
            canvas.drawText(l.hebrew, x + width - pad, y + enH + heH - he.descent(), he)
        }
        canvas.restore()
    }
}
