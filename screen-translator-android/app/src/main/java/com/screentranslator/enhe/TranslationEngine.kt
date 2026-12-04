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

data class TranslatedWord(val box: Rect, val english: String, val hebrew: String)
data class TranslatedLine(val box: Rect, val words: List<TranslatedWord>)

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

    private val punctuation = ".,:;!?\"'“”‘’()[]{}<>-–—…*•|/\\".toCharArray()

    private fun translateWord(key: String): String? =
        synchronized(cache) { cache[key] } ?: runCatching { Tasks.await(translator.translate(key)) }
            .getOrNull()?.trim()?.also { synchronized(cache) { cache[key] = it } }

    /** Blocking – call from a background thread. Word over word: every English word gets its own translation. */
    fun process(bitmap: Bitmap): List<TranslatedLine> {
        Tasks.await(translator.downloadModelIfNeeded(DownloadConditions.Builder().build()))
        val text = Tasks.await(recognizer.process(InputImage.fromBitmap(bitmap, 0)))
        val out = ArrayList<TranslatedLine>()
        for (block in text.textBlocks) for (line in block.lines) {
            val lineBox = line.boundingBox ?: continue
            if (!english.containsMatchIn(line.text)) continue
            val words = ArrayList<TranslatedWord>()
            for (el in line.elements) {
                val box = el.boundingBox ?: continue
                val src = el.text.trim()
                val key = src.trim(*punctuation)
                val he = if (english.containsMatchIn(key)) translateWord(key) else null
                val ok = he != null && he.isNotBlank() && !he.equals(key, ignoreCase = true)
                words += TranslatedWord(box, src, if (ok) he!! else "")
            }
            if (words.any { it.hebrew.isNotEmpty() }) out += TranslatedLine(lineBox, words)
        }
        return out
    }
}
