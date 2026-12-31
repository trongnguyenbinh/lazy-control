package io.github.hlgaukll.lazycontrol.connection

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardAnswer
import io.github.hlgaukll.lazycontrol.link.ContentRights
import io.github.hlgaukll.lazycontrol.link.MirrorRights
import io.github.hlgaukll.lazycontrol.notices.ViewerAnswer

enum class PcStatus { PAIR_AGAIN, OFFLINE, NO_FILES, FILES_OFF, OLDER, NEWER, CONNECTED }

data class PcSession(
    val version: Int,
    val hasFilesOn: Boolean,
    val clipboard: ClipboardAnswer = ClipboardAnswer.WAITING,
    val notices: ViewerAnswer = ViewerAnswer.WAITING
)

data class PairedPc(
    val id: String,
    val name: String,
    val getsFiles: Boolean = false,
    val sendsFiles: Boolean = false,
    val session: PcSession? = null,
    val mustPairAgain: Boolean = false,
    val controls: Boolean = false,
    val getsClipboard: Boolean = false,
    val sendsClipboard: Boolean = false,
    val managesPhone: Boolean = false,
    val mirror: MirrorRights = MirrorRights(),
    val content: ContentRights = ContentRights()
) {
    val isConnected: Boolean get() = session != null
    val takesClipboard: Boolean get() = getsClipboard && session?.clipboard == ClipboardAnswer.TAKES
    val isTooOldForControl: Boolean get() = session != null && session.version < FIRST_WITH_CONTROL
    val isTooOldToManage: Boolean
        get() = session != null && (session.version < FIRST_WITH_MANAGING || session.clipboard == ClipboardAnswer.MISSING)

    val isTooOldForNotices: Boolean
        get() = session != null && (session.version < FIRST_WITH_CONTROL || session.notices == ViewerAnswer.MISSING)

    fun status(isFilesOnHere: Boolean): PcStatus = when {
        session == null -> if (mustPairAgain) PcStatus.PAIR_AGAIN else PcStatus.OFFLINE
        session.version < FIRST_WITH_FILES -> PcStatus.NO_FILES
        isFilesOnHere && !session.hasFilesOn -> PcStatus.FILES_OFF
        session.version < OWN_VERSION -> PcStatus.OLDER
        session.version > OWN_VERSION -> PcStatus.NEWER
        else -> PcStatus.CONNECTED
    }

    private companion object {
        const val FIRST_WITH_FILES = 2
        const val FIRST_WITH_MANAGING = 3
        const val FIRST_WITH_CONTROL = 4
        const val OWN_VERSION = 4
    }
}
