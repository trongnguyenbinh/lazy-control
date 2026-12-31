package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.DueTime
import io.github.hlgaukll.lazycontrol.link.Flag
import io.github.hlgaukll.lazycontrol.link.KnownPc
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.MirrorPeer
import io.github.hlgaukll.lazycontrol.pictures.HeldPictures
import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow

class NoticeViewer internal constructor(private val clock: Clock, private val echoes: EchoMemory, private val pictures: HeldPictures) {
    private val boards = LinkedHashMap<String, NoticeBoard>()
    private val shown = MutableStateFlow(emptyMap<String, PcNotices>())
    private val stopped = MutableSharedFlow<String>(extraBufferCapacity = MAX_WAITING, onBufferOverflow = BufferOverflow.DROP_OLDEST)
    private val due = DueTime(clock)
    private var shownAt: Long? = null

    val view: StateFlow<Map<String, PcNotices>> = shown.asStateFlow()
    val floods: SharedFlow<String> = stopped.asSharedFlow()

    @Synchronized
    fun dismiss(pcId: String, id: Int) {
        val board = boards[pcId] ?: return
        val peer = board.peer?.takeIf { board.takes } ?: return
        val act = board.dismiss(id, clock.milliseconds() + ACT_LIMIT) ?: return
        peer.post(Message(MessageType.NOTICE_ACT, act.write()))
        show()
    }

    @Synchronized
    internal fun connected(peer: MirrorPeer) {
        val board = boards.getOrPut(peer.id) { NoticeBoard(peer.name) }
        board.connect(peer)
        board.want(peer.mirrorRights.showsNotices)
        show()
    }

    @Synchronized
    internal fun disconnected(peer: MirrorPeer) {
        val board = boardOf(peer) ?: return
        board.disconnect()
        if (board.isRemoved) boards.remove(peer.id)
        show()
    }

    @Synchronized
    internal fun received(peer: MirrorPeer, notice: Notice) = use(peer) { board, now ->
        board.put(notice, now)
        echoes.add(peer.id, notice.title, notice.text)
        notice.icon?.let { pictures.want(peer.id, it) }
    }

    @Synchronized
    internal fun gone(peer: MirrorPeer, id: Int) = use(peer) { board, _ -> board.remove(id) }

    @Synchronized
    internal fun answered(peer: MirrorPeer, done: NoticeDone) {
        boardOf(peer)?.answered(done)
        showSoon()
    }

    @Synchronized
    internal fun refresh(known: List<KnownPc>) {
        val pcs = known.associateBy { it.id }
        boards.entries.removeAll { (pcId, board) -> pcId !in pcs && board.peer == null }
        for ((pcId, board) in boards) {
            board.know(pcId in pcs)
            board.want(pcs[pcId]?.mirror?.showsNotices == true)
        }
        show()
    }

    internal suspend fun run(): Unit = due.run(::refresh)

    @Synchronized
    internal fun refresh() = show()

    private fun use(peer: MirrorPeer, act: (NoticeBoard, Long) -> Unit) {
        val board = boardOf(peer)?.takeIf { it.takes && peer.mirrorRights.showsNotices } ?: return
        val now = clock.milliseconds()
        if (board.isFlood(now)) {
            board.stop()
            stopped.tryEmit(peer.id)
            return show()
        }
        act(board, now)
        showSoon()
    }

    private fun boardOf(peer: MirrorPeer) = boards[peer.id]?.takeIf { it.peer === peer }

    private fun showSoon() {
        val last = shownAt
        if (last == null || clock.milliseconds() - last >= SHOW_INTERVAL) show() else plan(last + SHOW_INTERVAL)
    }

    private fun show() {
        val now = clock.milliseconds()
        for (board in boards.values) {
            board.expire(now)
            tell(board)
        }
        shownAt = now
        shown.value = boards.filterValues { it.isStopped || it.takes && (it.peer != null || !it.isEmpty) }.mapValues { it.value.view }
        plan(null)
    }

    private fun tell(board: NoticeBoard) {
        val peer = board.peer ?: return
        if (board.told == board.takes) return
        board.told = board.takes
        peer.post(Message(MessageType.NOTICES_ON, Flag.write(board.takes)))
    }

    private fun plan(showAt: Long?) = due.set((boards.values.map { it.nextAt } + showAt).filterNotNull().minOrNull())

    private companion object {
        const val ACT_LIMIT = 5_000L
        const val SHOW_INTERVAL = 250L
        const val MAX_WAITING = 16
    }
}
