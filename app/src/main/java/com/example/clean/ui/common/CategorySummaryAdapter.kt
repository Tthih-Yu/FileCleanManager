package com.example.clean.ui.common

import android.view.LayoutInflater
import android.view.ViewGroup
import androidx.recyclerview.widget.DiffUtil
import androidx.recyclerview.widget.ListAdapter
import androidx.recyclerview.widget.RecyclerView
import com.example.clean.data.CategorySummary
import com.example.clean.data.formatBytes
import com.example.clean.databinding.ItemCategorySummaryBinding

class CategorySummaryAdapter(
    private val onCategoryClick: (CategorySummary) -> Unit
) : ListAdapter<CategorySummary, CategorySummaryAdapter.ViewHolder>(DiffCallback) {

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): ViewHolder {
        val binding = ItemCategorySummaryBinding.inflate(LayoutInflater.from(parent.context), parent, false)
        return ViewHolder(binding, onCategoryClick)
    }

    override fun onBindViewHolder(holder: ViewHolder, position: Int) {
        holder.bind(getItem(position))
    }

    class ViewHolder(
        private val binding: ItemCategorySummaryBinding,
        private val onCategoryClick: (CategorySummary) -> Unit
    ) : RecyclerView.ViewHolder(binding.root) {

        fun bind(item: CategorySummary) {
            binding.categoryIcon.setImageResource(item.category.iconRes)
            binding.categoryTitle.text = item.category.title
            binding.categorySubtitle.text = "${item.category.group.title}  |  ${item.fileCount} 个文件"
            binding.categorySize.text = item.sizeBytes.formatBytes()
            binding.root.setOnClickListener { onCategoryClick(item) }
            binding.root.alpha = if (item.fileCount == 0) 0.62f else 1f
        }
    }

    private object DiffCallback : DiffUtil.ItemCallback<CategorySummary>() {
        override fun areItemsTheSame(oldItem: CategorySummary, newItem: CategorySummary): Boolean {
            return oldItem.category == newItem.category
        }

        override fun areContentsTheSame(oldItem: CategorySummary, newItem: CategorySummary): Boolean {
            return oldItem == newItem
        }
    }
}
