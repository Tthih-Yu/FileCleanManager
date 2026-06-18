package com.example.clean.data

import java.util.Date

data class ScannedFile(
    val name: String,
    val path: String,
    val extension: String,
    val sizeBytes: Long,
    val modifiedAt: Long,
    val category: FileCategory
)

data class RecycleEntry(
    val id: String,
    val originalPath: String,
    val trashPath: String,
    val name: String,
    val extension: String,
    val sizeBytes: Long,
    val deletedAt: Long,
    val category: FileCategory
) {
    fun toScannedFile(): ScannedFile {
        return ScannedFile(
            name = name,
            path = trashPath,
            extension = extension,
            sizeBytes = sizeBytes,
            modifiedAt = deletedAt,
            category = category
        )
    }
}

data class CategorySummary(
    val category: FileCategory,
    val fileCount: Int,
    val sizeBytes: Long
)

enum class CleanupType {
    RECYCLE_BIN,
    APP_CACHE,
    CLEANUP_RULES,
    UNINSTALLED_APP_RESIDUE,
    EMPTY_DIRECTORIES,
    HARD_LINKS,
    LARGE_FILES,
    LARGE_VIDEOS,
    DUPLICATES,
    SIMILAR_IMAGES,
    LOW_RES_IMAGES,
    TEMP_FILES,
    EMPTY_FILES,
    SCREENSHOTS,
    INSTALLERS,
    INSTALLED_APKS,
    OLD_APKS,
    DUPLICATE_APKS,
    ARCHIVES,
    DOWNLOADS,
    OLD_DOWNLOADS,
    DIRECTORY_USAGE
}

data class CleanupSuggestion(
    val type: CleanupType,
    val title: String,
    val description: String,
    val files: List<ScannedFile>,
    val actionFiles: List<ScannedFile> = files
) {
    val fileCount: Int = files.size
    val sizeBytes: Long = actionFiles.sumOf { it.sizeBytes }
}

data class DeleteResult(
    val deletedFiles: List<ScannedFile>,
    val failedFiles: List<ScannedFile>
) {
    val freedBytes: Long = deletedFiles.sumOf { it.sizeBytes }
}

data class FileOperationResult(
    val completedFiles: List<ScannedFile>,
    val failedFiles: List<ScannedFile>
) {
    val completedBytes: Long = completedFiles.sumOf { it.sizeBytes }
}

data class RecycleOperationResult(
    val completedEntries: List<RecycleEntry>,
    val failedEntries: List<RecycleEntry>
) {
    val completedBytes: Long = completedEntries.sumOf { it.sizeBytes }
}

data class DuplicateFileGroup(
    val signature: String,
    val keepFile: ScannedFile,
    val files: List<ScannedFile>
) {
    val removableFiles: List<ScannedFile> = files.filterNot { it.path == keepFile.path }
    val wastedBytes: Long = removableFiles.sumOf { it.sizeBytes }
}

data class ImageSimilarityGroup(
    val signature: String,
    val keepFile: ScannedFile,
    val files: List<ScannedFile>
) {
    val lowerQualityFiles: List<ScannedFile> = files.filterNot { it.path == keepFile.path }
    val reclaimableBytes: Long = lowerQualityFiles.sumOf { it.sizeBytes }
}

data class ImageQualityInfo(
    val file: ScannedFile,
    val width: Int,
    val height: Int,
    val perceptualHash: Long?
) {
    val pixels: Long = width.toLong() * height.toLong()
}

data class ApkFileInfo(
    val file: ScannedFile,
    val packageName: String?,
    val versionName: String?,
    val versionCode: Long?,
    val installedVersionCode: Long?
) {
    val isInstalled: Boolean = packageName != null && installedVersionCode != null
    val isOldVersion: Boolean = versionCode != null && installedVersionCode != null && versionCode < installedVersionCode
}

data class DirectoryStat(
    val path: String,
    val sizeBytes: Long,
    val fileCount: Int,
    val isSensitive: Boolean,
    val files: List<ScannedFile>
)

data class AppCleanupGroup(
    val appName: String,
    val packageName: String?,
    val files: List<ScannedFile>,
    val isSensitive: Boolean
) {
    val fileCount: Int = files.size
    val sizeBytes: Long = files.sumOf { it.sizeBytes }
}

data class RuleMatchGroup(
    val ruleId: String,
    val title: String,
    val description: String,
    val files: List<ScannedFile>,
    val riskLevel: Int
) {
    val fileCount: Int = files.size
    val sizeBytes: Long = files.sumOf { it.sizeBytes }
}

data class EmptyDirectoryInfo(
    val path: String,
    val modifiedAt: Long,
    val isSensitive: Boolean
)

data class ResidualDirectoryInfo(
    val path: String,
    val packageName: String?,
    val sizeBytes: Long,
    val fileCount: Int,
    val files: List<ScannedFile>
)

data class HardLinkGroup(
    val deviceId: Long,
    val inode: Long,
    val files: List<ScannedFile>
) {
    val fileCount: Int = files.size
    val sizeBytes: Long = files.maxOfOrNull { it.sizeBytes } ?: 0L
}

data class ScanProgress(
    val filesScanned: Int,
    val directoriesScanned: Int,
    val currentPath: String,
    val percent: Int
)

data class ScanOptions(
    val scanRootFiles: Boolean = true,
    val includedDirectories: Set<String> = emptySet(),
    val skippedDirectories: Set<String> = emptySet(),
    val customExtensions: Set<String> = emptySet(),
    val customExtensionsOnly: Boolean = false,
    val scanDuplicateFiles: Boolean = false,
    val scanImageQuality: Boolean = false,
    val scanHardLinks: Boolean = false
) {
    fun accepts(extension: String): Boolean {
        return !customExtensionsOnly || extension in customExtensions
    }

    companion object {
        val DEFAULT = ScanOptions()
    }
}

data class ScanReport(
    val files: List<ScannedFile>,
    val summaries: List<CategorySummary>,
    val cleanupSuggestions: List<CleanupSuggestion>,
    val totalBytes: Long,
    val skippedDirectories: Int,
    val duplicateGroups: List<DuplicateFileGroup> = emptyList(),
    val imageSimilarityGroups: List<ImageSimilarityGroup> = emptyList(),
    val lowResolutionImages: List<ScannedFile> = emptyList(),
    val apkFiles: List<ApkFileInfo> = emptyList(),
    val directoryStats: List<DirectoryStat> = emptyList(),
    val appCleanupGroups: List<AppCleanupGroup> = emptyList(),
    val ruleMatchGroups: List<RuleMatchGroup> = emptyList(),
    val emptyDirectories: List<EmptyDirectoryInfo> = emptyList(),
    val residualDirectories: List<ResidualDirectoryInfo> = emptyList(),
    val hardLinkGroups: List<HardLinkGroup> = emptyList(),
    val recycleEntries: List<RecycleEntry> = emptyList(),
    val scannedAt: Long = Date().time
) {
    val totalFiles: Int = files.size

    companion object {
        val EMPTY = ScanReport(
            files = emptyList(),
            summaries = emptyList(),
            cleanupSuggestions = emptyList(),
            totalBytes = 0L,
            skippedDirectories = 0,
            duplicateGroups = emptyList(),
            imageSimilarityGroups = emptyList(),
            lowResolutionImages = emptyList(),
            apkFiles = emptyList(),
            directoryStats = emptyList(),
            appCleanupGroups = emptyList(),
            ruleMatchGroups = emptyList(),
            emptyDirectories = emptyList(),
            residualDirectories = emptyList(),
            hardLinkGroups = emptyList(),
            recycleEntries = emptyList()
        )
    }
}

data class StorageUiState(
    val isScanning: Boolean = false,
    val scanProgress: ScanProgress? = null,
    val hasStorageAccess: Boolean = false,
    val report: ScanReport = ScanReport.EMPTY,
    val scanOptions: ScanOptions = ScanOptions.DEFAULT,
    val selectedGroup: FileGroup? = null,
    val selectedCategory: FileCategory? = null,
    val notice: String? = null
)
