package io.github.hlgaukll.lazycontrol.storage

import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonObject

internal class StoredNotices(private val stored: JsonElement?) {
    private val fields = stored as? JsonObject
    private val apps = fields?.get(HIDDEN_APPS)
    private val names = (apps as? JsonObject)?.mapValues { it.value.asText() }.orEmpty()
    private val areAppsLost = fields != null && apps !is JsonObject

    val isWhole: Boolean get() = stored == null || !areAppsLost && null !in names.values && flags.all { flag(it) != null }

    val choices: NoticeChoices
        get() {
            val usual = NoticeChoices()
            return NoticeChoices(
                !areAppsLost && flag(CHECKED_APPS) ?: usual.hasCheckedApps,
                names.mapValues { (id, name) -> name ?: id },
                flag(HIDES_TEXT) ?: usual.hidesTextWhileLocked,
                flag(FOLLOWS_QUIET) ?: usual.followsDoNotDisturb,
                flag(SHOWS_PLAYERS) ?: usual.showsPlayers
            )
        }

    private fun flag(name: String): Boolean? = fields?.get(name).asFlag()

    companion object {
        private const val CHECKED_APPS = "checkedApps"
        private const val HIDDEN_APPS = "hiddenApps"
        private const val HIDES_TEXT = "hidesTextWhileLocked"
        private const val FOLLOWS_QUIET = "followsDoNotDisturb"
        private const val SHOWS_PLAYERS = "showsPlayers"
        private val flags = listOf(CHECKED_APPS, HIDES_TEXT, FOLLOWS_QUIET, SHOWS_PLAYERS)

        fun write(choices: NoticeChoices): JsonObject = buildJsonObject {
            put(CHECKED_APPS, choices.hasCheckedApps)
            put(HIDES_TEXT, choices.hidesTextWhileLocked)
            put(FOLLOWS_QUIET, choices.followsDoNotDisturb)
            put(SHOWS_PLAYERS, choices.showsPlayers)
            putJsonObject(HIDDEN_APPS) { choices.hiddenApps.forEach { (id, name) -> put(id, name) } }
        }
    }
}
