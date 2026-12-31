package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.Pump
import io.github.hlgaukll.lazycontrol.link.RateLimit
import io.github.hlgaukll.lazycontrol.pictures.GivenPictures

internal class SentNotices {
    private val limit = RateLimit(MAX_MESSAGES)
    private val acts = RateLimit(MAX_ACTS)
    private val answers = ArrayDeque<NoticeDone>()
    private val sent = LinkedHashMap<Int, Notice>()
    private val sentAt = HashMap<Int, Long>()
    private var mustClear = false
    private var wasAllowed = false
    val icons = GivenPictures()

    var isOn = false
        private set

    fun turn(isOn: Boolean, isAllowed: Boolean) {
        this.isOn = isOn
        mustClear = isOn
        wasAllowed = isAllowed
        sent.clear()
    }

    fun check(isAllowed: Boolean) {
        if (isAllowed != wasAllowed) clear()
        wasAllowed = isAllowed
    }

    fun clear() {
        if (isOn) mustClear = true
        sent.clear()
    }

    fun takeAct(now: Long): Boolean = acts.take(now)

    fun shown(id: Int): Notice? = sent[id]

    fun answer(done: NoticeDone) {
        if (answers.size < MAX_ANSWERS) answers.addLast(done)
    }

    fun next(now: Long, wanted: List<Notice>, isQuiet: (Notice) -> Boolean): Pump.Step {
        answers.removeFirstOrNull()?.let { return Pump.Step(Message(MessageType.NOTICE_DONE, it.write())) }
        if (!isOn) return Pump.Step()
        sentAt.values.removeAll { now - it >= NOTICE_INTERVAL }
        val ids = wanted.map { it.id }.toSet()
        val gone = if (mustClear) NoticeGone.ALL else sent.keys.firstOrNull { it !in ids }
        val changed = wanted.filter { sent[it.id] != it }
        val notice = changed.firstOrNull { it.id !in sentAt }
        val freeAt = limit.freeAt(now)
        return when {
            gone == null && changed.isEmpty() -> Pump.Step()
            freeAt > now -> Pump.Step(at = freeAt)
            gone != null -> tellGone(gone, now)
            notice != null -> tell(notice, now, isQuiet(notice))
            else -> Pump.Step(at = changed.minOf { sentAt.getValue(it.id) } + NOTICE_INTERVAL)
        }
    }

    private fun tellGone(id: Int, now: Long): Pump.Step {
        limit.take(now)
        mustClear = false
        if (id == NoticeGone.ALL) sent.clear() else sent.remove(id)
        return Pump.Step(Message(MessageType.NOTICE_GONE, NoticeGone.write(id)))
    }

    private fun tell(notice: Notice, now: Long, isQuiet: Boolean): Pump.Step {
        limit.take(now)
        sent[notice.id] = notice
        sentAt[notice.id] = now
        return Pump.Step(Message(MessageType.NOTICE, notice.copy(isQuiet = isQuiet).write()), appId = notice.appId)
    }

    private companion object {
        const val MAX_MESSAGES = 10
        const val MAX_ACTS = 10
        const val MAX_ANSWERS = 64
        const val NOTICE_INTERVAL = 1_000L
    }
}
