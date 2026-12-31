package io.github.hlgaukll.lazycontrol.pages.connect

import android.content.Intent
import android.provider.Settings
import androidx.compose.runtime.Composable
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.openSettings

@Composable
internal fun CableCard() = Panel {
    val context = LocalContext.current
    CardTitle(R.drawable.ic_connect, stringResource(R.string.cable_title))
    Hint(stringResource(R.string.cable_steps))
    Hint(stringResource(R.string.cable_notes))
    SideButton(R.drawable.ic_open, stringResource(R.string.cable_open)) {
        openSettings(context, Intent(Settings.ACTION_WIRELESS_SETTINGS), Intent(Settings.ACTION_SETTINGS))
    }
}
