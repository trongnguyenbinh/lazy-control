package io.github.hlgaukll.lazycontrol.storage

import java.io.File
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.io.TempDir

class SettingsTest {
    @TempDir
    lateinit var folder: File
    private val file get() = File(folder, "settings.json")
    private val settings get() = Settings(ChoicesFile(SafeFile(file)))

    @Test
    fun `everything is off at first`() {
        assertEquals(Choices(false, false, false), settings.choices.value)
        assertFalse(File(folder, "settings.json.damaged").exists())
    }

    @Test
    fun `a change is there after a restart`() {
        assertTrue(settings.change { it.copy(isFilesOn = true) })
        assertEquals(Choices(true, false, false), settings.choices.value)
    }

    @Test
    fun `a wrong value is off and a copy is kept`() {
        file.writeText("""{"files":"true","stayConnected":true,"toldNoNotices":0}""")
        assertEquals(Choices(false, true, false), settings.choices.value)
        assertTrue(File(folder, "settings.json.damaged").exists())
    }

    @Test
    fun `a change that cannot be saved is not taken`() {
        val current = settings
        folder.deleteRecursively()
        assertFalse(current.change { it.copy(isFilesOn = true) })
        assertFalse(current.choices.value.isFilesOn)
    }

    @Test
    fun `a stop of control is there after a restart until it is taken back`() {
        assertTrue(settings.change { it.copy(isControlStopped = true) })
        assertTrue(settings.choices.value.isControlStopped)
        assertTrue(settings.change { it.copy(isControlStopped = false) })
        assertFalse(settings.choices.value.isControlStopped)
    }

    @Test
    fun `a file from before has no stop, and a stop that cannot be read counts as stopped`() {
        file.writeText("""{"files":true,"stayConnected":true,"toldNoNotices":true}""")
        assertFalse(settings.choices.value.isControlStopped)
        assertFalse(File(folder, "settings.json.damaged").exists())
        for (text in listOf("", "{", """{"files":true,"stayConnected":true,"toldNoNotices":true,"controlStopped":"no"}""")) {
            file.writeText(text)
            assertTrue(settings.choices.value.isControlStopped, text)
            assertTrue(File(folder, "settings.json.damaged").delete(), text)
        }
    }

    @Test
    fun `Telex is not chosen at first and in a file from before, and a choice is there after a restart`() {
        assertEquals(null, settings.choices.value.isTelexOn)
        file.writeText("""{"files":true,"stayConnected":true,"toldNoNotices":true,"controlStopped":false}""")
        assertEquals(null, settings.choices.value.isTelexOn)
        assertFalse(File(folder, "settings.json.damaged").exists())
        for (isOn in listOf(true, false)) {
            assertTrue(settings.change { it.copy(isTelexOn = isOn) })
            assertEquals(isOn, settings.choices.value.isTelexOn)
        }
    }

    @Test
    fun `a wrong choice of Telex counts as not chosen and a copy is kept`() {
        file.writeText("""{"files":true,"stayConnected":true,"toldNoNotices":true,"controlStopped":false,"telex":"on"}""")
        assertEquals(Choices(true, true, true), settings.choices.value)
        assertTrue(File(folder, "settings.json.damaged").exists())
    }

    @Test
    fun `speed and direction of each PC are there after a restart`() {
        val pads = mapOf("a" to PadChoice(25, true), "b" to PadChoice(400, false))
        assertTrue(settings.change { it.copy(pads = pads) })
        assertEquals(pads, settings.choices.value.pads)
        assertFalse(File(folder, "settings.json.damaged").exists())
    }

    @Test
    fun `a wrong speed or direction counts as not chosen and a copy is kept`() {
        val start = """{"files":true,"stayConnected":true,"toldNoNotices":true,"controlStopped":false,"pads":"""
        for (pads in listOf("""{"a":{"speed":24,"reversed":true}}""", """{"a":{"speed":401,"reversed":true}}""", """{"a":{"speed":100}}""", """{"a":1}""", "[]")) {
            file.writeText("$start$pads}")
            assertEquals(Choices(true, true, true), settings.choices.value, pads)
            assertTrue(File(folder, "settings.json.damaged").delete(), pads)
        }
    }

    @Test
    fun `the choices for notifications are there after a restart, and a file from before has the first ones`() {
        file.writeText("""{"files":true,"stayConnected":true,"toldNoNotices":true,"controlStopped":false}""")
        assertEquals(NoticeChoices(false, emptyMap(), true, true, false), settings.choices.value.notices)
        assertFalse(File(folder, "settings.json.damaged").exists())
        for (notices in listOf(NoticeChoices(true, mapOf("b" to "Bank"), false, false, true), NoticeChoices(hasCheckedApps = true))) {
            assertTrue(settings.change { it.copy(notices = notices) })
            assertEquals(notices, settings.choices.value.notices)
        }
        assertFalse(File(folder, "settings.json.damaged").exists())
    }

    @Test
    fun `lost choices for notifications keep apps hidden or send nothing until the list is confirmed again`() {
        val start = """{"files":true,"stayConnected":true,"toldNoNotices":true,"controlStopped":false,"notices":"""
        val flags = """"checkedApps":true,"hidesTextWhileLocked":false,"followsDoNotDisturb":false,"showsPlayers":true"""
        val cases = mapOf(
            "5" to NoticeChoices(),
            "{$flags}" to NoticeChoices(false, emptyMap(), false, false, true),
            """{$flags,"hiddenApps":[]}""" to NoticeChoices(false, emptyMap(), false, false, true),
            """{$flags,"hiddenApps":{"b":1}}""" to NoticeChoices(true, mapOf("b" to "b"), false, false, true),
            """{"checkedApps":1,"hidesTextWhileLocked":"no","followsDoNotDisturb":0,"showsPlayers":null,"hiddenApps":{}}""" to NoticeChoices()
        )
        for ((text, expected) in cases) {
            file.writeText("$start$text}")
            assertEquals(expected, settings.choices.value.notices, text)
            assertTrue(File(folder, "settings.json.damaged").delete(), text)
        }
    }
}
