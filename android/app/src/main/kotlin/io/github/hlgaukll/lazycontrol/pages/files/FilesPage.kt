package io.github.hlgaukll.lazycontrol.pages.files

import android.app.DownloadManager
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.key
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.IconAction
import io.github.hlgaukll.lazycontrol.pages.PageList
import io.github.hlgaukll.lazycontrol.pages.PageTitle
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.QuietButton
import io.github.hlgaukll.lazycontrol.pages.Rows
import io.github.hlgaukll.lazycontrol.pages.SwitchRow
import io.github.hlgaukll.lazycontrol.pages.TransferEntry
import io.github.hlgaukll.lazycontrol.pages.askForNotices
import io.github.hlgaukll.lazycontrol.pages.named
import io.github.hlgaukll.lazycontrol.pages.titleOf

@Composable
internal fun FilesPage(state: FilesState, actions: FilesActions, openConnect: () -> Unit, padding: PaddingValues) {
    val askForNotices = askForNotices(actions::noticesRefused)
    val context = LocalContext.current
    PageList(padding) {
        item { PageTitle(stringResource(R.string.page_files)) }
        item {
            Panel {
                SwitchRow(R.drawable.ic_files, stringResource(R.string.files_switch), state.isOn, stringResource(R.string.files_switch_hint)) {
                    if (it) askForNotices()
                    actions.setOn(it)
                }
            }
        }
        item { SendPanel(state, actions, openConnect) }
        if (state.shelf.isNotEmpty()) item { Shelf(state.shelf, actions) }
        item {
            Panel {
                CardTitle(R.drawable.ic_gets_files, stringResource(R.string.files_transfers)) {
                    QuietButton(stringResource(R.string.files_open_folder)) { openDownloads(context) }
                }
                if (state.transfers.isEmpty()) Hint(stringResource(R.string.files_none))
                Rows(state.transfers) { row -> key(row.item.number) { TransferEntry(row, actions) } }
            }
        }
        item { Hint(stringResource(R.string.files_folder)) }
    }
}

@Composable
private fun Shelf(rows: List<ShelfRow>, actions: FilesActions) = Panel {
    CardTitle(R.drawable.ic_folder, stringResource(R.string.files_shelf))
    Rows(rows) { row -> key(row.item.number) { ShelfEntry(row, actions) } }
}

@Composable
private fun ShelfEntry(row: ShelfRow, actions: FilesActions) {
    val title = titleOf(row.item.name, row.item.count)
    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text(title, maxLines = 2, overflow = TextOverflow.Ellipsis)
            Hint(stringResource(R.string.files_from, row.pcName))
        }
        if (!row.item.isFetching) IconAction(R.drawable.ic_get, named(R.string.files_get, title)) { actions.fetch(row.item.number) }
        IconAction(R.drawable.ic_remove, named(R.string.files_take_off, title)) { actions.removeFromShelf(row.item.number) }
    }
}

private fun openDownloads(context: Context) {
    try {
        context.startActivity(Intent(DownloadManager.ACTION_VIEW_DOWNLOADS))
    } catch (_: ActivityNotFoundException) {
        return
    }
}
