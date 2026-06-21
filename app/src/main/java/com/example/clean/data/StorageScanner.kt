package com.example.clean.data

import android.content.Context
import android.content.pm.PackageInfo
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.system.Os
import android.os.Build
import android.os.Environment
import android.util.Base64
import java.io.BufferedInputStream
import java.io.File
import java.io.FileInputStream
import java.security.MessageDigest
import java.util.LinkedHashMap
import java.util.Locale
import java.util.UUID
import kotlin.math.max
import kotlin.math.min

class StorageScanner(private val context: Context) {

    private val tempExtensions = setOf("tmp", "temp", "log", "bak", "old", "part", "crdownload")
    private val ignoredDirectoryNames = setOf("Android/data", "Android/obb")
    private val maxSimilarityImages = 600
    private val fingerprintBytes = 64 * 1024
    private val hexChars = "0123456789abcdef".toCharArray()
    private val fullHashCache = lruCache<String>(512)
    private val partialHashCache = lruCache<String>(1_500)
    private val imageQualityCache = lruCache<ImageQualityInfo?>(700)
    private val apkInfoCache = lruCache<ApkFileInfo>(300)
    private val scanIndexDatabase = ScanIndexDatabase(context)

    fun scan(
        options: ScanOptions = ScanOptions.DEFAULT,
        onProgress: ((ScanProgress) -> Unit)? = null
    ): ScanReport {
        val root = Environment.getExternalStorageDirectory()
        val scannedFiles = mutableListOf<ScannedFile>()
        val skipped = intArrayOf(0)
        val directoriesScanned = intArrayOf(0)
        val visited = mutableSetOf<String>()
        val scanRoots = scanRoots(root, options, skipped)
        scanRoots.forEach { scanRoot ->
            walkDirectory(
                directory = scanRoot,
                root = root,
                options = options,
                output = scannedFiles,
                skipped = skipped,
                directoriesScanned = directoriesScanned,
                visited = visited,
                onProgress = onProgress
            )
        }
        val report = createReport(scannedFiles, skipped.first(), options) { label, percent ->
            onProgress?.invoke(
                ScanProgress(
                    filesScanned = scannedFiles.size,
                    directoriesScanned = directoriesScanned.first(),
                    currentPath = label,
                    percent = percent
                )
            )
        }
        onProgress?.invoke(
            ScanProgress(
                filesScanned = scannedFiles.size,
                directoriesScanned = directoriesScanned.first(),
                currentPath = root.absolutePath,
                percent = 100
            )
        )
        return report
    }

    private fun scanRoots(root: File, options: ScanOptions, skipped: IntArray): List<File> {
        if (options.includedDirectories.isEmpty()) return listOf(root)
        val roots = options.includedDirectories
            .map { File(it) }
            .filter { candidate ->
                val readable = candidate.exists() && candidate.isDirectory
                if (!readable) skipped[0] += 1
                readable
            }
            .distinctBy { runCatching { it.canonicalPath }.getOrDefault(it.absolutePath) }
        return roots
    }

    fun createReport(
        files: List<ScannedFile>,
        skippedDirectories: Int = 0,
        options: ScanOptions = ScanOptions.DEFAULT,
        onAnalysisProgress: ((String, Int) -> Unit)? = null
    ): ScanReport {
        val sortedFiles = files
            .filter { it.sizeBytes >= 0L }
            .sortedWith { left, right ->
                val sizeCompare = right.sizeBytes.compareTo(left.sizeBytes)
                if (sizeCompare != 0) sizeCompare else left.name.compareTo(right.name, ignoreCase = true)
            }

        onAnalysisProgress?.invoke("正在整理文件分类", 88)
        val categoryCounts = IntArray(FileCategory.entries.size)
        val categorySizes = LongArray(FileCategory.entries.size)
        var totalBytes = 0L
        sortedFiles.forEach { file ->
            categoryCounts[file.category.ordinal] += 1
            categorySizes[file.category.ordinal] += file.sizeBytes
            totalBytes += file.sizeBytes
        }
        val summaries = FileCategory.entries
            .map { category ->
                CategorySummary(
                    category = category,
                    fileCount = categoryCounts[category.ordinal],
                    sizeBytes = categorySizes[category.ordinal]
                )
            }
            .sortedWith(
                compareByDescending<CategorySummary> { if (it.fileCount > 0) 1 else 0 }
                    .thenBy { it.category.group.ordinal }
                    .thenBy { it.category.ordinal }
            )

        val duplicateGroups = if (options.scanDuplicateFiles) {
            onAnalysisProgress?.invoke("正在识别重复文件", 91)
            buildDuplicateGroups(sortedFiles)
        } else {
            onAnalysisProgress?.invoke("已跳过重复文件识别", 91)
            emptyList()
        }
        val imageQuality = if (options.scanImageQuality) {
            onAnalysisProgress?.invoke("正在分析图片质量", 94)
            buildImageQuality(sortedFiles)
        } else {
            onAnalysisProgress?.invoke("已跳过图片质量分析", 94)
            emptyList()
        }
        val imageSimilarityGroups = buildImageSimilarityGroups(imageQuality)
        val lowResolutionImages = buildLowResolutionImages(imageQuality, imageSimilarityGroups)
        onAnalysisProgress?.invoke("正在读取安装包信息", 96)
        val apkFiles = buildApkInfo(sortedFiles)
        onAnalysisProgress?.invoke("正在统计目录占用", 98)
        val directoryStats = buildDirectoryStats(sortedFiles)
        val appCleanupGroups = buildAppCleanupGroups(sortedFiles)
        val ruleMatchGroups = buildRuleMatchGroups(sortedFiles)
        val emptyDirectories = buildEmptyDirectories(options)
        val residualDirectories = buildResidualDirectories(directoryStats)
        val hardLinkGroups = if (options.scanHardLinks) {
            buildHardLinkGroups(sortedFiles)
        } else {
            emptyList()
        }
        val recycleEntries = recycleEntries()
        scanIndexDatabase.replaceFiles(sortedFiles)

        return ScanReport(
            files = sortedFiles,
            summaries = summaries,
            cleanupSuggestions = buildCleanupSuggestions(
                files = sortedFiles,
                duplicateGroups = duplicateGroups,
                imageSimilarityGroups = imageSimilarityGroups,
                lowResolutionImages = lowResolutionImages,
                apkFiles = apkFiles,
                directoryStats = directoryStats,
                appCleanupGroups = appCleanupGroups,
                ruleMatchGroups = ruleMatchGroups,
                emptyDirectories = emptyDirectories,
                residualDirectories = residualDirectories,
                hardLinkGroups = hardLinkGroups,
                recycleEntries = recycleEntries
            ),
            totalBytes = totalBytes,
            skippedDirectories = skippedDirectories,
            duplicateGroups = duplicateGroups,
            imageSimilarityGroups = imageSimilarityGroups,
            lowResolutionImages = lowResolutionImages,
            apkFiles = apkFiles,
            directoryStats = directoryStats,
            appCleanupGroups = appCleanupGroups,
            ruleMatchGroups = ruleMatchGroups,
            emptyDirectories = emptyDirectories,
            residualDirectories = residualDirectories,
            hardLinkGroups = hardLinkGroups,
            recycleEntries = recycleEntries
        )
    }

    fun externalRootPath(): String = Environment.getExternalStorageDirectory().absolutePath

    fun recycleEntries(): List<RecycleEntry> {
        val index = recycleIndexFile()
        if (!index.exists()) return emptyList()
        return runCatching {
            index.readLines()
                .mapNotNull(::decodeRecycleEntry)
                .filter { File(it.trashPath).exists() }
                .sortedByDescending { it.deletedAt }
        }.getOrDefault(emptyList())
    }

    fun deleteFiles(files: List<ScannedFile>): DeleteResult {
        val moved = mutableListOf<ScannedFile>()
        val failed = mutableListOf<ScannedFile>()
        val entries = recycleEntries().toMutableList()
        val targetDirectory = recycleDirectory().apply { mkdirs() }

        files.forEach { scanned ->
            val source = File(scanned.path)
            val id = "${System.currentTimeMillis()}_${UUID.randomUUID()}"
            val target = uniqueDestination(targetDirectory, "${id}_${source.name}")
            val ok = movePath(source, target)
            if (ok) {
                moved += scanned
                entries += RecycleEntry(
                    id = id,
                    originalPath = scanned.path,
                    trashPath = target.absolutePath,
                    name = scanned.name,
                    extension = scanned.extension,
                    sizeBytes = scanned.sizeBytes,
                    deletedAt = System.currentTimeMillis(),
                    category = scanned.category
                )
            } else {
                failed += scanned
            }
        }

        writeRecycleEntries(entries)
        return DeleteResult(deletedFiles = moved, failedFiles = failed)
    }

    fun restoreRecycleEntries(entries: List<RecycleEntry>): RecycleOperationResult {
        val restored = mutableListOf<RecycleEntry>()
        val failed = mutableListOf<RecycleEntry>()
        val currentEntries = recycleEntries().toMutableList()
        entries.forEach { entry ->
            val source = File(entry.trashPath)
            val original = File(entry.originalPath)
            val parent = original.parentFile ?: File(externalRootPath())
            parent.mkdirs()
            val target = if (original.exists()) uniqueDestination(parent, entry.name) else original
            if (movePath(source, target)) {
                restored += entry
                currentEntries.removeAll { it.id == entry.id }
            } else {
                failed += entry
            }
        }
        writeRecycleEntries(currentEntries)
        return RecycleOperationResult(restored, failed)
    }

    fun permanentlyDeleteRecycleEntries(entries: List<RecycleEntry>): RecycleOperationResult {
        val completed = mutableListOf<RecycleEntry>()
        val failed = mutableListOf<RecycleEntry>()
        val currentEntries = recycleEntries().toMutableList()
        entries.forEach { entry ->
            val removed = runCatching { File(entry.trashPath).delete() }.getOrDefault(false)
            if (removed || !File(entry.trashPath).exists()) {
                completed += entry
                currentEntries.removeAll { it.id == entry.id }
            } else {
                failed += entry
            }
        }
        writeRecycleEntries(currentEntries)
        return RecycleOperationResult(completed, failed)
    }

    fun copyFilesTo(files: List<ScannedFile>, targetDirectory: String): FileOperationResult {
        return copyOrMove(files, targetDirectory, move = false)
    }

    fun moveFilesTo(files: List<ScannedFile>, targetDirectory: String): FileOperationResult {
        return copyOrMove(files, targetDirectory, move = true)
    }

    fun renameFiles(files: List<ScannedFile>, prefix: String): FileOperationResult {
        val safePrefix = prefix.trim().ifBlank { "文件" }
            .replace(Regex("[\\\\/:*?\"<>|]"), "_")
        val completed = mutableListOf<ScannedFile>()
        val failed = mutableListOf<ScannedFile>()
        files.forEachIndexed { index, scanned ->
            val source = File(scanned.path)
            val parent = source.parentFile
            if (parent == null || !source.exists() || !source.isFile) {
                failed += scanned
                return@forEachIndexed
            }
            val nextName = buildString {
                append(safePrefix)
                append("_")
                append((index + 1).toString().padStart(3, '0'))
                if (scanned.extension.isNotBlank()) {
                    append(".")
                    append(scanned.extension)
                }
            }
            val target = uniqueDestination(parent, nextName)
            val ok = runCatching { source.renameTo(target) }.getOrDefault(false)
            if (ok) {
                target.toScannedFile()?.let(completed::add) ?: failed.add(scanned)
            } else {
                failed += scanned
            }
        }
        return FileOperationResult(completedFiles = completed, failedFiles = failed)
    }

    private fun walkDirectory(
        directory: File,
        root: File,
        options: ScanOptions,
        output: MutableList<ScannedFile>,
        skipped: IntArray,
        directoriesScanned: IntArray,
        visited: MutableSet<String>,
        onProgress: ((ScanProgress) -> Unit)?
    ) {
        val canonical = runCatching { directory.canonicalPath }.getOrNull() ?: directory.absolutePath
        if (!visited.add(canonical) || shouldSkipDirectory(directory, options)) return
        directoriesScanned[0] += 1
        if (directoriesScanned.first() == 1 || directoriesScanned.first() % 12 == 0) {
            notifyProgress(output.size, directoriesScanned.first(), directory.absolutePath, onProgress)
        }

        val children = runCatching { directory.listFiles() }.getOrNull()
        if (children == null) {
            skipped[0] += 1
            return
        }

        children.forEach { child ->
            when {
                child.isDirectory -> walkDirectory(child, root, options, output, skipped, directoriesScanned, visited, onProgress)
                child.isFile -> {
                    if (!options.scanRootFiles && directory.absolutePath == root.absolutePath) {
                        return@forEach
                    }
                    val scannedFile = child.toScannedFile()?.takeIf { options.accepts(it.extension) }
                    if (scannedFile != null) {
                        output += scannedFile
                        if (output.size % 80 == 0) {
                            notifyProgress(output.size, directoriesScanned.first(), child.absolutePath, onProgress)
                        }
                    }
                }
            }
        }
    }

    fun File.toScannedFile(): ScannedFile? {
        val fileName = name.ifBlank { return null }
        val extension = fileName.substringAfterLast('.', "").lowercase(Locale.getDefault())
        return ScannedFile(
            name = fileName,
            path = absolutePath,
            extension = extension,
            sizeBytes = max(length(), 0L),
            modifiedAt = lastModified(),
            category = categoryFor(this, extension)
        )
    }

    private fun categoryFor(file: File, extension: String): FileCategory {
        val base = FileCategory.fromExtension(extension)
        if (base == FileCategory.IMAGE || base == FileCategory.AUDIO) {
            val path = file.absolutePath.replace('\\', '/')
            val name = file.name
            if (base == FileCategory.IMAGE && isScreenshotPath(path, name)) return FileCategory.SCREENSHOT
            if (base == FileCategory.AUDIO && isRecordingPath(path, name)) return FileCategory.RECORDING
        }
        return base
    }

    private fun isScreenshotPath(path: String, name: String): Boolean {
        return path.contains("/Screenshots/", ignoreCase = true) ||
            name.contains("screenshot", ignoreCase = true) ||
            name.contains("screen_shot", ignoreCase = true)
    }

    private fun isRecordingPath(path: String, name: String): Boolean {
        return path.contains("/Recordings/", ignoreCase = true) ||
            path.contains("/Recorder/", ignoreCase = true) ||
            name.contains("record", ignoreCase = true) ||
            name.contains("录音")
    }

    private fun shouldSkipDirectory(directory: File, options: ScanOptions): Boolean {
        val path = normalizePath(directory.absolutePath)
        val recyclePath = normalizePath(recycleDirectory().absolutePath)
        return path.startsWith(recyclePath) ||
            ignoredDirectoryNames.any { matchesSkippedDirectory(path, directory.name, it) } ||
            options.skippedDirectories.any { matchesSkippedDirectory(path, directory.name, it) }
    }

    private fun matchesSkippedDirectory(path: String, directoryName: String, rule: String): Boolean {
        val normalizedRule = normalizePath(rule)
        if (normalizedRule.isBlank()) return false
        val normalizedName = directoryName.lowercase(Locale.getDefault())
        return if ('/' in normalizedRule) {
            path == normalizedRule ||
                path.endsWith("/$normalizedRule") ||
                path.contains("/$normalizedRule/")
        } else {
            normalizedName == normalizedRule ||
                path.endsWith("/$normalizedRule") ||
                path.contains("/$normalizedRule/")
        }
    }

    private fun normalizePath(value: String): String {
        return value.replace('\\', '/')
            .trim()
            .trim('/')
            .lowercase(Locale.getDefault())
    }

    private fun copyOrMove(
        files: List<ScannedFile>,
        targetDirectory: String,
        move: Boolean
    ): FileOperationResult {
        val target = File(targetDirectory)
        if (!target.exists() || !target.isDirectory) {
            return FileOperationResult(completedFiles = emptyList(), failedFiles = files)
        }

        val completed = mutableListOf<ScannedFile>()
        val failed = mutableListOf<ScannedFile>()
        files.forEach { scanned ->
            val source = File(scanned.path)
            val destination = uniqueDestination(target, source.name)
            val ok = runCatching {
                if (!source.exists() || !source.isFile) return@runCatching false
                if (move && source.renameTo(destination)) return@runCatching true
                source.copyTo(destination, overwrite = false)
                if (!move) {
                    true
                } else if (source.delete()) {
                    true
                } else {
                    destination.delete()
                    false
                }
            }.getOrDefault(false)

            if (ok) {
                destination.toScannedFile()?.let(completed::add) ?: failed.add(scanned)
            } else {
                failed += scanned
            }
        }

        return FileOperationResult(completedFiles = completed, failedFiles = failed)
    }

    private fun buildDuplicateGroups(files: List<ScannedFile>): List<DuplicateFileGroup> {
        val bySize = HashMap<Long, MutableList<ScannedFile>>()
        files.forEach { file ->
            if (file.sizeBytes > 0L) {
                bySize.getOrPut(file.sizeBytes) { mutableListOf() } += file
            }
        }

        val byFingerprint = HashMap<PartialFingerprintKey, MutableList<ScannedFile>>()
        bySize.values.forEach { sameSizeFiles ->
            if (sameSizeFiles.size > 1) {
                sameSizeFiles.forEach { file ->
                    val fingerprint = partialHashFile(file) ?: return@forEach
                    byFingerprint.getOrPut(PartialFingerprintKey(file.sizeBytes, fingerprint)) { mutableListOf() } += file
                }
            }
        }

        val byHash = HashMap<String, MutableList<ScannedFile>>()
        byFingerprint.values.forEach { sameFingerprintFiles ->
            if (sameFingerprintFiles.size > 1) {
                sameFingerprintFiles.forEach { file ->
                    val hash = hashFile(file) ?: return@forEach
                    byHash.getOrPut(hash) { mutableListOf() } += file
                }
            }
        }

        return byHash
            .filter { it.value.size > 1 }
            .map { (hash, groupFiles) ->
                val keep = chooseKeepFile(groupFiles)
                DuplicateFileGroup(hash, keep, groupFiles.sortedByDescending { it.modifiedAt })
            }
            .filter { it.removableFiles.isNotEmpty() }
            .sortedByDescending { it.wastedBytes }
    }

    private fun buildImageQuality(files: List<ScannedFile>): List<ImageQualityInfo> {
        val images = ArrayList<ImageQualityInfo>(min(maxSimilarityImages, files.size))
        for (file in files) {
            if (file.category != FileCategory.IMAGE && file.category != FileCategory.SCREENSHOT) continue
            readImageQuality(file)?.let(images::add)
            if (images.size >= maxSimilarityImages) break
        }
        return images
    }

    private fun buildImageSimilarityGroups(images: List<ImageQualityInfo>): List<ImageSimilarityGroup> {
        val remaining = images.filter { it.perceptualHash != null }.toMutableList()
        val groups = mutableListOf<ImageSimilarityGroup>()
        while (remaining.isNotEmpty()) {
            val seed = remaining.removeAt(0)
            val similar = mutableListOf(seed)
            val iterator = remaining.iterator()
            while (iterator.hasNext()) {
                val candidate = iterator.next()
                val distance = hammingDistance(seed.perceptualHash ?: 0L, candidate.perceptualHash ?: 0L)
                if (distance <= 6) {
                    similar += candidate
                    iterator.remove()
                }
            }
            if (similar.size > 1) {
                val files = similar.map { it.file }
                val keep = similar.maxWith(compareBy<ImageQualityInfo> { it.pixels }.thenBy { it.file.sizeBytes }).file
                groups += ImageSimilarityGroup(
                    signature = seed.perceptualHash.toString(),
                    keepFile = keep,
                    files = files.sortedByDescending { it.sizeBytes }
                )
            }
        }
        return groups.sortedByDescending { it.reclaimableBytes }
    }

    private fun buildLowResolutionImages(
        images: List<ImageQualityInfo>,
        groups: List<ImageSimilarityGroup>
    ): List<ScannedFile> {
        val lowResolution = images
            .filter { it.pixels in 1 until 1_000_000L }
            .map { it.file }
        val similarLowQuality = groups.flatMap { it.lowerQualityFiles }
        return (lowResolution + similarLowQuality)
            .distinctBy { it.path }
            .sortedByDescending { it.sizeBytes }
    }

    @Suppress("DEPRECATION")
    private fun buildApkInfo(files: List<ScannedFile>): List<ApkFileInfo> {
        val packageManager = context.packageManager
        return files
            .filter { it.category == FileCategory.APK }
            .map { file ->
                val key = file.cacheKey()
                apkInfoCache[key] ?: run {
                    val archiveInfo = packageManager.getPackageArchiveInfo(file.path, 0)
                    val packageName = archiveInfo?.packageName
                    val versionCode = archiveInfo?.versionCodeCompat()
                    val installedVersion = packageName?.let { name ->
                        runCatching { packageManager.getPackageInfo(name, 0).versionCodeCompat() }.getOrNull()
                    }
                    ApkFileInfo(
                        file = file,
                        packageName = packageName,
                        versionName = archiveInfo?.versionName,
                        versionCode = versionCode,
                        installedVersionCode = installedVersion
                    ).also { apkInfoCache[key] = it }
                }
            }
            .sortedByDescending { it.file.sizeBytes }
    }

    private fun buildDirectoryStats(files: List<ScannedFile>): List<DirectoryStat> {
        val rootPath = externalRootPath().replace('\\', '/')
        val stats = mutableMapOf<String, MutableDirectoryStat>()
        files.forEach { file ->
            var currentPath = file.path.replace('\\', '/').substringBeforeLast('/', "")
            while (currentPath.isNotBlank() && currentPath != rootPath) {
                val stat = stats.getOrPut(currentPath) { MutableDirectoryStat() }
                stat.sizeBytes += file.sizeBytes
                stat.fileCount += 1
                if (stat.files.size < 80) stat.files += file
                currentPath = currentPath.substringBeforeLast('/', "")
            }
        }
        return stats
            .map { (path, stat) ->
                DirectoryStat(
                    path = path,
                    sizeBytes = stat.sizeBytes,
                    fileCount = stat.fileCount,
                    isSensitive = StorageSafety.isSensitivePath(path),
                    files = stat.files.sortedByDescending { it.sizeBytes }
                )
            }
            .filter { it.sizeBytes > 0L }
            .sortedByDescending { it.sizeBytes }
            .take(40)
    }

    private fun buildAppCleanupGroups(files: List<ScannedFile>): List<AppCleanupGroup> {
        val installedApps = installedAppProfiles()
        if (installedApps.isEmpty()) return emptyList()

        val groups = linkedMapOf<String, MutableList<ScannedFile>>()
        files.forEach { file ->
            if (!isAppCleanupCandidate(file)) return@forEach
            val app = installedAppForPath(file.path, installedApps) ?: return@forEach
            groups.getOrPut(app.packageName.lowercase(Locale.getDefault())) { mutableListOf() } += file
        }
        return groups.mapNotNull { (packageName, appFiles) ->
            val profile = installedApps[packageName] ?: return@mapNotNull null
            AppCleanupGroup(
                appName = profile.displayName,
                packageName = profile.packageName,
                files = appFiles.sortedByDescending { it.sizeBytes },
                isSensitive = appFiles.any { StorageSafety.isSensitivePath(it.path) }
            )
        }.filter { it.files.isNotEmpty() }
            .sortedByDescending { it.sizeBytes }
    }

    private fun buildRuleMatchGroups(files: List<ScannedFile>): List<RuleMatchGroup> {
        return CleanupRuleLibrary.defaultRules.mapNotNull { rule ->
            val matched = files.filter(rule::matches).distinctBy { it.path }
            if (matched.isEmpty()) {
                null
            } else {
                RuleMatchGroup(
                    ruleId = rule.id,
                    title = rule.title,
                    description = rule.description,
                    files = matched.sortedByDescending { it.sizeBytes },
                    riskLevel = rule.riskLevel
                )
            }
        }.sortedByDescending { it.sizeBytes }
    }

    private fun buildEmptyDirectories(options: ScanOptions): List<EmptyDirectoryInfo> {
        val root = Environment.getExternalStorageDirectory()
        val skipped = intArrayOf(0)
        val visited = mutableSetOf<String>()
        val result = mutableListOf<EmptyDirectoryInfo>()
        scanRoots(root, options, skipped).forEach { scanRoot ->
            collectEmptyDirectories(scanRoot, options, visited, result)
        }
        return result
            .filterNot { it.isSensitive }
            .sortedByDescending { it.modifiedAt }
            .take(250)
    }

    private fun collectEmptyDirectories(
        directory: File,
        options: ScanOptions,
        visited: MutableSet<String>,
        output: MutableList<EmptyDirectoryInfo>
    ): Boolean {
        val canonical = runCatching { directory.canonicalPath }.getOrNull() ?: directory.absolutePath
        if (!visited.add(canonical) || shouldSkipDirectory(directory, options)) return false
        val children = runCatching { directory.listFiles() }.getOrNull() ?: return false
        if (children.isEmpty()) {
            output += EmptyDirectoryInfo(
                path = directory.absolutePath,
                modifiedAt = directory.lastModified(),
                isSensitive = StorageSafety.isSensitivePath(directory.absolutePath)
            )
            return true
        }
        var hasRemainingChild = false
        children.forEach { child ->
            if (child.isDirectory) {
                val childEmpty = collectEmptyDirectories(child, options, visited, output)
                if (!childEmpty) hasRemainingChild = true
            } else {
                hasRemainingChild = true
            }
        }
        return !hasRemainingChild
    }

    private fun buildResidualDirectories(directoryStats: List<DirectoryStat>): List<ResidualDirectoryInfo> {
        val installedPackages = installedPackageNames()
        return directoryStats.mapNotNull { stat ->
            val packageName = packageNameFromPath(stat.path) ?: return@mapNotNull null
            if (packageName in installedPackages) return@mapNotNull null
            if (StorageSafety.isSensitivePath(stat.path)) return@mapNotNull null
            ResidualDirectoryInfo(
                path = stat.path,
                packageName = packageName,
                sizeBytes = stat.sizeBytes,
                fileCount = stat.fileCount,
                files = stat.files
            )
        }.sortedByDescending { it.sizeBytes }
            .take(40)
    }

    private fun buildHardLinkGroups(files: List<ScannedFile>): List<HardLinkGroup> {
        val groups = HashMap<Pair<Long, Long>, MutableList<ScannedFile>>()
        files.forEach { file ->
            val source = File(file.path)
            val stat = runCatching { Os.lstat(source.absolutePath) }.getOrNull() ?: return@forEach
            if (stat.st_nlink <= 1L) return@forEach
            groups.getOrPut(stat.st_dev to stat.st_ino) { mutableListOf() } += file
        }
        return groups
            .filter { it.value.size > 1 }
            .map { (key, groupFiles) ->
                HardLinkGroup(
                    deviceId = key.first,
                    inode = key.second,
                    files = groupFiles.sortedBy { it.path }
                )
            }
            .sortedByDescending { it.fileCount }
            .take(80)
    }

    @Suppress("DEPRECATION")
    private fun installedAppProfiles(): Map<String, InstalledAppProfile> {
        val packageManager = context.packageManager
        return runCatching {
            packageManager.getInstalledApplications(0)
                .map { appInfo ->
                    val packageName = appInfo.packageName ?: ""
                    val displayName = appInfo.loadLabel(packageManager)
                        .toString()
                        .trim()
                        .ifBlank { packageName }
                    InstalledAppProfile(displayName = displayName, packageName = packageName)
                }
                .filter { it.packageName.isNotBlank() }
                .distinctBy { it.packageName }
                .associateBy { it.packageName.lowercase(Locale.getDefault()) }
        }.getOrDefault(emptyMap())
    }

    private fun installedAppForPath(
        path: String,
        installedApps: Map<String, InstalledAppProfile>
    ): InstalledAppProfile? {
        val normalized = path.replace('\\', '/').lowercase(Locale.getDefault())
        return normalized.split('/')
            .asSequence()
            .map { it.trim() }
            .filter { it.isNotBlank() }
            .firstNotNullOfOrNull { segment ->
                installedApps[segment] ?: packageNameFromPath(segment)
                    ?.lowercase(Locale.getDefault())
                    ?.let(installedApps::get)
            }
    }

    private fun isAppCleanupCandidate(file: ScannedFile): Boolean {
        val path = file.path.replace('\\', '/').lowercase(Locale.getDefault())
        val name = file.name.lowercase(Locale.getDefault())
        if (path.contains("/database/") || name.endsWith(".db") || name.endsWith(".sqlite")) {
            return false
        }
        return path.contains("/cache/") ||
            path.contains("/temp/") ||
            path.contains("/tmp/") ||
            path.contains("/thumb") ||
            path.contains("/log/") ||
            path.contains("/logs/") ||
            file.extension in tempExtensions ||
            name.endsWith(".log")
    }

    private fun installedPackageNames(): Set<String> {
        return runCatching {
            context.packageManager.getInstalledPackages(0)
                .mapTo(mutableSetOf()) { it.packageName }
        }.getOrDefault(emptySet())
    }

    private fun packageNameFromPath(path: String): String? {
        val normalized = path.replace('\\', '/')
        val packageRegex = Regex("""[a-zA-Z][a-zA-Z0-9_]*(\.[a-zA-Z0-9_]+){1,5}""")
        return packageRegex.findAll(normalized)
            .map { it.value }
            .firstOrNull { candidate ->
                candidate.count { it == '.' } in 1..5 &&
                    candidate.length in 5..80 &&
                    !candidate.endsWith(".jpg", ignoreCase = true) &&
                    !candidate.endsWith(".png", ignoreCase = true) &&
                    !candidate.endsWith(".mp4", ignoreCase = true)
            }
    }

    private fun EmptyDirectoryInfo.toScannedFile(): ScannedFile {
        val file = File(path)
        return ScannedFile(
            name = file.name.ifBlank { path },
            path = path,
            extension = "",
            sizeBytes = 0L,
            modifiedAt = modifiedAt,
            category = FileCategory.OTHER
        )
    }

    private fun buildCleanupSuggestions(
        files: List<ScannedFile>,
        duplicateGroups: List<DuplicateFileGroup>,
        imageSimilarityGroups: List<ImageSimilarityGroup>,
        lowResolutionImages: List<ScannedFile>,
        apkFiles: List<ApkFileInfo>,
        directoryStats: List<DirectoryStat>,
        appCleanupGroups: List<AppCleanupGroup>,
        ruleMatchGroups: List<RuleMatchGroup>,
        emptyDirectories: List<EmptyDirectoryInfo>,
        residualDirectories: List<ResidualDirectoryInfo>,
        hardLinkGroups: List<HardLinkGroup>,
        recycleEntries: List<RecycleEntry>
    ): List<CleanupSuggestion> {
        val oneHundredMb = 100L * 1024L * 1024L
        val twoHundredMb = 200L * 1024L * 1024L
        val thirtyDaysMs = 30L * 24L * 60L * 60L * 1000L
        val now = System.currentTimeMillis()

        val recycleFiles = recycleEntries.map { it.toScannedFile() }
        val largeFiles = mutableListOf<ScannedFile>()
        val largeVideos = mutableListOf<ScannedFile>()
        val tempFiles = mutableListOf<ScannedFile>()
        val emptyFiles = mutableListOf<ScannedFile>()
        val screenshots = mutableListOf<ScannedFile>()
        val installers = mutableListOf<ScannedFile>()
        val archives = mutableListOf<ScannedFile>()
        val downloads = mutableListOf<ScannedFile>()
        val oldDownloads = mutableListOf<ScannedFile>()

        files.forEach { file ->
            if (file.sizeBytes >= oneHundredMb) largeFiles += file
            if (file.category == FileCategory.VIDEO && file.sizeBytes >= twoHundredMb) largeVideos += file
            if (file.extension in tempExtensions ||
                file.path.contains("/cache/", ignoreCase = true) ||
                file.path.contains("/temp/", ignoreCase = true) ||
                file.path.contains("/tmp/", ignoreCase = true)
            ) {
                tempFiles += file
            }
            if (file.sizeBytes == 0L) emptyFiles += file
            if (file.category == FileCategory.SCREENSHOT ||
                file.path.contains("/ScreenRecorder/", ignoreCase = true) ||
                file.name.contains("screenrecord", ignoreCase = true)
            ) {
                screenshots += file
            }
            if (file.category == FileCategory.APK) installers += file
            if (file.category == FileCategory.ARCHIVE) archives += file
            if (file.path.contains("/Download/", ignoreCase = true)) {
                downloads += file
                if (now - file.modifiedAt > thirtyDaysMs) oldDownloads += file
            }
        }

        val exactDuplicates = duplicateGroups.flatMap { it.removableFiles }.distinctBy { it.path }
        val exactDuplicateReviewFiles = duplicateGroups.flatMap { it.files }.distinctBy { it.path }
        val similarImages = imageSimilarityGroups.flatMap { it.lowerQualityFiles }.distinctBy { it.path }
        val similarImageReviewFiles = imageSimilarityGroups.flatMap { it.files }.distinctBy { it.path }

        val installedApks = mutableListOf<ScannedFile>()
        val oldApks = mutableListOf<ScannedFile>()
        val apksByVersion = HashMap<ApkVersionKey, MutableList<ApkFileInfo>>()
        apkFiles.forEach { apk ->
            if (apk.isInstalled) installedApks += apk.file
            if (apk.isOldVersion) oldApks += apk.file
            val packageName = apk.packageName
            val versionCode = apk.versionCode
            if (packageName != null && versionCode != null) {
                apksByVersion.getOrPut(ApkVersionKey(packageName, versionCode)) { mutableListOf() } += apk
            }
        }
        val duplicateApks = mutableListOf<ScannedFile>()
        apksByVersion.values.forEach { group ->
            if (group.size > 1) {
                group.sortedByDescending { it.file.modifiedAt }
                    .drop(1)
                    .forEach { duplicateApks += it.file }
            }
        }
        val directoryUsageFiles = directoryStats
            .filterNot { it.isSensitive }
            .take(5)
            .flatMap { it.files }
            .distinctBy { it.path }
        val directoryUsageDescription = directoryStats
            .take(3)
            .joinToString("；") { "${File(it.path).name.ifBlank { it.path }} ${it.sizeBytes.formatBytes()}" }
        val appCleanupFiles = appCleanupGroups
            .filterNot { it.isSensitive }
            .flatMap { it.files }
            .distinctBy { it.path }
        val appCleanupReviewFiles = appCleanupGroups
            .flatMap { it.files }
            .distinctBy { it.path }
        val ruleFiles = ruleMatchGroups
            .filter { it.riskLevel <= 1 }
            .flatMap { it.files }
            .distinctBy { it.path }
        val ruleReviewFiles = ruleMatchGroups
            .flatMap { it.files }
            .distinctBy { it.path }
        val emptyDirectoryFiles = emptyDirectories
            .map { it.toScannedFile() }
        val residualFiles = residualDirectories
            .flatMap { it.files }
            .distinctBy { it.path }
        val residualDescription = residualDirectories
            .take(3)
            .joinToString("；") { directory ->
                "${File(directory.path).name.ifBlank { directory.path }} ${directory.sizeBytes.formatBytes()}"
            }
        val hardLinkFiles = hardLinkGroups
            .flatMap { it.files }
            .distinctBy { it.path }

        return listOfNotNull(
            recycleFiles.toSuggestion(
                type = CleanupType.RECYCLE_BIN,
                title = "回收站",
                description = "最近移入回收站的文件，可恢复，也可彻底删除。"
            ),
            appCleanupReviewFiles.toSuggestion(
                type = CleanupType.APP_CACHE,
                title = "应用缓存",
                description = "扫描已安装应用在外部存储中可访问的缓存、缩略图、日志和临时文件；应用私有缓存需进入系统应用详情清理。",
                actionFiles = appCleanupFiles
            ),
            ruleReviewFiles.toSuggestion(
                type = CleanupType.CLEANUP_RULES,
                title = "规则库命中",
                description = "内置规则识别日志、临时文件、缩略图、旧备份和网络缓存。",
                actionFiles = ruleFiles
            ),
            residualFiles.toSuggestion(
                type = CleanupType.UNINSTALLED_APP_RESIDUE,
                title = "卸载残留",
                description = residualDescription.ifBlank { "疑似已卸载应用遗留的目录和文件。" }
            ),
            emptyDirectoryFiles.toSuggestion(
                type = CleanupType.EMPTY_DIRECTORIES,
                title = "空文件夹",
                description = "没有文件内容的空目录，会先移入回收站，必要时可恢复。"
            ),
            hardLinkFiles.toSuggestion(
                type = CleanupType.HARD_LINKS,
                title = "硬链接",
                description = "实验功能：识别共享同一 inode 的路径，仅用于高级用户核对，不建议直接批量删除。",
                actionFiles = emptyList()
            ),
            largeFiles.toSuggestion(
                type = CleanupType.LARGE_FILES,
                title = "大文件",
                description = "超过 100MB 的文件，适合先人工确认。"
            ),
            largeVideos.toSuggestion(
                type = CleanupType.LARGE_VIDEOS,
                title = "超大视频",
                description = "超过 200MB 的视频文件，通常是最主要的空间占用。"
            ),
            exactDuplicateReviewFiles.toSuggestion(
                type = CleanupType.DUPLICATES,
                title = "重复文件",
                description = "内容哈希完全一致。列表会显示整组文件，一键处理只移动推荐副本。",
                actionFiles = exactDuplicates
            ),
            similarImageReviewFiles.toSuggestion(
                type = CleanupType.SIMILAR_IMAGES,
                title = "相似图片",
                description = "画面相近的图片。列表会显示整组图片，一键处理只移动低质量副本。",
                actionFiles = similarImages
            ),
            lowResolutionImages.toSuggestion(
                type = CleanupType.LOW_RES_IMAGES,
                title = "低分辨率图片",
                description = "低于 100 万像素或相似组中的低质量图片，建议人工确认。"
            ),
            tempFiles.toSuggestion(
                type = CleanupType.TEMP_FILES,
                title = "临时/日志文件",
                description = "常见缓存残留、下载中断文件和日志文件。"
            ),
            emptyFiles.toSuggestion(
                type = CleanupType.EMPTY_FILES,
                title = "空文件",
                description = "大小为 0B 的文件，通常可以安全清理。"
            ),
            screenshots.toSuggestion(
                type = CleanupType.SCREENSHOTS,
                title = "截图和录屏",
                description = "截图、录屏常被遗忘，建议定期检查。"
            ),
            installers.toSuggestion(
                type = CleanupType.INSTALLERS,
                title = "安装包",
                description = "手机里的 APK/XAPK 安装包。"
            ),
            installedApks.toSuggestion(
                type = CleanupType.INSTALLED_APKS,
                title = "已安装过的 APK",
                description = "包名已安装在手机上，安装包通常可以移入回收站。"
            ),
            oldApks.toSuggestion(
                type = CleanupType.OLD_APKS,
                title = "旧版本 APK",
                description = "低于当前已安装版本的安装包。"
            ),
            duplicateApks.toSuggestion(
                type = CleanupType.DUPLICATE_APKS,
                title = "重复 APK",
                description = "同包名同版本的重复安装包，默认保留最新文件。"
            ),
            archives.toSuggestion(
                type = CleanupType.ARCHIVES,
                title = "压缩包",
                description = "ZIP、RAR、7Z 等归档文件，常占用较多空间。"
            ),
            downloads.toSuggestion(
                type = CleanupType.DOWNLOADS,
                title = "下载文件",
                description = "下载目录中的文件，建议按时间和大小筛选。"
            ),
            oldDownloads.toSuggestion(
                type = CleanupType.OLD_DOWNLOADS,
                title = "旧下载文件",
                description = "下载目录中 30 天以上没有修改的文件。"
            ),
            directoryUsageFiles.toSuggestion(
                type = CleanupType.DIRECTORY_USAGE,
                title = "目录占用",
                description = directoryUsageDescription.ifBlank { "按文件夹统计空间占用，帮助定位空间被谁占了。" }
            )
        ).sortedWith(
            compareByDescending<CleanupSuggestion> { if (it.type == CleanupType.RECYCLE_BIN) 1 else 0 }
                .thenByDescending { it.sizeBytes }
        )
    }

    private fun List<ScannedFile>.toSuggestion(
        type: CleanupType,
        title: String,
        description: String,
        actionFiles: List<ScannedFile> = this
    ): CleanupSuggestion? {
        val sorted = sortedByDescending { it.sizeBytes }
        val sortedActionFiles = actionFiles.sortedByDescending { it.sizeBytes }
        return if (sorted.isEmpty()) {
            null
        } else {
            CleanupSuggestion(type, title, description, sorted, sortedActionFiles)
        }
    }

    private fun chooseKeepFile(files: List<ScannedFile>): ScannedFile {
        return files.maxWith(
            compareBy<ScannedFile> { if (StorageSafety.isSensitivePath(it.path)) 0 else 1 }
                .thenBy { it.modifiedAt }
                .thenBy { it.sizeBytes }
        )
    }

    private fun partialHashFile(file: ScannedFile): String? {
        val key = file.cacheKey()
        partialHashCache[key]?.let { return it }

        val source = File(file.path)
        if (!source.exists() || !source.isFile) return null
        val fingerprint = runCatching {
            val digest = MessageDigest.getInstance("SHA-256")
            FileInputStream(source).use { input ->
                updateDigest(input, digest, min(file.sizeBytes, fingerprintBytes.toLong()).toInt())
            }
            if (file.sizeBytes > fingerprintBytes) {
                FileInputStream(source).use { input ->
                    skipFully(input, max(0L, file.sizeBytes - fingerprintBytes))
                    updateDigest(input, digest, fingerprintBytes)
                }
            }
            digest.digest().toHexString()
        }.getOrNull()

        if (fingerprint != null) partialHashCache[key] = fingerprint
        return fingerprint
    }

    private fun hashFile(file: ScannedFile): String? {
        val key = file.cacheKey()
        fullHashCache[key]?.let { return it }

        val source = File(file.path)
        if (!source.exists() || !source.isFile) return null
        val hash = runCatching {
            val digest = MessageDigest.getInstance("SHA-256")
            BufferedInputStream(FileInputStream(source)).use { input ->
                val buffer = ByteArray(DEFAULT_BUFFER_SIZE)
                while (true) {
                    val read = input.read(buffer)
                    if (read <= 0) break
                    digest.update(buffer, 0, read)
                }
            }
            digest.digest().toHexString()
        }.getOrNull()

        if (hash != null) fullHashCache[key] = hash
        return hash
    }

    private fun updateDigest(input: FileInputStream, digest: MessageDigest, byteLimit: Int) {
        val buffer = ByteArray(DEFAULT_BUFFER_SIZE)
        var remaining = byteLimit
        while (remaining > 0) {
            val read = input.read(buffer, 0, min(buffer.size, remaining))
            if (read <= 0) break
            digest.update(buffer, 0, read)
            remaining -= read
        }
    }

    private fun skipFully(input: FileInputStream, byteCount: Long) {
        var remaining = byteCount
        while (remaining > 0L) {
            val skipped = input.skip(remaining)
            if (skipped > 0L) {
                remaining -= skipped
            } else if (input.read() == -1) {
                break
            } else {
                remaining -= 1L
            }
        }
    }

    private fun ByteArray.toHexString(): String {
        val chars = CharArray(size * 2)
        for (index in indices) {
            val value = this[index].toInt() and 0xff
            chars[index * 2] = hexChars[value ushr 4]
            chars[index * 2 + 1] = hexChars[value and 0x0f]
        }
        return String(chars)
    }

    private fun readImageQuality(file: ScannedFile): ImageQualityInfo? {
        val key = file.cacheKey()
        if (imageQualityCache.containsKey(key)) return imageQualityCache[key]

        val options = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        BitmapFactory.decodeFile(file.path, options)
        val info = if (options.outWidth <= 0 || options.outHeight <= 0) {
            null
        } else {
            ImageQualityInfo(
                file = file,
                width = options.outWidth,
                height = options.outHeight,
                perceptualHash = averageHash(file.path, options.outWidth, options.outHeight)
            )
        }

        imageQualityCache[key] = info
        return info
    }

    private fun averageHash(path: String, width: Int, height: Int): Long? {
        return runCatching {
            val decodeOptions = BitmapFactory.Options().apply {
                inPreferredConfig = Bitmap.Config.RGB_565
                inSampleSize = calculateInSampleSize(width, height, 96, 96)
            }
            val decoded = BitmapFactory.decodeFile(path, decodeOptions) ?: return@runCatching null
            val scaled = Bitmap.createScaledBitmap(decoded, 8, 8, true)
            if (scaled != decoded) decoded.recycle()
            val luminance = IntArray(64)
            var index = 0
            var sum = 0
            for (y in 0 until 8) {
                for (x in 0 until 8) {
                    val color = scaled.getPixel(x, y)
                    val r = color shr 16 and 0xFF
                    val g = color shr 8 and 0xFF
                    val b = color and 0xFF
                    val value = (r * 30 + g * 59 + b * 11) / 100
                    luminance[index++] = value
                    sum += value
                }
            }
            val average = sum / 64
            var hash = 0L
            luminance.forEachIndexed { bit, value ->
                if (value >= average) hash = hash or (1L shl bit)
            }
            scaled.recycle()
            hash
        }.getOrNull()
    }

    private fun calculateInSampleSize(width: Int, height: Int, reqWidth: Int, reqHeight: Int): Int {
        var sampleSize = 1
        var halfWidth = width / 2
        var halfHeight = height / 2
        while (halfWidth / sampleSize >= reqWidth && halfHeight / sampleSize >= reqHeight) {
            sampleSize *= 2
        }
        return max(1, sampleSize)
    }

    private fun hammingDistance(left: Long, right: Long): Int {
        return java.lang.Long.bitCount(left xor right)
    }

    private fun PackageInfo.versionCodeCompat(): Long {
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) longVersionCode else versionCode.toLong()
    }

    private fun movePath(source: File, target: File): Boolean {
        return runCatching {
            if (!source.exists()) return@runCatching false
            target.parentFile?.mkdirs()
            if (source.renameTo(target)) return@runCatching true
            if (source.isFile) {
                source.copyTo(target, overwrite = false)
                if (source.delete()) {
                    true
                } else {
                    target.delete()
                    false
                }
            } else if (source.isDirectory && source.listFiles()?.isEmpty() == true) {
                target.mkdirs() && source.delete()
            } else {
                false
            }
        }.getOrDefault(false)
    }

    private fun recycleDirectory(): File {
        return context.getExternalFilesDir("recycle_bin") ?: File(context.filesDir, "recycle_bin")
    }

    private fun recycleIndexFile(): File {
        return File(context.filesDir, "recycle_bin.tsv")
    }

    private fun writeRecycleEntries(entries: List<RecycleEntry>) {
        val index = recycleIndexFile()
        index.parentFile?.mkdirs()
        index.writeText(entries.joinToString("\n") { encodeRecycleEntry(it) })
    }

    private fun encodeRecycleEntry(entry: RecycleEntry): String {
        return listOf(
            entry.id,
            encode(entry.originalPath),
            encode(entry.trashPath),
            encode(entry.name),
            entry.extension,
            entry.sizeBytes.toString(),
            entry.deletedAt.toString(),
            entry.category.name
        ).joinToString("\t")
    }

    private fun decodeRecycleEntry(line: String): RecycleEntry? {
        val parts = line.split('\t')
        if (parts.size < 8) return null
        return runCatching {
            RecycleEntry(
                id = parts[0],
                originalPath = decode(parts[1]),
                trashPath = decode(parts[2]),
                name = decode(parts[3]),
                extension = parts[4],
                sizeBytes = parts[5].toLong(),
                deletedAt = parts[6].toLong(),
                category = FileCategory.valueOf(parts[7])
            )
        }.getOrNull()
    }

    private fun encode(value: String): String {
        return Base64.encodeToString(value.toByteArray(Charsets.UTF_8), Base64.NO_WRAP)
    }

    private fun decode(value: String): String {
        return String(Base64.decode(value, Base64.NO_WRAP), Charsets.UTF_8)
    }

    private fun uniqueDestination(directory: File, fileName: String): File {
        val baseName = fileName.substringBeforeLast('.', fileName)
        val extension = fileName.substringAfterLast('.', "")
        var candidate = File(directory, fileName)
        var index = 1
        while (candidate.exists()) {
            val nextName = if (extension.isBlank()) {
                "$baseName ($index)"
            } else {
                "$baseName ($index).$extension"
            }
            candidate = File(directory, nextName)
            index += 1
        }
        return candidate
    }

    private fun notifyProgress(
        filesScanned: Int,
        directoriesScanned: Int,
        currentPath: String,
        onProgress: ((ScanProgress) -> Unit)?
    ) {
        onProgress?.invoke(
            ScanProgress(
                filesScanned = filesScanned,
                directoriesScanned = directoriesScanned,
                currentPath = currentPath,
                percent = estimatePercent(filesScanned, directoriesScanned)
            )
        )
    }

    private fun estimatePercent(filesScanned: Int, directoriesScanned: Int): Int {
        val fileScore = filesScanned / 28
        val directoryScore = directoriesScanned / 2
        return min(96, 3 + fileScore + directoryScore)
    }

    private fun <V> lruCache(maxEntries: Int): MutableMap<FileCacheKey, V> {
        return object : LinkedHashMap<FileCacheKey, V>(maxEntries, 0.75f, true) {
            override fun removeEldestEntry(eldest: MutableMap.MutableEntry<FileCacheKey, V>?): Boolean {
                return size > maxEntries
            }
        }
    }

    private fun ScannedFile.cacheKey(): FileCacheKey {
        return FileCacheKey(path = path, sizeBytes = sizeBytes, modifiedAt = modifiedAt)
    }

    private data class PartialFingerprintKey(
        val sizeBytes: Long,
        val fingerprint: String
    )

    private data class ApkVersionKey(
        val packageName: String,
        val versionCode: Long
    )

    private data class FileCacheKey(
        val path: String,
        val sizeBytes: Long,
        val modifiedAt: Long
    )

    private data class InstalledAppProfile(
        val displayName: String,
        val packageName: String
    )

    private class MutableDirectoryStat {
        var sizeBytes: Long = 0L
        var fileCount: Int = 0
        val files: MutableList<ScannedFile> = mutableListOf()
    }
}
