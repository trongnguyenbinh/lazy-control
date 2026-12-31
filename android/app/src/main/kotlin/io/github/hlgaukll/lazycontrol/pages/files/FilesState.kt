package io.github.hlgaukll.lazycontrol.pages.files

import android.net.Uri
import io.github.hlgaukll.lazycontrol.connection.ShelfItem
import io.github.hlgaukll.lazycontrol.pages.Receiver
import io.github.hlgaukll.lazycontrol.pages.TransferActions
import io.github.hlgaukll.lazycontrol.pages.TransferRow

data class ShelfRow(val item: ShelfItem, val pcName: String)

data class FilesState(
    val isOn: Boolean = false,
    val receivers: List<Receiver> = emptyList(),
    val shelf: List<ShelfRow> = emptyList(),
    val transfers: List<TransferRow> = emptyList()
)

interface FilesActions : TransferActions {
    fun setOn(isOn: Boolean)

    fun noticesRefused()

    fun beforeChoosing()

    fun nothingChosen()

    fun sendFiles(pcId: String, addresses: List<Uri>)

    fun sendFolder(pcId: String, tree: Uri)

    fun fetch(shelfNumber: Int)

    fun removeFromShelf(shelfNumber: Int)
}
