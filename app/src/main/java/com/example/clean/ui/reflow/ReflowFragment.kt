package com.example.clean.ui.reflow

import android.content.Context
import android.content.res.ColorStateList
import android.os.Bundle
import android.text.Editable
import android.text.TextUtils
import android.text.TextWatcher
import android.view.LayoutInflater
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import androidx.core.content.ContextCompat
import androidx.core.view.isVisible
import androidx.fragment.app.Fragment
import androidx.lifecycle.lifecycleScope
import androidx.lifecycle.ViewModelProvider
import androidx.recyclerview.widget.GridLayoutManager
import com.example.clean.MainActivity
import com.example.clean.R
import com.example.clean.data.FileCategory
import com.example.clean.data.FileGroup
import com.example.clean.data.ScannedFile
import com.example.clean.data.StorageSafety
import com.example.clean.data.StorageUiState
import com.example.clean.data.StorageViewModel
import com.example.clean.data.formatBytes
import com.example.clean.databinding.FragmentReflowBinding
import com.example.clean.ui.common.FileActions
import com.example.clean.ui.common.FileGridAdapter
import com.example.clean.ui.common.FileListAdapter
import com.google.android.material.button.MaterialButton
import com.google.android.material.chip.Chip
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import java.io.File
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class ReflowFragment : Fragment() {

    private var _binding: FragmentReflowBinding? = null
    private val binding get() = _binding!!
    private lateinit var viewModel: StorageViewModel
    private lateinit var fileAdapter: FileListAdapter
    private lateinit var gridAdapter: FileGridAdapter
    private var sortMode = SortMode.SIZE
    private var viewMode = ViewMode.LIST
    private var currentFiles: List<ScannedFile> = emptyList()
    private var currentFilesSizeBytes = 0L
    private val selectedPaths = linkedSetOf<String>()
    private var searchQuery = ""
    private var searchExpanded = false
    private var selectionBarShown = false
    private var listRefreshing = false
    private var pendingScrollToTop = false
    private var filterPanelCollapsed = false
    private var visibleFilesJob: Job? = null
    private var lastRefreshKey: String? = null

    override fun onCreateView(
        inflater: LayoutInflater,
        container: ViewGroup?,
        savedInstanceState: Bundle?
    ): View {
        viewModel = ViewModelProvider(requireActivity())[StorageViewModel::class.java]
        _binding = FragmentReflowBinding.inflate(inflater, container, false)
        setupAdapters()
        setupActions()
        setupLandscapeFilterPanel()
        rebuildSortChips()
        viewModel.state.observe(viewLifecycleOwner, ::bindState)
        return binding.root
    }

    override fun onDestroyView() {
        super.onDestroyView()
        visibleFilesJob?.cancel()
        _binding = null
    }

    private fun setupAdapters() {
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

        binding.fileRecycler.adapter = fileAdapter
        binding.fileGridRecycler.layoutManager = GridLayoutManager(requireContext(), 3)
        binding.fileGridRecycler.adapter = gridAdapter
    }

    private fun setupActions() {
        binding.scanButton.setOnClickListener {
            (requireActivity() as MainActivity).scanOrRequestStorageAccess()
        }
        binding.listModeButton.setOnClickListener {
            viewMode = ViewMode.LIST
            updateFileViews()
        }
        binding.gridModeButton.setOnClickListener {
            viewMode = ViewMode.GRID
            updateFileViews()
        }
        binding.searchToggleButton.setOnClickListener {
            setSearchExpanded(!searchExpanded, focus = !searchExpanded)
        }
        binding.selectAllButton.setOnClickListener {
            if (selectedPaths.size == currentFiles.size) {
                clearSelection()
            } else {
                selectedPaths.clear()
                selectedPaths += currentFiles.map { it.path }
                updateSelectionUi()
            }
        }
        binding.copySelectedButton.setOnClickListener { confirmCopyMoveSelected(move = false) }
        binding.moveSelectedButton.setOnClickListener { confirmCopyMoveSelected(move = true) }
        binding.renameSelectedButton.setOnClickListener { confirmRenameSelected() }
        binding.deleteSelectedButton.setOnClickListener { confirmDeleteSelected() }
        binding.searchEditText.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) = Unit
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) = Unit
            override fun afterTextChanged(s: Editable?) {
                searchQuery = s?.toString().orEmpty().trim()
                refreshVisibleFiles(scrollToTop = true)
            }
        })
    }

    private fun setupLandscapeFilterPanel() {
        val toggle = binding.root.findViewById<MaterialButton>(R.id.filter_panel_toggle) ?: return
        if (toggle.visibility == View.GONE) return
        toggle.setOnClickListener {
            filterPanelCollapsed = !filterPanelCollapsed
            updateLandscapeFilterPanel()
        }
        updateLandscapeFilterPanel()
    }

    private fun updateLandscapeFilterPanel() {
        val panel = binding.root.findViewById<View>(R.id.filter_panel) ?: return
        val toggle = binding.root.findViewById<MaterialButton>(R.id.filter_panel_toggle) ?: return
        val expanded = !filterPanelCollapsed
        val targetX = if (expanded) 294f.dp() else 0f
        toggle.text = if (expanded) "‹" else "筛"
        toggle.contentDescription = if (expanded) "收起筛选栏" else "展开筛选栏"
        toggle.animate().cancel()
        toggle.animate()
            .translationX(targetX)
            .setDuration(180L)
            .start()

        panel.animate().cancel()
        if (expanded) {
            panel.isVisible = true
            panel.alpha = 0f
            panel.animate()
                .alpha(1f)
                .setDuration(160L)
                .start()
        } else {
            panel.animate()
                .alpha(0f)
                .setDuration(130L)
                .withEndAction {
                    val safeBinding = _binding ?: return@withEndAction
                    val safePanel = safeBinding.root.findViewById<View>(R.id.filter_panel) ?: return@withEndAction
                    safePanel.isVisible = false
                    safePanel.alpha = 1f
                }
                .start()
        }
    }

    private fun bindState(state: StorageUiState) {
        binding.progressBar.isVisible = state.isScanning || listRefreshing
        binding.progressBar.isIndeterminate = !state.isScanning && listRefreshing
        binding.progressText.isVisible = (state.isScanning && state.scanProgress != null) || listRefreshing
        state.scanProgress?.let { progress ->
            if (state.isScanning) {
                binding.progressBar.isIndeterminate = false
                binding.progressBar.progress = progress.percent
                binding.progressText.text = "扫描 ${progress.percent}%  |  ${progress.filesScanned} 个文件  |  ${progress.currentPath}"
            }
        }
        if (!state.isScanning && listRefreshing) {
            binding.progressText.text = "正在切换列表..."
        }

        rebuildChips(state)
        val scrollToTop = pendingScrollToTop
        pendingScrollToTop = false
        if (lastRefreshKey != refreshKey(state) || scrollToTop) {
            refreshVisibleFiles(scrollToTop = scrollToTop)
        }
        updateEmptyState(state)
        binding.scanButton.isVisible = state.report.totalFiles == 0
        binding.scanButton.isEnabled = !state.isScanning
        binding.scanButton.text = if (state.isScanning) "正在扫描..." else getString(R.string.scan_now)
        updateFileViews()
        updateSelectionUi()
    }

    private fun rebuildChips(state: StorageUiState) {
        binding.categoryChipGroup.removeAllViews()
        binding.categoryChipGroup.addView(
            createCategoryChip(
                "全部 ${state.report.totalFiles}",
                null,
                state.selectedCategory == null && state.selectedGroup == null
            )
        )
        FileGroup.entries
            .filter { group -> group != FileGroup.OTHER }
            .forEach { group ->
                val count = state.report.files.count { it.category.group == group }
                binding.categoryChipGroup.addView(
                    createGroupChip("${group.title} $count", group, state.selectedGroup == group)
                )
            }
        state.report.summaries.forEach { summary ->
            binding.categoryChipGroup.addView(
                createCategoryChip(
                    "${summary.category.title} ${summary.fileCount}",
                    summary.category,
                    state.selectedCategory == summary.category
                )
            )
        }
    }

    private fun createCategoryChip(label: String, category: FileCategory?, checked: Boolean): Chip {
        return Chip(requireContext()).apply {
            id = View.generateViewId()
            text = label
            isCheckable = true
            isChecked = checked
            applyFilterChipStyle()
            setOnClickListener {
                clearSelection()
                pendingScrollToTop = true
                viewModel.setSelectedCategory(category)
            }
        }
    }

    private fun createGroupChip(label: String, group: FileGroup, checked: Boolean): Chip {
        return Chip(requireContext()).apply {
            id = View.generateViewId()
            text = label
            isCheckable = true
            isChecked = checked
            applyFilterChipStyle()
            setOnClickListener {
                clearSelection()
                pendingScrollToTop = true
                viewModel.setSelectedGroup(group)
            }
        }
    }

    private fun rebuildSortChips() {
        binding.sortChipGroup.removeAllViews()
        SortMode.entries.forEach { mode ->
            binding.sortChipGroup.addView(
                Chip(requireContext()).apply {
                    id = View.generateViewId()
                    text = mode.title
                    isCheckable = true
                    isChecked = sortMode == mode
                    applyFilterChipStyle()
                    setOnClickListener {
                        sortMode = mode
                        rebuildSortChips()
                        refreshVisibleFiles(scrollToTop = true)
                    }
                }
            )
        }
    }

    private fun refreshVisibleFiles(scrollToTop: Boolean = false) {
        val state = viewModel.state.value ?: StorageUiState()
        val sourceFiles = viewModel.visibleFiles()
        val query = searchQuery
        val mode = sortMode
        lastRefreshKey = refreshKey(state)
        visibleFilesJob?.cancel()
        setListRefreshing(sourceFiles.size > LARGE_LIST_THRESHOLD)

        visibleFilesJob = viewLifecycleOwner.lifecycleScope.launch {
            val result = withContext(Dispatchers.Default) {
                val visibleFiles = filterBySearch(sortFiles(sourceFiles, mode), query)
                VisibleFilesResult(
                    files = visibleFiles,
                    sizeBytes = visibleFiles.sumOf { it.sizeBytes }
                )
            }
            if (_binding == null) return@launch
            currentFiles = result.files
            currentFilesSizeBytes = result.sizeBytes
            selectedPaths.retainAll(currentFiles.mapTo(mutableSetOf()) { it.path })
            fileAdapter.submitList(currentFiles)
            gridAdapter.submitList(currentFiles)
            if (scrollToTop) {
                scrollFilesToTop()
            }
            setListRefreshing(false)
            updateResultSummary()
            updateSelectionUi()
            updateEmptyState(viewModel.state.value ?: StorageUiState())
        }
    }

    private fun scrollFilesToTop() {
        if (currentFiles.isEmpty()) return
        binding.fileRecycler.stopScroll()
        binding.fileGridRecycler.stopScroll()
        binding.fileRecycler.scrollToPosition(0)
        binding.fileGridRecycler.scrollToPosition(0)
    }

    private fun filterBySearch(files: List<ScannedFile>, rawQuery: String): List<ScannedFile> {
        if (rawQuery.isBlank()) return files
        val query = rawQuery.lowercase()
        return files.filter { file ->
            file.name.lowercase().contains(query) ||
                file.path.lowercase().contains(query) ||
                file.extension.lowercase().contains(query) ||
                file.category.title.lowercase().contains(query) ||
                file.category.group.title.lowercase().contains(query)
        }
    }

    private fun sortFiles(files: List<ScannedFile>, mode: SortMode): List<ScannedFile> {
        return when (mode) {
            SortMode.SIZE -> files
            SortMode.DATE -> files.sortedByDescending { it.modifiedAt }
            SortMode.NAME -> files.sortedBy { it.name.lowercase() }
        }
    }

    private fun updateFileViews() {
        binding.fileRecycler.isVisible = viewMode == ViewMode.LIST
        binding.fileGridRecycler.isVisible = viewMode == ViewMode.GRID
        binding.searchBox.isVisible = searchExpanded || searchQuery.isNotBlank()
        setSelectionBarVisible(selectedPaths.isNotEmpty())
        binding.listModeButton.alpha = if (viewMode == ViewMode.LIST) 1f else 0.62f
        binding.gridModeButton.alpha = if (viewMode == ViewMode.GRID) 1f else 0.62f
        updateSearchToggleUi()
        updateResultSummary()
    }

    private fun toggleSelection(file: ScannedFile) {
        if (!selectedPaths.add(file.path)) {
            selectedPaths.remove(file.path)
        }
        updateSelectionUi()
    }

    private fun clearSelection() {
        selectedPaths.clear()
        updateSelectionUi()
    }

    private fun selectedFiles(): List<ScannedFile> {
        return currentFiles.filter { it.path in selectedPaths }
    }

    private fun updateSelectionUi() {
        val count = selectedPaths.size
        setSelectionBarVisible(count > 0)
        binding.selectedCountText.text = "已选择 $count / ${currentFiles.size}"
        binding.selectAllButton.text = if (count == currentFiles.size && count > 0) "取消" else "全选"
        binding.copySelectedButton.isEnabled = count > 0
        binding.moveSelectedButton.isEnabled = count > 0
        binding.renameSelectedButton.isEnabled = count > 0
        binding.deleteSelectedButton.isEnabled = count > 0
        fileAdapter.updateSelection(selectedPaths)
        gridAdapter.updateSelection(selectedPaths)
    }

    private fun updateResultSummary() {
        val searchHint = if (searchQuery.isNotBlank()) " · 搜索“$searchQuery”" else ""
        binding.fileCountText.text = "${currentFiles.size} 个文件 · ${currentFilesSizeBytes.formatBytes()}$searchHint"
        updateSearchToggleUi()
    }

    private fun updateEmptyState(state: StorageUiState) {
        binding.emptyView.isVisible = currentFiles.isEmpty() && !listRefreshing
        binding.emptyView.text = if (state.report.totalFiles == 0) {
            "还没有文件数据。请先扫描手机存储。"
        } else if (searchQuery.isNotBlank()) {
            "没有找到“$searchQuery”相关文件。"
        } else {
            "当前分类没有文件。"
        }
    }

    private fun setListRefreshing(refreshing: Boolean) {
        listRefreshing = refreshing
        val state = viewModel.state.value
        if (state?.isScanning == true) return
        binding.progressBar.isIndeterminate = refreshing
        binding.progressBar.isVisible = refreshing
        binding.progressText.isVisible = refreshing
        if (refreshing) {
            binding.progressText.text = "正在切换列表..."
        }
    }

    private fun refreshKey(state: StorageUiState): String {
        return listOf(
            state.report.scannedAt,
            state.report.totalFiles,
            state.report.totalBytes,
            state.selectedGroup?.name.orEmpty(),
            state.selectedCategory?.name.orEmpty(),
            sortMode.name,
            searchQuery
        ).joinToString("|")
    }

    private fun setSearchExpanded(expanded: Boolean, focus: Boolean = false) {
        searchExpanded = expanded
        if (!expanded) {
            binding.searchEditText.text?.clear()
            hideKeyboard()
        }
        updateFileViews()
        if (expanded && focus) {
            binding.searchEditText.post {
                binding.searchEditText.requestFocus()
                showKeyboard()
            }
        }
    }

    private fun updateSearchToggleUi() {
        val active = searchExpanded || searchQuery.isNotBlank()
        binding.searchToggleButton.text = if (active) "收" else "搜"
        binding.searchToggleButton.contentDescription = if (active) "收起搜索" else "展开搜索"
        binding.searchToggleButton.alpha = if (active) 1f else 0.78f
    }

    private fun showKeyboard() {
        val manager = requireContext().getSystemService(Context.INPUT_METHOD_SERVICE) as InputMethodManager
        manager.showSoftInput(binding.searchEditText, InputMethodManager.SHOW_IMPLICIT)
    }

    private fun hideKeyboard() {
        val manager = requireContext().getSystemService(Context.INPUT_METHOD_SERVICE) as InputMethodManager
        manager.hideSoftInputFromWindow(binding.searchEditText.windowToken, 0)
    }

    private fun setSelectionBarVisible(visible: Boolean) {
        if (selectionBarShown == visible && binding.selectionBar.isVisible == visible) return
        selectionBarShown = visible
        binding.selectionBar.animate().cancel()
        if (visible) {
            binding.selectionBar.isVisible = true
            binding.selectionBar.alpha = 0f
            binding.selectionBar.translationY = (-10f).dp()
            binding.selectionBar.animate()
                .alpha(1f)
                .translationY(0f)
                .setDuration(170L)
                .start()
        } else {
            binding.selectionBar.animate()
                .alpha(0f)
                .translationY((-8f).dp())
                .setDuration(120L)
                .withEndAction {
                    val safeBinding = _binding ?: return@withEndAction
                    safeBinding.selectionBar.isVisible = false
                    safeBinding.selectionBar.alpha = 1f
                    safeBinding.selectionBar.translationY = 0f
                }
                .start()
        }
    }

    private fun isLandscapeFilterPanelActive(): Boolean {
        val toggle = _binding?.root?.findViewById<View>(R.id.filter_panel_toggle) ?: return false
        return toggle.visibility != View.GONE
    }

    private fun Chip.applyFilterChipStyle() {
        val sidePanelStyle = isLandscapeFilterPanelActive()
        val checkedState = intArrayOf(android.R.attr.state_checked)
        val defaultState = intArrayOf()
        val states = arrayOf(checkedState, defaultState)
        chipMinHeight = if (sidePanelStyle) 42f.dp() else 34f.dp()
        chipStartPadding = if (sidePanelStyle) 14f.dp() else 12f.dp()
        chipEndPadding = if (sidePanelStyle) 14f.dp() else 12f.dp()
        textStartPadding = 0f
        textEndPadding = 0f
        chipStrokeWidth = 1f.dp()
        if (sidePanelStyle) {
            layoutParams = ViewGroup.MarginLayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.WRAP_CONTENT
            )
            chipCornerRadius = 0f
            minWidth = 0
            gravity = Gravity.CENTER
            maxLines = 1
            ellipsize = TextUtils.TruncateAt.END
        }
        setCheckedIconVisible(false)
        chipBackgroundColor = ColorStateList(
            states,
            intArrayOf(
                ContextCompat.getColor(requireContext(), R.color.brand_primary),
                ContextCompat.getColor(requireContext(), R.color.app_background)
            )
        )
        chipStrokeColor = ColorStateList(
            states,
            intArrayOf(
                ContextCompat.getColor(requireContext(), R.color.brand_primary),
                ContextCompat.getColor(requireContext(), R.color.card_stroke)
            )
        )
        setTextColor(
            ColorStateList(
                states,
                intArrayOf(
                    ContextCompat.getColor(requireContext(), R.color.white),
                    ContextCompat.getColor(requireContext(), R.color.text_secondary)
                )
            )
        )
    }

    private fun Float.dp(): Float {
        return this * resources.displayMetrics.density
    }

    private fun confirmCopyMoveSelected(move: Boolean) {
        val files = selectedFiles()
        if (files.isEmpty()) return
        val targets = commonTargetDirectories()
        val action = if (move) "移动" else "复制"
        val labels = targets.map { target ->
            val title = if (target.absolutePath == viewModel.externalRootPath()) "存储根目录" else target.name
            "$title\n${target.absolutePath}"
        }.toTypedArray()
        MaterialAlertDialogBuilder(requireContext())
            .setTitle("$action ${files.size} 个文件到")
            .setItems(labels) { _, which ->
                clearSelection()
                val target = targets[which].absolutePath
                if (move) viewModel.moveFilesTo(files, target) else viewModel.copyFilesTo(files, target)
            }
            .setNegativeButton("取消", null)
            .show()
    }

    private fun commonTargetDirectories(): List<File> {
        val root = File(viewModel.externalRootPath())
        return listOf(
            root,
            File(root, "Download"),
            File(root, "Documents"),
            File(root, "DCIM"),
            File(root, "Pictures"),
            File(root, "Movies"),
            File(root, "Music")
        ).distinctBy { it.absolutePath }.filter { it == root || it.exists() }
    }

    private fun confirmDeleteFile(file: ScannedFile) {
        MaterialAlertDialogBuilder(requireContext())
            .setTitle("移入回收站")
            .setMessage(deleteMessage(listOf(file)))
            .setNegativeButton("取消", null)
            .setPositiveButton("移入回收站") { _, _ -> viewModel.deleteFiles(listOf(file)) }
            .show()
    }

    private fun confirmRenameSelected() {
        val files = selectedFiles()
        if (files.isEmpty()) return
        val input = EditText(requireContext()).apply {
            hint = "例如：旅行照片"
            setSingleLine(true)
            setTextColor(ContextCompat.getColor(requireContext(), R.color.text_primary))
            setHintTextColor(ContextCompat.getColor(requireContext(), R.color.text_tertiary))
            setPadding(16f.dp().toInt(), 8f.dp().toInt(), 16f.dp().toInt(), 8f.dp().toInt())
        }
        MaterialAlertDialogBuilder(requireContext())
            .setTitle("批量重命名")
            .setMessage("将按“前缀_001、前缀_002...”保留原扩展名重命名 ${files.size} 个文件。")
            .setView(input)
            .setNegativeButton("取消", null)
            .setPositiveButton("重命名") { _, _ ->
                val prefix = input.text?.toString().orEmpty().trim()
                if (prefix.isNotBlank()) {
                    clearSelection()
                    viewModel.renameFiles(files, prefix)
                }
            }
            .show()
    }

    private fun confirmDeleteSelected() {
        val files = selectedFiles()
        if (files.isEmpty()) return
        MaterialAlertDialogBuilder(requireContext())
            .setTitle("批量移入回收站")
            .setMessage(deleteMessage(files))
            .setNegativeButton("取消", null)
            .setPositiveButton("移入回收站") { _, _ ->
                clearSelection()
                viewModel.deleteFiles(files)
            }
            .show()
    }

    private fun deleteMessage(files: List<ScannedFile>): String {
        val base = "将把 ${files.size} 个文件移入回收站，可稍后恢复。预计占用 ${files.sumOf { it.sizeBytes }.formatBytes()}。"
        return StorageSafety.warningFor(files)?.let { warning -> "$base\n\n$warning" } ?: base
    }

    private enum class SortMode(val title: String) {
        SIZE("按大小"),
        DATE("按时间"),
        NAME("按名称")
    }

    private enum class ViewMode {
        LIST,
        GRID
    }

    private data class VisibleFilesResult(
        val files: List<ScannedFile>,
        val sizeBytes: Long
    )

    private companion object {
        const val LARGE_LIST_THRESHOLD = 1_000
    }
}
