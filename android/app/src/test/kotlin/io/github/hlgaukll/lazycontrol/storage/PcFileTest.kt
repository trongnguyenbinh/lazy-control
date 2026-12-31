package io.github.hlgaukll.lazycontrol.storage

import io.github.hlgaukll.lazycontrol.link.DeviceKind
import io.github.hlgaukll.lazycontrol.link.ContentRights
import io.github.hlgaukll.lazycontrol.link.KnownPc
import io.github.hlgaukll.lazycontrol.link.MirrorRights
import io.github.hlgaukll.lazycontrol.link.PcAddress
import java.io.File
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.io.TempDir

class PcFileTest {
    @TempDir
    lateinit var folder: File
    private val file get() = File(folder, "pcs.json")
    private val damaged get() = File(folder, "pcs.json.damaged")
    private val store get() = PcFile(SafeFile(file))
    private val id = "a".repeat(64)

    private fun entry(id: String = this.id, name: String = "\"PC\"", gets: String = "true", host: String = "192.168.1.20", port: String = "48610", kind: String = "\"pc\"") =
        """{"id":"$id","name":$name,"kind":$kind,"getsFiles":$gets,"sendsFiles":false,"addresses":[{"host":"$host","port":$port}]}"""

    private fun loaded(vararg entries: String): List<KnownPc> {
        file.writeText("""{"pcs":[${entries.joinToString()}]}""")
        return store.load()
    }

    @Test
    fun `a missing file is empty and not damaged`() {
        assertEquals(emptyList<KnownPc>(), store.load())
        assertFalse(damaged.exists())
    }

    @Test
    fun `what is saved is loaded`() {
        val pcs = listOf(
            KnownPc(id, "Máy \"nhà\"", listOf(PcAddress("10.0.0.2", 5000)), true, false),
            KnownPc("b".repeat(64), "Phone", kind = DeviceKind.PHONE)
        )
        store.save(listOf(pcs[1]))
        store.save(pcs)
        assertEquals(pcs, store.load())
        assertFalse(damaged.exists())
        assertEquals(listOf("pcs.json"), folder.list()?.toList())
    }

    @Test
    fun `a file that is not JSON is kept as a copy`() {
        for (text in listOf("{\"pcs\":[", "[]", "", "{}", "{\"pcs\":5}")) {
            file.writeText(text)
            assertEquals(emptyList<KnownPc>(), store.load(), text)
            assertEquals(text, damaged.readText())
            damaged.delete()
        }
    }

    @Test
    fun `a wrong entry is left out and the others stay`() {
        val wrong = listOf(entry(id = "xyz"), entry(name = "5"), entry(name = "\"\""), entry(name = "\"a\\nb\""), entry(name = "\"${"n".repeat(65)}\""), "7")
        for (text in wrong) {
            assertEquals(listOf("b".repeat(64)), loaded(text, entry("b".repeat(64))).map { it.id }, text)
            assertTrue(damaged.delete(), text)
        }
    }

    @Test
    fun `a wrong permission counts as off`() {
        assertEquals(listOf(false, false), loaded(entry(gets = "\"true\""), entry("b".repeat(64), gets = "1")).map { it.getsFiles })
        assertTrue(damaged.exists())
        assertTrue(loaded(entry()).single().getsFiles)
    }

    @Test
    fun `a wrong address is left out and a wrong kind is a PC`() {
        for (address in listOf(entry(host = "example.com"), entry(host = "256.1.1.1"), entry(port = "0"), entry(port = "65536"), entry(port = "\"80\""))) {
            assertEquals(emptyList<PcAddress>(), loaded(address).single().addresses, address)
        }
        assertEquals(DeviceKind.PC, loaded(entry(kind = "\"tv\"")).single().kind)
        assertTrue(damaged.exists())
    }

    @Test
    fun `the same identifier counts once`() {
        assertEquals(1, loaded(entry(), entry()).size)
        assertTrue(damaged.exists())
    }

    @Test
    fun `control is stored, a file from before has it off and is not damaged, and a wrong value is off`() {
        store.save(listOf(KnownPc(id, "PC", controls = true)))
        assertTrue(store.load().single().controls)
        assertFalse(loaded(entry()).single().controls)
        assertFalse(damaged.exists())
        assertFalse(loaded(entry().dropLast(1) + ",\"controls\":\"true\"}").single().controls)
        assertTrue(damaged.exists())
    }

    @Test
    fun `clipboard and managing are stored, a file from before has them off and is not damaged, and a wrong value is off`() {
        fun flags(pc: KnownPc) = listOf(pc.getsClipboard, pc.sendsClipboard, pc.managesPhone)
        listOf("getsClipboard", "sendsClipboard", "managesPhone").forEachIndexed { index, name ->
            store.save(listOf(KnownPc(id, "PC", getsClipboard = index == 0, sendsClipboard = index == 1, managesPhone = index == 2)))
            assertEquals(List(3) { it == index }, flags(store.load().single()))
            assertFalse(damaged.exists())
            assertEquals(List(3) { it == index }, flags(loaded(entry().dropLast(1) + ",\"$name\":true}").single()))
            assertFalse(damaged.exists())
            assertEquals(List(3) { false }, flags(loaded(entry().dropLast(1) + ",\"$name\":1}").single()))
            assertTrue(damaged.delete())
        }
        assertEquals(List(3) { false }, flags(loaded(entry()).single()))
        assertFalse(damaged.exists())
    }

    @Test
    fun `photos are stored, a file from before has them off and is not damaged, and a wrong value is off or stopped`() {
        fun read(flags: String) = loaded(entry().dropLast(1) + flags + "}").single().content
        val all = ContentRights(seesPhotos = true, whileLocked = true, isStopped = true)
        for (rights in listOf(all, all.copy(isStopped = false), ContentRights(seesPhotos = true), ContentRights())) {
            store.save(listOf(KnownPc(id, "PC", content = rights)))
            assertEquals(rights, store.load().single().content)
        }
        assertEquals(ContentRights(), read(""))
        assertEquals(ContentRights(seesPhotos = true), read(""","seesPhotos":true,"photosWhileLocked":false,"photosStopped":false"""))
        assertFalse(damaged.exists())
        assertEquals(ContentRights(whileLocked = true), read(""","seesPhotos":1,"photosWhileLocked":true,"photosStopped":false"""))
        assertTrue(damaged.delete())
        assertEquals(ContentRights(seesPhotos = true), read(""","seesPhotos":true,"photosWhileLocked":"true","photosStopped":false"""))
        assertTrue(damaged.delete())
        assertEquals(ContentRights(seesPhotos = true, isStopped = true), read(""","seesPhotos":true,"photosWhileLocked":false,"photosStopped":0"""))
        assertTrue(damaged.delete())
        assertEquals(ContentRights(seesPhotos = true, isStopped = true), read(""","seesPhotos":true,"photosWhileLocked":false"""))
        assertTrue(damaged.delete())
    }

    @Test
    fun `notifications and player are stored, a file from before has them off and is not damaged, and a wrong value is off`() {
        val all = mapOf(
            "getsNotices" to MirrorRights(getsNotices = true), "repliesToNotices" to MirrorRights(repliesToNotices = true),
            "showsNotices" to MirrorRights(showsNotices = true), "controlsPlayer" to MirrorRights(controlsPlayer = true)
        )
        for ((name, rights) in all) {
            store.save(listOf(KnownPc(id, "PC", mirror = rights)))
            assertEquals(rights, store.load().single().mirror)
            assertEquals(rights, loaded(entry().dropLast(1) + ",\"$name\":true}").single().mirror)
            assertFalse(damaged.exists())
            assertEquals(MirrorRights(), loaded(entry().dropLast(1) + ",\"$name\":\"true\"}").single().mirror)
            assertTrue(damaged.delete())
        }
        assertEquals(MirrorRights(), loaded(entry()).single().mirror)
        assertFalse(damaged.exists())
    }
}
