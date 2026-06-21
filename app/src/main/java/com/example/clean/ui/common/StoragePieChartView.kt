package com.example.clean.ui.common

import android.animation.Animator
import android.animation.AnimatorListenerAdapter
import android.animation.ValueAnimator
import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.RectF
import android.text.TextPaint
import android.text.TextUtils
import android.util.AttributeSet
import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.View
import android.view.animation.PathInterpolator
import androidx.core.content.ContextCompat
import com.example.clean.R
import com.example.clean.data.formatBytes
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.min
import kotlin.math.sin

class StoragePieChartView @JvmOverloads constructor(
    context: Context,
    attrs: AttributeSet? = null,
    defStyleAttr: Int = 0
) : View(context, attrs, defStyleAttr) {

    data class Node(
        val key: String,
        val label: String,
        val sizeBytes: Long,
        val fileCount: Int,
        val color: Int,
        val children: List<Node> = emptyList()
    )

    private val chartBounds = RectF()
    private val arcPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.STROKE
        strokeCap = Paint.Cap.ROUND
    }
    private val trackPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.STROKE
        strokeCap = Paint.Cap.ROUND
        color = ContextCompat.getColor(context, R.color.card_stroke)
    }
    private val backPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.STROKE
        strokeCap = Paint.Cap.ROUND
        strokeJoin = Paint.Join.ROUND
        color = ContextCompat.getColor(context, R.color.text_secondary)
        strokeWidth = dp(2f)
    }
    private val leaderPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.STROKE
        strokeCap = Paint.Cap.ROUND
        strokeWidth = dp(1.2f)
    }
    private val dotPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.FILL
    }
    private val centerTitlePaint = TextPaint(Paint.ANTI_ALIAS_FLAG).apply {
        color = ContextCompat.getColor(context, R.color.text_primary)
        textAlign = Paint.Align.CENTER
        textSize = sp(15f)
        isFakeBoldText = true
    }
    private val centerMetaPaint = TextPaint(Paint.ANTI_ALIAS_FLAG).apply {
        color = ContextCompat.getColor(context, R.color.text_secondary)
        textAlign = Paint.Align.CENTER
        textSize = sp(12f)
    }
    private val calloutTitlePaint = TextPaint(Paint.ANTI_ALIAS_FLAG).apply {
        color = ContextCompat.getColor(context, R.color.text_primary)
        textSize = sp(11f)
        isFakeBoldText = true
    }
    private val calloutMetaPaint = TextPaint(Paint.ANTI_ALIAS_FLAG).apply {
        color = ContextCompat.getColor(context, R.color.text_secondary)
        textSize = sp(10f)
    }

    private val motionInterpolator = PathInterpolator(0.2f, 0f, 0f, 1f)

    private var rootNode: Node? = null
    private var nodeStack: List<Node> = emptyList()
    private var pathKeys: List<String> = emptyList()
    private var activeSlices: List<Node> = emptyList()
    private var outgoingSlices: List<Node> = emptyList()
    private var displaySignature: String = ""

    private var selectedIndex = -1
    private var pressedIndex = -1
    private var centerPressed = false
    private var transitionProgress = 1f
    private var selectionProgress = 1f
    private var transitionDirection = 1
    private var transitionAnimator: ValueAnimator? = null
    private var selectionAnimator: ValueAnimator? = null

    private var centerX = 0f
    private var centerY = 0f
    private var centerlineRadius = 0f
    private var strokeWidth = 0f
    private var innerRadius = 0f
    private var outerRadius = 0f

    init {
        isClickable = true
        isFocusable = true
        contentDescription = "目录空间分布"
    }

    fun submitRoot(nextRoot: Node?) {
        val normalizedRoot = nextRoot?.takeIf { it.sizeBytes > 0L && it.children.isNotEmpty() }
        if (normalizedRoot == null) {
            rootNode = null
            nodeStack = emptyList()
            pathKeys = emptyList()
            activeSlices = emptyList()
            outgoingSlices = emptyList()
            displaySignature = ""
            selectedIndex = -1
            invalidate()
            return
        }

        val previousSlices = activeSlices
        rootNode = normalizedRoot
        val resolvedStack = resolveStack(normalizedRoot, pathKeys)
        nodeStack = resolvedStack
        pathKeys = resolvedStack.map { it.key }
        val nextSlices = visibleSlices(resolvedStack.last())
        val nextSignature = signatureFor(resolvedStack.last(), nextSlices)
        if (nextSignature == displaySignature) {
            updateContentDescription()
            invalidate()
            return
        }

        selectedIndex = selectedIndex.takeIf { it in nextSlices.indices } ?: -1
        startTransition(previousSlices, nextSlices, if (previousSlices.isEmpty()) 1 else transitionDirection)
        displaySignature = nextSignature
        updateContentDescription()
    }

    override fun onMeasure(widthMeasureSpec: Int, heightMeasureSpec: Int) {
        val desired = dp(292f).toInt()
        val measuredWidth = resolveSize(desired, widthMeasureSpec)
        val measuredHeight = resolveSize(desired, heightMeasureSpec)
        setMeasuredDimension(measuredWidth, measuredHeight)
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        if (!updateGeometry()) return

        drawTrack(canvas)
        val currentNode = nodeStack.lastOrNull()
        if (currentNode == null || activeSlices.isEmpty()) {
            drawCenteredText(canvas, "暂无数据", "完成扫描后显示", 1f, showBack = false)
            return
        }

        if (transitionProgress < 1f && outgoingSlices.isNotEmpty()) {
            val outgoingAlpha = 1f - transitionProgress
            val outgoingScale = lerp(1f, if (transitionDirection > 0) 1.06f else 0.94f, transitionProgress)
            val outgoingRotation = lerp(0f, -14f * transitionDirection, transitionProgress)
            drawSegments(canvas, outgoingSlices, outgoingAlpha, outgoingScale, outgoingRotation, false)
        }

        val incomingScale = if (transitionProgress < 1f) {
            lerp(if (transitionDirection > 0) 0.92f else 1.06f, 1f, transitionProgress)
        } else {
            1f
        }
        val incomingRotation = if (transitionProgress < 1f) {
            lerp(14f * transitionDirection, 0f, transitionProgress)
        } else {
            0f
        }
        drawSegments(canvas, activeSlices, transitionProgress, incomingScale, incomingRotation, true)
        drawCallouts(canvas, activeSlices, transitionProgress, incomingScale, incomingRotation)

        val focusNode = activeSlices.getOrNull(selectedIndex) ?: currentNode
        val meta = "${focusNode.sizeBytes.formatBytes()} · ${focusNode.fileCount} 个文件"
        drawCenteredText(
            canvas = canvas,
            title = focusNode.label,
            meta = meta,
            alpha = (0.42f + 0.58f * transitionProgress).coerceIn(0f, 1f),
            showBack = nodeStack.size > 1
        )
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        if (rootNode == null || activeSlices.isEmpty()) return super.onTouchEvent(event)
        updateGeometry()
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                centerPressed = canNavigateUp() && isCenterHit(event.x, event.y)
                pressedIndex = if (centerPressed) -1 else sliceIndexAt(event.x, event.y)
                if (centerPressed || pressedIndex >= 0) {
                    parent?.requestDisallowInterceptTouchEvent(true)
                    invalidate()
                    return true
                }
            }

            MotionEvent.ACTION_MOVE -> {
                val nextCenterPressed = canNavigateUp() && isCenterHit(event.x, event.y)
                val nextPressedIndex = if (nextCenterPressed) -1 else sliceIndexAt(event.x, event.y)
                if (nextCenterPressed != centerPressed || nextPressedIndex != pressedIndex) {
                    centerPressed = nextCenterPressed
                    pressedIndex = nextPressedIndex
                    invalidate()
                }
                return true
            }

            MotionEvent.ACTION_UP -> {
                val handled = when {
                    centerPressed && isCenterHit(event.x, event.y) -> {
                        navigateUp()
                        true
                    }

                    else -> {
                        val index = sliceIndexAt(event.x, event.y)
                        if (index >= 0) {
                            activateSlice(index)
                            true
                        } else {
                            false
                        }
                    }
                }
                clearPressState()
                parent?.requestDisallowInterceptTouchEvent(false)
                if (handled) {
                    performClick()
                    return true
                }
            }

            MotionEvent.ACTION_CANCEL -> {
                clearPressState()
                parent?.requestDisallowInterceptTouchEvent(false)
                return true
            }
        }
        return super.onTouchEvent(event)
    }

    override fun performClick(): Boolean {
        super.performClick()
        return true
    }

    override fun onDetachedFromWindow() {
        transitionAnimator?.cancel()
        selectionAnimator?.cancel()
        transitionAnimator = null
        selectionAnimator = null
        super.onDetachedFromWindow()
    }

    private fun drawTrack(canvas: Canvas) {
        trackPaint.strokeWidth = strokeWidth
        trackPaint.alpha = 110
        canvas.drawArc(chartBounds, -90f, 360f, false, trackPaint)
        trackPaint.alpha = 255
    }

    private fun drawSegments(
        canvas: Canvas,
        nodes: List<Node>,
        alpha: Float,
        scale: Float,
        rotation: Float,
        interactive: Boolean
    ) {
        if (nodes.isEmpty() || alpha <= 0f) return
        val save = canvas.save()
        canvas.rotate(rotation, centerX, centerY)
        canvas.scale(scale, scale, centerX, centerY)

        val totalBytes = nodes.sumOf { it.sizeBytes }.coerceAtLeast(1L).toFloat()
        var startAngle = -90f
        nodes.forEachIndexed { index, node ->
            val sweep = node.sizeBytes.toFloat() / totalBytes * 360f
            if (sweep <= 0f) return@forEachIndexed
            val selected = interactive && index == selectedIndex
            val pressed = interactive && index == pressedIndex
            val lift = when {
                selected -> selectionProgress
                pressed -> 0.55f
                else -> 0f
            }
            val gap = if (nodes.size == 1) 0f else if (sweep > 8f) 1.8f else 0.7f
            val midAngle = startAngle + sweep / 2f
            val offset = dp(7f) * lift
            val dx = cos(Math.toRadians(midAngle.toDouble())).toFloat() * offset
            val dy = sin(Math.toRadians(midAngle.toDouble())).toFloat() * offset
            val segmentBounds = RectF(chartBounds)
            segmentBounds.offset(dx, dy)

            arcPaint.color = node.color
            arcPaint.alpha = (255f * alpha.coerceIn(0f, 1f)).toInt().coerceIn(0, 255)
            arcPaint.strokeWidth = strokeWidth + dp(7f) * lift
            canvas.drawArc(
                segmentBounds,
                startAngle + gap / 2f,
                (sweep - gap).coerceAtLeast(if (nodes.size == 1) 360f else 0.5f),
                false,
                arcPaint
            )
            startAngle += sweep
        }
        arcPaint.alpha = 255
        canvas.restoreToCount(save)
    }

    private fun drawCallouts(
        canvas: Canvas,
        nodes: List<Node>,
        alpha: Float,
        scale: Float,
        rotation: Float
    ) {
        if (nodes.isEmpty() || alpha <= 0f) return
        val totalBytes = nodes.sumOf { it.sizeBytes }.coerceAtLeast(1L).toFloat()
        val labels = buildCalloutLabels(nodes, totalBytes, scale, rotation)
        spreadLabels(labels.filter { it.rightSide })
        spreadLabels(labels.filterNot { it.rightSide })

        val maxLabelWidth = labelWidthLimit()
        labels.forEach { label ->
            val selected = label.index == selectedIndex
            val dimmedBySelection = selectedIndex >= 0 && !selected
            val localAlpha = alpha * when {
                selected -> 1f
                dimmedBySelection -> 0.42f
                else -> 0.82f
            }
            val intAlpha = (255f * localAlpha).toInt().coerceIn(0, 255)
            val metaAlpha = (190f * localAlpha).toInt().coerceIn(0, 190)
            val textX = label.textX
            val lineEndX = textX + if (label.rightSide) -dp(5f) else dp(5f)

            leaderPaint.color = label.color
            leaderPaint.alpha = intAlpha
            dotPaint.color = label.color
            dotPaint.alpha = intAlpha
            canvas.drawLine(label.startX, label.startY, label.kneeX, label.labelY, leaderPaint)
            canvas.drawLine(label.kneeX, label.labelY, lineEndX, label.labelY, leaderPaint)
            canvas.drawCircle(label.startX, label.startY, dp(if (selected) 2.4f else 1.8f), dotPaint)

            calloutTitlePaint.textAlign = if (label.rightSide) Paint.Align.LEFT else Paint.Align.RIGHT
            calloutMetaPaint.textAlign = calloutTitlePaint.textAlign
            calloutTitlePaint.alpha = intAlpha
            calloutMetaPaint.alpha = metaAlpha
            val title = TextUtils.ellipsize(
                label.node.label,
                calloutTitlePaint,
                maxLabelWidth,
                TextUtils.TruncateAt.END
            ).toString()
            canvas.drawText(title, textX, label.labelY - dp(2f), calloutTitlePaint)
            canvas.drawText(label.meta, textX, label.labelY + dp(12f), calloutMetaPaint)
        }
        leaderPaint.alpha = 255
        dotPaint.alpha = 255
        calloutTitlePaint.alpha = 255
        calloutMetaPaint.alpha = 255
    }

    private fun buildCalloutLabels(
        nodes: List<Node>,
        totalBytes: Float,
        scale: Float,
        rotation: Float
    ): MutableList<CalloutLabel> {
        val labels = mutableListOf<CalloutLabel>()
        var startAngle = -90f
        nodes.forEachIndexed { index, node ->
            val sweep = node.sizeBytes.toFloat() / totalBytes * 360f
            val percent = node.sizeBytes.toFloat() / totalBytes.coerceAtLeast(1f) * 100f
            if (percent < 0.7f && index != selectedIndex && nodes.size > 4) {
                startAngle += sweep
                return@forEachIndexed
            }
            val midAngle = startAngle + sweep / 2f + rotation
            val radians = Math.toRadians(midAngle.toDouble())
            val cosValue = cos(radians).toFloat()
            val sinValue = sin(radians).toFloat()
            val rightSide = cosValue >= 0f
            val startRadius = centerlineRadius * scale + strokeWidth * 0.5f + dp(3f)
            val kneeRadius = centerlineRadius * scale + strokeWidth * 0.86f + dp(8f)
            val startX = centerX + cosValue * startRadius
            val startY = centerY + sinValue * startRadius
            val kneeX = centerX + cosValue * kneeRadius
            val rawY = centerY + sinValue * kneeRadius
            val textX = if (rightSide) {
                width - paddingRight - dp(9f) - labelWidthLimit()
            } else {
                paddingLeft + dp(9f) + labelWidthLimit()
            }
            labels += CalloutLabel(
                index = index,
                node = node,
                rightSide = rightSide,
                startX = startX,
                startY = startY,
                kneeX = kneeX,
                rawY = rawY,
                labelY = rawY,
                textX = textX,
                color = node.color,
                meta = "${percentText(node.sizeBytes, totalBytes)} · ${node.sizeBytes.formatBytes()}"
            )
            startAngle += sweep
        }
        return labels
    }

    private fun spreadLabels(labels: List<CalloutLabel>) {
        if (labels.isEmpty()) return
        val sorted = labels.sortedBy { it.rawY }
        val minY = paddingTop + dp(22f)
        val maxY = height - paddingBottom - dp(22f)
        val gap = dp(29f)
        sorted.forEachIndexed { index, label ->
            val previousY = sorted.getOrNull(index - 1)?.labelY
            label.labelY = if (previousY == null) {
                label.rawY.coerceIn(minY, maxY)
            } else {
                label.rawY.coerceAtLeast(previousY + gap).coerceAtMost(maxY)
            }
        }
        val overflow = sorted.last().labelY - maxY
        if (overflow > 0f) {
            sorted.asReversed().forEachIndexed { index, label ->
                val nextY = sorted.asReversed().getOrNull(index - 1)?.labelY
                label.labelY = if (nextY == null) {
                    (label.labelY - overflow).coerceAtLeast(minY)
                } else {
                    (nextY - gap).coerceAtLeast(minY)
                }
            }
        }
    }

    private fun drawCenteredText(
        canvas: Canvas,
        title: String,
        meta: String,
        alpha: Float,
        showBack: Boolean
    ) {
        val maxTextWidth = (innerRadius * 1.55f).coerceAtLeast(dp(92f))
        val titleText = TextUtils.ellipsize(title, centerTitlePaint, maxTextWidth, TextUtils.TruncateAt.END).toString()
        val titleAlpha = (255f * alpha).toInt().coerceIn(0, 255)
        val metaAlpha = (205f * alpha).toInt().coerceIn(0, 205)
        centerTitlePaint.alpha = titleAlpha
        centerMetaPaint.alpha = metaAlpha
        backPaint.alpha = if (centerPressed) 255 else metaAlpha

        if (showBack) {
            val y = centerY - dp(32f)
            canvas.drawLine(centerX + dp(5f), y - dp(5f), centerX - dp(2f), y, backPaint)
            canvas.drawLine(centerX - dp(2f), y, centerX + dp(5f), y + dp(5f), backPaint)
        }
        canvas.drawText(titleText, centerX, centerY - dp(4f), centerTitlePaint)
        canvas.drawText(meta, centerX, centerY + dp(18f), centerMetaPaint)
        centerTitlePaint.alpha = 255
        centerMetaPaint.alpha = 255
        backPaint.alpha = 255
    }

    private fun activateSlice(index: Int) {
        val node = activeSlices.getOrNull(index) ?: return
        performHapticFeedback(HapticFeedbackConstants.CONTEXT_CLICK)
        if (node.children.isNotEmpty()) {
            transitionDirection = 1
            pathKeys = pathKeys + node.key
            nodeStack = nodeStack + node
            selectedIndex = -1
            val nextSlices = visibleSlices(node)
            displaySignature = signatureFor(node, nextSlices)
            startTransition(activeSlices, nextSlices, 1)
            updateContentDescription()
        } else {
            selectedIndex = index
            animateSelection()
            updateContentDescription()
        }
    }

    private fun navigateUp() {
        if (!canNavigateUp()) return
        performHapticFeedback(HapticFeedbackConstants.CONTEXT_CLICK)
        val previousSlices = activeSlices
        nodeStack = nodeStack.dropLast(1)
        pathKeys = pathKeys.dropLast(1)
        selectedIndex = -1
        transitionDirection = -1
        val node = nodeStack.last()
        val nextSlices = visibleSlices(node)
        displaySignature = signatureFor(node, nextSlices)
        startTransition(previousSlices, nextSlices, -1)
        updateContentDescription()
    }

    private fun animateSelection() {
        selectionAnimator?.cancel()
        selectionProgress = 0f
        selectionAnimator = ValueAnimator.ofFloat(0f, 1f).apply {
            duration = 260L
            interpolator = motionInterpolator
            addUpdateListener {
                selectionProgress = it.animatedValue as Float
                postInvalidateOnAnimation()
            }
            start()
        }
    }

    private fun startTransition(previousSlices: List<Node>, nextSlices: List<Node>, direction: Int) {
        transitionAnimator?.cancel()
        outgoingSlices = previousSlices
        activeSlices = nextSlices
        transitionDirection = if (direction < 0) -1 else 1
        transitionProgress = 0f
        selectionProgress = 1f
        transitionAnimator = ValueAnimator.ofFloat(0f, 1f).apply {
            duration = if (previousSlices.isEmpty()) 560L else 460L
            interpolator = motionInterpolator
            addUpdateListener {
                transitionProgress = it.animatedValue as Float
                postInvalidateOnAnimation()
            }
            addListener(object : AnimatorListenerAdapter() {
                override fun onAnimationEnd(animation: Animator) {
                    transitionProgress = 1f
                    outgoingSlices = emptyList()
                    postInvalidateOnAnimation()
                }
            })
            start()
        }
    }

    private fun visibleSlices(node: Node): List<Node> {
        val sorted = node.children
            .filter { it.sizeBytes > 0L }
            .sortedByDescending { it.sizeBytes }
        if (sorted.size <= MAX_VISIBLE_SLICES) return sorted

        val visible = sorted.take(MAX_VISIBLE_SLICES - 1)
        val collapsed = sorted.drop(MAX_VISIBLE_SLICES - 1)
        val other = Node(
            key = "${node.key}/__other",
            label = "其他",
            sizeBytes = collapsed.sumOf { it.sizeBytes },
            fileCount = collapsed.sumOf { it.fileCount },
            color = ContextCompat.getColor(context, R.color.text_tertiary),
            children = collapsed
        )
        return visible + other
    }

    private fun resolveStack(root: Node, keys: List<String>): List<Node> {
        if (keys.isEmpty() || keys.first() != root.key) return listOf(root)
        val resolved = mutableListOf(root)
        var current = root
        keys.drop(1).forEach { key ->
            val next = current.children.firstOrNull { it.key == key } ?: return resolved
            resolved += next
            current = next
        }
        return resolved
    }

    private fun signatureFor(node: Node, slices: List<Node>): String {
        return buildString {
            append(node.key)
            append(':')
            append(node.sizeBytes)
            slices.forEach {
                append('|')
                append(it.key)
                append(':')
                append(it.sizeBytes)
                append(':')
                append(it.fileCount)
                append(':')
                append(it.children.size)
            }
        }
    }

    private fun sliceIndexAt(x: Float, y: Float): Int {
        if (activeSlices.isEmpty()) return -1
        val dx = x - centerX
        val dy = y - centerY
        val distanceSquared = dx * dx + dy * dy
        if (distanceSquared < innerRadius * innerRadius || distanceSquared > outerRadius * outerRadius) return -1

        val touchAngle = ((Math.toDegrees(atan2(dy, dx).toDouble()).toFloat() + 450f) % 360f)
        val totalBytes = activeSlices.sumOf { it.sizeBytes }.coerceAtLeast(1L).toFloat()
        var accumulated = 0f
        activeSlices.forEachIndexed { index, node ->
            val sweep = node.sizeBytes.toFloat() / totalBytes * 360f
            if (touchAngle >= accumulated && touchAngle <= accumulated + sweep) return index
            accumulated += sweep
        }
        return activeSlices.lastIndex
    }

    private fun updateGeometry(): Boolean {
        val horizontalSpace = (width - paddingLeft - paddingRight).toFloat()
        val verticalSpace = (height - paddingTop - paddingBottom).toFloat()
        val reserve = when {
            horizontalSpace >= dp(560f) -> dp(130f)
            horizontalSpace >= dp(360f) -> dp(96f)
            else -> dp(72f)
        }
        val chartLimit = (horizontalSpace - reserve * 2f).coerceAtLeast(horizontalSpace * 0.52f)
        val available = min(chartLimit, verticalSpace)
        if (available <= 0f) return false
        strokeWidth = (available * 0.13f).coerceIn(dp(24f), dp(42f))
        centerlineRadius = available / 2f - strokeWidth / 2f - dp(10f)
        centerX = width / 2f
        centerY = height / 2f
        innerRadius = (centerlineRadius - strokeWidth / 2f).coerceAtLeast(0f)
        outerRadius = centerlineRadius + strokeWidth / 2f + dp(8f)
        chartBounds.set(
            centerX - centerlineRadius,
            centerY - centerlineRadius,
            centerX + centerlineRadius,
            centerY + centerlineRadius
        )
        return true
    }

    private fun isCenterHit(x: Float, y: Float): Boolean {
        val dx = x - centerX
        val dy = y - centerY
        val hitRadius = innerRadius * 0.92f
        return dx * dx + dy * dy <= hitRadius * hitRadius
    }

    private fun canNavigateUp(): Boolean = nodeStack.size > 1

    private fun clearPressState() {
        if (pressedIndex != -1 || centerPressed) {
            pressedIndex = -1
            centerPressed = false
            invalidate()
        }
    }

    private fun updateContentDescription() {
        val node = nodeStack.lastOrNull()
        contentDescription = when {
            node == null -> "目录空间分布"
            canNavigateUp() -> "${node.label}，${node.sizeBytes.formatBytes()}，中心区域可返回上一级"
            else -> "${node.label}，${node.sizeBytes.formatBytes()}，可点选目录查看下一级"
        }
    }

    private fun labelWidthLimit(): Float {
        val horizontalSpace = (width - paddingLeft - paddingRight).toFloat()
        return when {
            horizontalSpace >= dp(560f) -> dp(108f)
            horizontalSpace >= dp(360f) -> dp(82f)
            else -> dp(64f)
        }
    }

    private fun percentText(sizeBytes: Long, totalBytes: Float): String {
        val percent = sizeBytes.toFloat() / totalBytes.coerceAtLeast(1f) * 100f
        return if (percent < 1f) {
            "<1%"
        } else {
            "${percent.toInt()}%"
        }
    }

    private fun lerp(start: Float, end: Float, fraction: Float): Float {
        return start + (end - start) * fraction.coerceIn(0f, 1f)
    }

    private fun dp(value: Float): Float = value * resources.displayMetrics.density

    private fun sp(value: Float): Float = value * resources.displayMetrics.scaledDensity

    private data class CalloutLabel(
        val index: Int,
        val node: Node,
        val rightSide: Boolean,
        val startX: Float,
        val startY: Float,
        val kneeX: Float,
        val rawY: Float,
        var labelY: Float,
        val textX: Float,
        val color: Int,
        val meta: String
    )

    private companion object {
        const val MAX_VISIBLE_SLICES = 6
    }
}
