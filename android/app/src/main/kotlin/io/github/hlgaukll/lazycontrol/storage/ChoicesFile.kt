package io.github.hlgaukll.lazycontrol.storage

import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonObject

class ChoicesFile(private val file: SafeFile) {
    fun load(): Choices {
        val stored = StoredObject.read(file)
        val flags = listOf(FILES, STAY_CONNECTED, TOLD_NO_NOTICES).map { stored[it].asFlag() }
        val stop = stored[CONTROL_STOPPED]
        val isStopLost = stop.asFlag() == null && (stop != null || flags.all { it == null })
        val isTelexWrong = stored[TELEX] != null && stored[TELEX].asFlag() == null
        val pads = readPads(stored[PADS])
        val notices = StoredNotices(stored[NOTICES])
        if (!stored.isMissing && (null in flags || isStopLost || isTelexWrong || null in pads.values || !notices.isWhole)) file.keepDamaged()
        val (isFilesOn, isStayingConnected, hasToldNoNotices) = flags.map { it == true }
        val isStopped = !stored.isMissing && (isStopLost || stop.asFlag() == true)
        val chosenPads = pads.mapNotNull { (id, pad) -> pad?.let { id to it } }.toMap()
        return Choices(isFilesOn, isStayingConnected, hasToldNoNotices, isStopped, stored[TELEX].asFlag(), chosenPads, notices.choices)
    }

    private fun readPads(stored: JsonElement?): Map<String, PadChoice?> = when (stored) {
        null -> emptyMap()
        is JsonObject -> stored.mapValues { (_, pad) -> (pad as? JsonObject)?.let(::readPad) }
        else -> mapOf(PADS to null)
    }

    private fun readPad(stored: JsonObject): PadChoice? {
        val speed = stored[SPEED].asWhole()?.takeIf { it in PadChoice.speeds } ?: return null
        return PadChoice(speed, stored[REVERSED].asFlag() ?: return null)
    }

    fun save(choices: Choices) {
        val content = buildJsonObject {
            put(FILES, choices.isFilesOn)
            put(STAY_CONNECTED, choices.isStayingConnected)
            put(TOLD_NO_NOTICES, choices.hasToldNoNotices)
            put(CONTROL_STOPPED, choices.isControlStopped)
            choices.isTelexOn?.let { put(TELEX, it) }
            if (choices.pads.isNotEmpty()) putJsonObject(PADS) {
                for ((id, pad) in choices.pads) putJsonObject(id) {
                    put(SPEED, pad.speed)
                    put(REVERSED, pad.isReversed)
                }
            }
            if (choices.notices != NoticeChoices()) put(NOTICES, StoredNotices.write(choices.notices))
        }
        file.write(content.toString())
    }

    private companion object {
        const val FILES = "files"
        const val STAY_CONNECTED = "stayConnected"
        const val TOLD_NO_NOTICES = "toldNoNotices"
        const val CONTROL_STOPPED = "controlStopped"
        const val TELEX = "telex"
        const val PADS = "pads"
        const val NOTICES = "notices"
        const val SPEED = "speed"
        const val REVERSED = "reversed"
    }
}
