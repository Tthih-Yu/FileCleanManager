package com.example.clean.data

import android.R

enum class FileGroup(val title: String) {
    DOCUMENT("文档"),
    MEDIA("媒体"),
    PACKAGE("安装与压缩"),
    SYSTEM("数据与缓存"),
    OTHER("其他")
}

enum class FileCategory(
    val title: String,
    val extensions: Set<String>,
    val iconRes: Int,
    val group: FileGroup
) {
    PDF(
        title = "PDF",
        extensions = setOf("pdf", "xps", "oxps"),
        iconRes = R.drawable.ic_menu_upload,
        group = FileGroup.DOCUMENT
    ),
    WORD(
        title = "Word",
        extensions = setOf("doc", "docx", "dot", "dotx", "rtf", "odt", "wps", "pages"),
        iconRes = R.drawable.ic_menu_edit,
        group = FileGroup.DOCUMENT
    ),
    POWERPOINT(
        title = "PPT/演示",
        extensions = setOf("ppt", "pptx", "pps", "ppsx", "odp", "key"),
        iconRes = R.drawable.ic_menu_slideshow,
        group = FileGroup.DOCUMENT
    ),
    SPREADSHEET(
        title = "Excel/表格",
        extensions = setOf("xls", "xlsx", "csv", "tsv", "ods", "numbers", "et"),
        iconRes = R.drawable.ic_menu_sort_by_size,
        group = FileGroup.DOCUMENT
    ),
    TEXT(
        title = "文本",
        extensions = setOf("txt", "text", "log", "ini", "conf", "cfg"),
        iconRes = R.drawable.ic_menu_edit,
        group = FileGroup.DOCUMENT
    ),
    MARKDOWN(
        title = "Markdown/笔记",
        extensions = setOf("md", "markdown", "note", "memo"),
        iconRes = R.drawable.ic_menu_edit,
        group = FileGroup.DOCUMENT
    ),
    EBOOK(
        title = "电子书",
        extensions = setOf("epub", "mobi", "azw", "azw3", "fb2", "chm"),
        iconRes = R.drawable.ic_menu_agenda,
        group = FileGroup.DOCUMENT
    ),
    IMAGE(
        title = "图片",
        extensions = setOf("jpg", "jpeg", "png", "webp", "gif", "bmp", "heic", "heif", "raw", "dng", "tif", "tiff"),
        iconRes = R.drawable.ic_menu_gallery,
        group = FileGroup.MEDIA
    ),
    SCREENSHOT(
        title = "截图",
        extensions = setOf("jpg", "jpeg", "png", "webp", "heic", "heif"),
        iconRes = R.drawable.ic_menu_camera,
        group = FileGroup.MEDIA
    ),
    VIDEO(
        title = "视频",
        extensions = setOf("mp4", "mkv", "avi", "mov", "wmv", "flv", "webm", "3gp", "m4v", "ts"),
        iconRes = R.drawable.ic_media_play,
        group = FileGroup.MEDIA
    ),
    AUDIO(
        title = "音频",
        extensions = setOf("mp3", "aac", "flac", "wav", "ogg", "m4a", "opus", "wma", "amr"),
        iconRes = R.drawable.ic_media_ff,
        group = FileGroup.MEDIA
    ),
    RECORDING(
        title = "录音",
        extensions = setOf("mp3", "aac", "flac", "wav", "ogg", "m4a", "opus", "amr"),
        iconRes = R.drawable.ic_btn_speak_now,
        group = FileGroup.MEDIA
    ),
    ARCHIVE(
        title = "压缩包",
        extensions = setOf("zip", "rar", "7z", "tar", "gz", "bz2", "xz", "iso"),
        iconRes = R.drawable.ic_menu_save,
        group = FileGroup.PACKAGE
    ),
    APK(
        title = "安装包",
        extensions = setOf("apk", "apks", "xapk"),
        iconRes = R.drawable.sym_def_app_icon,
        group = FileGroup.PACKAGE
    ),
    DATA(
        title = "数据/备份",
        extensions = setOf("json", "xml", "db", "sqlite", "sql", "bak", "backup"),
        iconRes = R.drawable.ic_menu_manage,
        group = FileGroup.SYSTEM
    ),
    OTHER(
        title = "其他",
        extensions = emptySet(),
        iconRes = R.drawable.ic_menu_help,
        group = FileGroup.OTHER
    );

    companion object {
        fun fromExtension(extension: String): FileCategory {
            val normalized = extension.lowercase()
            return entries.firstOrNull { normalized in it.extensions } ?: OTHER
        }
    }
}
