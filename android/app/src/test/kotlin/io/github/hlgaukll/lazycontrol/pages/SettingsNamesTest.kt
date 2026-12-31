package io.github.hlgaukll.lazycontrol.pages

import io.github.hlgaukll.lazycontrol.pages.control.SettingsNames
import io.github.hlgaukll.lazycontrol.pages.control.settingsNamesOf
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class SettingsNamesTest {
    @Test
    fun `a Samsung device has the names of Samsung in any case`() {
        assertEquals(SettingsNames.SAMSUNG, settingsNamesOf("samsung"))
        assertEquals(SettingsNames.SAMSUNG, settingsNamesOf("Samsung"))
        assertEquals(SettingsNames.SAMSUNG, settingsNamesOf("SAMSUNG"))
    }

    @Test
    fun `every other device has the names of Android`() {
        assertEquals(SettingsNames.ANDROID, settingsNamesOf("Google"))
        assertEquals(SettingsNames.ANDROID, settingsNamesOf("unknown"))
        assertEquals(SettingsNames.ANDROID, settingsNamesOf(""))
    }
}
