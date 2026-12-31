package io.github.hlgaukll.lazycontrol.pages.general

import io.github.hlgaukll.lazycontrol.Preferences
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.stateIn

class GeneralModel(scope: CoroutineScope, private val preferences: Preferences, name: () -> String, version: String) : GeneralActions {
    val state: StateFlow<GeneralState> = preferences.choices.map { GeneralState(name(), version, it.isStayingConnected) }
        .stateIn(scope, SharingStarted.WhileSubscribed(), GeneralState())

    override fun setStayingConnected(isOn: Boolean) = preferences.setStayingConnected(isOn)

    override fun noticesRefused() = preferences.noticesRefused()
}
