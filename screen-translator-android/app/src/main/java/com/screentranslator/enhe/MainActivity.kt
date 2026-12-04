package com.screentranslator.enhe

import android.Manifest
import android.app.Activity
import android.content.Intent
import android.graphics.Color
import android.graphics.Typeface
import android.media.projection.MediaProjectionManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import android.view.Gravity
import android.view.View
import android.widget.Button
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.result.contract.ActivityResultContracts
import androidx.core.content.ContextCompat

class MainActivity : ComponentActivity() {

    private lateinit var status: TextView

    private val notifPermission =
        registerForActivityResult(ActivityResultContracts.RequestPermission()) { askScreenCapture() }

    private val screenCapture =
        registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { result ->
            if (result.resultCode == Activity.RESULT_OK && result.data != null) {
                val i = Intent(this, TranslatorService::class.java)
                    .putExtra(TranslatorService.EXTRA_RESULT_CODE, result.resultCode)
                    .putExtra(TranslatorService.EXTRA_DATA, result.data)
                ContextCompat.startForegroundService(this, i)
                Toast.makeText(this, "המתרגם פועל – לחץ על הבועה הכחולה כדי לתרגם", Toast.LENGTH_LONG).show()
                moveTaskToBack(true)
            } else {
                Toast.makeText(this, "צריך לאשר צילום מסך כדי לתרגם", Toast.LENGTH_LONG).show()
            }
        }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val dp = resources.displayMetrics.density
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutDirection = View.LAYOUT_DIRECTION_RTL
            setPadding((20 * dp).toInt(), (48 * dp).toInt(), (20 * dp).toInt(), (20 * dp).toInt())
            fitsSystemWindows = true
        }
        fun text(s: String, size: Float, bold: Boolean = false) = TextView(this).apply {
            text = s; textSize = size; setTextColor(Color.rgb(30, 30, 30))
            gravity = Gravity.START; textDirection = View.TEXT_DIRECTION_RTL
            if (bold) setTypeface(typeface, Typeface.BOLD)
            setPadding(0, (6 * dp).toInt(), 0, (6 * dp).toInt())
        }
        fun button(s: String, onClick: () -> Unit) = Button(this).apply {
            text = s; textSize = 17f; isAllCaps = false; setOnClickListener { onClick() }
        }

        root.addView(text("מתרגם מסך  English ⇢ עברית", 24f, true))
        root.addView(text("כל טקסט באנגלית על המסך מתורגם לעברית, והאנגלית המקורית מופיעה מעל התרגום.", 16f))
        status = text("", 15f).apply { setTextColor(Color.rgb(26, 115, 232)) }
        root.addView(status)

        root.addView(text("שלב 1", 14f, true))
        root.addView(button("אישור הצגה מעל אפליקציות אחרות") {
            startActivity(Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$packageName")))
        })
        root.addView(text("שלב 2 (פעם אחת, דורש אינטרנט, כ-30MB)", 14f, true))
        root.addView(button("הורדת מילון תרגום אנגלית-עברית") { downloadModel() })
        root.addView(text("שלב 3", 14f, true))
        root.addView(button("▶  הפעל את המתרגם") { start() })
        root.addView(button("■  עצור") {
            stopService(Intent(this, TranslatorService::class.java)); refresh()
        })
        root.addView(text(
            "איך משתמשים:\n" +
            "• אחרי ההפעלה מופיעה בועה כחולה \"עב\" על המסך. אפשר לגרור אותה לכל מקום.\n" +
            "• לחיצה על הבועה – כל המסך מתורגם.\n" +
            "• לחיצה על התרגום או על הבועה שוב – סוגר את התרגום.\n" +
            "• לחיצה ארוכה על הבועה – עוצרת את המתרגם.\n" +
            "• התרגום נעשה על הטלפון עצמו, גם בלי אינטרנט (אחרי הורדת המילון).", 15f))

        setContentView(ScrollView(this).apply { addView(root) })
    }

    override fun onResume() {
        super.onResume()
        refresh()
    }

    private fun refresh() {
        val overlay = Settings.canDrawOverlays(this)
        status.text = buildString {
            append(if (overlay) "✓ הרשאת הצגה מעל אפליקציות ניתנה\n" else "✗ חסרה הרשאת הצגה מעל אפליקציות\n")
            append(if (TranslatorService.running) "✓ המתרגם פועל" else "המתרגם כבוי")
        }
    }

    private fun downloadModel() {
        status.text = "מוריד מילון... (זה יכול לקחת דקה)"
        TranslationEngine.ensureModel(
            onDone = { runOnUiThread { Toast.makeText(this, "המילון מוכן ✓", Toast.LENGTH_SHORT).show(); refresh() } },
            onError = { e -> runOnUiThread { status.text = "שגיאה בהורדה: ${e.message}\nבדוק חיבור לאינטרנט ונסה שוב" } }
        )
    }

    private fun start() {
        if (!Settings.canDrawOverlays(this)) {
            Toast.makeText(this, "קודם צריך לאשר הצגה מעל אפליקציות (שלב 1)", Toast.LENGTH_LONG).show()
            return
        }
        if (Build.VERSION.SDK_INT >= 33 &&
            ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) != android.content.pm.PackageManager.PERMISSION_GRANTED
        ) {
            notifPermission.launch(Manifest.permission.POST_NOTIFICATIONS)
        } else askScreenCapture()
    }

    private fun askScreenCapture() {
        val mpm = getSystemService(MEDIA_PROJECTION_SERVICE) as MediaProjectionManager
        screenCapture.launch(mpm.createScreenCaptureIntent())
    }
}
