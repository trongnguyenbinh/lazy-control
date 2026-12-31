package io.github.hlgaukll.lazycontrol.pages.control

import io.github.hlgaukll.lazycontrol.Messages
import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PhoneLink
import io.github.hlgaukll.lazycontrol.remote.RemoteControl
import java.io.IOException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class ControlModel(
    private val scope: CoroutineScope,
    private val link: PhoneLink,
    private val preferences: Preferences,
    private val remote: RemoteControl,
    telex: StateFlow<Boolean>,
    private val messages: Messages
) : ControlActions {
    val state: StateFlow<ControlState> = combine(
        link.paired, remote.isServiceOn, remote.view, preferences.choices, telex
    ) { pcs, isOn, view, choices, isTelexOn ->
        ControlState(pcs, isOn, view.isStopped, choices.isStayingConnected, isTelexOn)
    }.stateIn(scope, SharingStarted.WhileSubscribed(), ControlState())

    override fun allowControl(pcId: String, isAllowed: Boolean) {
        scope.launch {
            try {
                link.allowControl(pcId, isAllowed)
            } catch (_: IOException) {
                messages.tell(R.string.settings_not_saved)
            }
        }
    }

    override fun allowAgain() {
        if (!remote.allowAgain()) messages.tell(R.string.control_not_yet)
    }

    override fun setStayingConnected(isOn: Boolean) = preferences.setStayingConnected(isOn)

    override fun setTelex(isOn: Boolean) = preferences.setTelex(isOn)

    override fun noticesRefused() = preferences.noticesRefused()
}
