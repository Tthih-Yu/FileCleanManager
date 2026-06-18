package com.example.clean.ui.common

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.os.Handler
import android.os.Looper
import android.util.LruCache
import android.widget.ImageView
import com.example.clean.R
import java.util.concurrent.Executors

object ImageThumbnailLoader {

    private val mainHandler = Handler(Looper.getMainLooper())
    private val executor = Executors.newFixedThreadPool(2)
    private val memoryCache = object : LruCache<String, Bitmap>(12 * 1024) {
        override fun sizeOf(key: String, value: Bitmap): Int {
            return value.byteCount / 1024
        }
    }

    fun load(
        imageView: ImageView,
        path: String,
        maxWidth: Int,
        maxHeight: Int,
        placeholderRes: Int,
        onLoaded: ((Boolean) -> Unit)? = null
    ) {
        val key = "$path|$maxWidth|$maxHeight"
        imageView.setTag(R.id.thumbnail_request_tag, key)

        memoryCache.get(key)?.let { cached ->
            imageView.setImageBitmap(cached)
            onLoaded?.invoke(true)
            return
        }

        imageView.setImageResource(placeholderRes)
        executor.execute {
            val thumbnail = decode(path, maxWidth, maxHeight)
            if (thumbnail != null) {
                memoryCache.put(key, thumbnail)
            }
            mainHandler.post {
                if (imageView.getTag(R.id.thumbnail_request_tag) == key) {
                    if (thumbnail != null) {
                        imageView.setImageBitmap(thumbnail)
                    } else {
                        imageView.setImageResource(placeholderRes)
                    }
                    onLoaded?.invoke(thumbnail != null)
                }
            }
        }
    }

    fun decode(path: String, maxWidth: Int, maxHeight: Int): Bitmap? {
        val bounds = BitmapFactory.Options().apply {
            inJustDecodeBounds = true
        }
        BitmapFactory.decodeFile(path, bounds)
        if (bounds.outWidth <= 0 || bounds.outHeight <= 0) return null

        val options = BitmapFactory.Options().apply {
            inSampleSize = sampleSize(bounds.outWidth, bounds.outHeight, maxWidth, maxHeight)
            inPreferredConfig = Bitmap.Config.RGB_565
        }
        return runCatching { BitmapFactory.decodeFile(path, options) }.getOrNull()
    }

    private fun sampleSize(width: Int, height: Int, maxWidth: Int, maxHeight: Int): Int {
        var sample = 1
        var halfWidth = width / 2
        var halfHeight = height / 2
        while (halfWidth / sample >= maxWidth && halfHeight / sample >= maxHeight) {
            sample *= 2
        }
        return sample.coerceAtLeast(1)
    }
}
