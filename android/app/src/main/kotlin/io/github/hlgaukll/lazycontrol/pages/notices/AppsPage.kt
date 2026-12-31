package io.github.hlgaukll.lazycontrol.pages.notices

import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.lazy.items
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.ui.res.stringResource
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.MainButton
import io.github.hlgaukll.lazycontrol.pages.PageList
import io.github.hlgaukll.lazycontrol.pages.PageTitle
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.SwitchRow

@Composable
internal fun AppsPage(rows: List<AppRow>?, actions: AppsActions, confirm: (() -> Unit)?, close: () -> Unit, padding: PaddingValues) {
    LaunchedEffect(actions) { actions.load() }
    PageList(padding) {
        item { PageTitle(stringResource(R.string.apps_title)) }
        item { SideButton(R.drawable.ic_back, stringResource(R.string.back), press = close) }
        item { Hint(stringResource(R.string.apps_hint)) }
        item { Hint(stringResource(R.string.apps_codes)) }
        if (confirm != null) {
            item { Hint(stringResource(R.string.apps_confirm_hint)) }
            item { MainButton(R.drawable.ic_check, stringResource(R.string.apps_confirm), isEnabled = rows != null, press = confirm) }
        }
        if (rows == null) item { Hint(stringResource(R.string.apps_loading)) }
        items(rows.orEmpty(), key = { it.id }) { app ->
            SwitchRow(if (app.isSent) R.drawable.ic_notices else R.drawable.ic_hide, app.name, app.isSent) { actions.send(app, it) }
        }
    }
}
