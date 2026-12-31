package io.github.hlgaukll.lazycontrol.pages.notices

import android.content.Context
import android.text.format.DateUtils
import androidx.activity.compose.BackHandler
import androidx.annotation.StringRes
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import io.github.hlgaukll.lazycontrol.Parts
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.notices.ActProblem
import io.github.hlgaukll.lazycontrol.notices.PcNotices
import io.github.hlgaukll.lazycontrol.notices.ShownNotice
import io.github.hlgaukll.lazycontrol.pages.Banner
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.InfoRow
import io.github.hlgaukll.lazycontrol.pages.PageList
import io.github.hlgaukll.lazycontrol.pages.PageTitle
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.Rows
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.SwitchRow
import io.github.hlgaukll.lazycontrol.pages.Tone
import io.github.hlgaukll.lazycontrol.pages.areNoticesOff
import io.github.hlgaukll.lazycontrol.pages.openNotices
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture

@Composable
internal fun NoticePages(parts: Parts, close: () -> Unit, padding: PaddingValues) {
    var isShowingApps by rememberSaveable { mutableStateOf(false) }
    if (!isShowingApps) {
        val state by parts.notices.state.collectAsStateWithLifecycle()
        return NoticesPage(state, parts.notices, { isShowingApps = true }, close, padding)
    }
    BackHandler { isShowingApps = false }
    val rows by parts.apps.rows.collectAsStateWithLifecycle()
    AppsPage(rows, parts.apps, null, { isShowingApps = false }, padding)
}

@Composable
private fun NoticesPage(state: NoticesState, actions: NoticesActions, openApps: () -> Unit, close: () -> Unit, padding: PaddingValues) {
    val context = LocalContext.current
    val areNoticesOff = areNoticesOff(context)
    PageList(padding) {
        item { PageTitle(stringResource(R.string.notices_title)) }
        item { SideButton(R.drawable.ic_back, stringResource(R.string.back), press = close) }
        if (areNoticesOff && state.isShowingAny) {
            item {
                Banner(stringResource(R.string.notices_refused), Tone.WARNING) {
                    SideButton(R.drawable.ic_notices, stringResource(R.string.open_settings)) { openNotices(context) }
                }
            }
        }
        if (state.pcs.isEmpty()) item { Hint(stringResource(if (state.isShowingAny) R.string.notices_offline else R.string.notices_none_shown)) }
        for ((pcId, pc) in state.pcs) {
            item(pcId) { PcPanel(pc, { state.pictures[pcId]?.get(it.notice.icon) }, { actions.wantPicture(pcId, it) }) { actions.dismiss(pcId, it) } }
        }
        item { Choices(state, actions, openApps) }
    }
}

@Composable
private fun PcPanel(
    pc: PcNotices, pictureOf: (ShownNotice) -> SmallPicture?, want: (PictureName) -> Unit, dismiss: (Int) -> Unit
) = Panel(pc.isCurrent) {
    CardTitle(R.drawable.ic_pc, pc.pcName)
    when {
        pc.isStopped -> Banner(stringResource(R.string.notices_flood, pc.pcName), Tone.WARNING)
        !pc.isCurrent -> Hint(stringResource(R.string.notices_not_current))
        pc.notices.isEmpty() -> Hint(stringResource(R.string.notices_empty))
    }
    Rows(pc.notices) { NoticeEntry(it, pictureOf(it), want, if (pc.isCurrent) dismiss else null) }
}

@Composable
private fun NoticeEntry(shown: ShownNotice, picture: SmallPicture?, want: (PictureName) -> Unit, dismiss: ((Int) -> Unit)?) {
    val notice = shown.notice
    WantPicture(notice.icon, picture, want)
    val context = LocalContext.current
    Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Row(
            Modifier.fillMaxWidth().semantics(mergeDescendants = true) { }, horizontalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            PictureOrIcon(picture, R.drawable.ic_notices)
            Column(Modifier.weight(1f)) {
                Hint(stringResource(R.string.notices_app_and_time, notice.app, timeOf(context, notice.time)))
                notice.title?.let { Text(it, style = MaterialTheme.typography.titleSmall) }
                notice.text?.let { Text(it) }
            }
        }
        shown.problem?.let {
            Text(stringResource(textOf(it)), Modifier.semantics { liveRegion = LiveRegionMode.Polite }, MaterialTheme.colorScheme.error)
        }
        if (dismiss != null) {
            val description = stringResource(R.string.notices_dismiss_from, notice.app)
            SideButton(R.drawable.ic_cancel, stringResource(R.string.notices_dismiss), Modifier.semantics { contentDescription = description }) {
                dismiss(notice.id)
            }
        }
    }
}

@Composable
private fun Choices(state: NoticesState, actions: NoticesActions, openApps: () -> Unit) = Panel {
    val choices = state.choices
    CardTitle(R.drawable.ic_general, stringResource(R.string.notices_settings))
    SwitchRow(R.drawable.ic_lock, stringResource(R.string.notices_hide_text), choices.hidesTextWhileLocked, stringResource(R.string.notices_hide_text_hint)) { isOn ->
        actions.change { it.copy(hidesTextWhileLocked = isOn) }
    }
    SwitchRow(R.drawable.ic_muted, stringResource(R.string.notices_quiet), choices.followsDoNotDisturb, stringResource(R.string.notices_quiet_hint)) { isOn ->
        actions.change { it.copy(followsDoNotDisturb = isOn) }
    }
    SwitchRow(R.drawable.ic_volume, stringResource(R.string.notices_players), choices.showsPlayers, stringResource(R.string.notices_players_hint)) { isOn ->
        actions.change { it.copy(showsPlayers = isOn) }
    }
    HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
    InfoRow(R.drawable.ic_hide, stringResource(R.string.apps_title), stringResource(R.string.apps_row_hint), press = openApps)
}

private fun timeOf(context: Context, time: Long): String {
    val date = if (DateUtils.isToday(time)) 0 else DateUtils.FORMAT_SHOW_DATE
    return DateUtils.formatDateTime(context, time, DateUtils.FORMAT_SHOW_TIME or date)
}

@StringRes
internal fun textOf(problem: ActProblem): Int = when (problem) {
    ActProblem.NOT_ALLOWED -> R.string.notices_not_allowed
    ActProblem.NOT_POSSIBLE -> R.string.notices_not_possible
    ActProblem.NOT_CONFIRMED -> R.string.notices_not_confirmed
}
