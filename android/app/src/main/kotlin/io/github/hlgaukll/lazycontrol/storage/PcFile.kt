package io.github.hlgaukll.lazycontrol.storage

import io.github.hlgaukll.lazycontrol.link.ContentRights
import io.github.hlgaukll.lazycontrol.link.DeviceKind
import io.github.hlgaukll.lazycontrol.link.KnownPc
import io.github.hlgaukll.lazycontrol.link.MirrorRights
import io.github.hlgaukll.lazycontrol.link.PcAddress
import io.github.hlgaukll.lazycontrol.link.PcStore
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.addJsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonArray

class PcFile(private val file: SafeFile) : PcStore {
    private class Checked(val pc: KnownPc, val isComplete: Boolean)

    override fun load(): List<KnownPc> {
        val stored = StoredObject.read(file)
        val entries = stored[PCS] as? JsonArray
        val checked = entries.orEmpty().mapNotNull(::check)
        val pcs = checked.map { it.pc }.distinctBy { it.id }
        val isWhole = pcs.size == entries?.size && checked.all { it.isComplete }
        if (!stored.isMissing && !isWhole) file.keepDamaged()
        return pcs
    }

    override fun save(pcs: List<KnownPc>) {
        val content = buildJsonObject {
            putJsonArray(PCS) {
                for (pc in pcs) {
                    addJsonObject {
                        put(ID, pc.id)
                        put(NAME, pc.name)
                        put(KIND, pc.kind.wireName)
                        put(GETS_FILES, pc.getsFiles)
                        put(SENDS_FILES, pc.sendsFiles)
                        put(CONTROLS, pc.controls)
                        put(GETS_CLIPBOARD, pc.getsClipboard)
                        put(SENDS_CLIPBOARD, pc.sendsClipboard)
                        put(MANAGES_PHONE, pc.managesPhone)
                        put(GETS_NOTICES, pc.mirror.getsNotices)
                        put(REPLIES_TO_NOTICES, pc.mirror.repliesToNotices)
                        put(SHOWS_NOTICES, pc.mirror.showsNotices)
                        put(CONTROLS_PLAYER, pc.mirror.controlsPlayer)
                        put(SEES_PHOTOS, pc.content.seesPhotos)
                        put(PHOTOS_WHILE_LOCKED, pc.content.whileLocked)
                        put(PHOTOS_STOPPED, pc.content.isStopped)
                        putJsonArray(ADDRESSES) {
                            for (address in pc.addresses) {
                                addJsonObject {
                                    put(HOST, address.host)
                                    put(PORT, address.port)
                                }
                            }
                        }
                    }
                }
            }
        }
        file.write(content.toString())
    }

    private fun check(entry: JsonElement): Checked? {
        val fields = entry as? JsonObject ?: return null
        val name = fields[NAME].asText()?.takeIf(::isName) ?: return null
        val stored = fields[ADDRESSES] as? JsonArray
        val addresses = stored.orEmpty().mapNotNull(::addressOf).take(MAX_ADDRESSES)
        val kind = DeviceKind.entries.find { it.wireName == fields[KIND].asText() }
        val gets = fields[GETS_FILES].asFlag()
        val sends = fields[SENDS_FILES].asFlag()
        val later = LATER_FLAGS.associateWith { fields[it].asFlag() }
        val isStopLost = later[PHOTOS_STOPPED] == null && (PHOTOS_STOPPED in fields || SEES_PHOTOS in fields)
        val areFlagsWhole = !isStopLost && gets != null && sends != null && later.all { (name, value) -> value != null || name !in fields }
        val isComplete = kind != null && areFlagsWhole && addresses.size == stored?.size
        return try {
            val pc = KnownPc(
                fields[ID].asText().orEmpty(), name, addresses, gets == true, sends == true, kind ?: DeviceKind.PC,
                controls = later[CONTROLS] == true,
                getsClipboard = later[GETS_CLIPBOARD] == true,
                sendsClipboard = later[SENDS_CLIPBOARD] == true,
                managesPhone = later[MANAGES_PHONE] == true,
                mirror = MirrorRights(
                    getsNotices = later[GETS_NOTICES] == true,
                    repliesToNotices = later[REPLIES_TO_NOTICES] == true,
                    showsNotices = later[SHOWS_NOTICES] == true,
                    controlsPlayer = later[CONTROLS_PLAYER] == true
                ),
                content = ContentRights(
                    seesPhotos = later[SEES_PHOTOS] == true,
                    whileLocked = later[PHOTOS_WHILE_LOCKED] == true,
                    isStopped = isStopLost || later[PHOTOS_STOPPED] == true
                )
            )
            Checked(pc, isComplete)
        } catch (_: IllegalArgumentException) {
            null
        }
    }

    private fun isName(name: String) = name.length in 1..MAX_NAME && name.none { it.isISOControl() }

    private fun addressOf(element: JsonElement): PcAddress? {
        val fields = element as? JsonObject ?: return null
        val host = fields[HOST].asText() ?: return null
        val port = fields[PORT].asWhole() ?: return null
        return if (ADDRESS.matches(host) && port in PORTS) PcAddress(host, port) else null
    }

    private companion object {
        const val PCS = "pcs"
        const val ID = "id"
        const val NAME = "name"
        const val KIND = "kind"
        const val GETS_FILES = "getsFiles"
        const val SENDS_FILES = "sendsFiles"
        const val CONTROLS = "controls"
        const val GETS_CLIPBOARD = "getsClipboard"
        const val SENDS_CLIPBOARD = "sendsClipboard"
        const val MANAGES_PHONE = "managesPhone"
        const val GETS_NOTICES = "getsNotices"
        const val REPLIES_TO_NOTICES = "repliesToNotices"
        const val SHOWS_NOTICES = "showsNotices"
        const val CONTROLS_PLAYER = "controlsPlayer"
        const val SEES_PHOTOS = "seesPhotos"
        const val PHOTOS_WHILE_LOCKED = "photosWhileLocked"
        const val PHOTOS_STOPPED = "photosStopped"
        const val ADDRESSES = "addresses"
        const val HOST = "host"
        const val PORT = "port"
        const val MAX_NAME = 64
        const val MAX_ADDRESSES = 4
        const val BYTE = "(25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])"
        val LATER_FLAGS = listOf(
            CONTROLS, GETS_CLIPBOARD, SENDS_CLIPBOARD, MANAGES_PHONE, GETS_NOTICES, REPLIES_TO_NOTICES, SHOWS_NOTICES, CONTROLS_PLAYER,
            SEES_PHOTOS, PHOTOS_WHILE_LOCKED, PHOTOS_STOPPED
        )
        val PORTS = 1..65_535
        val ADDRESS = Regex("$BYTE(\\.$BYTE){3}")
    }
}
