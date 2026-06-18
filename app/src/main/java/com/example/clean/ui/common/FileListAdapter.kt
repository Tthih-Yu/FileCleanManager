package com.example.clean.ui.common

import android.content.res.ColorStateList
import android.view.LayoutInflater
import android.view.ViewGroup
import android.widget.ImageView
import androidx.core.content.ContextCompat
import androidx.core.view.isVisible
import androidx.recyclerview.widget.RecyclerView
import com.example.clean.R
import com.example.clean.data.FileCategory
import com.example.clean.data.ScannedFile
import com.example.clean.data.formatBytes
import com.example.clean.data.formatDateTime
import com.example.clean.databinding.ItemFileBinding

class FileListAdapter(
    private val onOpen: (ScannedFile) -> Unit,
    private val onShare: (ScannedFile) -> Unit,
    private val onDelete: (ScannedFile) -> Unit,
    private val onToggleSelection: (ScannedFile) -> Unit = {}
) : RecyclerView.Adapter<FileListAdapter.ViewHolder>() {

    private var items: List<ScannedFile> = emptyList()
    private var selectedPaths: Set<String> = emptySet()
    private var selectionMode = false

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): ViewHolder {
        val binding = ItemFileBinding.inflate(LayoutInflater.from(parent.context), parent, false)
        return ViewHolder(
            binding,
            onOpen,
            onShare,
            onDelete,
            onToggleSelection,
            selectedPathsProvider = { selectedPaths },
            selectionModeProvider = { selectionMode }
        )
    }

    override fun getItemCount(): Int = items.size

    override fun onBindViewHolder(holder: ViewHolder, position: Int) {
        holder.bind(items[position])
    }

    fun submitList(files: List<ScannedFile>) {
        items = files
        notifyDataSetChanged()
    }

    fun updateSelection(paths: Set<String>, selectionMode: Boolean = paths.isNotEmpty()) {
        if (selectedPaths == paths && this.selectionMode == selectionMode) return
        selectedPaths = paths.toSet()
        this.selectionMode = selectionMode
        notifyDataSetChanged()
    }

    class ViewHolder(
        private val binding: ItemFileBinding,
        private val onOpen: (ScannedFile) -> Unit,
        private val onShare: (ScannedFile) -> Unit,
        private val onDelete: (ScannedFile) -> Unit,
        private val onToggleSelection: (ScannedFile) -> Unit,
        private val selectedPathsProvider: () -> Set<String>,
        private val selectionModeProvider: () -> Boolean
    ) : RecyclerView.ViewHolder(binding.root) {

        fun bind(item: ScannedFile) {
            val selectedPaths = selectedPathsProvider()
            val hasSelection = selectionModeProvider() || selectedPaths.isNotEmpty()
            val isSelected = item.path in selectedPaths
            bindIcon(item)
            binding.fileTitle.text = item.name
            binding.fileMeta.text = "${item.category.title}  |  ${item.sizeBytes.formatBytes()}  |  ${item.modifiedAt.formatDateTime()}"
            binding.filePath.text = item.path
            binding.selectionCheckbox.isVisible = hasSelection
            binding.selectionCheckbox.isChecked = isSelected
            binding.openButton.isVisible = !hasSelection
            binding.shareButton.isVisible = !hasSelection
            binding.deleteButton.isVisible = !hasSelection
            binding.openButton.setOnClickListener { onOpen(item) }
            binding.shareButton.setOnClickListener { onShare(item) }
            binding.deleteButton.setOnClickListener { onDelete(item) }
            binding.selectionCheckbox.setOnClickListener { onToggleSelection(item) }
            binding.root.setOnClickListener {
                if (hasSelection) onToggleSelection(item) else onOpen(item)
            }
            binding.root.setOnLongClickListener {
                onToggleSelection(item)
                true
            }
        }

        private fun bindIcon(item: ScannedFile) {
            if (item.category == FileCategory.IMAGE || item.category == FileCategory.SCREENSHOT) {
                binding.fileIcon.clearColorFilter()
                binding.fileIcon.imageTintList = null
                binding.fileIcon.setPadding(0, 0, 0, 0)
                binding.fileIcon.scaleType = ImageView.ScaleType.CENTER_CROP
                binding.fileIcon.setBackgroundResource(R.drawable.bg_thumbnail)
                ImageThumbnailLoader.load(
                    imageView = binding.fileIcon,
                    path = item.path,
                    maxWidth = 128,
                    maxHeight = 128,
                    placeholderRes = item.category.iconRes
                )
                return
            }

            binding.fileIcon.setTag(R.id.thumbnail_request_tag, null)
            binding.fileIcon.setBackgroundResource(R.drawable.bg_icon_soft)
            val padding = (9 * binding.root.resources.displayMetrics.density).toInt()
            binding.fileIcon.setPadding(padding, padding, padding, padding)
            binding.fileIcon.scaleType = ImageView.ScaleType.CENTER_INSIDE
            binding.fileIcon.setImageResource(item.category.iconRes)
            binding.fileIcon.imageTintList = ColorStateList.valueOf(
                ContextCompat.getColor(binding.root.context, R.color.brand_primary)
            )
        }
    }
}
