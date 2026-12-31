package io.github.hlgaukll.lazycontrol.pages.notices

import io.github.hlgaukll.lazycontrol.Messages
import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PhoneLink
import java.io.IOException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class MirrorModel(
    private val scope: CoroutineScope,
    private val link: PhoneLink,
    private val preferences: Preferences,
    isListening: Flow<Boolean>,
    private val isSupported: Boolean,
    private val hasAccess: () -> Boolean,
    private val messages: Messages
) : MirrorActions {
    private val isGiven = MutableStateFlow(hasAccess())

    val state: StateFlow<MirrorState> = combine(link.paired, isListening, isGiven, preferences.choices) { pcs, isOn, given, choices ->
        MirrorState(pcs, isSupported, isOn || given, choices.notices.hasCheckedApps)
    }.stateIn(scope, SharingStarted.WhileSubscribed(), MirrorState())

    override fun allow(pcId: String, right: MirrorRight, isAllowed: Boolean) {
        scope.launch {
            try {
                link.allowMirror(pcId) { right.change(it, isAllowed) }
            } catch (_: IOException) {
                messages.tell(R.string.settings_not_saved)
            }
        }
    }

    override fun confirmApps(pcId: String?, right: MirrorRight?) {
        preferences.changeNotices { it.copy(hasCheckedApps = true) }
        if (pcId != null && right != null) allow(pcId, right, true)
    }

    override fun checkAccess() {
        isGiven.value = hasAccess()
    }

    override fun accessPageMissing() = messages.tell(R.string.mirror_no_page)

    override fun noticesRefused() = preferences.noticesRefused()
}
