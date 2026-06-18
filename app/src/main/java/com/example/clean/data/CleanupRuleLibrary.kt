package com.example.clean.data

data class CleanupRule(
    val id: String,
    val title: String,
    val description: String,
    val riskLevel: Int,
    val pathKeywords: Set<String> = emptySet(),
    val nameSuffixes: Set<String> = emptySet(),
    val namePrefixes: Set<String> = emptySet()
) {
    fun matches(file: ScannedFile): Boolean {
        val normalizedPath = file.path.replace('\\', '/').lowercase()
        val normalizedName = file.name.lowercase()
        return pathKeywords.any { normalizedPath.contains(it) } ||
            nameSuffixes.any { normalizedName.endsWith(it) } ||
            namePrefixes.any { normalizedName.startsWith(it) }
    }
}

object CleanupRuleLibrary {

    val defaultRules: List<CleanupRule> = listOf(
        CleanupRule(
            id = "logs",
            title = "日志文件",
            description = "常见运行日志、崩溃日志和调试日志。",
            riskLevel = 1,
            pathKeywords = setOf("/logs/", "/log/", "/crash/", "/crashes/"),
            nameSuffixes = setOf(".log", ".trace", ".stacktrace")
        ),
        CleanupRule(
            id = "temporary",
            title = "临时文件",
            description = "下载中断、临时缓存和可重建的临时文件。",
            riskLevel = 1,
            pathKeywords = setOf("/tmp/", "/temp/", "/temporary/", "/cache/"),
            nameSuffixes = setOf(".tmp", ".temp", ".part", ".crdownload", ".download")
        ),
        CleanupRule(
            id = "thumbnails",
            title = "缩略图缓存",
            description = "图片、视频和聊天应用生成的缩略图缓存。",
            riskLevel = 1,
            pathKeywords = setOf("/thumb/", "/thumbs/", "/thumbnail/", "/thumbnails/", "/.thumbnails/")
        ),
        CleanupRule(
            id = "backup_old",
            title = "旧备份文件",
            description = "常见 .bak/.old/.backup 文件，需要确认后清理。",
            riskLevel = 2,
            nameSuffixes = setOf(".bak", ".old", ".backup", ".orig")
        ),
        CleanupRule(
            id = "app_ad_cache",
            title = "广告与网络缓存",
            description = "广告 SDK、WebView、网络请求等缓存目录。",
            riskLevel = 1,
            pathKeywords = setOf("/ad/", "/ads/", "/webview/", "/httpcache/", "/okhttp/", "/netcache/")
        )
    )
}
