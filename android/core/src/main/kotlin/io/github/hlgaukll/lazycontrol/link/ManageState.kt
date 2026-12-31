package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.manage.Battery
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonArray

object ManageState {
    private const val MAX_WAKE_ADDRESSES = 8
    private const val WAKE_ADDRESS_LENGTH = 12
    private const val GROUP_BIT = 1
    private val percent = 0..100
    private val detailNames =
        listOf("battery", "charging", "volume", "muted", "canSleep", "locked", "ringing", "countdown", "wake")

    val NOT_ALLOWED: ByteArray get() = writeJson { put("allowed", false) }

    fun ofPhone(battery: Battery?, isRinging: Boolean): ByteArray = writeJson {
        put("allowed", true)
        if (battery != null) {
            put("battery", battery.percent)
            put("charging", battery.isCharging)
        }
        put("canSleep", false)
        put("locked", false)
        put("ringing", isRinging)
        putJsonArray("wake") { }
    }

    fun check(content: ByteArray) {
        read(content)
    }

    fun read(content: ByteArray): PcState? {
        val fields = JsonFields.read(content)
        if (fields.flag("allowed")) return details(fields)
        if (detailNames.any(fields::has)) refuse("A state that is not allowed has values.")
        return null
    }

    private fun details(fields: JsonFields): PcState {
        val wake = fields.texts("wake")
        if (wake.size > MAX_WAKE_ADDRESSES || !wake.all(::isWakeAddress)) refuse("The addresses for waking are not valid.")
        return PcState(
            pair(fields, "battery", "charging")?.let { (level, isCharging) -> Battery(level, isCharging) },
            pair(fields, "volume", "muted")?.let { (level, isMuted) -> PcSound(level, isMuted) },
            fields.flag("canSleep"),
            fields.flag("locked"),
            fields.flag("ringing"),
            if (fields.has("countdown")) fields.named("countdown", PcCountdown.entries) else null
        )
    }

    private fun pair(fields: JsonFields, number: String, flag: String): Pair<Int, Boolean>? {
        if (fields.has(number) != fields.has(flag)) refuse("A part of the state is missing.")
        return if (fields.has(number)) fields.whole(number, percent) to fields.flag(flag) else null
    }

    private fun isWakeAddress(address: String) = Hex.isLowerCase(address, WAKE_ADDRESS_LENGTH) &&
        address.any { it != '0' } && address.hexToByteArray().first().toInt() and GROUP_BIT == 0
}
