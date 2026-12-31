package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.control.GestureResult

internal class Outstanding(private val report: (Long, GestureResult) -> Unit) {
    private val ids = LinkedHashSet<Long>()

    fun add(id: Long) {
        ids += id
    }

    fun finish(id: Long, result: GestureResult) {
        if (ids.remove(id)) report(id, result)
    }

    fun cancelAll() = ids.toList().forEach { finish(it, GestureResult.CANCELLED) }
}
