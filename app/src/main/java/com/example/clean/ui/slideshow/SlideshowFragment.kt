package com.example.clean.ui.slideshow

import android.os.Bundle
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import androidx.core.view.isVisible
import androidx.fragment.app.Fragment
import androidx.lifecycle.ViewModelProvider
import androidx.recyclerview.widget.GridLayoutManager
import com.example.clean.MainActivity
import com.example.clean.R
import com.example.clean.data.CleanupSuggestion
import com.example.clean.data.CleanupType
import com.example.clean.data.ScannedFile
import com.example.clean.data.StorageSafety
import com.example.clean.data.StorageUiState
import com.example.clean.data.StorageViewModel
import com.example.clean.data.formatBytes
import com.example.clean.databinding.FragmentSlideshowBinding
import com.example.clean.ui.common.CleanupSuggestionAdapter
import com.example.clean.ui.common.FileActions
import com.example.clean.ui.common.FileGridAdapter
import com.example.clean.ui.common.FileListAdapter
import com.google.android.material.dialog.MaterialAlertDialogBuilder

class SlideshowFragment : Fragment() {

    private var _binding: FragmentSlideshowBinding? = null
    private val binding get() = _binding!!
    private lateinit var viewModel: StorageViewModel
    private lateinit var cleanupAdapter: CleanupSuggestionAdapter
    private lateinit var fileAdapter: FileListAdapter
    private lateinit var gridAdapter: FileGridAdapter
    private var activeSuggestionType: CleanupType? = null
    private var activeSuggestion: CleanupSuggestion? = null
    private var viewMode = ReviewViewMode.LIST
    private var currentFiles: List<ScannedFile> = emptyList()
    private var selectionMode = false
    private val selectedPaths = linkedSetOf<String>()

    override fun onCreateView(
        inflater: LayoutInflater,
        container: ViewGroup?,
        savedInstanceState: Bundle?
    ): View {
        viewModel = ViewModelProvider(requireActivity())[StorageViewModel::class.java]
        _binding = FragmentSlideshowBinding.inflate(inflater, container, false)
        setupAdapters()
        setupActions()
        viewModel.state.observe(viewLifecycleOwner, ::bindState)
        return binding.root
    }

    override fun onDestroyView() {
        super.onDestroyView()
        _binding = null
    }

    private fun setupAdapters() {
        cleanupAdapter = CleanupSuggestionAdapter(
            onReview = ::openSuggestion,
            onDelete = ::confirmDeleteSuggestion
        )
        fileAdapter = FileListAdapter(
            onOpen = { FileActions.previewOrOpen(requireContext(), it) },
            onShare = { FileActions.share(requireContext(), it) },
            onDelete = ::confirmDeleteFile,
            onToggleSelection = ::toggleSelection
        )
        gridAdapter = FileGridAdapter(
            onOpen = { FileActions.previewOrOpen(requireContext(), it) },
            onToggleSelection = ::toggleSelection
        )

        binding.cleanupRecycler.adapter = cleanupAdapter
        binding.cleanupFileRecycler.adapter = fileAdapter
        binding.cleanupFileGridRecycler.layoutManager = GridLayoutManager(requireContext(), 3)
        binding.cleanupFileGridRecycler.adapter = gridAdapter
    }

    private fun setupActions() {
        binding.scanButton.setOnClickListener {
            (requireActivity() as MainActivity).scanOrRequestStorageAccess()
        }
        binding.recycleBinButton.setOnClickListener { openRecycleBin() }
        binding.backToSuggestionsButton.setOnClickListener {
            activeSuggestionType = null
            activeSuggestion = null
            clearSelection(exitSelectionMode = true)
            updateReviewViews()
        }
        binding.cleanupListModeButton.setOnClickListener {
            viewMode = ReviewViewMode.LIST
            updateReviewViews()
        }
        binding.cleanupGridModeButton.setOnClickListener {
            viewMode = ReviewViewMode.GRID
            updateReviewViews()
        }
        binding.cleanupSelectAllButton.setOnClickListener {
            if (selectedPaths.size == currentFiles.size) {
                clearSelection()
            } else {
                selectedPaths.clear()
                selectedPaths += currentFiles.map { it.path }
                updateSelectionUi()
            }
        }
        binding.cleanupRestoreSelectedButton.setOnClickListener { confirmRestoreSelected() }
        binding.cleanupDeleteSelectedButton.setOnClickListener { confirmDeleteSelected() }
        binding.cleanupEmptyRecycleButton.setOnClickListener { confirmClearRecycleBin() }
        binding.cleanupMultiSelectButton.setOnClickListener { toggleSelectionMode() }
    }

    private fun bindState(state: StorageUiState) {
        val recycleSuggestion = recycleBinSuggestion(state)
        val suggestions = state.report.cleanupSuggestions.filterNot { it.type == CleanupType.RECYCLE_BIN }
        val reclaimableBytes = suggestions.sumOf { it.sizeBytes }
        binding.progressBar.isVisible = state.isScanning
        binding.progressText.isVisible = state.isScanning && state.scanProgress != null
        state.scanProgress?.let { progress ->
            binding.progressBar.progress = progress.percent
            binding.progressText.text = "扫描 ${progress.percent}%  |  ${progress.filesScanned} 个文件  |  ${progress.currentPath}"
        }

        activeSuggestion = when (activeSuggestionType) {
            CleanupType.RECYCLE_BIN -> recycleSuggestion
            null -> null
            else -> suggestions.firstOrNull { it.type == activeSuggestionType }
        }
        if (activeSuggestionType != null && activeSuggestion == null) {
            activeSuggestionType = null
            clearSelection(exitSelectionMode = true)
        }

        binding.cleanupSummary.text = if (state.report.totalFiles == 0) {
            "扫描后会显示回收站、APK、目录占用和大文件；重复文件与图片质量建议取决于设置里的分析开关。"
        } else {
            "发现 ${suggestions.size} 类建议，可检查 ${reclaimableBytes.formatBytes()}。删除会先进入回收站。"
        }
        binding.emptyCleanupView.isVisible = suggestions.isEmpty() && activeSuggestion == null
        binding.emptyCleanupView.text = if (state.report.totalFiles == 0) {
            "还没有清理建议。请先扫描手机存储。"
        } else {
            "当前没有明显可清理项目。"
        }
        val recycleSize = state.report.recycleEntries.sumOf { it.sizeBytes }
        binding.recycleBinButton.text = "回收站 ${state.report.recycleEntries.size} 个 · ${recycleSize.formatBytes()}"
        binding.scanButton.isVisible = state.report.totalFiles == 0
        binding.scanButton.isEnabled = !state.isScanning
        binding.scanButton.text = if (state.isScanning) "正在扫描..." else getString(R.string.scan_now)
        cleanupAdapter.submitList(suggestions)

        currentFiles = activeSuggestion?.let { suggestion ->
            if (activeSuggestionType == CleanupType.RECYCLE_BIN) {
                suggestion.files.sortedByDescending { it.modifiedAt }
            } else {
                suggestion.files.sortedByDescending { it.sizeBytes }
            }
        } ?: emptyList()
        selectedPaths.retainAll(currentFiles.mapTo(mutableSetOf()) { it.path })
        if (currentFiles.isEmpty()) {
            selectionMode = false
        }
        fileAdapter.submitList(currentFiles)
        gridAdapter.submitList(currentFiles)
        updateReviewViews()
        updateSelectionUi()
    }

    private fun openRecycleBin() {
        val state = viewModel.state.value ?: StorageUiState()
        val suggestion = recycleBinSuggestion(state)
        activeSuggestionType = CleanupType.RECYCLE_BIN
        activeSuggestion = suggestion
        currentFiles = suggestion.files.sortedByDescending { it.modifiedAt }
        selectionMode = false
        selectedPaths.clear()
        fileAdapter.submitList(currentFiles)
        gridAdapter.submitList(currentFiles)
        updateReviewViews()
        updateSelectionUi()
    }

    private fun openSuggestion(suggestion: CleanupSuggestion) {
        activeSuggestionType = suggestion.type
        activeSuggestion = suggestion
        currentFiles = suggestion.files.sortedByDescending { it.sizeBytes }
        selectionMode = false
        selectedPaths.clear()
        fileAdapter.submitList(currentFiles)
        gridAdapter.submitList(currentFiles)
        updateReviewViews()
        updateSelectionUi()
    }

    private fun updateReviewViews() {
        val reviewing = activeSuggestion != null
        binding.cleanupReviewBar.isVisible = reviewing
        binding.cleanupRecycler.isVisible = !reviewing
        binding.cleanupFileRecycler.isVisible = reviewing && viewMode == ReviewViewMode.LIST
        binding.cleanupFileGridRecycler.isVisible = reviewing && viewMode == ReviewViewMode.GRID
        binding.cleanupListModeButton.alpha = if (viewMode == ReviewViewMode.LIST) 1f else 0.62f
        binding.cleanupGridModeButton.alpha = if (viewMode == ReviewViewMode.GRID) 1f else 0.62f
        binding.cleanupEmptyRecycleButton.isVisible =
            activeSuggestionType == CleanupType.RECYCLE_BIN && currentFiles.isNotEmpty()
        binding.cleanupMultiSelectButton.isVisible =
            activeSuggestionType == CleanupType.RECYCLE_BIN && currentFiles.isNotEmpty()
        binding.cleanupMultiSelectButton.text = if (selectionMode) "完成" else "多选"
        binding.activeSuggestionText.text = activeSuggestion?.let {
            "${it.title}  ${it.fileCount} 个  ${it.sizeBytes.formatBytes()}"
        } ?: ""
        if (reviewing) {
            binding.emptyCleanupView.isVisible = currentFiles.isEmpty()
            if (currentFiles.isEmpty()) {
                binding.emptyCleanupView.text = if (activeSuggestionType == CleanupType.RECYCLE_BIN) {
                    "回收站为空。移入回收站的文件会显示在这里。"
                } else {
                    "当前建议没有可显示的文件。"
                }
            }
        }
    }

    private fun toggleSelection(file: ScannedFile) {
        selectionMode = true
        if (!selectedPaths.add(file.path)) {
            selectedPaths.remove(file.path)
        }
        updateReviewViews()
        updateSelectionUi()
    }

    private fun toggleSelectionMode() {
        selectionMode = !selectionMode
        if (!selectionMode) {
            selectedPaths.clear()
        }
        updateReviewViews()
        updateSelectionUi()
    }

    private fun clearSelection(exitSelectionMode: Boolean = false) {
        selectedPaths.clear()
        if (exitSelectionMode) {
            selectionMode = false
        }
        updateSelectionUi()
    }

    private fun selectedFiles(): List<ScannedFile> {
        return currentFiles.filter { it.path in selectedPaths }
    }

    private fun updateSelectionUi() {
        val count = selectedPaths.size
        val selecting = selectionMode || count > 0
        binding.cleanupSelectionBar.isVisible = selecting
        binding.cleanupSelectedCountText.text = "已选择 $count 个"
        binding.cleanupSelectAllButton.text = if (count == currentFiles.size && count > 0) "取消" else "全选"
        binding.cleanupRestoreSelectedButton.isVisible = activeSuggestionType == CleanupType.RECYCLE_BIN && selecting
        binding.cleanupRestoreSelectedButton.isEnabled = count > 0
        binding.cleanupDeleteSelectedButton.isEnabled = count > 0
        binding.cleanupDeleteSelectedButton.text = if (activeSuggestionType == CleanupType.RECYCLE_BIN) "彻底删除" else "移入回收站"
        fileAdapter.updateSelection(selectedPaths, selecting)
        gridAdapter.updateSelection(selectedPaths, selecting)
    }

    private fun confirmDeleteFile(file: ScannedFile) {
        if (activeSuggestionType == CleanupType.RECYCLE_BIN) {
            confirmPermanentDelete(listOf(file))
            return
        }
        MaterialAlertDialogBuilder(requireContext())
            .setTitle("移入回收站")
            .setMessage(deleteMessage(listOf(file)))
            .setNegativeButton("取消", null)
            .setPositiveButton("移入回收站") { _, _ -> viewModel.deleteFiles(listOf(file)) }
            .show()
    }

    private fun confirmDeleteSelected() {
        val files = selectedFiles()
        if (files.isEmpty()) return
        if (activeSuggestionType == CleanupType.RECYCLE_BIN) {
            confirmPermanentDelete(files)
            return
        }
        MaterialAlertDialogBuilder(requireContext())
            .setTitle("批量移入回收站")
            .setMessage(deleteMessage(files))
            .setNegativeButton("取消", null)
                .setPositiveButton("移入回收站") { _, _ ->
                clearSelection(exitSelectionMode = true)
                viewModel.deleteFiles(files)
            }
            .show()
    }

    private fun confirmDeleteSuggestion(suggestion: CleanupSuggestion) {
        if (suggestion.type == CleanupType.RECYCLE_BIN) {
            confirmPermanentDelete(suggestion.actionFiles)
            return
        }
        if (suggestion.actionFiles.isEmpty()) {
            MaterialAlertDialogBuilder(requireContext())
                .setTitle("仅供查看")
                .setMessage("这个建议需要进入列表逐项确认，不支持一键清理。")
                .setPositiveButton("知道了", null)
                .show()
            return
        }
        val safeFiles = suggestion.actionFiles.filterNot { StorageSafety.isSensitivePath(it.path) }
        val skipped = suggestion.actionFiles.size - safeFiles.size
        if (safeFiles.isEmpty()) {
            MaterialAlertDialogBuilder(requireContext())
                .setTitle("需要手动确认")
                .setMessage("这个建议里的文件都位于相册、聊天应用或 Android 数据等高风险目录。请点“查看文件”后逐项确认。")
                .setPositiveButton("知道了", null)
                .show()
            return
        }
        val skippedMessage = if (skipped > 0) "\n\n已自动跳过 $skipped 个高风险目录文件，需要你手动进入列表选择。" else ""
        MaterialAlertDialogBuilder(requireContext())
            .setTitle("移入回收站：${suggestion.title}")
            .setMessage(deleteMessage(safeFiles) + skippedMessage)
            .setNegativeButton("取消", null)
            .setPositiveButton("移入回收站") { _, _ -> viewModel.deleteFiles(safeFiles) }
            .show()
    }

    private fun confirmRestoreSelected() {
        val files = selectedFiles()
        if (files.isEmpty()) return
        MaterialAlertDialogBuilder(requireContext())
            .setTitle("恢复文件")
            .setMessage("将尝试恢复 ${files.size} 个文件到原路径。若原路径已有同名文件，会自动改名。")
            .setNegativeButton("取消", null)
            .setPositiveButton("恢复") { _, _ ->
                clearSelection(exitSelectionMode = true)
                viewModel.restoreFromRecycleBin(files)
            }
            .show()
    }

    private fun confirmPermanentDelete(files: List<ScannedFile>) {
        MaterialAlertDialogBuilder(requireContext())
            .setTitle("彻底删除")
            .setMessage("将从回收站彻底删除 ${files.size} 个文件，释放 ${files.sumOf { it.sizeBytes }.formatBytes()}。此操作无法恢复。")
            .setNegativeButton("取消", null)
            .setPositiveButton("彻底删除") { _, _ ->
                clearSelection(exitSelectionMode = true)
                viewModel.permanentlyDeleteRecycleFiles(files)
            }
            .show()
    }

    private fun confirmClearRecycleBin() {
        val files = currentFiles
        if (files.isEmpty()) return
        MaterialAlertDialogBuilder(requireContext())
            .setTitle("清空回收站")
            .setMessage("将彻底删除回收站内 ${files.size} 个文件，释放 ${files.sumOf { it.sizeBytes }.formatBytes()}。此操作无法恢复。")
            .setNegativeButton("取消", null)
            .setPositiveButton("清空") { _, _ ->
                clearSelection(exitSelectionMode = true)
                viewModel.permanentlyDeleteRecycleFiles(files)
            }
            .show()
    }

    private fun deleteMessage(files: List<ScannedFile>): String {
        val base = "将把 ${files.size} 个文件移入回收站，可稍后恢复。预计占用 ${files.sumOf { it.sizeBytes }.formatBytes()}。"
        return StorageSafety.warningFor(files)?.let { warning -> "$base\n\n$warning" } ?: base
    }

    private fun recycleBinSuggestion(state: StorageUiState): CleanupSuggestion {
        val files = state.report.recycleEntries.map { it.toScannedFile() }
        return CleanupSuggestion(
            type = CleanupType.RECYCLE_BIN,
            title = "回收站",
            description = "已移入回收站的文件，可恢复，也可彻底删除。",
            files = files,
            actionFiles = files
        )
    }

    private enum class ReviewViewMode {
        LIST,
        GRID
    }
}
