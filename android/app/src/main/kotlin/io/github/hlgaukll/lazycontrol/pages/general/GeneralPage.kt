package io.github.hlgaukll.lazycontrol.pages.general

import android.content.Context
import android.content.Intent
import android.provider.Settings
import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.size
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.Banner
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.InfoRow
import io.github.hlgaukll.lazycontrol.pages.PageList
import io.github.hlgaukll.lazycontrol.pages.PageTitle
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.SwitchRow
import io.github.hlgaukll.lazycontrol.pages.Tone
import io.github.hlgaukll.lazycontrol.pages.areNoticesOff
import io.github.hlgaukll.lazycontrol.pages.askForNotices
import io.github.hlgaukll.lazycontrol.pages.openNotices
import io.github.hlgaukll.lazycontrol.pages.openSettings

@Composable
internal fun GeneralPage(state: GeneralState, actions: GeneralActions, openLicences: () -> Unit, padding: PaddingValues) {
    val context = LocalContext.current
    val areNoticesOff = areNoticesOff(context)
    PageList(padding) {
        item { PageTitle(stringResource(R.string.page_general)) }
        if (areNoticesOff && state.isStayingConnected) {
            item {
                Banner(stringResource(R.string.notice_refused), Tone.WARNING) {
                    SideButton(R.drawable.ic_notices, stringResource(R.string.open_settings)) { openNotices(context) }
                }
            }
        }
        item {
            Panel { InfoRow(R.drawable.ic_phone, stringResource(R.string.general_name), stringResource(R.string.general_name_hint), state.name) }
        }
        item { Background(state, actions, context) }
        item { About(state.version, openLicences) }
    }
}

@Composable
private fun Background(state: GeneralState, actions: GeneralActions, context: Context) = Panel {
    val askForNotices = askForNotices(actions::noticesRefused)
    CardTitle(R.drawable.ic_general, stringResource(R.string.general_background))
    SwitchRow(R.drawable.ic_stay_connected, stringResource(R.string.connect_stay), state.isStayingConnected, stringResource(R.string.connect_stay_hint)) {
        if (it) askForNotices()
        actions.setStayingConnected(it)
    }
    HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
    InfoRow(R.drawable.ic_battery, stringResource(R.string.general_battery), stringResource(R.string.general_battery_hint)) {
        openSettings(context, Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS))
    }
    HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
    InfoRow(R.drawable.ic_notices, stringResource(R.string.general_notices), stringResource(R.string.general_notices_hint)) { openNotices(context) }
}

@Composable
private fun About(version: String, openLicences: () -> Unit) = Panel {
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) {
        Image(painterResource(R.drawable.logo), contentDescription = null, modifier = Modifier.size(40.dp))
        Column {
            Text(stringResource(R.string.app_name), style = MaterialTheme.typography.titleMedium)
            Hint(version)
        }
    }
    HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
    InfoRow(R.drawable.ic_document, stringResource(R.string.page_licences), stringResource(R.string.general_licences_hint), press = openLicences)
    HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
    InfoRow(R.drawable.ic_direct, stringResource(R.string.general_no_server), stringResource(R.string.general_no_server_hint))
}
