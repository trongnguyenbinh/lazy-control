package io.github.hlgaukll.lazycontrol.pages.files

import android.net.Uri
import io.github.hlgaukll.lazycontrol.Messages
import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.Sending
import io.github.hlgaukll.lazycontrol.background.Upkeep
import io.github.hlgaukll.lazycontrol.connection.PhoneLink
import io.github.hlgaukll.lazycontrol.connection.TransferDesk
import io.github.hlgaukll.lazycontrol.pages.nameOf
import io.github.hlgaukll.lazycontrol.pages.receiversOf
import io.github.hlgaukll.lazycontrol.pages.rowsOf
import io.github.hlgaukll.lazycontrol.remote.ChoiceGuard
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class FilesModel(
    private val scope: CoroutineScope,
    link: PhoneLink,
    private val desk: TransferDesk,
    private val preferences: Preferences,
    private val upkeep: Upkeep,
    private val sending: Sending,
    private val guard: ChoiceGuard,
    private val messages: Messages
) : FilesActions {
    val state: StateFlow<FilesState> = combine(link.paired, desk.view, preferences.choices) { pcs, view, choices ->
        FilesState(
            choices.isFilesOn,
            receiversOf(view.receivers, pcs),
            view.shelf.map { ShelfRow(it, nameOf(it.pcId, pcs)) },
            rowsOf(view.transfers, pcs)
        )
    }.stateIn(scope, SharingStarted.WhileSubscribed(), FilesState())

    override fun setOn(isOn: Boolean) = preferences.setFiles(isOn)

    override fun noticesRefused() = preferences.noticesRefused()

    override fun beforeChoosing() {
        guard.begin()
        upkeep.beginChoosing()
    }

    override fun nothingChosen() = upkeep.endChoosing()

    override fun sendFiles(pcId: String, addresses: List<Uri>) {
        sendChosen { sending.files(pcId, addresses) }
    }

    override fun sendFolder(pcId: String, tree: Uri) {
        sendChosen { sending.folder(pcId, tree) }
    }

    private fun sendChosen(send: suspend () -> Unit) {
        if (guard.isSafe) {
            scope.launch { send() }
        } else {
            upkeep.endChoosing()
            messages.tell(R.string.control_choice_refused)
        }
    }

    override fun pause(number: Int) = desk.pause(number)

    override fun resume(number: Int) = desk.resume(number)

    override fun cancel(number: Int) = desk.cancel(number)

    override fun hide(number: Int) = desk.hide(number)

    override fun fetch(shelfNumber: Int) = desk.fetch(shelfNumber)

    override fun removeFromShelf(shelfNumber: Int) = desk.removeFromShelf(shelfNumber)
}
