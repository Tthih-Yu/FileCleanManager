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
import com.example.clean.databinding.ItemFileGridBinding

class FileGridAdapter(
    private val onOpen: (ScannedFile) -> Unit,
    private val onToggleSelection: (ScannedFile) -> Unit
) : RecyclerView.Adapter<FileGridAdapter.ViewHolder>() {

    private var items: List<ScannedFile> = emptyList()
    private var selectedPaths: Set<String> = emptySet()
    private var selectionMode = false

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): ViewHolder {
        val binding = ItemFileGridBinding.inflate(LayoutInflater.from(parent.context), parent, false)
        return ViewHolder(
            binding,
            onOpen,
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
        private val binding: ItemFileGridBinding,
        private val onOpen: (ScannedFile) -> Unit,
        private val onToggleSelection: (ScannedFile) -> Unit,
        private val selectedPathsProvider: () -> Set<String>,
        private val selectionModeProvider: () -> Boolean
    ) : RecyclerView.ViewHolder(binding.root) {

        fun bind(item: ScannedFile) {
            val selectedPaths = selectedPathsProvider()
            val hasSelection = selectionModeProvider() || selectedPaths.isNotEmpty()
            val isSelected = item.path in selectedPaths

            bindIcon(item)
            binding.gridTitle.text = item.name
            binding.gridMeta.text = item.sizeBytes.formatBytes()
            binding.gridCheckbox.isVisible = hasSelection
            binding.gridCheckbox.isChecked = isSelected
            binding.gridCheckbox.setOnClickListener { onToggleSelection(item) }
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
                binding.gridIcon.clearColorFilter()
                binding.gridIcon.imageTintList = null
                binding.gridIcon.setPadding(0, 0, 0, 0)
                binding.gridIcon.scaleType = ImageView.ScaleType.CENTER_CROP
                binding.gridIcon.setBackgroundResource(R.drawable.bg_thumbnail)
                ImageThumbnailLoader.load(
                    imageView = binding.gridIcon,
                    path = item.path,
                    maxWidth = 240,
                    maxHeight = 240,
                    placeholderRes = item.category.iconRes
                )
                return
            }

            binding.gridIcon.setTag(R.id.thumbnail_request_tag, null)
            val padding = (24 * binding.root.resources.displayMetrics.density).toInt()
            binding.gridIcon.setBackgroundResource(R.drawable.bg_icon_soft)
            binding.gridIcon.setPadding(padding, padding, padding, padding)
            binding.gridIcon.scaleType = ImageView.ScaleType.CENTER_INSIDE
            binding.gridIcon.setImageResource(item.category.iconRes)
            binding.gridIcon.imageTintList = ColorStateList.valueOf(
                ContextCompat.getColor(binding.root.context, R.color.brand_primary)
            )
        }
    }
}
