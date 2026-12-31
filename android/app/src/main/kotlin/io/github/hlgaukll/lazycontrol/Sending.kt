package io.github.hlgaukll.lazycontrol

import android.content.ContentResolver
import android.net.Uri
import io.github.hlgaukll.lazycontrol.background.Upkeep
import io.github.hlgaukll.lazycontrol.connection.SendOutcome
import io.github.hlgaukll.lazycontrol.connection.TransferDesk
import io.github.hlgaukll.lazycontrol.connection.reaches
import io.github.hlgaukll.lazycontrol.content.PickedFiles
import io.github.hlgaukll.lazycontrol.content.PickedFolder
import io.github.hlgaukll.lazycontrol.files.FileSource
import java.io.IOException

class Sending(
    private val resolver: ContentResolver,
    private val upkeep: Upkeep,
    private val desk: TransferDesk,
    private val messages: Messages
) {
    suspend fun files(pcId: String, addresses: List<Uri>): Boolean =
        upkeep.whileSending(addresses) { send(pcId) { PickedFiles.of(resolver, addresses) } }

    suspend fun folder(pcId: String, tree: Uri): Boolean = upkeep.whileSending(listOf(tree), isFolder = true) {
        send(pcId) {
            messages.tell(R.string.files_reading_folder)
            PickedFolder.of(resolver, tree)
        }
    }

    suspend fun namesOf(addresses: List<Uri>): List<String> = PickedFiles.namesOf(resolver, addresses)

    private suspend fun send(pcId: String, open: suspend () -> FileSource): Boolean {
        if (!isReached(pcId)) {
            messages.tell(R.string.files_not_sent)
            return false
        }
        val source = try {
            open()
        } catch (_: IOException) {
            messages.tell(R.string.files_not_read)
            return false
        }
        val outcome = desk.send(pcId, source)
        if (outcome == SendOutcome.STARTED) return true
        source.close()
        messages.tell(if (outcome == SendOutcome.TOO_MANY) R.string.files_too_many else R.string.files_not_sent)
        return false
    }

    private suspend fun isReached(pcId: String): Boolean {
        if (pcId in desk.view.value.receivers) return true
        messages.tell(R.string.share_waiting)
        return desk.view.reaches(pcId, WAITING_LIMIT)
    }

    private companion object {
        const val WAITING_LIMIT = 15_000L
    }
}
