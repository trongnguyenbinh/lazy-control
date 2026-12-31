package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.storage.Choices
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn

class TelexSetting(scope: CoroutineScope, choices: StateFlow<Choices>, private val isVietnamese: () -> Boolean) {
    private val isLanguageVietnamese = MutableStateFlow(isVietnamese())

    val isOn: StateFlow<Boolean> = combine(choices, isLanguageVietnamese) { chosen, isDefault -> chosen.isTelexOn ?: isDefault }
        .stateIn(scope, SharingStarted.Eagerly, choices.value.isTelexOn ?: isLanguageVietnamese.value)

    fun languageChanged() {
        isLanguageVietnamese.value = isVietnamese()
    }
}
