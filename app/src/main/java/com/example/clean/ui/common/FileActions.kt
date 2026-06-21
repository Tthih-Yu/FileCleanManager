package com.example.clean.ui.common

import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.webkit.MimeTypeMap
import android.view.ViewGroup
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.Toast
import androidx.core.content.FileProvider
import com.example.clean.R
import com.example.clean.data.FileCategory
import com.example.clean.data.ScannedFile
import com.example.clean.data.formatBytes
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import java.io.File

object FileActions {

    fun previewOrOpen(context: Context, file: ScannedFile) {
        if (file.category == FileCategory.IMAGE || file.category == FileCategory.SCREENSHOT) {
            previewImage(context, file)
        } else {
            open(context, file)
        }
    }

    fun open(context: Context, file: ScannedFile) {
        openExternal(context, file)
    }

    private fun openExternal(context: Context, file: ScannedFile) {
        val uri = file.toContentUriOrNull(context) ?: run {
            Toast.makeText(context, "无法访问此文件，可能已被移动或删除。", Toast.LENGTH_SHORT).show()
            return
        }
        val intent = Intent(Intent.ACTION_VIEW).apply {
            setDataAndType(uri, file.mimeType())
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        }
        runCatching { context.startActivity(intent) }
            .onFailure { error ->
                val message = if (error is ActivityNotFoundException) {
                    "没有找到可以打开此文件的应用。"
                } else {
                    "打开文件失败。"
                }
                Toast.makeText(context, message, Toast.LENGTH_SHORT).show()
            }
    }

    fun share(context: Context, file: ScannedFile) {
        val uri = file.toContentUriOrNull(context) ?: run {
            Toast.makeText(context, "无法分享此文件，可能已被移动或删除。", Toast.LENGTH_SHORT).show()
            return
        }
        val intent = Intent(Intent.ACTION_SEND).apply {
            type = file.mimeType()
            putExtra(Intent.EXTRA_STREAM, uri)
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        }
        runCatching { context.startActivity(Intent.createChooser(intent, "分享文件")) }
            .onFailure { Toast.makeText(context, "没有找到可以分享此文件的应用。", Toast.LENGTH_SHORT).show() }
    }

    private fun ScannedFile.toContentUriOrNull(context: Context): Uri? =
        runCatching {
            val source = File(path)
            if (!source.exists()) return@runCatching null
            FileProvider.getUriForFile(
                context,
                "${context.packageName}.fileprovider",
                source
            )
        }.getOrNull()

    private fun ScannedFile.mimeType(): String {
        return MimeTypeMap.getSingleton()
            .getMimeTypeFromExtension(extension)
            ?: "application/octet-stream"
    }

    private fun previewImage(context: Context, file: ScannedFile) {
        val metrics = context.resources.displayMetrics
        val imageView = ImageView(context).apply {
            adjustViewBounds = true
            maxHeight = metrics.heightPixels * 2 / 3
            scaleType = ImageView.ScaleType.FIT_CENTER
            setImageResource(file.category.iconRes)
            setTag(R.id.thumbnail_request_tag, null)
        }
        val container = FrameLayout(context).apply {
            setPadding(24, 16, 24, 0)
            addView(
                imageView,
                FrameLayout.LayoutParams(
                    ViewGroup.LayoutParams.MATCH_PARENT,
                    ViewGroup.LayoutParams.WRAP_CONTENT
                )
            )
        }

        MaterialAlertDialogBuilder(context)
            .setTitle(file.name)
            .setMessage("${file.sizeBytes.formatBytes()}  |  ${file.path}")
            .setView(container)
            .setNegativeButton("关闭", null)
            .setNeutralButton("分享") { _, _ -> share(context, file) }
            .setPositiveButton("外部打开") { _, _ -> openExternal(context, file) }
            .show()

        ImageThumbnailLoader.load(
            imageView = imageView,
            path = file.path,
            maxWidth = metrics.widthPixels,
            maxHeight = metrics.heightPixels,
            placeholderRes = file.category.iconRes
        ) { loaded ->
            if (!loaded) {
                Toast.makeText(context, "无法预览此图片，可尝试用外部应用打开。", Toast.LENGTH_SHORT).show()
            }
        }
    }
}
