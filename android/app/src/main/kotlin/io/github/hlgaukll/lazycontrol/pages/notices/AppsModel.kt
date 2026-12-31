package io.github.hlgaukll.lazycontrol.pages.notices

import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.notices.InstalledApp
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class AppsModel(private val scope: CoroutineScope, private val preferences: Preferences, private val list: suspend () -> List<InstalledApp>) : AppsActions {
    private val installed = MutableStateFlow<List<InstalledApp>?>(null)

    val rows: StateFlow<List<AppRow>?> = combine(installed, preferences.choices) { apps, choices ->
        apps?.let { AppRow.of(it, choices.notices.hiddenApps) }
    }.stateIn(scope, SharingStarted.WhileSubscribed(), null)

    override fun load() {
        scope.launch { installed.value = list() }
    }

    override fun send(app: AppRow, isSent: Boolean) =
        preferences.changeNotices { it.copy(hiddenApps = if (isSent) it.hiddenApps - app.id else it.hiddenApps + (app.id to app.name)) }
}
