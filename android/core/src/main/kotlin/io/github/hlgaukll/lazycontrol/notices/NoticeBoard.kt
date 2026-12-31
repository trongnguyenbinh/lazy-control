package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.MirrorPeer
import io.github.hlgaukll.lazycontrol.link.RateLimit

internal class NoticeBoard(var pcName: String) {
    private class Act(val request: Int, val until: Long)

    private class Row(val notice: Notice, val isAnnounced: Boolean) {
        var act: Act? = null
        var problem: ActProblem? = null
    }

    private val rows = LinkedHashMap<Int, Row>()
    private val flood = RateLimit(MAX_MESSAGES, FLOOD_WINDOW)
    private val together = RateLimit(MAX_TOGETHER, TOGETHER_WINDOW)
    private val inMinute = RateLimit(MAX_IN_MINUTE, MINUTE)
    private var lastRequest = 0
    private var wasTurnedOff = false
    private var isCurrent = false
    var peer: MirrorPeer? = null
        private set
    var told: Boolean? = null
    var isWanted = false
        private set
    var isStopped = false
        private set
    var isRemoved = false
        private set

    val takes: Boolean get() = isWanted && !isStopped
    val isEmpty: Boolean get() = rows.isEmpty()
    val nextAt: Long? get() = rows.values.mapNotNull { it.act?.until }.minOrNull()
    val view: PcNotices
        get() = PcNotices(
            pcName, isCurrent, isStopped,
            rows.values.filter { it.act == null }.map { ShownNotice(it.notice, it.isAnnounced, it.problem) }.sortedByDescending { it.notice.time }
        )

    fun connect(peer: MirrorPeer) {
        this.peer = peer
        pcName = peer.name
        told = null
        lastRequest = 0
        endSession()
    }

    fun disconnect() {
        peer = null
        endSession()
    }

    fun want(isWanted: Boolean) {
        this.isWanted = isWanted
        if (!isWanted) wasTurnedOff = true
        if (isWanted && wasTurnedOff) isStopped = false
        if (isWanted) wasTurnedOff = false
        if (!isWanted) rows.clear()
    }

    fun know(isKnown: Boolean) {
        isRemoved = !isKnown
        if (isRemoved) isStopped = false
    }

    fun stop() {
        isStopped = true
        wasTurnedOff = false
        rows.clear()
    }

    fun isFlood(now: Long): Boolean = !flood.take(now)

    fun put(notice: Notice, now: Long) {
        if (!isCurrent) removeAll()
        val old = rows[notice.id]
        rows[notice.id] = Row(notice, !notice.isQuiet && mayAnnounce(now)).apply { act = old?.act }
        if (rows.size > MAX_NOTICES) rows.remove(rows.keys.first())
    }

    fun remove(id: Int) {
        if (id == NoticeGone.ALL) removeAll() else rows.remove(id)
    }

    fun dismiss(id: Int, until: Long): NoticeAct? {
        val row = rows[id]?.takeIf { isCurrent && it.act == null } ?: return null
        row.act = Act(++lastRequest, until)
        row.problem = null
        return NoticeAct(lastRequest, id, NoticeAct.DISMISS)
    }

    fun answered(done: NoticeDone) {
        val row = rows.values.find { it.act?.request == done.request } ?: return
        when (done.result) {
            NoticeResult.DONE -> return
            NoticeResult.NOT_ALLOWED -> row.problem = ActProblem.NOT_ALLOWED
            NoticeResult.NOT_POSSIBLE -> row.problem = ActProblem.NOT_POSSIBLE
        }
        row.act = null
    }

    fun expire(now: Long) {
        for (row in rows.values) {
            if ((row.act?.until ?: continue) > now) continue
            row.act = null
            row.problem = ActProblem.NOT_CONFIRMED
        }
    }

    private fun removeAll() {
        rows.clear()
        isCurrent = true
    }

    private fun endSession() {
        isCurrent = false
        rows.values.forEach { it.act = null }
    }

    private fun mayAnnounce(now: Long): Boolean {
        val isFree = together.freeAt(now) <= now && inMinute.freeAt(now) <= now
        return isFree && together.take(now) && inMinute.take(now)
    }

    private companion object {
        const val MAX_NOTICES = 50
        const val MAX_MESSAGES = 300
        const val FLOOD_WINDOW = 10_000L
        const val MAX_TOGETHER = 3
        const val TOGETHER_WINDOW = 6_000L
        const val MAX_IN_MINUTE = 10
        const val MINUTE = 60_000L
    }
}
