package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.storage.Choices
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class TelexSettingTest {
    private val choices = MutableStateFlow(Choices())
    private var isVietnamese = true
    private val scope = CoroutineScope(Dispatchers.Unconfined)

    @Test
    fun `until the user chooses, Telex follows the language of the app`() {
        val telex = TelexSetting(scope, choices) { isVietnamese }
        assertTrue(telex.isOn.value)
        isVietnamese = false
        telex.languageChanged()
        assertFalse(telex.isOn.value)
    }

    @Test
    fun `the choice of the user stays in every language`() {
        val telex = TelexSetting(scope, choices) { isVietnamese }
        choices.value = Choices(isTelexOn = false)
        assertFalse(telex.isOn.value)
        choices.value = Choices(isTelexOn = true)
        isVietnamese = false
        telex.languageChanged()
        assertTrue(telex.isOn.value)
    }
}
