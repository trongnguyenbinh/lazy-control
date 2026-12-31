package io.github.hlgaukll.lazycontrol.steering

import io.github.hlgaukll.lazycontrol.control.InputReport
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType

internal class OutgoingInput {
    class Step(val message: Message? = null, val at: Long? = null)

    private sealed interface Entry {
        class Whole(val message: Message, val units: Int = 0, val isBackspace: Boolean = false, val isSecret: Boolean = false) : Entry {
            val isText: Boolean get() = units > 0 || isBackspace
        }

        class Movement(val buttons: Int, var x: Int, var y: Int, var wheel: Int, var pan: Int) : Entry {
            val isEmpty: Boolean get() = x == 0 && y == 0 && wheel == 0 && pan == 0

            fun takeReport(): InputReport.Mouse {
                val report = InputReport.Mouse(
                    buttons, x.coerceIn(-MAX_DISTANCE, MAX_DISTANCE), y.coerceIn(-MAX_DISTANCE, MAX_DISTANCE),
                    wheel.coerceIn(-MAX_STEPS, MAX_STEPS), pan.coerceIn(-MAX_STEPS, MAX_STEPS)
                )
                x -= report.x
                y -= report.y
                wheel -= report.wheel
                pan -= report.pan
                return report
            }
        }
    }

    private val waiting = ArrayDeque<Entry>()
    private val sentAt = ArrayDeque<Long>()
    private val written = ArrayDeque<Pair<Long, Int>>()
    private var movedAt: Long? = null
    private var isHeld = false
    private var returned = ""

    val isEmpty: Boolean get() = waiting.isEmpty()
    val hasReturned: Boolean get() = returned.isNotEmpty()

    fun enter() = add(MessageType.ENTER, "{\"fraction\":0}".encodeToByteArray())

    fun leave() = add(MessageType.LEAVE)

    fun report(report: InputReport) = add(MessageType.REPORT, report.write())

    fun write(text: String, isSecret: Boolean) {
        waiting += Entry.Whole(Message(MessageType.WRITE, text.encodeToByteArray()), text.length, isSecret = isSecret)
    }

    fun backspace(isSecret: Boolean) {
        val press = InputReport.Keyboard(0, setOf(PcKey.BACKSPACE.usage))
        waiting += Entry.Whole(Message(MessageType.REPORT, press.write()), isBackspace = true, isSecret = isSecret)
        report(InputReport.Keyboard(0, emptySet()))
    }

    fun move(buttons: Int, x: Int, y: Int, wheel: Int, pan: Int) {
        val last = waiting.lastOrNull() as? Entry.Movement
        if (last == null || last.buttons != buttons) {
            waiting += Entry.Movement(buttons, x, y, wheel, pan)
            return
        }
        last.x += x
        last.y += y
        last.wheel += wheel
        last.pan += pan
    }

    fun open() {
        isHeld = false
    }

    fun drop() = removeFrom(0, waiting.size)

    fun withholdText() = withhold { it.isText }

    fun takeReturned(): String = returned.also { returned = "" }

    fun cancelEntry(): Boolean {
        val wasSent = isHeld
        if (wasSent) {
            drop()
        } else {
            val entry = waiting.indexOfLast { it is Entry.Whole && it.message.type == MessageType.ENTER }
            if (entry >= 0) removeFrom(entry, waiting.size - entry)
        }
        isHeld = false
        return wasSent
    }

    fun next(now: Long): Step? {
        while (!isHeld) {
            val entry = waiting.firstOrNull() ?: return null
            if (entry is Entry.Movement && entry.isEmpty) {
                waiting.removeFirstOrNull()
                continue
            }
            val limit = limitOf(entry, now)
            if (limit <= now && entry is Entry.Movement) movedAt?.plus(MOVE_INTERVAL)?.let { if (it > now) return Step(at = it) }
            if (limit <= now) return Step(take(entry, now))
            if (!dropUntilLeave()) return Step(at = limit)
        }
        return null
    }

    private fun take(entry: Entry, now: Long): Message {
        sentAt += now
        if (entry is Entry.Movement) {
            movedAt = now
            val report = entry.takeReport()
            if (entry.isEmpty) waiting.removeFirstOrNull()
            return Message(MessageType.REPORT, report.write())
        }
        waiting.removeFirstOrNull()
        val whole = entry as Entry.Whole
        if (whole.units > 0) written += now to whole.units
        if (whole.message.type == MessageType.ENTER) isHeld = true
        return whole.message
    }

    private fun limitOf(entry: Entry, now: Long): Long {
        while (sentAt.isNotEmpty() && sentAt.first() <= now - SECOND) sentAt.removeFirstOrNull()
        while (written.isNotEmpty() && written.first().first <= now - SECOND) written.removeFirstOrNull()
        if (entry is Entry.Whole && entry.message.type in borders) return now
        val byCount = if (sentAt.size < MAX_MESSAGES) now else sentAt[sentAt.size - MAX_MESSAGES] + SECOND
        val units = (entry as? Entry.Whole)?.units ?: 0
        var used = written.sumOf { it.second }
        val byText = if (units == 0 || used + units <= MAX_UNITS) now else written.first { (_, length) ->
            used -= length
            used + units <= MAX_UNITS
        }.first + SECOND
        return maxOf(byCount, byText)
    }

    private fun dropUntilLeave(): Boolean {
        val leave = waiting.indexOfFirst { it is Entry.Whole && it.message.type == MessageType.LEAVE }
        removeFrom(0, leave.coerceAtLeast(0))
        if (hasReturned) withhold { it.isText && !it.isSecret }
        return leave > 0
    }

    private fun removeFrom(start: Int, count: Int) = repeat(count) { giveBack(waiting.removeAt(start)) }

    private fun withhold(isMeant: (Entry.Whole) -> Boolean) {
        val texts = waiting.filter { it is Entry.Whole && isMeant(it) }
        waiting.removeAll(texts)
        texts.forEach(::giveBack)
    }

    private fun giveBack(entry: Entry) {
        if (entry !is Entry.Whole || entry.isSecret) return
        if (entry.units > 0) returned += entry.message.content.decodeToString()
        if (entry.isBackspace) returned = Characters.withoutLast(returned)
    }

    private fun add(type: MessageType, content: ByteArray = ByteArray(0)) {
        waiting += Entry.Whole(Message(type, content))
    }

    private companion object {
        const val MAX_DISTANCE = 32_767
        const val MAX_STEPS = 127
        const val MOVE_INTERVAL = 8L
        const val SECOND = 1_000L
        const val MAX_MESSAGES = 990
        const val MAX_UNITS = 5_000
        val borders = setOf(MessageType.ENTER, MessageType.LEAVE)
    }
}
