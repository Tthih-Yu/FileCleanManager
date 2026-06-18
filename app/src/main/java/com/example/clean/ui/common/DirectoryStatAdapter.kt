package com.example.clean.ui.common

import android.view.LayoutInflater
import android.view.ViewGroup
import androidx.recyclerview.widget.DiffUtil
import androidx.recyclerview.widget.ListAdapter
import androidx.recyclerview.widget.RecyclerView
import com.example.clean.data.DirectoryStat
import com.example.clean.data.formatBytes
import com.example.clean.databinding.ItemDirectoryStatBinding
import java.io.File
import kotlin.math.max

class DirectoryStatAdapter : ListAdapter<DirectoryStat, DirectoryStatAdapter.ViewHolder>(DiffCallback) {

    private var maxBytes: Long = 1L

    override fun submitList(list: List<DirectoryStat>?) {
        maxBytes = max(1L, list?.maxOfOrNull { it.sizeBytes } ?: 1L)
        super.submitList(list)
    }

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): ViewHolder {
        val binding = ItemDirectoryStatBinding.inflate(LayoutInflater.from(parent.context), parent, false)
        return ViewHolder(binding) { maxBytes }
    }

    override fun onBindViewHolder(holder: ViewHolder, position: Int) {
        holder.bind(getItem(position))
    }

    class ViewHolder(
        private val binding: ItemDirectoryStatBinding,
        private val maxBytesProvider: () -> Long
    ) : RecyclerView.ViewHolder(binding.root) {

        fun bind(item: DirectoryStat) {
            val name = File(item.path).name.ifBlank { item.path }
            binding.directoryTitle.text = if (item.isSensitive) "$name · 高风险" else name
            binding.directoryPath.text = item.path
            binding.directoryMeta.text = "${item.fileCount} 个文件  |  ${item.sizeBytes.formatBytes()}"
            binding.directoryProgress.max = 1000
            binding.directoryProgress.progress = ((item.sizeBytes.toDouble() / maxBytesProvider()) * 1000).toInt()
        }
    }

    private object DiffCallback : DiffUtil.ItemCallback<DirectoryStat>() {
        override fun areItemsTheSame(oldItem: DirectoryStat, newItem: DirectoryStat): Boolean {
            return oldItem.path == newItem.path
        }

        override fun areContentsTheSame(oldItem: DirectoryStat, newItem: DirectoryStat): Boolean {
            return oldItem == newItem
        }
    }
}
