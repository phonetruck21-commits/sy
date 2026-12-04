package com.screentranslator.enhe

import android.annotation.SuppressLint
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Intent
import android.content.pm.ServiceInfo
import android.content.res.Configuration
import android.graphics.Bitmap
import android.graphics.Color
import android.graphics.PixelFormat
import android.graphics.drawable.GradientDrawable
import android.hardware.display.DisplayManager
import android.hardware.display.VirtualDisplay
import android.media.Image
import android.media.ImageReader
import android.media.projection.MediaProjection
import android.media.projection.MediaProjectionManager
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.os.IBinder
import android.os.Looper
import android.util.DisplayMetrics
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.ViewConfiguration
import android.view.WindowManager
import android.widget.TextView
import android.widget.Toast
import java.util.concurrent.Executors
import kotlin.math.abs

/**
 * Foreground service that owns the screen capture, the floating bubble and the translation overlay.
 */
class TranslatorService : Service() {

    companion object {
        const val EXTRA_RESULT_CODE = "result_code"
        const val EXTRA_DATA = "data"
        private const val ACTION_STOP = "stop"
        private const val CHANNEL = "translator"
        @Volatile var running = false
    }

    private lateinit var wm: WindowManager
    private val main = Handler(Looper.getMainLooper())
    private val worker = Executors.newSingleThreadExecutor()
    private val imageThread = HandlerThread("capture").apply { start() }
    private val imageHandler = Handler(imageThread.looper)

    private var projection: MediaProjection? = null
    private var display: VirtualDisplay? = null
    private var reader: ImageReader? = null
    private val imageLock = Any()
    private var latest: Image? = null
    private var captureW = 0
    private var captureH = 0

    private var bubble: TextView? = null
    private var bubbleParams: WindowManager.LayoutParams? = null
    private var overlay: View? = null
    private var busy = false

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        wm = getSystemService(WINDOW_SERVICE) as WindowManager
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_STOP) { stopSelf(); return START_NOT_STICKY }

        val code = intent?.getIntExtra(EXTRA_RESULT_CODE, 0) ?: 0
        @Suppress("DEPRECATION")
        val data: Intent? = if (Build.VERSION.SDK_INT >= 33)
            intent?.getParcelableExtra(EXTRA_DATA, Intent::class.java) else intent?.getParcelableExtra(EXTRA_DATA)
        if (data == null || projection != null) return START_NOT_STICKY

        // Must be in the foreground (mediaProjection type) BEFORE getMediaProjection on Android 14+.
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            startForeground(1, buildNotification(), ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION)
        } else startForeground(1, buildNotification())

        val mpm = getSystemService(MEDIA_PROJECTION_SERVICE) as MediaProjectionManager
        val p = mpm.getMediaProjection(code, data) ?: run { stopSelf(); return START_NOT_STICKY }
        projection = p
        p.registerCallback(object : MediaProjection.Callback() {
            override fun onStop() { main.post { stopSelf() } }
        }, main)
        startCapture()
        showBubble()
        running = true
        return START_NOT_STICKY
    }

    // ------------------------------------------------------------------ capture
    private fun realMetrics(): DisplayMetrics {
        val m = DisplayMetrics()
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            val b = wm.maximumWindowMetrics.bounds
            m.widthPixels = b.width(); m.heightPixels = b.height()
            m.densityDpi = resources.displayMetrics.densityDpi
        } else {
            @Suppress("DEPRECATION") wm.defaultDisplay.getRealMetrics(m)
        }
        return m
    }

    private fun startCapture() {
        val m = realMetrics()
        captureW = m.widthPixels; captureH = m.heightPixels
        val r = ImageReader.newInstance(captureW, captureH, PixelFormat.RGBA_8888, 3)
        r.setOnImageAvailableListener({ ir ->
            val img = try { ir.acquireLatestImage() } catch (e: Exception) { null } ?: return@setOnImageAvailableListener
            synchronized(imageLock) { latest?.close(); latest = img }
        }, imageHandler)
        val old = reader
        reader = r
        val d = display
        if (d == null) {
            display = projection?.createVirtualDisplay(
                "screen-translator", captureW, captureH, m.densityDpi,
                DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, r.surface, null, imageHandler
            )
        } else {
            d.resize(captureW, captureH, m.densityDpi)
            d.surface = r.surface
        }
        synchronized(imageLock) { latest?.close(); latest = null }
        old?.close()
    }

    override fun onConfigurationChanged(newConfig: Configuration) {
        super.onConfigurationChanged(newConfig)
        if (projection != null) {  // rotation: match the new screen size
            closeOverlay()
            main.postDelayed({ if (projection != null) startCapture() }, 300)
        }
    }

    private fun grabBitmap(): Bitmap? = synchronized(imageLock) {
        val img = latest ?: return null
        val plane = img.planes[0]
        val buf = plane.buffer.duplicate().apply { rewind() }
        val rowPixels = plane.rowStride / plane.pixelStride
        val full = Bitmap.createBitmap(rowPixels, img.height, Bitmap.Config.ARGB_8888)
        full.copyPixelsFromBuffer(buf)
        if (rowPixels == img.width) full
        else Bitmap.createBitmap(full, 0, 0, img.width, img.height).also { full.recycle() }
    }

    // ------------------------------------------------------------------ bubble
    private fun overlayType() =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY
        else @Suppress("DEPRECATION") WindowManager.LayoutParams.TYPE_PHONE

    @SuppressLint("ClickableViewAccessibility")
    private fun showBubble() {
        val dp = resources.displayMetrics.density
        val size = (56 * dp).toInt()
        val v = TextView(this).apply {
            text = "עב"; textSize = 18f; setTextColor(Color.WHITE); gravity = Gravity.CENTER
            background = GradientDrawable().apply {
                shape = GradientDrawable.OVAL; setColor(Color.rgb(26, 115, 232)); setStroke((2 * dp).toInt(), Color.WHITE)
            }
            elevation = 6 * dp
        }
        val lp = WindowManager.LayoutParams(
            size, size, overlayType(),
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS,
            PixelFormat.TRANSLUCENT
        ).apply {
            gravity = Gravity.TOP or Gravity.START
            x = resources.displayMetrics.widthPixels - size - (8 * dp).toInt()
            y = resources.displayMetrics.heightPixels / 3
        }
        val slop = ViewConfiguration.get(this).scaledTouchSlop
        var downX = 0f; var downY = 0f; var startX = 0; var startY = 0; var moved = false; var longPressed = false
        val longPress = Runnable {
            longPressed = true
            Toast.makeText(this, "המתרגם נעצר", Toast.LENGTH_SHORT).show()
            stopSelf()
        }
        v.setOnTouchListener { _, e ->
            when (e.action) {
                MotionEvent.ACTION_DOWN -> {
                    downX = e.rawX; downY = e.rawY; startX = lp.x; startY = lp.y; moved = false; longPressed = false
                    main.postDelayed(longPress, 800)
                }
                MotionEvent.ACTION_MOVE -> {
                    val dx = e.rawX - downX; val dy = e.rawY - downY
                    if (!moved && (abs(dx) > slop || abs(dy) > slop)) { moved = true; main.removeCallbacks(longPress) }
                    if (moved) {
                        lp.x = startX + dx.toInt(); lp.y = startY + dy.toInt()
                        bubble?.let { wm.updateViewLayout(it, lp) }
                    }
                }
                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                    main.removeCallbacks(longPress)
                    if (!moved && !longPressed && e.action == MotionEvent.ACTION_UP) onBubbleTap()
                }
            }
            true
        }
        bubble = v; bubbleParams = lp
        wm.addView(v, lp)
    }

    private fun onBubbleTap() {
        if (overlay != null) { closeOverlay(); return }
        if (busy) return
        busy = true
        val b = bubble ?: return
        b.visibility = View.INVISIBLE          // keep the bubble out of the screenshot
        main.postDelayed({
            val bmp = grabBitmap()
            b.visibility = View.VISIBLE
            b.text = "…"
            if (bmp == null) {
                busy = false; b.text = "עב"
                Toast.makeText(this, "לא הצלחתי לצלם את המסך, נסה שוב", Toast.LENGTH_SHORT).show()
                return@postDelayed
            }
            val scale = realMetrics().widthPixels.toFloat() / bmp.width
            worker.execute {
                val result = runCatching { TranslationEngine.process(bmp) }
                bmp.recycle()
                main.post {
                    busy = false
                    bubble?.text = "עב"
                    result.onSuccess { lines ->
                        if (lines.isEmpty()) Toast.makeText(this, "לא נמצא טקסט באנגלית על המסך", Toast.LENGTH_SHORT).show()
                        else showOverlay(lines, scale)
                    }.onFailure { e ->
                        Toast.makeText(this, "שגיאה: ${e.message ?: e.javaClass.simpleName}\nאולי צריך להוריד את המילון (באפליקציה)", Toast.LENGTH_LONG).show()
                    }
                }
            }
        }, 250)
    }

    // ------------------------------------------------------------------ overlay
    private fun showOverlay(lines: List<TranslatedLine>, scale: Float) {
        closeOverlay()
        val v = OverlayView(this, lines, scale)
        v.setOnClickListener { closeOverlay() }
        val lp = WindowManager.LayoutParams(
            WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.MATCH_PARENT, overlayType(),
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or
                WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS,
            PixelFormat.TRANSLUCENT
        ).apply {
            gravity = Gravity.TOP or Gravity.START
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R)
                layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS
            else if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P)
                layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
        }
        wm.addView(v, lp)
        overlay = v
        // keep the bubble above the overlay
        bubble?.let { b -> wm.removeView(b); wm.addView(b, bubbleParams) }
    }

    private fun closeOverlay() {
        overlay?.let { runCatching { wm.removeView(it) } }
        overlay = null
    }

    // ------------------------------------------------------------------ notification
    private fun buildNotification(): Notification {
        val nm = getSystemService(NOTIFICATION_SERVICE) as NotificationManager
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O)
            nm.createNotificationChannel(NotificationChannel(CHANNEL, "מתרגם מסך", NotificationManager.IMPORTANCE_LOW))
        val stop = PendingIntent.getService(
            this, 0, Intent(this, TranslatorService::class.java).setAction(ACTION_STOP),
            PendingIntent.FLAG_IMMUTABLE
        )
        val open = PendingIntent.getActivity(
            this, 1, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE
        )
        val builder = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) Notification.Builder(this, CHANNEL)
        else @Suppress("DEPRECATION") Notification.Builder(this)
        return builder
            .setSmallIcon(R.drawable.ic_notify)
            .setContentTitle("מתרגם המסך פועל")
            .setContentText("לחץ על הבועה הכחולה כדי לתרגם את המסך")
            .setContentIntent(open)
            .setOngoing(true)
            .addAction(Notification.Action.Builder(null, "עצור", stop).build())
            .build()
    }

    override fun onDestroy() {
        running = false
        closeOverlay()
        bubble?.let { runCatching { wm.removeView(it) } }
        bubble = null
        display?.release(); display = null
        reader?.close(); reader = null
        synchronized(imageLock) { latest?.close(); latest = null }
        projection?.stop(); projection = null
        imageThread.quitSafely()
        worker.shutdown()
        super.onDestroy()
    }
}
