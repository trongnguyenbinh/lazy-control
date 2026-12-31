package io.github.hlgaukll.lazycontrol.look

import io.github.hlgaukll.lazycontrol.link.refuse

internal class OpenRequests {
    private val open = HashMap<Int, RequestKind>()
    private val cancelled = HashSet<Int>()
    private var highest = 0

    val size: Int @Synchronized get() = open.size

    @Synchronized
    fun hasRoomFor(kind: RequestKind): Boolean = open.values.count { it == kind } < kind.mostOpen

    @Synchronized
    fun begin(request: ContentRequest) {
        if (request.number <= highest) refuse("The number of a request is not higher than the ones before.")
        if (!hasRoomFor(request.kind)) refuse("Too many requests are open.")
        highest = request.number
        open[request.number] = request.kind
    }

    @Synchronized
    fun cancel(number: Int) {
        if (number > highest) refuse("A request that was not made cannot be cancelled.")
        if (number in open) cancelled += number
    }

    @Synchronized
    fun isCancelled(number: Int): Boolean = number in cancelled

    @Synchronized
    fun end(number: Int) {
        open -= number
        cancelled -= number
    }
}
