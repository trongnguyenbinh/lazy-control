package io.github.hlgaukll.lazycontrol.pages

import android.text.format.Formatter
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.TransferItem

interface TransferActions {
    fun pause(number: Int)

    fun resume(number: Int)

    fun cancel(number: Int)

    fun hide(number: Int)
}

data class TransferRow(val item: TransferItem, val pcName: String)

@Composable
internal fun TransferEntry(row: TransferRow, actions: TransferActions?) = Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
    val item = row.item
    val title = titleOf(item.name, item.count)
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(
            painterResource(if (item.isIncoming) R.drawable.ic_incoming else R.drawable.ic_outgoing),
            contentDescription = null,
            tint = MaterialTheme.colorScheme.secondary
        )
        Column(Modifier.weight(1f)) {
            Text(title, maxLines = 2, overflow = TextOverflow.Ellipsis, style = MaterialTheme.typography.bodyLarge)
            Hint(stringResource(if (item.isIncoming) R.string.files_from else R.string.files_to, row.pcName))
        }
        if (actions != null) TransferButtons(item, title, actions)
    }
    Text(stringResource(textOf(item)), style = MaterialTheme.typography.bodyMedium)
    if (!item.isEnded && item.totalBytes > 0) {
        LinearProgressIndicator(progress = { item.progress }, modifier = Modifier.fillMaxWidth())
        Hint(stringResource(R.string.files_progress, sizeOf(item.doneBytes), sizeOf(item.totalBytes)))
    }
    troubleOf(item)?.let {
        Text(stringResource(it, sizeOf(item.neededBytes)), color = LocalTones.current.error, style = MaterialTheme.typography.bodyMedium)
    }
    if (item.missing.isNotEmpty()) {
        val names = MissingNames.of(item.missing)
        val text = if (item.isIncoming) R.string.files_missing else R.string.files_left_out
        Hint(stringResource(text, titleOf(names.shown, names.others + 1)))
    }
}

@Composable
internal fun titleOf(name: String, count: Int): String =
    if (count <= 1) name else pluralStringResource(R.plurals.files_name_and_others, count - 1, name, count - 1)

@Composable
private fun TransferButtons(item: TransferItem, title: String, actions: TransferActions) {
    if (item.canPause) IconAction(R.drawable.ic_pause, named(R.string.files_pause, title)) { actions.pause(item.number) }
    if (item.canResume) IconAction(R.drawable.ic_resume, named(R.string.files_resume, title)) { actions.resume(item.number) }
    if (item.isEnded) {
        IconAction(R.drawable.ic_remove, named(R.string.files_hide, title)) { actions.hide(item.number) }
    }
    if (item.canCancel) {
        IconAction(R.drawable.ic_cancel, named(R.string.cancel, title)) { actions.cancel(item.number) }
    }
}

@Composable
internal fun named(action: Int, target: String): String = stringResource(R.string.files_action, stringResource(action), target)

@Composable
private fun sizeOf(bytes: Long): String = Formatter.formatShortFileSize(LocalContext.current, bytes)
