package com.example.clean.data

import android.app.Application
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.LiveData
import androidx.lifecycle.MutableLiveData
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File

class StorageViewModel(application: Application) : AndroidViewModel(application) {

    private val scanner = StorageScanner(application.applicationContext)
    private val cache = StorageCache(application.applicationContext)
    private val _state = MutableLiveData(StorageUiState())
    val state: LiveData<StorageUiState> = _state

    init {
        loadCachedScan()
    }

    fun refreshPermission(hasStorageAccess: Boolean) {
        updateState { it.copy(hasStorageAccess = hasStorageAccess) }
    }

    fun externalRootPath(): String = scanner.externalRootPath()

    fun updateScanOptions(options: ScanOptions) {
        updateState { it.copy(scanOptions = options) }
        val report = _state.value?.report ?: ScanReport.EMPTY
        viewModelScope.launch {
            saveCachedScan(options, report)
        }
    }

    fun scanStorage() {
        val current = _state.value ?: StorageUiState()
        if (current.isScanning) return
        if (!current.hasStorageAccess) {
            updateState { it.copy(notice = "需要先授予文件访问权限。") }
            return
        }
        if (current.scanOptions.customExtensionsOnly && current.scanOptions.customExtensions.isEmpty()) {
            updateState { it.copy(notice = "请先在设置里添加要扫描的扩展名。") }
            return
        }

        viewModelScope.launch {
            updateState {
                it.copy(
                    isScanning = true,
                    scanProgress = ScanProgress(0, 0, "准备扫描", 0),
                    notice = "正在扫描手机存储..."
                )
            }
            val report = withContext(Dispatchers.IO) {
                scanner.scan(current.scanOptions) { progress ->
                    _state.postValue(
                        (_state.value ?: StorageUiState()).copy(
                            isScanning = true,
                            scanProgress = progress,
                            notice = "已扫描 ${progress.filesScanned} 个文件"
                        )
                    )
                }
                    .also { cache.save(current.scanOptions, it) }
            }
            updateState {
                it.copy(
                    isScanning = false,
                    scanProgress = null,
                    report = report,
                    selectedGroup = it.selectedGroup?.takeIf { group ->
                        report.files.any { file -> file.category.group == group }
                    },
                    selectedCategory = it.selectedCategory?.takeIf { category ->
                        report.files.any { file -> file.category == category }
                    },
                    notice = "扫描完成：${report.totalFiles} 个文件。"
                )
            }
        }
    }

    fun setSelectedCategory(category: FileCategory?) {
        updateState { it.copy(selectedCategory = category, selectedGroup = null) }
    }

    fun setSelectedGroup(group: FileGroup?) {
        updateState { it.copy(selectedGroup = group, selectedCategory = null) }
    }

    fun clearNotice() {
        updateState { it.copy(notice = null) }
    }

    fun deleteFiles(files: List<ScannedFile>) {
        if (files.isEmpty()) return

        viewModelScope.launch {
            updateState { it.copy(isScanning = true, scanProgress = null, notice = "正在移入回收站...") }
            val result = withContext(Dispatchers.IO) { scanner.deleteFiles(files) }
            val deletedPaths = result.deletedFiles.mapTo(mutableSetOf()) { it.path }
            val missingPaths = withContext(Dispatchers.IO) {
                result.failedFiles
                    .filterNot { File(it.path).exists() }
                    .mapTo(mutableSetOf()) { it.path }
            }
            val removedPaths = deletedPaths + missingPaths
            val missingBytes = result.failedFiles
                .filter { it.path in missingPaths }
                .sumOf { it.sizeBytes }
            val failedCount = result.failedFiles.size - missingPaths.size
            val previous = _state.value?.report ?: ScanReport.EMPTY
            val immediateRecycleEntries = withContext(Dispatchers.IO) { scanner.recycleEntries() }
            val immediateFiles = previous.files.filterNot { it.path in removedPaths }
            val options = (_state.value ?: StorageUiState()).scanOptions
            val immediateReport = previous.copy(
                files = immediateFiles,
                totalBytes = (previous.totalBytes - result.freedBytes - missingBytes).coerceAtLeast(0L),
                recycleEntries = immediateRecycleEntries,
                cleanupSuggestions = previous.cleanupSuggestions.withoutPaths(removedPaths)
            )
            updateState {
                it.copy(
                    isScanning = false,
                    scanProgress = null,
                    report = immediateReport,
                    notice = deleteResultNotice(
                        movedCount = result.deletedFiles.size,
                        missingCount = missingPaths.size,
                        failedCount = failedCount
                    )
                )
            }
            saveCachedScan(options, immediateReport)

            val nextReport = withContext(Dispatchers.IO) {
                scanner.createReport(immediateFiles, options = options).also { cache.save(options, it) }
            }

            updateState {
                it.copy(
                    report = nextReport,
                    selectedGroup = it.selectedGroup?.takeIf { group ->
                        nextReport.files.any { file -> file.category.group == group }
                    },
                    selectedCategory = it.selectedCategory?.takeIf { category ->
                        nextReport.files.any { file -> file.category == category }
                    }
                )
            }
        }
    }

    fun restoreFromRecycleBin(files: List<ScannedFile>) {
        val current = _state.value ?: StorageUiState()
        val entries = current.report.recycleEntries.filter { entry ->
            files.any { it.path == entry.trashPath }
        }
        if (entries.isEmpty()) return

        viewModelScope.launch {
            updateState { it.copy(isScanning = true, scanProgress = null, notice = "正在恢复回收站文件...") }
            val result = withContext(Dispatchers.IO) { scanner.restoreRecycleEntries(entries) }
            val immediateRecycleEntries = withContext(Dispatchers.IO) { scanner.recycleEntries() }
            val options = (_state.value ?: StorageUiState()).scanOptions
            updateState {
                it.copy(
                    isScanning = false,
                    scanProgress = null,
                    report = it.report.copy(recycleEntries = immediateRecycleEntries),
                    notice = "已恢复 ${result.completedEntries.size} 个，失败 ${result.failedEntries.size} 个。"
                )
            }
            saveCachedScan(options, _state.value?.report ?: ScanReport.EMPTY)
            val report = withContext(Dispatchers.IO) { scanner.scan(options).also { cache.save(options, it) } }
            updateState {
                it.copy(
                    report = report
                )
            }
        }
    }

    fun permanentlyDeleteRecycleFiles(files: List<ScannedFile>) {
        val current = _state.value ?: StorageUiState()
        val entries = current.report.recycleEntries.filter { entry ->
            files.any { it.path == entry.trashPath }
        }
        if (entries.isEmpty()) return

        viewModelScope.launch {
            updateState { it.copy(isScanning = true, scanProgress = null, notice = "正在彻底删除回收站文件...") }
            val previous = _state.value?.report ?: ScanReport.EMPTY
            val options = (_state.value ?: StorageUiState()).scanOptions
            val result = withContext(Dispatchers.IO) { scanner.permanentlyDeleteRecycleEntries(entries) }
            val immediateRecycleEntries = withContext(Dispatchers.IO) { scanner.recycleEntries() }
            val immediateReport = previous.copy(recycleEntries = immediateRecycleEntries)
            updateState {
                it.copy(
                    isScanning = false,
                    scanProgress = null,
                    report = immediateReport,
                    notice = "已彻底删除 ${result.completedEntries.size} 个，失败 ${result.failedEntries.size} 个。"
                )
            }
            saveCachedScan(options, immediateReport)

            val report = withContext(Dispatchers.IO) {
                scanner.createReport(previous.files, options = options).also { cache.save(options, it) }
            }
            updateState {
                it.copy(
                    report = report
                )
            }
        }
    }

    fun copyFilesTo(files: List<ScannedFile>, targetDirectory: String) {
        operateFiles(files, targetDirectory, move = false)
    }

    fun moveFilesTo(files: List<ScannedFile>, targetDirectory: String) {
        operateFiles(files, targetDirectory, move = true)
    }

    fun renameFiles(files: List<ScannedFile>, prefix: String) {
        if (files.isEmpty() || prefix.isBlank()) return
        viewModelScope.launch {
            updateState { it.copy(isScanning = true, scanProgress = null, notice = "正在批量重命名...") }
            val options = (_state.value ?: StorageUiState()).scanOptions
            val result = withContext(Dispatchers.IO) { scanner.renameFiles(files, prefix) }
            val report = withContext(Dispatchers.IO) { scanner.scan(options).also { cache.save(options, it) } }
            updateState {
                it.copy(
                    isScanning = false,
                    scanProgress = null,
                    report = report,
                    notice = "已重命名 ${result.completedFiles.size} 个，失败 ${result.failedFiles.size} 个。"
                )
            }
        }
    }

    fun visibleFiles(): List<ScannedFile> {
        val current = _state.value ?: return emptyList()
        return current.selectedCategory?.let { category ->
            current.report.files.filter { it.category == category }
        } ?: current.selectedGroup?.let { group ->
            current.report.files.filter { it.category.group == group }
        } ?: current.report.files
    }

    private fun updateState(reducer: (StorageUiState) -> StorageUiState) {
        _state.value = reducer(_state.value ?: StorageUiState())
    }

    private fun loadCachedScan() {
        viewModelScope.launch {
            val cached = withContext(Dispatchers.IO) { cache.load() } ?: return@launch
            val current = _state.value ?: StorageUiState()
            val currentHasReport = current.report.totalFiles > 0 || current.report.recycleEntries.isNotEmpty()
            if (current.isScanning || currentHasReport) return@launch
            updateState { state ->
                state.copy(
                    report = cached.report,
                    scanOptions = cached.options,
                    selectedGroup = state.selectedGroup?.takeIf { group ->
                        cached.report.files.any { file -> file.category.group == group }
                    },
                    selectedCategory = state.selectedCategory?.takeIf { category ->
                        cached.report.files.any { file -> file.category == category }
                    },
                    notice = if (cached.report.totalFiles > 0) {
                        "已载入上次扫描记录：${cached.report.totalFiles} 个文件。"
                    } else {
                        state.notice
                    }
                )
            }
        }
    }

    private suspend fun saveCachedScan(options: ScanOptions, report: ScanReport) {
        withContext(Dispatchers.IO) {
            cache.save(options, report)
        }
    }

    private fun deleteResultNotice(movedCount: Int, missingCount: Int, failedCount: Int): String {
        val parts = mutableListOf<String>()
        if (movedCount > 0) parts += "已移入回收站 $movedCount 个，可恢复"
        if (missingCount > 0) parts += "已从列表移除 $missingCount 个不存在的文件"
        if (failedCount > 0) {
            parts += "失败 $failedCount 个，可能没有写入权限、文件正在被占用，或位于 Android/data 等受限目录"
        }
        return if (parts.isEmpty()) {
            "没有文件被移入回收站。可能文件已不存在或当前目录没有写入权限。"
        } else {
            parts.joinToString("；") + "。"
        }
    }

    private fun List<CleanupSuggestion>.withoutPaths(paths: Set<String>): List<CleanupSuggestion> {
        if (paths.isEmpty()) return this
        return mapNotNull { suggestion ->
            val files = suggestion.files.filterNot { it.path in paths }
            val actionFiles = suggestion.actionFiles.filterNot { it.path in paths }
            if (files.isEmpty() || (suggestion.actionFiles.isNotEmpty() && actionFiles.isEmpty())) {
                null
            } else {
                suggestion.copy(files = files, actionFiles = actionFiles)
            }
        }
    }

    private fun operateFiles(files: List<ScannedFile>, targetDirectory: String, move: Boolean) {
        if (files.isEmpty() || targetDirectory.isBlank()) return

        viewModelScope.launch {
            val action = if (move) "移动" else "复制"
            updateState { it.copy(isScanning = true, scanProgress = null, notice = "正在${action}选中文件...") }
            val options = (_state.value ?: StorageUiState()).scanOptions
            val result = withContext(Dispatchers.IO) {
                if (move) {
                    scanner.moveFilesTo(files, targetDirectory)
                } else {
                    scanner.copyFilesTo(files, targetDirectory)
                }
            }
            val report = withContext(Dispatchers.IO) { scanner.scan(options).also { cache.save(options, it) } }
            updateState {
                it.copy(
                    isScanning = false,
                    scanProgress = null,
                    report = report,
                    notice = "已${action} ${result.completedFiles.size} 个，失败 ${result.failedFiles.size} 个。"
                )
            }
        }
    }
}
