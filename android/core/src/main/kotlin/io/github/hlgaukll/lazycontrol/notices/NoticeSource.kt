package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.DueTime
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MirrorPeer
import io.github.hlgaukll.lazycontrol.link.Pump
import io.github.hlgaukll.lazycontrol.link.ShownName
import io.github.hlgaukll.lazycontrol.link.Unicode
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

class NoticeSource internal constructor(
    private val clock: Clock, private val actor: NoticeActor, codeWords: List<String>, private val echoes: EchoMemory
) {
    private class Entry(val key: String, val content: Notice, val icon: SmallPicture?, val alert: Long)

    private class Viewer {
        val alerted = HashMap<Int, Long>()
        val cleared = HashMap<Int, Notice>()
    }

    private class Line(val viewer: Viewer, val connectedAt: Long) {
        val sent = SentNotices()
        var answer = ViewerAnswer.WAITING
    }

    private val codes = CodeFinder(codeWords)
    private val entries = LinkedHashMap<String, Entry>()
    private val viewers = HashMap<String, Viewer>()
    private val lines = LinkedHashMap<MirrorPeer, Line>()
    private val shown = MutableStateFlow(emptyMap<String, ViewerAnswer>())
    private val pump = Pump(clock)
    private val due = DueTime(clock)
    private var hidden = emptySet<String>()
    private var hasAccess = false
    private var isQuietTime = false
    private var lastId = 0
    private var lastAlert = 0L

    val answers: StateFlow<Map<String, ViewerAnswer>> = shown.asStateFlow()

    fun accessGiven(present: List<LocalNotice>) = change {
        startAnew(isAllowed = true)
        present.forEach { put(it, isAlerting = false) }
    }

    fun accessLost() = change {
        startAnew(isAllowed = false)
    }

    fun posted(notice: LocalNotice) = change {
        val isRepeated = notice.alertsOnce && notice.key in entries
        if (hasAccess) put(notice, !notice.isSilent && !isRepeated)
    }

    fun removed(key: String) = change {
        val entry = entries.remove(key) ?: return@change
        for (viewer in viewers.values) {
            viewer.alerted.remove(entry.content.id)
            viewer.cleared.remove(entry.content.id)
        }
    }

    fun setHidden(appIds: Set<String>) = change { hidden = appIds }

    fun setQuietTime(isOn: Boolean) = change { isQuietTime = isOn }

    internal fun connected(peer: MirrorPeer) = change {
        lines[peer] = Line(viewers.getOrPut(peer.id) { Viewer() }, clock.milliseconds())
    }

    internal fun disconnected(peer: MirrorPeer) = change { lines.remove(peer) }

    internal fun turned(peer: MirrorPeer, isOn: Boolean) = change {
        val line = lines[peer] ?: return@change
        line.sent.turn(isOn, mayGet(peer))
        line.answer = if (isOn) ViewerAnswer.TAKES else ViewerAnswer.REFUSES
    }

    internal fun received(peer: MirrorPeer, act: NoticeAct) {
        val key = keyFor(peer, act)
        val isDone = key != null && if (act.text == null) actor.dismiss(key) else actor.reply(key, act.text)
        if (key != null) answer(peer, act, if (isDone) NoticeResult.DONE else NoticeResult.NOT_POSSIBLE)
    }

    internal fun refresh(knownIds: Set<String>) = change { viewers.keys.retainAll(knownIds + lines.keys.map { it.id }) }

    internal suspend fun run(): Unit = due.run { change { } }

    internal suspend fun serve(peer: MirrorPeer, send: suspend (Message, () -> Boolean) -> Unit) =
        pump.run({ next(peer) }, { mayGo(peer, it) }, send)

    @Synchronized
    internal fun next(peer: MirrorPeer): Pump.Step {
        val line = lines[peer] ?: return Pump.Step()
        val isAllowed = mayGet(peer)
        line.sent.check(isAllowed)
        val possible = if (isAllowed) entries.values.filter { it.content.appId !in hidden } else emptyList()
        val echoEnds = possible.mapNotNull { entry -> echoEnd(peer, line.viewer, entry)?.let { entry to it } }.toMap()
        val step = line.sent.next(clock.milliseconds(), wantedBy(peer, possible - echoEnds.keys)) { isQuietFor(line, it) }
        return if (step.message != null) step else Pump.Step(at = (echoEnds.values + step.at).filterNotNull().minOrNull())
    }

    @Synchronized
    internal fun mayGo(peer: MirrorPeer, appId: String): Boolean {
        val sent = lines[peer]?.sent ?: return false
        if (sent.isOn && mayGet(peer) && appId !in hidden) return true
        sent.clear()
        pump.wake()
        return false
    }

    @Synchronized
    internal fun iconFor(peer: MirrorPeer, name: PictureName): SmallPicture? =
        lines[peer]?.takeIf { it.sent.isOn && mayGet(peer) }?.sent?.icons?.find(name)

    private fun startAnew(isAllowed: Boolean) {
        hasAccess = isAllowed
        entries.clear()
        viewers.values.forEach {
            it.alerted.clear()
            it.cleared.clear()
        }
        lines.values.forEach { it.sent.clear() }
    }

    private fun mayGet(peer: MirrorPeer) = hasAccess && peer.mirrorRights.getsNotices

    private fun wantedBy(peer: MirrorPeer, possible: List<Entry>): List<Notice> {
        val mayReply = peer.mirrorRights.repliesToNotices
        return possible.takeLast(MAX_NOTICES).map { it.content.copy(canReply = it.content.canReply && mayReply) }
    }

    private fun echoEnd(peer: MirrorPeer, viewer: Viewer, entry: Entry): Long? {
        val content = entry.content
        if (viewer.cleared[content.id]?.let { it.title == content.title && it.text == content.text } == true) return null
        val until = echoes.heldUntil(peer.id, content.title, content.text)
        if (until == null) viewer.cleared[content.id] = content else viewer.alerted[content.id] = entry.alert
        return until?.let { it + 1 }
    }

    private fun isQuietFor(line: Line, notice: Notice): Boolean {
        val entry = entries.values.first { it.content.id == notice.id }
        entry.icon?.let(line.sent.icons::add)
        val isNew = entry.alert > (line.viewer.alerted.put(notice.id, entry.alert) ?: 0)
        return isQuietTime || !isNew
    }

    private fun put(notice: LocalNotice, isAlerting: Boolean) {
        val old = entries[notice.key]
        val alert = if (isAlerting) ++lastAlert else old?.alert ?: 0
        entries[notice.key] = Entry(notice.key, contentOf(notice, old?.content?.id ?: ++lastId), notice.icon, alert)
    }

    private fun contentOf(notice: LocalNotice, id: Int): Notice {
        val hasCode = codes.hasCode((listOfNotNull(notice.title, notice.text) + notice.otherTexts).joinToString("\n"))
        return Notice(
            id,
            ShownName.clean(notice.app, NoticeText.MAX_APP),
            notice.appId,
            NoticeText.cutLine(notice.title).takeUnless { hasCode },
            NoticeText.cutLines(notice.text).takeUnless { hasCode },
            notice.time.coerceIn(Notice.times),
            isQuiet = false,
            canReply = notice.canReply && !hasCode,
            icon = notice.icon?.name
        )
    }

    @Synchronized
    private fun keyFor(peer: MirrorPeer, act: NoticeAct): String? {
        val sent = lines[peer]?.sent ?: return null
        val rights = peer.mirrorRights
        val isAllowed = mayGet(peer) && (act.action != NoticeAct.REPLY || rights.repliesToNotices)
        val shown = sent.shown(act.id)
        val isPossible = sent.takeAct(clock.milliseconds()) && shown != null && when (act.action) {
            NoticeAct.DISMISS -> true
            NoticeAct.REPLY -> shown.canReply
            else -> false
        }
        val key = entries.values.find { it.content.id == act.id }?.key
        if (isAllowed && isPossible && key != null) return key
        answer(peer, act, if (isAllowed) NoticeResult.NOT_POSSIBLE else NoticeResult.NOT_ALLOWED)
        return null
    }

    private fun answer(peer: MirrorPeer, act: NoticeAct, result: NoticeResult) = change {
        lines[peer]?.sent?.answer(NoticeDone(act.request, result))
    }

    @Synchronized
    private fun change(change: () -> Unit) {
        change.invoke()
        val now = clock.milliseconds()
        for (line in lines.values) {
            if (line.answer == ViewerAnswer.WAITING && now >= line.connectedAt + ANSWER_LIMIT) line.answer = ViewerAnswer.MISSING
        }
        due.set(lines.values.filter { it.answer == ViewerAnswer.WAITING }.minOfOrNull { it.connectedAt + ANSWER_LIMIT })
        shown.value = lines.entries.associate { (peer, line) -> peer.id to line.answer }
        pump.wake()
    }

    private companion object {
        const val MAX_NOTICES = 50
        const val ANSWER_LIMIT = 5_000L
    }
}
