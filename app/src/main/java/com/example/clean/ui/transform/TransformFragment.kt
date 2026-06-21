package com.example.clean.ui.transform

import android.graphics.Color
import android.os.Bundle
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import androidx.core.view.isVisible
import androidx.fragment.app.Fragment
import androidx.lifecycle.ViewModelProvider
import androidx.navigation.fragment.findNavController
import com.example.clean.MainActivity
import com.example.clean.R
import com.example.clean.data.FileGroup
import com.example.clean.data.ScanOptions
import com.example.clean.data.ScannedFile
import com.example.clean.data.StorageSafety
import com.example.clean.data.StorageUiState
import com.example.clean.data.StorageViewModel
import com.example.clean.data.formatBytes
import com.example.clean.data.formatDateTime
import com.example.clean.databinding.FragmentTransformBinding
import com.example.clean.ui.common.CategorySummaryAdapter
import com.example.clean.ui.common.DirectoryStatAdapter
import com.example.clean.ui.common.FileActions
import com.example.clean.ui.common.FileListAdapter
import com.example.clean.ui.common.StoragePieChartView
import com.google.android.material.dialog.MaterialAlertDialogBuilder
import java.io.File

class TransformFragment : Fragment() {

    private var _binding: FragmentTransformBinding? = null
    private val binding get() = _binding!!
    private lateinit var viewModel: StorageViewModel
    private lateinit var categoryAdapter: CategorySummaryAdapter
    private lateinit var directoryStatAdapter: DirectoryStatAdapter
    private lateinit var fileAdapter: FileListAdapter

    override fun onCreateView(
        inflater: LayoutInflater,
        container: ViewGroup?,
        savedInstanceState: Bundle?
    ): View {
        viewModel = ViewModelProvider(requireActivity())[StorageViewModel::class.java]
        _binding = FragmentTransformBinding.inflate(inflater, container, false)
        setupLists()
        setupActions()
        viewModel.state.observe(viewLifecycleOwner, ::bindState)
        return binding.root
    }

    override fun onDestroyView() {
        super.onDestroyView()
        _binding = null
    }

    private fun setupLists() {
        categoryAdapter = CategorySummaryAdapter { summary ->
            viewModel.setSelectedCategory(summary.category)
            findNavController().navigate(R.id.nav_reflow)
        }
        directoryStatAdapter = DirectoryStatAdapter()
        fileAdapter = FileListAdapter(
            onOpen = { FileActions.previewOrOpen(requireContext(), it) },
            onShare = { FileActions.share(requireContext(), it) },
            onDelete = ::confirmDeleteFile
        )
        binding.categoryRecycler.adapter = categoryAdapter
        binding.directoryStatRecycler.adapter = directoryStatAdapter
        binding.recentRecycler.adapter = fileAdapter
    }

    private fun setupActions() {
        binding.scanButton.setOnClickListener {
            (requireActivity() as MainActivity).scanOrRequestStorageAccess()
        }
        binding.permissionButton.setOnClickListener {
            (requireActivity() as MainActivity).requestStorageAccess()
        }
        binding.scanSettingsButton.setOnClickListener {
            findNavController().navigate(R.id.nav_settings)
        }
        binding.documentsButton.setOnClickListener {
            viewModel.setSelectedGroup(FileGroup.DOCUMENT)
            findNavController().navigate(R.id.nav_reflow)
        }
        binding.mediaButton.setOnClickListener {
            viewModel.setSelectedGroup(FileGroup.MEDIA)
            findNavController().navigate(R.id.nav_reflow)
        }
        binding.cleanupButton.setOnClickListener {
            findNavController().navigate(R.id.nav_slideshow)
        }
    }

    private fun bindState(state: StorageUiState) {
        val report = state.report
        binding.permissionCard.isVisible = !state.hasStorageAccess
        binding.scanRulesSummary.text = scanRulesSummary(state.scanOptions)
        binding.progressBar.isVisible = state.isScanning
        binding.progressText.isVisible = state.isScanning && state.scanProgress != null
        state.scanProgress?.let { progress ->
            binding.progressBar.progress = progress.percent
            binding.progressText.text = "扫描 ${progress.percent}%  |  ${progress.filesScanned} 个文件  |  ${progress.currentPath}"
        }
        binding.scanButton.isEnabled = !state.isScanning
        binding.scanButton.text = if (state.isScanning) "正在扫描..." else getString(R.string.scan_now)
        binding.scanSettingsButton.isEnabled = !state.isScanning
        binding.totalFilesValue.text = report.totalFiles.toString()
        binding.totalSizeValue.text = report.totalBytes.formatBytes()
        binding.scannedAtValue.text = if (report.totalFiles == 0) {
            "还没有扫描"
        } else {
            "上次扫描：${report.scannedAt.formatDateTime()}"
        }
        binding.skippedValue.isVisible = report.skippedDirectories > 0
        binding.skippedValue.text = "跳过 ${report.skippedDirectories} 个无法访问的目录"
        val documentCount = report.files.count { it.category.group == FileGroup.DOCUMENT }
        val mediaCount = report.files.count { it.category.group == FileGroup.MEDIA }
        binding.scanDetailValue.text = "文档 $documentCount 个  |  媒体 $mediaCount 个  |  重复组 ${report.duplicateGroups.size}  |  相似图 ${report.imageSimilarityGroups.size}  |  回收站 ${report.recycleEntries.size}"
        binding.scanDetailValue.isVisible = report.totalFiles > 0
        binding.emptySummary.isVisible = report.totalFiles == 0
        binding.documentsButton.isEnabled = documentCount > 0
        binding.mediaButton.isEnabled = mediaCount > 0
        binding.cleanupButton.isEnabled = report.cleanupSuggestions.isNotEmpty()
        val pieRoot = buildSpacePieRoot(report.files)
        binding.spacePieCard.isVisible = pieRoot != null
        binding.spacePieChart.submitRoot(pieRoot)
        categoryAdapter.submitList(report.summaries)
        directoryStatAdapter.submitList(report.directoryStats.take(8))
        fileAdapter.submitList(report.files.take(5))
    }

    private fun scanRulesSummary(options: ScanOptions): String {
        val rootText = if (options.includedDirectories.isEmpty()) {
            if (options.scanRootFiles) "全盘扫描，包含根目录文件" else "全盘扫描，跳过根目录文件"
        } else {
            "仅扫描 ${options.includedDirectories.size} 个指定目录"
        }
        val skipText = if (options.skippedDirectories.isEmpty()) {
            "未设置跳过目录"
        } else {
            "跳过 ${options.skippedDirectories.size} 个目录"
        }
        val extensionText = if (options.customExtensionsOnly && options.customExtensions.isNotEmpty()) {
            "仅扫描 ${options.customExtensions.joinToString(", ") { ".$it" }}"
        } else if (options.customExtensions.isNotEmpty()) {
            "已保存 ${options.customExtensions.size} 个扩展名，未启用过滤"
        } else {
            "扫描全部文件类型"
        }
        val duplicateText = if (options.scanDuplicateFiles) "识别重复文件" else "跳过重复文件识别"
        val imageQualityText = if (options.scanImageQuality) "分析图片质量" else "跳过图片质量分析"
        val hardLinkText = if (options.scanHardLinks) "实验性识别硬链接" else "跳过硬链接识别"
        return "$rootText；$skipText；$extensionText；$duplicateText；$imageQualityText；$hardLinkText。"
    }

    private fun buildSpacePieRoot(files: List<ScannedFile>): StoragePieChartView.Node? {
        if (files.isEmpty()) return null
        val rootPath = viewModel.externalRootPath().replace('\\', '/').trimEnd('/')
        val root = PieBucket(key = "root", label = "全部空间")
        files.forEach { file ->
            if (file.sizeBytes <= 0L) return@forEach
            root.add(file)
            val segments = directorySegments(file, rootPath)
            val topLabel = segments.getOrNull(0)
                ?: "根目录"
            val top = root.child("root/$topLabel", topLabel).also { it.add(file) }

            val secondLabel = segments.getOrNull(1)
            if (secondLabel == null) {
                top.child("${top.key}/category/${file.category.name}", file.category.title).add(file)
            } else {
                val second = top.child("${top.key}/$secondLabel", secondLabel).also { it.add(file) }
                val thirdLabel = segments.getOrNull(2)
                if (thirdLabel == null) {
                    second.child("${second.key}/category/${file.category.name}", file.category.title).add(file)
                } else {
                    second.child("${second.key}/$thirdLabel", thirdLabel).add(file)
                }
            }
        }
        if (root.children.isEmpty()) return null

        val palette = listOf(
            Color.parseColor("#0F766E"),
            Color.parseColor("#2563EB"),
            Color.parseColor("#E11D48"),
            Color.parseColor("#C97706"),
            Color.parseColor("#7C3AED"),
            Color.parseColor("#0891B2"),
            Color.parseColor("#16A34A"),
            Color.parseColor("#475569")
        )
        return root.toNode(palette, depth = 0, siblingIndex = 0)
    }

    private fun directorySegments(file: ScannedFile, rootPath: String): List<String> {
        val normalizedPath = file.path.replace('\\', '/')
        val directoryPath = if (normalizedPath.startsWith("$rootPath/")) {
            val relativePath = normalizedPath.removePrefix("$rootPath/").trim('/')
            relativePath.substringBeforeLast('/', missingDelimiterValue = "")
        } else {
            return File(file.path).parentFile
                ?.name
                ?.takeIf { it.isNotBlank() }
                ?.let { listOf(it) }
                .orEmpty()
        }
        if (directoryPath.isBlank()) return listOf("根目录")
        return directoryPath
            .split('/')
            .map { it.trim() }
            .filter { it.isNotBlank() }
            .take(MAX_PIE_TREE_DEPTH)
    }

    private class PieBucket(
        val key: String,
        val label: String
    ) {
        var sizeBytes: Long = 0L
            private set
        var fileCount: Int = 0
            private set
        val children: LinkedHashMap<String, PieBucket> = linkedMapOf()

        fun add(file: ScannedFile) {
            sizeBytes += file.sizeBytes
            fileCount += 1
        }

        fun child(key: String, label: String): PieBucket {
            return children.getOrPut(key) { PieBucket(key, label) }
        }

        fun toNode(
            palette: List<Int>,
            depth: Int,
            siblingIndex: Int
        ): StoragePieChartView.Node {
            val childNodes = children.values
                .sortedByDescending { it.sizeBytes }
                .mapIndexed { index, child -> child.toNode(palette, depth + 1, index) }
            return StoragePieChartView.Node(
                key = key,
                label = label,
                sizeBytes = sizeBytes,
                fileCount = fileCount,
                color = palette[(siblingIndex + depth * 2) % palette.size],
                children = childNodes
            )
        }
    }

    private fun confirmDeleteFile(file: ScannedFile) {
        val base = "将把 ${file.name} 移入回收站，可稍后恢复。"
        val message = StorageSafety.warningFor(listOf(file))?.let { "$base\n\n$it" } ?: base
        MaterialAlertDialogBuilder(requireContext())
            .setTitle("移入回收站")
            .setMessage(message)
            .setNegativeButton("取消", null)
            .setPositiveButton("移入回收站") { _, _ -> viewModel.deleteFiles(listOf(file)) }
            .show()
    }

    private companion object {
        const val MAX_PIE_TREE_DEPTH = 3
    }
}
