package io.github.hlgaukll.lazycontrol.pages.remote

import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PhoneLink
import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.steering.PcKey
import io.github.hlgaukll.lazycontrol.steering.Shortcut
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs
import io.github.hlgaukll.lazycontrol.steering.SteeringView
import io.github.hlgaukll.lazycontrol.storage.Choices
import io.github.hlgaukll.lazycontrol.storage.PadChoice
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

class RemoteModel(
    scope: CoroutineScope,
    private val link: PhoneLink,
    val input: SteeredPcs,
    private val preferences: Preferences,
    private val clock: Clock
) {
    private data class Page(val state: RemoteState = RemoteState(), val isShown: Boolean = false, val hasFocus: Boolean = false)

    private val page = MutableStateFlow(Page())

    val state: StateFlow<RemoteState> =
        combine(link.paired, input.view, preferences.choices, page, ::stateOf).stateIn(scope, SharingStarted.Eagerly, RemoteState())

    init {
        scope.launch {
            state.collect {
                forgetRemovedPc()
                aim()
            }
        }
        scope.launch { link.loadedPcs.collect { known -> preferences.keepPadsOf(known.map { it.id }.toSet()) } }
        scope.launch { input.view.collect { view -> view.usedId?.let { id -> change { copy(chosenId = id) } } } }
        scope.launch { input.enters.collect { if (page.value.state.isPassword) setPassword(false) } }
    }

    fun setShown(isShown: Boolean) {
        page.update { it.copy(isShown = isShown) }
        if (isShown && page.value.state.tab == RemoteTab.KEYBOARD) input.openText()
        aim()
    }

    fun setFocused(hasFocus: Boolean) {
        page.update { it.copy(hasFocus = hasFocus) }
        aim()
    }

    fun close() {
        closeText()
        setShown(false)
    }

    fun choose(pcId: String) {
        if (page.value.state.isPassword && pcId != current().chosen?.id) setPassword(false)
        change { copy(chosenId = pcId) }
    }

    fun setTab(tab: RemoteTab) {
        if (tab == page.value.state.tab) return
        closeText()
        input.releaseLatches()
        change { copy(tab = tab) }
        if (tab == RemoteTab.KEYBOARD) input.openText()
    }

    fun setSpeed(percent: Int) = changePad { it.copy(speed = percent) }

    fun setReversed(isReversed: Boolean) = changePad { it.copy(isReversed = isReversed) }

    fun setLettersAtOnce(isOn: Boolean) = change { copy(sendsLettersAtOnce = isOn) }

    fun setPassword(isOn: Boolean) {
        input.setSecret(isOn)
        change { copy(isPassword = isOn) }
    }

    fun setGoogleSlides(isOn: Boolean) = change { copy(isGoogleSlides = isOn) }

    fun startPresentation() {
        if (page.value.state.isGoogleSlides) input.send(Shortcut.START_GOOGLE_SLIDES) else input.tap(PcKey.F5)
        change { copy(startedAt = clock.milliseconds()) }
    }

    fun endPresentation() {
        input.tap(PcKey.ESCAPE)
        change { copy(startedAt = null) }
    }

    fun typed(text: String, finished: Int) {
        val own = page.value.state
        input.typed(text, if (own.isPassword || own.sendsLettersAtOnce) text.length else finished)
    }

    fun enter() = input.enter()

    private fun closeText() {
        if (!page.value.state.isPassword) return input.closeText()
        setPassword(false)
        input.hideText()
    }

    private fun forgetRemovedPc() {
        val now = current()
        if (now.chosenId == null || now.chosen?.id == now.chosenId) return
        if (now.isPassword) setPassword(false)
        input.forgetText()
        change { copy(chosenId = null) }
    }

    private fun changePad(change: (PadChoice) -> PadChoice) {
        current().chosen?.let { preferences.changePad(it.id, change) }
    }

    private fun change(change: RemoteState.() -> RemoteState) {
        page.update { it.copy(state = it.state.change()) }
        aim()
    }

    private fun aim() {
        val now = current()
        input.setPad(now.pad.speed / FULL, now.pad.isReversed)
        input.aim(now.chosen?.id?.takeIf { now.isOpen })
    }

    private fun current() = stateOf(link.paired.value, input.view.value, preferences.choices.value, page.value)

    private fun stateOf(pcs: List<PairedPc>, view: SteeringView, choices: Choices, page: Page) =
        page.state.copy(pcs = pcs, view = view, pads = choices.pads, isOpen = page.isShown && page.hasFocus)

    private companion object {
        const val FULL = 100.0
    }
}
