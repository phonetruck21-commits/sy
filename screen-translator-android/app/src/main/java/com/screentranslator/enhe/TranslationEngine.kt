package com.screentranslator.enhe

import android.graphics.Bitmap
import android.graphics.Rect
import com.google.android.gms.tasks.Tasks
import com.google.mlkit.common.model.DownloadConditions
import com.google.mlkit.nl.translate.TranslateLanguage
import com.google.mlkit.nl.translate.Translation
import com.google.mlkit.nl.translate.TranslatorOptions
import com.google.mlkit.vision.common.InputImage
import com.google.mlkit.vision.text.TextRecognition
import com.google.mlkit.vision.text.latin.TextRecognizerOptions

data class TranslatedLine(val box: Rect, val english: String, val hebrew: String)

/** On-device OCR (ML Kit text recognition) + on-device English→Hebrew translation. */
object TranslationEngine {
    private val recognizer by lazy { TextRecognition.getClient(TextRecognizerOptions.DEFAULT_OPTIONS) }
    private val translator by lazy {
        Translation.getClient(
            TranslatorOptions.Builder()
                .setSourceLanguage(TranslateLanguage.ENGLISH)
                .setTargetLanguage(TranslateLanguage.HEBREW)
                .build()
        )
    }
    private val cache = object : LinkedHashMap<String, String>(512, 0.75f, true) {
        override fun removeEldestEntry(eldest: MutableMap.MutableEntry<String, String>?) = size > 2000
    }
    private val english = Regex("[A-Za-z]{2,}")

    fun ensureModel(onDone: () -> Unit, onError: (Exception) -> Unit) {
        translator.downloadModelIfNeeded(DownloadConditions.Builder().build())
            .addOnSuccessListener { onDone() }
            .addOnFailureListener { onError(it) }
    }

    /** Blocking – call from a background thread. */
    fun process(bitmap: Bitmap): List<TranslatedLine> {
        Tasks.await(translator.downloadModelIfNeeded(DownloadConditions.Builder().build()))
        val text = Tasks.await(recognizer.process(InputImage.fromBitmap(bitmap, 0)))
        val out = ArrayList<TranslatedLine>()
        for (block in text.textBlocks) for (line in block.lines) {
            val src = line.text.trim()
            val box = line.boundingBox ?: continue
            if (!english.containsMatchIn(src)) continue
            val he = synchronized(cache) { cache[src] } ?: runCatching {
                Tasks.await(translator.translate(src))
            }.getOrNull()?.also { synchronized(cache) { cache[src] = it } } ?: continue
            if (he.isNotBlank() && !he.equals(src, ignoreCase = true)) out += TranslatedLine(box, src, he)
        }
        return out
    }
}
