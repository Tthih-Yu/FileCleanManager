package com.example.clean.ui.settings

import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.os.Environment
import android.provider.DocumentsContract
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.view.inputmethod.EditorInfo
import android.widget.TextView
import android.widget.Toast
import androidx.activity.result.contract.ActivityResultContracts
import androidx.fragment.app.Fragment
import androidx.lifecycle.ViewModelProvider
import com.example.clean.MainActivity
import com.example.clean.R
import com.example.clean.data.ScanOptions
import com.example.clean.data.StorageUiState
import com.example.clean.data.StorageViewModel
import com.example.clean.data.formatDateTime
import com.example.clean.databinding.FragmentSettingsBinding
import com.google.android.material.chip.Chip
import java.io.File
import java.net.URLDecoder
import java.util.Locale

class SettingsFragment : Fragment() {

    private var _binding: FragmentSettingsBinding? = null
    private val binding get() = _binding!!
    private lateinit var viewModel: StorageViewModel
    private var updatingScanControls = false
    private var scanRootFiles = true
    private var customExtensionsOnly = false
    private var scanDuplicateFiles = false
    private var scanImageQuality = false
    private var scanHardLinks = false
    private val includedDirectories = linkedSetOf<String>()
    private val skippedDirectories = linkedSetOf<String>()
    private val customExtensions = linkedSetOf<String>()

    private val includedDirectoryPicker =
        registerForActivityResult(ActivityResultContracts.OpenDocumentTree()) { uri ->
            addDirectoryRule(uri, includedDirectories)
        }

    private val skippedDirectoryPicker =
        registerForActivityResult(ActivityResultContracts.OpenDocumentTree()) { uri ->
            addDirectoryRule(uri, skippedDirectories)
        }

    override fun onCreateView(
        inflater: LayoutInflater,
        container: ViewGroup?,
        savedInstanceState: Bundle?
    ): View {
        viewModel = ViewModelProvider(requireActivity())[StorageViewModel::class.java]
        _binding = FragmentSettingsBinding.inflate(inflater, container, false)
        setupActions()
        viewModel.state.observe(viewLifecycleOwner, ::bindState)
        return binding.root
    }

    override fun onDestroyView() {
        super.onDestroyView()
        _binding = null
    }

    private fun setupActions() {
        binding.permissionButton.setOnClickListener {
            (requireActivity() as MainActivity).requestStorageAccess()
        }
        binding.scanButton.setOnClickListener {
            addExtensionsFromInput(showEmptyMessage = false)
            if (!applyCurrentScanOptions(validate = true)) return@setOnClickListener
            (requireActivity() as MainActivity).scanOrRequestStorageAccess()
        }
        binding.scanRootFilesCheckbox.setOnCheckedChangeListener { _, checked ->
            if (updatingScanControls) return@setOnCheckedChangeListener
            scanRootFiles = checked
            applyCurrentScanOptions()
        }
        binding.scanDuplicateFilesCheckbox.setOnCheckedChangeListener { _, checked ->
            if (updatingScanControls) return@setOnCheckedChangeListener
            scanDuplicateFiles = checked
            applyCurrentScanOptions()
        }
        binding.scanImageQualityCheckbox.setOnCheckedChangeListener { _, checked ->
            if (updatingScanControls) return@setOnCheckedChangeListener
            scanImageQuality = checked
            applyCurrentScanOptions()
        }
        binding.scanHardLinksCheckbox.setOnCheckedChangeListener { _, checked ->
            if (updatingScanControls) return@setOnCheckedChangeListener
            scanHardLinks = checked
            applyCurrentScanOptions()
        }
        binding.addIncludedDirectoryButton.setOnClickListener {
            includedDirectoryPicker.launch(null)
        }
        binding.clearIncludedDirectoriesButton.setOnClickListener {
            includedDirectories.clear()
            applyCurrentScanOptions()
            renderScanRuleLists()
        }
        binding.addSkippedDirectoryButton.setOnClickListener {
            skippedDirectoryPicker.launch(null)
        }
        binding.clearSkippedDirectoriesButton.setOnClickListener {
            skippedDirectories.clear()
            applyCurrentScanOptions()
            renderScanRuleLists()
        }
        binding.addExtensionButton.setOnClickListener {
            addExtensionsFromInput()
        }
        binding.customExtensionEditText.setOnEditorActionListener { _, actionId, _ ->
            if (actionId == EditorInfo.IME_ACTION_DONE) {
                addExtensionsFromInput()
                true
            } else {
                false
            }
        }
        binding.customExtensionsOnlyCheckbox.setOnCheckedChangeListener { _, checked ->
            if (updatingScanControls) return@setOnCheckedChangeListener
            if (checked && customExtensions.isEmpty()) {
                Toast.makeText(requireContext(), "请先添加要扫描的扩展名。", Toast.LENGTH_SHORT).show()
                updatingScanControls = true
                binding.customExtensionsOnlyCheckbox.isChecked = false
                updatingScanControls = false
                return@setOnCheckedChangeListener
            }
            customExtensionsOnly = checked
            applyCurrentScanOptions()
        }
        binding.clearExtensionsButton.setOnClickListener {
            customExtensions.clear()
            customExtensionsOnly = false
            bindScanControls(currentScanOptions())
            applyCurrentScanOptions()
        }
    }

    private fun bindState(state: StorageUiState) {
        val permissionText = if (state.hasStorageAccess) {
            "已授权，可以扫描外部存储。"
        } else {
            "未授权。Android 11 及以上需要打开“所有文件访问权限”。"
        }
        val scanText = if (state.report.totalFiles > 0) {
            "\n上次扫描：${state.report.scannedAt.formatDateTime()}，共 ${state.report.totalFiles} 个文件。"
        } else {
            "\n还没有完成扫描。"
        }
        binding.permissionStatus.text = permissionText + scanText
        val canEdit = !state.isScanning
        binding.scanButton.isEnabled = canEdit
        binding.scanButton.text = if (state.isScanning) "正在扫描..." else "按当前设置扫描"
        bindScanControls(state.scanOptions)
        binding.addIncludedDirectoryButton.isEnabled = canEdit
        binding.clearIncludedDirectoriesButton.isEnabled = canEdit && state.scanOptions.includedDirectories.isNotEmpty()
        binding.addSkippedDirectoryButton.isEnabled = canEdit
        binding.clearSkippedDirectoriesButton.isEnabled = canEdit && state.scanOptions.skippedDirectories.isNotEmpty()
        binding.addExtensionButton.isEnabled = canEdit
        binding.clearExtensionsButton.isEnabled = canEdit && state.scanOptions.customExtensions.isNotEmpty()
        binding.customExtensionsOnlyCheckbox.isEnabled = canEdit && state.scanOptions.customExtensions.isNotEmpty()
        binding.scanRootFilesCheckbox.isEnabled = canEdit && state.scanOptions.includedDirectories.isEmpty()
        binding.scanDuplicateFilesCheckbox.isEnabled = canEdit
        binding.scanImageQualityCheckbox.isEnabled = canEdit
        binding.scanHardLinksCheckbox.isEnabled = canEdit
    }

    private fun bindScanControls(options: ScanOptions) {
        updatingScanControls = true
        scanRootFiles = options.scanRootFiles
        customExtensionsOnly = options.customExtensionsOnly && options.customExtensions.isNotEmpty()
        scanDuplicateFiles = options.scanDuplicateFiles
        scanImageQuality = options.scanImageQuality
        scanHardLinks = options.scanHardLinks
        includedDirectories.clear()
        includedDirectories += options.includedDirectories
        skippedDirectories.clear()
        skippedDirectories += options.skippedDirectories
        customExtensions.clear()
        customExtensions += options.customExtensions
        binding.scanRootFilesCheckbox.isChecked = scanRootFiles
        binding.customExtensionsOnlyCheckbox.isChecked = customExtensionsOnly
        binding.scanDuplicateFilesCheckbox.isChecked = scanDuplicateFiles
        binding.scanImageQualityCheckbox.isChecked = scanImageQuality
        binding.scanHardLinksCheckbox.isChecked = scanHardLinks
        updatingScanControls = false
        renderScanRuleLists()
    }

    private fun currentScanOptions(): ScanOptions {
        return ScanOptions(
            scanRootFiles = scanRootFiles,
            includedDirectories = includedDirectories.toSet(),
            skippedDirectories = skippedDirectories.toSet(),
            customExtensions = customExtensions.toSet(),
            customExtensionsOnly = customExtensionsOnly && customExtensions.isNotEmpty(),
            scanDuplicateFiles = scanDuplicateFiles,
            scanImageQuality = scanImageQuality,
            scanHardLinks = scanHardLinks
        )
    }

    private fun applyCurrentScanOptions(validate: Boolean = false): Boolean {
        val options = currentScanOptions()
        if (validate && options.customExtensionsOnly && options.customExtensions.isEmpty()) {
            Toast.makeText(requireContext(), "请先添加要扫描的扩展名。", Toast.LENGTH_SHORT).show()
            return false
        }
        viewModel.updateScanOptions(options)
        binding.scanRulesSummary.text = scanRulesSummary(options)
        return true
    }

    private fun addDirectoryRule(uri: Uri?, target: MutableSet<String>) {
        uri ?: return
        runCatching {
            requireContext().contentResolver.takePersistableUriPermission(
                uri,
                Intent.FLAG_GRANT_READ_URI_PERMISSION
            )
        }
        val rule = treeUriToPath(uri) ?: fallbackDirectoryRule(uri)
        if (rule.isBlank()) {
            Toast.makeText(requireContext(), "无法识别这个目录。", Toast.LENGTH_SHORT).show()
            return
        }
        target += rule
        applyCurrentScanOptions()
        renderScanRuleLists()
    }

    private fun addExtensionsFromInput(showEmptyMessage: Boolean = true) {
        val values = parseExtensions(binding.customExtensionEditText.text?.toString().orEmpty())
        if (values.isEmpty()) {
            if (showEmptyMessage) {
                Toast.makeText(requireContext(), "请输入扩展名。", Toast.LENGTH_SHORT).show()
            }
            return
        }
        customExtensions += values
        customExtensionsOnly = true
        binding.customExtensionEditText.text?.clear()
        bindScanControls(currentScanOptions())
        applyCurrentScanOptions()
    }

    private fun parseExtensions(value: String): Set<String> {
        return value.split(',', '，', ';', '；', '\n', '\t', ' ')
            .map { it.trim().trimStart('.').lowercase(Locale.getDefault()) }
            .filter { it.isNotBlank() && it.all { char -> char.isLetterOrDigit() || char == '_' || char == '-' } }
            .toSet()
    }

    private fun renderScanRuleLists() {
        binding.scanRulesSummary.text = scanRulesSummary(currentScanOptions())
        renderRuleRows(
            container = binding.includedDirectoriesList,
            values = includedDirectories.toList(),
            emptyText = "未指定路径，将扫描整个存储",
            onRemove = { value ->
                includedDirectories.remove(value)
                applyCurrentScanOptions()
                renderScanRuleLists()
            }
        )
        renderRuleRows(
            container = binding.skippedDirectoriesList,
            values = skippedDirectories.toList(),
            emptyText = "未设置跳过路径",
            onRemove = { value ->
                skippedDirectories.remove(value)
                applyCurrentScanOptions()
                renderScanRuleLists()
            }
        )
        renderRuleRows(
            container = binding.customExtensionsList,
            values = customExtensions.map { ".$it" },
            emptyText = "未添加自定义扩展名",
            onRemove = { value ->
                customExtensions.remove(value.trimStart('.'))
                if (customExtensions.isEmpty()) {
                    customExtensionsOnly = false
                }
                bindScanControls(currentScanOptions())
                applyCurrentScanOptions()
            }
        )
    }

    private fun renderRuleRows(
        container: ViewGroup,
        values: List<String>,
        emptyText: String,
        onRemove: (String) -> Unit
    ) {
        container.removeAllViews()
        if (values.isEmpty()) {
            container.addView(TextView(requireContext()).apply {
                text = emptyText
                setTextColor(resources.getColor(R.color.text_tertiary, null))
                textSize = 12f
                setPadding(0, dp(4), 0, dp(2))
            })
            return
        }
        values.forEach { value ->
            container.addView(Chip(requireContext()).apply {
                text = value
                setTextColor(resources.getColor(R.color.text_secondary, null))
                textSize = 12f
                maxLines = 1
                ellipsize = android.text.TextUtils.TruncateAt.END
                isCheckable = false
                isCloseIconVisible = true
                setOnCloseIconClickListener { onRemove(value) }
            })
        }
    }

    private fun scanRulesSummary(options: ScanOptions): String {
        val scopeText = if (options.includedDirectories.isEmpty()) {
            if (options.scanRootFiles) "全盘扫描，包含根目录文件" else "全盘扫描，跳过根目录文件"
        } else {
            "仅扫描 ${options.includedDirectories.size} 个指定路径"
        }
        val skipText = if (options.skippedDirectories.isEmpty()) {
            "未设置跳过路径"
        } else {
            "跳过 ${options.skippedDirectories.size} 个路径"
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
        return "$scopeText；$skipText；$extensionText；$duplicateText；$imageQualityText；$hardLinkText。"
    }

    private fun treeUriToPath(uri: Uri): String? {
        val documentId = runCatching { DocumentsContract.getTreeDocumentId(uri) }.getOrNull() ?: return null
        val decoded = URLDecoder.decode(documentId, Charsets.UTF_8.name())
        val parts = decoded.split(':', limit = 2)
        val volume = parts.getOrNull(0).orEmpty()
        val relative = parts.getOrNull(1).orEmpty().trim('/')
        val root = when (volume.lowercase(Locale.getDefault())) {
            "primary" -> Environment.getExternalStorageDirectory().absolutePath
            "home" -> File(Environment.getExternalStorageDirectory(), "Documents").absolutePath
            else -> "/storage/$volume"
        }
        return if (relative.isBlank()) root else "$root/$relative"
    }

    private fun fallbackDirectoryRule(uri: Uri): String {
        val path = URLDecoder.decode(uri.toString(), Charsets.UTF_8.name())
        return path.substringAfterLast(':', path)
            .substringAfterLast('/', path)
            .trim('/')
    }

    private fun dp(value: Int): Int {
        return (value * resources.displayMetrics.density).toInt()
    }
}
