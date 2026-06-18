package com.example.clean.ui.common

import android.view.LayoutInflater
import android.view.ViewGroup
import androidx.recyclerview.widget.DiffUtil
import androidx.recyclerview.widget.ListAdapter
import androidx.recyclerview.widget.RecyclerView
import com.example.clean.data.CleanupSuggestion
import com.example.clean.data.CleanupType
import com.example.clean.data.formatBytes
import com.example.clean.databinding.ItemCleanupSuggestionBinding

class CleanupSuggestionAdapter(
    private val onReview: (CleanupSuggestion) -> Unit,
    private val onDelete: (CleanupSuggestion) -> Unit
) : ListAdapter<CleanupSuggestion, CleanupSuggestionAdapter.ViewHolder>(DiffCallback) {

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): ViewHolder {
        val binding = ItemCleanupSuggestionBinding.inflate(LayoutInflater.from(parent.context), parent, false)
        return ViewHolder(binding, onReview, onDelete)
    }

    override fun onBindViewHolder(holder: ViewHolder, position: Int) {
        holder.bind(getItem(position))
    }

    class ViewHolder(
        private val binding: ItemCleanupSuggestionBinding,
        private val onReview: (CleanupSuggestion) -> Unit,
        private val onDelete: (CleanupSuggestion) -> Unit
    ) : RecyclerView.ViewHolder(binding.root) {

        fun bind(item: CleanupSuggestion) {
            binding.suggestionTitle.text = item.title
            binding.suggestionDescription.text = item.description
            binding.suggestionCount.text = "${item.fileCount} 个文件"
            binding.suggestionSize.text = item.sizeBytes.formatBytes()
            binding.reviewButton.text = if (item.type == CleanupType.RECYCLE_BIN) "打开" else "查看文件"
            binding.deleteSuggestionButton.text = when {
                item.type == CleanupType.RECYCLE_BIN -> "清空"
                item.actionFiles.isEmpty() -> "仅查看"
                else -> "移入回收站"
            }
            binding.reviewButton.setOnClickListener { onReview(item) }
            binding.deleteSuggestionButton.setOnClickListener { onDelete(item) }
        }
    }

    private object DiffCallback : DiffUtil.ItemCallback<CleanupSuggestion>() {
        override fun areItemsTheSame(oldItem: CleanupSuggestion, newItem: CleanupSuggestion): Boolean {
            return oldItem.type == newItem.type
        }

        override fun areContentsTheSame(oldItem: CleanupSuggestion, newItem: CleanupSuggestion): Boolean {
            return oldItem == newItem
        }
    }
}
