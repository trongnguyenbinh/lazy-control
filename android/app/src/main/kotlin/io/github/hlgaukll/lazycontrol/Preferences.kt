package io.github.hlgaukll.lazycontrol

import io.github.hlgaukll.lazycontrol.storage.Choices
import io.github.hlgaukll.lazycontrol.storage.NoticeChoices
import io.github.hlgaukll.lazycontrol.storage.PadChoice
import io.github.hlgaukll.lazycontrol.storage.Settings
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.launch

class Preferences(
    private val scope: CoroutineScope,
    private val settings: Settings,
    private val messages: Messages,
    private val saving: CoroutineDispatcher = Dispatchers.IO.limitedParallelism(1)
) {
    val choices: StateFlow<Choices> = settings.choices

    fun setFiles(isOn: Boolean) = change { it.copy(isFilesOn = isOn) }

    fun setStayingConnected(isOn: Boolean) = change { it.copy(isStayingConnected = isOn) }

    fun setControlStopped(isStopped: Boolean) = change { it.copy(isControlStopped = isStopped) }

    fun setTelex(isOn: Boolean) = change { it.copy(isTelexOn = isOn) }

    fun changePad(pcId: String, change: (PadChoice) -> PadChoice) =
        change { it.copy(pads = it.pads + (pcId to change(it.pads[pcId] ?: PadChoice()))) }

    fun keepPadsOf(pcIds: Set<String>) {
        if (choices.value.pads.keys.any { it !in pcIds }) change { it.copy(pads = it.pads.filterKeys { id -> id in pcIds }) }
    }

    fun changeNotices(change: (NoticeChoices) -> NoticeChoices) = change { it.copy(notices = change(it.notices)) }

    fun noticesRefused() {
        if (choices.value.hasToldNoNotices) return
        messages.tell(R.string.notice_refused)
        change { it.copy(hasToldNoNotices = true) }
    }

    private fun change(change: (Choices) -> Choices) {
        scope.launch(saving) { if (!settings.change(change)) messages.tell(R.string.settings_not_saved) }
    }
}
