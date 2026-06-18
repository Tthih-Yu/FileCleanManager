package com.example.clean.data

object StorageSafety {
    private val sensitivePatterns = listOf(
        "/android/data/",
        "/android/obb/",
        "/dcim/camera",
        "/dcim/",
        "/pictures/",
        "/tencent/",
        "/qq/",
        "/wechat/",
        "/micromsg/",
        "/com.tencent.mm/",
        "/com.tencent.mobileqq/"
    )

    fun isSensitivePath(path: String): Boolean {
        val normalized = path.replace('\\', '/').lowercase()
        return sensitivePatterns.any { normalized.contains(it) }
    }

    fun warningFor(files: List<ScannedFile>): String? {
        val sensitiveCount = files.count { isSensitivePath(it.path) }
        if (sensitiveCount == 0) return null
        return "其中 $sensitiveCount 个文件位于相册、聊天应用或 Android 数据等高风险目录。建议只删除你确认不再需要的文件。"
    }
}
