package io.github.hlgaukll.lazycontrol.pages

import androidx.annotation.StringRes
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PairingOutcome
import io.github.hlgaukll.lazycontrol.connection.PcStatus
import io.github.hlgaukll.lazycontrol.connection.TransferItem
import io.github.hlgaukll.lazycontrol.connection.TransferStatus
import io.github.hlgaukll.lazycontrol.connection.Trouble

@StringRes
internal fun textOf(status: PcStatus): Int = when (status) {
    PcStatus.PAIR_AGAIN -> R.string.status_pair_again
    PcStatus.OFFLINE -> R.string.status_offline
    PcStatus.NO_FILES -> R.string.status_no_files
    PcStatus.FILES_OFF -> R.string.status_files_off
    PcStatus.OLDER -> R.string.status_older
    PcStatus.NEWER -> R.string.status_newer
    PcStatus.CONNECTED -> R.string.status_connected
}

@StringRes
internal fun textOf(item: TransferItem): Int = if (item.isPublishing) R.string.state_publishing else textOf(item.status)

@StringRes
private fun textOf(status: TransferStatus): Int = when (status) {
    TransferStatus.PREPARING -> R.string.state_preparing
    TransferStatus.OFFERED -> R.string.state_offered
    TransferStatus.WAITING -> R.string.state_waiting
    TransferStatus.RUNNING -> R.string.state_running
    TransferStatus.PAUSED -> R.string.state_paused
    TransferStatus.DONE -> R.string.state_done
    TransferStatus.FAILED -> R.string.state_failed
    TransferStatus.REFUSED -> R.string.state_refused
    TransferStatus.CANCELLED -> R.string.state_cancelled
}

@StringRes
internal fun troubleOf(item: TransferItem): Int? = when (item.trouble) {
    Trouble.NO_SPACE -> R.string.problem_no_space
    Trouble.STORAGE_FULL -> R.string.problem_storage_full
    Trouble.STORAGE_UNAVAILABLE -> R.string.problem_storage_unavailable
    Trouble.GONE -> R.string.problem_gone
    Trouble.RULES_BROKEN -> R.string.problem_invalid_list
    Trouble.NO_ANSWER -> R.string.problem_no_answer
    Trouble.FILES_MISSING -> R.string.problem_files_missing
    null -> if (item.status == TransferStatus.FAILED) R.string.problem_see_other else null
}

@StringRes
internal fun textOf(outcome: PairingOutcome): Int? = when (outcome) {
    PairingOutcome.PAIRED, PairingOutcome.CANCELLED -> null
    PairingOutcome.BUSY -> R.string.pairing_busy
    PairingOutcome.FAILED -> R.string.pairing_failed
}
