package io.github.hlgaukll.lazycontrol.connection

import io.github.hlgaukll.lazycontrol.files.FileSource
import kotlinx.coroutines.flow.StateFlow

enum class Work { NONE, PAUSED, WAITING, WORKING }

enum class SendOutcome { STARTED, UNAVAILABLE, TOO_MANY }

data class ShelfItem(val number: Int, val pcId: String, val name: String, val count: Int, val isFetching: Boolean)

data class DeskView(
    val transfers: List<TransferItem> = emptyList(),
    val shelf: List<ShelfItem> = emptyList(),
    val receivers: Set<String> = emptySet(),
    val work: Work = Work.NONE
)

interface TransferDesk {
    val view: StateFlow<DeskView>

    suspend fun send(pcId: String, source: FileSource): SendOutcome

    fun pause(number: Int)

    fun resume(number: Int)

    fun cancel(number: Int)

    fun hide(number: Int)

    fun fetch(shelfNumber: Int)

    fun removeFromShelf(shelfNumber: Int)
}
