package io.github.hlgaukll.lazycontrol.remote

import android.accessibilityservice.AccessibilityService
import android.accessibilityservice.GestureDescription
import android.accessibilityservice.GestureDescription.StrokeDescription
import android.graphics.Path
import android.graphics.PointF
import io.github.hlgaukll.lazycontrol.control.Gesture
import io.github.hlgaukll.lazycontrol.control.GestureResult
import io.github.hlgaukll.lazycontrol.control.Point
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.android.awaitFrame
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull

internal class TouchStage(
    private val service: AccessibilityService,
    private val scope: CoroutineScope,
    private val actions: ActionStage,
    private val guard: SignGuard,
    private val emptyPoint: () -> PointF?
) : Stage {
    private class Held(val stroke: StrokeDescription, val end: PointF)

    private var held: Held? = null

    override fun perform(gesture: Gesture, finished: (GestureResult) -> Unit) = when (gesture) {
        is Gesture.Stroke -> draw(gesture, finished)
        is Gesture.Action -> finished(actions.perform(gesture.action))
        is Gesture.CancelFinger -> cancel(finished)
    }

    fun release() {
        val before = held ?: return
        held = null
        lift(before) {}
    }

    private fun draw(gesture: Gesture.Stroke, finished: (GestureResult) -> Unit) {
        val before = held.takeIf { gesture.isContinuation }
        held = null
        if (gesture.isContinuation && before == null) return finished(GestureResult.REFUSED)
        dispatch(finished) {
            val end = pointOf(gesture.to)
            val start = before?.end ?: pointOf(gesture.from)
            if (before == null) guard.began(start.x, start.y)
            val path = pathOf(start, end)
            val stroke = before?.stroke?.continueStroke(path, 0, gesture.duration, gesture.staysDown)
                ?: StrokeDescription(path, 0, gesture.duration, gesture.staysDown)
            if (gesture.staysDown) held = Held(stroke, end)
            stroke
        }
    }

    private fun cancel(finished: (GestureResult) -> Unit) {
        scope.launch {
            val point = withTimeoutOrNull(EMPTY_POINT_LIMIT) {
                while (emptyPoint() == null) awaitFrame()
                emptyPoint()
            }
            val before = held
            held = null
            when {
                point != null -> dispatch(finished) {
                    guard.began(point.x, point.y)
                    StrokeDescription(pathOf(point, point), 0, SHORTEST_TOUCH)
                }
                before != null -> lift(before, finished)
                else -> finished(GestureResult.REFUSED)
            }
        }
    }

    private fun lift(before: Held, finished: (GestureResult) -> Unit) = dispatch(finished) {
        before.stroke.continueStroke(pathOf(before.end, before.end), 0, SHORTEST_TOUCH, false)
    }

    private fun dispatch(finished: (GestureResult) -> Unit, describe: () -> StrokeDescription) {
        val callback = object : AccessibilityService.GestureResultCallback() {
            override fun onCompleted(description: GestureDescription) = finished(GestureResult.COMPLETED)

            override fun onCancelled(description: GestureDescription) = finished(GestureResult.CANCELLED)
        }
        val isTaken = try {
            service.dispatchGesture(GestureDescription.Builder().addStroke(describe()).build(), callback, null)
        } catch (_: IllegalArgumentException) {
            false
        } catch (_: IllegalStateException) {
            false
        }
        if (isTaken) return
        held = null
        finished(GestureResult.REFUSED)
    }

    private fun pathOf(from: PointF, to: PointF) = Path().apply {
        moveTo(from.x, from.y)
        lineTo(to.x, to.y)
    }

    private fun pointOf(point: Point) = PointF(point.x.toFloat(), point.y.toFloat())

    private companion object {
        const val EMPTY_POINT_LIMIT = 300L
        const val SHORTEST_TOUCH = 1L
    }
}
