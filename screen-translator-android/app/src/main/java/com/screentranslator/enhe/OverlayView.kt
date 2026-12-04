package com.screentranslator.enhe

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RectF
import android.view.View

/** Word over word: each English word in small grey letters directly above its Hebrew translation. */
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
    private val en = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(110, 110, 110); textAlign = Paint.Align.CENTER }
    private val enRow = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(150, 150, 150); textAlign = Paint.Align.CENTER }
    private val he = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(15, 15, 15); textAlign = Paint.Align.CENTER }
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
            val h = l.box.height() * scale
            he.textSize = (h * 0.75f).coerceIn(12 * dp, 28 * dp)
            en.textSize = (h * 0.45f).coerceIn(9 * dp, 14 * dp)
            val enH = en.fontSpacing
            val heH = he.fontSpacing
            val gap = maxOf(5 * dp, he.textSize / 2)

            // one column per word, centred over the original word, never overlapping the previous one
            val words = l.words.sortedBy { it.box.left }
            val xs = FloatArray(words.size)
            val ws = FloatArray(words.size)
            var cursor = 0f
            for ((i, w) in words.withIndex()) {
                val left = w.box.left * scale
                val bw = w.box.width() * scale
                val cw = maxOf(bw, en.measureText(w.english), he.measureText(w.hebrew.ifEmpty { w.english }))
                xs[i] = maxOf(left + bw / 2 - cw / 2, cursor)
                ws[i] = cw
                cursor = xs[i] + cw + gap
            }
            if (words.isEmpty()) continue
            val overflow = xs.last() + ws.last() + pad - screenW
            if (overflow > 0) for (i in xs.indices) xs[i] = (xs[i] - overflow).coerceAtLeast(0f)

            val height = enH + heH + pad
            val y = (l.box.bottom * scale + pad - height).coerceAtLeast(0f)  // Hebrew row on the original text
            val r = RectF(xs.first() - pad, y, xs.last() + ws.last() + pad, y + height)
            canvas.drawRoundRect(r, 4 * dp, 4 * dp, bg)
            canvas.drawRoundRect(r, 4 * dp, 4 * dp, border)
            for ((i, w) in words.withIndex()) {
                val cx = xs[i] + ws[i] / 2
                canvas.drawText(w.english, cx, y + enH - en.descent(), en)
                val p = if (w.hebrew.isEmpty()) enRow else he
                canvas.drawText(w.hebrew.ifEmpty { w.english }, cx, y + enH + heH - he.descent(), p.also { it.textSize = he.textSize })
            }
        }
        canvas.restore()
    }
}
