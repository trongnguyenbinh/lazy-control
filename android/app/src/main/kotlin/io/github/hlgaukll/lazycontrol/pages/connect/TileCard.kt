package io.github.hlgaukll.lazycontrol.pages.connect

import android.app.StatusBarManager
import android.content.ComponentName
import android.content.Context
import android.graphics.drawable.Icon
import android.os.Build
import androidx.annotation.RequiresApi
import androidx.compose.runtime.Composable
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.SendClipboardTile
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.SideButton

@Composable
internal fun TileCard(actions: ConnectActions) = Panel {
    val context = LocalContext.current
    CardTitle(R.drawable.ic_clipboard, stringResource(R.string.clipboard_send))
    Hint(stringResource(R.string.tile_hint))
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
        SideButton(R.drawable.ic_clipboard, stringResource(R.string.tile_add)) { askForTile(context, actions::tileAsked) }
    } else {
        Hint(stringResource(R.string.tile_by_hand))
    }
}

@RequiresApi(Build.VERSION_CODES.TIRAMISU)
private fun askForTile(context: Context, answered: (TileRequest) -> Unit) {
    val tile = ComponentName(context, SendClipboardTile::class.java)
    val icon = Icon.createWithResource(context, R.drawable.ic_clipboard)
    context.getSystemService(StatusBarManager::class.java)
        .requestAddTileService(tile, context.getString(R.string.clipboard_send), icon, context.mainExecutor) { answered(resultOf(it)) }
}

@RequiresApi(Build.VERSION_CODES.TIRAMISU)
private fun resultOf(result: Int) = when (result) {
    StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_ADDED -> TileRequest.ADDED
    StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_ALREADY_ADDED -> TileRequest.ALREADY_THERE
    StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_NOT_ADDED -> TileRequest.NOT_ADDED
    else -> TileRequest.FAILED
}
