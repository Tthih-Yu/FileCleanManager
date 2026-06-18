package com.example.clean.data

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.util.Locale

class StorageCache(context: Context) {

    private val cacheFile = File(context.applicationContext.filesDir, CACHE_FILE_NAME)

    data class CachedScan(
        val options: ScanOptions,
        val report: ScanReport
    )

    fun load(): CachedScan? {
        return runCatching {
            if (!cacheFile.exists() || cacheFile.length() == 0L) return null
            val root = JSONObject(cacheFile.readText(Charsets.UTF_8))
            if (root.optInt("version", 0) != CACHE_VERSION) return null
            val options = root.optJSONObject("options")?.toScanOptions() ?: ScanOptions.DEFAULT
            val report = root.optJSONObject("report")?.toScanReport() ?: return null
            CachedScan(options, report)
        }.getOrNull()
    }

    fun save(options: ScanOptions, report: ScanReport) {
        runCatching {
            val root = JSONObject()
                .put("version", CACHE_VERSION)
                .put("savedAt", System.currentTimeMillis())
                .put("options", options.toJson())
                .put("report", report.toJson())
            cacheFile.parentFile?.mkdirs()
            cacheFile.writeText(root.toString(), Charsets.UTF_8)
        }
    }

    fun clear() {
        runCatching { cacheFile.delete() }
    }

    private fun ScanOptions.toJson(): JSONObject {
        return JSONObject()
            .put("scanRootFiles", scanRootFiles)
            .put("includedDirectories", includedDirectories.toJsonArray())
            .put("skippedDirectories", skippedDirectories.toJsonArray())
            .put("customExtensions", customExtensions.toJsonArray())
            .put("customExtensionsOnly", customExtensionsOnly)
            .put("scanDuplicateFiles", scanDuplicateFiles)
            .put("scanImageQuality", scanImageQuality)
            .put("scanHardLinks", scanHardLinks)
    }

    private fun JSONObject.toScanOptions(): ScanOptions {
        return ScanOptions(
            scanRootFiles = optBoolean("scanRootFiles", true),
            includedDirectories = stringSet("includedDirectories"),
            skippedDirectories = stringSet("skippedDirectories"),
            customExtensions = stringSet("customExtensions").mapTo(linkedSetOf<String>()) {
                it.trim().trimStart('.').lowercase(Locale.getDefault())
            },
            customExtensionsOnly = optBoolean("customExtensionsOnly", false),
            scanDuplicateFiles = optBoolean("scanDuplicateFiles", false),
            scanImageQuality = optBoolean("scanImageQuality", false),
            scanHardLinks = optBoolean("scanHardLinks", false)
        )
    }

    private fun ScanReport.toJson(): JSONObject {
        return JSONObject()
            .put("files", files.toJsonArray { it.toJson() })
            .put("summaries", summaries.toJsonArray { it.toJson() })
            .put("cleanupSuggestions", cleanupSuggestions.toJsonArray { it.toJson() })
            .put("totalBytes", totalBytes)
            .put("skippedDirectories", skippedDirectories)
            .put("duplicateGroups", duplicateGroups.toJsonArray { it.toJson() })
            .put("imageSimilarityGroups", imageSimilarityGroups.toJsonArray { it.toJson() })
            .put("lowResolutionImages", lowResolutionImages.toJsonArray { it.toJson() })
            .put("apkFiles", apkFiles.toJsonArray { it.toJson() })
            .put("directoryStats", directoryStats.toJsonArray { it.toJson() })
            .put("appCleanupGroups", appCleanupGroups.toJsonArray { it.toJson() })
            .put("ruleMatchGroups", ruleMatchGroups.toJsonArray { it.toJson() })
            .put("emptyDirectories", emptyDirectories.toJsonArray { it.toJson() })
            .put("residualDirectories", residualDirectories.toJsonArray { it.toJson() })
            .put("hardLinkGroups", hardLinkGroups.toJsonArray { it.toJson() })
            .put("recycleEntries", recycleEntries.toJsonArray { it.toJson() })
            .put("scannedAt", scannedAt)
    }

    private fun JSONObject.toScanReport(): ScanReport {
        val files = fileList("files")
        return ScanReport(
            files = files,
            summaries = optJSONArray("summaries")?.mapObjects { it.toCategorySummary() }.orEmpty(),
            cleanupSuggestions = optJSONArray("cleanupSuggestions")?.mapObjects {
                it.toCleanupSuggestion()
            }.orEmpty(),
            totalBytes = optLong("totalBytes", files.sumOf { it.sizeBytes }),
            skippedDirectories = optInt("skippedDirectories", 0),
            duplicateGroups = optJSONArray("duplicateGroups")?.mapObjects {
                it.toDuplicateFileGroup()
            }.orEmpty(),
            imageSimilarityGroups = optJSONArray("imageSimilarityGroups")?.mapObjects {
                it.toImageSimilarityGroup()
            }.orEmpty(),
            lowResolutionImages = fileList("lowResolutionImages"),
            apkFiles = optJSONArray("apkFiles")?.mapObjects { it.toApkFileInfo() }.orEmpty(),
            directoryStats = optJSONArray("directoryStats")?.mapObjects { it.toDirectoryStat() }.orEmpty(),
            appCleanupGroups = optJSONArray("appCleanupGroups")?.mapObjects { it.toAppCleanupGroup() }.orEmpty(),
            ruleMatchGroups = optJSONArray("ruleMatchGroups")?.mapObjects { it.toRuleMatchGroup() }.orEmpty(),
            emptyDirectories = optJSONArray("emptyDirectories")?.mapObjects { it.toEmptyDirectoryInfo() }.orEmpty(),
            residualDirectories = optJSONArray("residualDirectories")?.mapObjects { it.toResidualDirectoryInfo() }.orEmpty(),
            hardLinkGroups = optJSONArray("hardLinkGroups")?.mapObjects { it.toHardLinkGroup() }.orEmpty(),
            recycleEntries = optJSONArray("recycleEntries")?.mapObjects { it.toRecycleEntry() }.orEmpty(),
            scannedAt = optLong("scannedAt", System.currentTimeMillis())
        )
    }

    private fun ScannedFile.toJson(): JSONObject {
        return JSONObject()
            .put("name", name)
            .put("path", path)
            .put("extension", extension)
            .put("sizeBytes", sizeBytes)
            .put("modifiedAt", modifiedAt)
            .put("category", category.name)
    }

    private fun JSONObject.toScannedFile(): ScannedFile? {
        val path = optString("path").takeIf { it.isNotBlank() } ?: return null
        val name = optString("name", File(path).name)
        val extension = optString("extension", name.substringAfterLast('.', ""))
            .trim()
            .trimStart('.')
            .lowercase(Locale.getDefault())
        val category = fileCategory("category") ?: FileCategory.fromExtension(extension)
        return ScannedFile(
            name = name,
            path = path,
            extension = extension,
            sizeBytes = optLong("sizeBytes", 0L),
            modifiedAt = optLong("modifiedAt", 0L),
            category = category
        )
    }

    private fun RecycleEntry.toJson(): JSONObject {
        return JSONObject()
            .put("id", id)
            .put("originalPath", originalPath)
            .put("trashPath", trashPath)
            .put("name", name)
            .put("extension", extension)
            .put("sizeBytes", sizeBytes)
            .put("deletedAt", deletedAt)
            .put("category", category.name)
    }

    private fun JSONObject.toRecycleEntry(): RecycleEntry? {
        val originalPath = optString("originalPath").takeIf { it.isNotBlank() } ?: return null
        val trashPath = optString("trashPath").takeIf { it.isNotBlank() } ?: return null
        val name = optString("name", File(originalPath).name)
        val extension = optString("extension", name.substringAfterLast('.', ""))
            .trim()
            .trimStart('.')
            .lowercase(Locale.getDefault())
        return RecycleEntry(
            id = optString("id", trashPath),
            originalPath = originalPath,
            trashPath = trashPath,
            name = name,
            extension = extension,
            sizeBytes = optLong("sizeBytes", 0L),
            deletedAt = optLong("deletedAt", 0L),
            category = fileCategory("category") ?: FileCategory.fromExtension(extension)
        )
    }

    private fun CategorySummary.toJson(): JSONObject {
        return JSONObject()
            .put("category", category.name)
            .put("fileCount", fileCount)
            .put("sizeBytes", sizeBytes)
    }

    private fun JSONObject.toCategorySummary(): CategorySummary? {
        val category = fileCategory("category") ?: return null
        return CategorySummary(
            category = category,
            fileCount = optInt("fileCount", 0),
            sizeBytes = optLong("sizeBytes", 0L)
        )
    }

    private fun CleanupSuggestion.toJson(): JSONObject {
        return JSONObject()
            .put("type", type.name)
            .put("title", title)
            .put("description", description)
            .put("files", files.toJsonArray { it.toJson() })
            .put("actionFiles", actionFiles.toJsonArray { it.toJson() })
    }

    private fun JSONObject.toCleanupSuggestion(): CleanupSuggestion? {
        val type = cleanupType("type") ?: return null
        val files = fileList("files")
        val actionFiles = if (has("actionFiles")) fileList("actionFiles") else files
        return CleanupSuggestion(
            type = type,
            title = optString("title", type.name),
            description = optString("description", ""),
            files = files,
            actionFiles = actionFiles
        )
    }

    private fun DuplicateFileGroup.toJson(): JSONObject {
        return JSONObject()
            .put("signature", signature)
            .put("keepFile", keepFile.toJson())
            .put("files", files.toJsonArray { it.toJson() })
    }

    private fun JSONObject.toDuplicateFileGroup(): DuplicateFileGroup? {
        val files = fileList("files")
        if (files.size < 2) return null
        val keepFile = optJSONObject("keepFile")?.toScannedFile() ?: files.first()
        return DuplicateFileGroup(
            signature = optString("signature", keepFile.path),
            keepFile = keepFile,
            files = files
        )
    }

    private fun ImageSimilarityGroup.toJson(): JSONObject {
        return JSONObject()
            .put("signature", signature)
            .put("keepFile", keepFile.toJson())
            .put("files", files.toJsonArray { it.toJson() })
    }

    private fun JSONObject.toImageSimilarityGroup(): ImageSimilarityGroup? {
        val files = fileList("files")
        if (files.size < 2) return null
        val keepFile = optJSONObject("keepFile")?.toScannedFile() ?: files.first()
        return ImageSimilarityGroup(
            signature = optString("signature", keepFile.path),
            keepFile = keepFile,
            files = files
        )
    }

    private fun ApkFileInfo.toJson(): JSONObject {
        return JSONObject()
            .put("file", file.toJson())
            .putNullable("packageName", packageName)
            .putNullable("versionName", versionName)
            .putNullable("versionCode", versionCode)
            .putNullable("installedVersionCode", installedVersionCode)
    }

    private fun JSONObject.toApkFileInfo(): ApkFileInfo? {
        val file = optJSONObject("file")?.toScannedFile() ?: return null
        return ApkFileInfo(
            file = file,
            packageName = nullableString("packageName"),
            versionName = nullableString("versionName"),
            versionCode = nullableLong("versionCode"),
            installedVersionCode = nullableLong("installedVersionCode")
        )
    }

    private fun DirectoryStat.toJson(): JSONObject {
        return JSONObject()
            .put("path", path)
            .put("sizeBytes", sizeBytes)
            .put("fileCount", fileCount)
            .put("isSensitive", isSensitive)
            .put("files", files.toJsonArray { it.toJson() })
    }

    private fun JSONObject.toDirectoryStat(): DirectoryStat? {
        val path = optString("path").takeIf { it.isNotBlank() } ?: return null
        return DirectoryStat(
            path = path,
            sizeBytes = optLong("sizeBytes", 0L),
            fileCount = optInt("fileCount", 0),
            isSensitive = optBoolean("isSensitive", false),
            files = fileList("files")
        )
    }

    private fun AppCleanupGroup.toJson(): JSONObject {
        return JSONObject()
            .put("appName", appName)
            .putNullable("packageName", packageName)
            .put("isSensitive", isSensitive)
            .put("files", files.toJsonArray { it.toJson() })
    }

    private fun JSONObject.toAppCleanupGroup(): AppCleanupGroup? {
        val files = fileList("files")
        if (files.isEmpty()) return null
        return AppCleanupGroup(
            appName = optString("appName", "应用缓存"),
            packageName = nullableString("packageName"),
            files = files,
            isSensitive = optBoolean("isSensitive", false)
        )
    }

    private fun RuleMatchGroup.toJson(): JSONObject {
        return JSONObject()
            .put("ruleId", ruleId)
            .put("title", title)
            .put("description", description)
            .put("riskLevel", riskLevel)
            .put("files", files.toJsonArray { it.toJson() })
    }

    private fun JSONObject.toRuleMatchGroup(): RuleMatchGroup? {
        val files = fileList("files")
        if (files.isEmpty()) return null
        return RuleMatchGroup(
            ruleId = optString("ruleId", "rule"),
            title = optString("title", "规则命中"),
            description = optString("description", ""),
            files = files,
            riskLevel = optInt("riskLevel", 1)
        )
    }

    private fun EmptyDirectoryInfo.toJson(): JSONObject {
        return JSONObject()
            .put("path", path)
            .put("modifiedAt", modifiedAt)
            .put("isSensitive", isSensitive)
    }

    private fun JSONObject.toEmptyDirectoryInfo(): EmptyDirectoryInfo? {
        val path = optString("path").takeIf { it.isNotBlank() } ?: return null
        return EmptyDirectoryInfo(
            path = path,
            modifiedAt = optLong("modifiedAt", 0L),
            isSensitive = optBoolean("isSensitive", false)
        )
    }

    private fun ResidualDirectoryInfo.toJson(): JSONObject {
        return JSONObject()
            .put("path", path)
            .putNullable("packageName", packageName)
            .put("sizeBytes", sizeBytes)
            .put("fileCount", fileCount)
            .put("files", files.toJsonArray { it.toJson() })
    }

    private fun JSONObject.toResidualDirectoryInfo(): ResidualDirectoryInfo? {
        val path = optString("path").takeIf { it.isNotBlank() } ?: return null
        return ResidualDirectoryInfo(
            path = path,
            packageName = nullableString("packageName"),
            sizeBytes = optLong("sizeBytes", 0L),
            fileCount = optInt("fileCount", 0),
            files = fileList("files")
        )
    }

    private fun HardLinkGroup.toJson(): JSONObject {
        return JSONObject()
            .put("deviceId", deviceId)
            .put("inode", inode)
            .put("files", files.toJsonArray { it.toJson() })
    }

    private fun JSONObject.toHardLinkGroup(): HardLinkGroup? {
        val files = fileList("files")
        if (files.size < 2) return null
        return HardLinkGroup(
            deviceId = optLong("deviceId", 0L),
            inode = optLong("inode", 0L),
            files = files
        )
    }

    private fun Iterable<String>.toJsonArray(): JSONArray {
        val array = JSONArray()
        forEach { value -> array.put(value) }
        return array
    }

    private fun <T> Iterable<T>.toJsonArray(transform: (T) -> JSONObject): JSONArray {
        val array = JSONArray()
        forEach { value -> array.put(transform(value)) }
        return array
    }

    private fun JSONObject.fileList(name: String): List<ScannedFile> {
        return optJSONArray(name)?.mapObjects { it.toScannedFile() }.orEmpty()
    }

    private fun JSONObject.stringSet(name: String): Set<String> {
        val array = optJSONArray(name) ?: return emptySet()
        val values = linkedSetOf<String>()
        for (index in 0 until array.length()) {
            val value = array.optString(index).trim()
            if (value.isNotBlank()) values += value
        }
        return values
    }

    private fun <T> JSONArray.mapObjects(transform: (JSONObject) -> T?): List<T> {
        val values = mutableListOf<T>()
        for (index in 0 until length()) {
            val mapped = optJSONObject(index)?.let(transform)
            if (mapped != null) values += mapped
        }
        return values
    }

    private fun JSONObject.putNullable(name: String, value: Any?): JSONObject {
        return put(name, value ?: JSONObject.NULL)
    }

    private fun JSONObject.nullableString(name: String): String? {
        if (!has(name) || isNull(name)) return null
        return optString(name).takeIf { it.isNotBlank() }
    }

    private fun JSONObject.nullableLong(name: String): Long? {
        if (!has(name) || isNull(name)) return null
        return optLong(name)
    }

    private fun JSONObject.fileCategory(name: String): FileCategory? {
        return runCatching { FileCategory.valueOf(optString(name)) }.getOrNull()
    }

    private fun JSONObject.cleanupType(name: String): CleanupType? {
        return runCatching { CleanupType.valueOf(optString(name)) }.getOrNull()
    }

    private companion object {
        const val CACHE_FILE_NAME = "last_scan_report.json"
        const val CACHE_VERSION = 1
    }
}
