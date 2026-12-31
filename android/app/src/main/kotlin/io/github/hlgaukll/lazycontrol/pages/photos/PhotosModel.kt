package io.github.hlgaukll.lazycontrol.pages.photos

import io.github.hlgaukll.lazycontrol.Messages
import io.github.hlgaukll.lazycontrol.Preferences
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PhoneLink
import io.github.hlgaukll.lazycontrol.link.ContentRights
import io.github.hlgaukll.lazycontrol.look.ContentAccess
import io.github.hlgaukll.lazycontrol.look.PhoneContent
import java.io.IOException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class PhotosModel(
    private val scope: CoroutineScope,
    private val link: PhoneLink,
    private val preferences: Preferences,
    private val content: PhoneContent,
    private val readAccess: () -> ContentAccess,
    isControlled: Flow<Boolean>,
    private val messages: Messages
) : PhotosActions {
    private val access = MutableStateFlow(readAccess())

    val state: StateFlow<PhotosState> =
        combine(link.paired, access, content.stopped, content.lookers, isControlled) { pcs, given, stopped, lookers, isBusy ->
            PhotosState(pcs, content.hasPhotos, given.photos, given.canShowNotice, stopped, lookers, isBusy)
        }.stateIn(scope, SharingStarted.WhileSubscribed(), PhotosState())

    override fun allow(pcId: String, whileLocked: Boolean, getsFiles: Boolean) = save {
        link.allowContent(pcId) { ContentRights(seesPhotos = true, whileLocked = whileLocked) }
        content.allowAgain(pcId)
        if (getsFiles) {
            link.allow(pcId, true, link.paired.value.any { it.id == pcId && it.sendsFiles })
            preferences.setFiles(true)
        }
    }

    override fun setWhileLocked(pcId: String, isAllowed: Boolean) = save {
        link.allowContent(pcId) { it.copy(whileLocked = isAllowed && it.seesPhotos) }
    }

    override fun forbid(pcId: String) = save { link.allowContent(pcId) { it.copy(seesPhotos = false, whileLocked = false) } }

    override fun stop(pcId: String) {
        content.stop(pcId)
        save { link.allowContent(pcId) { it.copy(isStopped = true) } }
    }

    override fun allowAgain(pcId: String) = save {
        link.allowContent(pcId) { it.copy(isStopped = false) }
        content.allowAgain(pcId)
    }

    override fun check() {
        access.value = readAccess()
        content.refresh()
    }

    private fun save(change: suspend () -> Unit) {
        scope.launch {
            try {
                change()
            } catch (_: IOException) {
                messages.tell(R.string.settings_not_saved)
            }
        }
    }
}
