package io.github.hlgaukll.lazycontrol.pages.remote

import android.view.WindowManager
import androidx.activity.compose.LocalActivity
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.LifecycleResumeEffect
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.Banner
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.LocalTones
import io.github.hlgaukll.lazycontrol.pages.PageTitle
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.PcChoice
import io.github.hlgaukll.lazycontrol.pages.Receiver
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.Tone

@Composable
internal fun RemotePage(state: RemoteState, model: RemoteModel, close: () -> Unit, padding: PaddingValues) {
    LifecycleResumeEffect(model) {
        model.setShown(true)
        onPauseOrDispose { model.setShown(false) }
    }
    if (state.isPassword) SecureWindow()
    Box(Modifier.fillMaxSize().padding(padding).consumeWindowInsets(padding).imePadding(), contentAlignment = Alignment.TopCenter) {
        Column(
            modifier = Modifier.widthIn(max = 640.dp).fillMaxSize().verticalScroll(rememberScrollState()).padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            FlowRow(
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                itemVerticalAlignment = Alignment.CenterVertically
            ) {
                SideButton(R.drawable.ic_back, stringResource(R.string.back), press = close)
                PageTitle(stringResource(R.string.remote_title))
            }
            if (state.pcs.size > 1) PcPanel(state, model)
            Note(state)
            RemoteTabs(state.tab, model::setTab)
            when (state.tab) {
                RemoteTab.TOUCHPAD -> TouchpadTab(state, model)
                RemoteTab.KEYBOARD -> KeyboardTab(state, model)
                RemoteTab.PRESENTATION -> PresentationTab(state, model)
            }
        }
    }
}

@Composable
private fun PcPanel(state: RemoteState, model: RemoteModel) = Panel {
    val receivers = state.pcs.map { Receiver(it.id, it.name) }
    PcChoice(receivers, receivers.find { it.id == state.chosen?.id }, stringResource(R.string.remote_pc)) { model.choose(it.id) }
}

@Composable
private fun Note(state: RemoteState) {
    val note = state.note
    val text = stringResource(note.text, state.chosen?.name.orEmpty())
    if (note.isProblem) Banner(text, Tone.WARNING) else Hint(text, Modifier.semantics { liveRegion = LiveRegionMode.Polite })
}

@Composable
private fun RemoteTabs(current: RemoteTab, choose: (RemoteTab) -> Unit) = FlowRow(
    modifier = Modifier.fillMaxWidth().selectableGroup(),
    horizontalArrangement = Arrangement.spacedBy(8.dp),
    verticalArrangement = Arrangement.spacedBy(8.dp)
) {
    val colors = MaterialTheme.colorScheme
    for (tab in RemoteTab.entries) {
        val isCurrent = tab == current
        val shape = MaterialTheme.shapes.small
        Surface(
            modifier = Modifier.clip(shape).selectable(isCurrent, role = Role.Tab) { choose(tab) },
            shape = shape,
            color = if (isCurrent) LocalTones.current.soft else LocalTones.current.panel,
            contentColor = if (isCurrent) colors.secondary else colors.onSurface,
            border = if (isCurrent) BorderStroke(2.dp, colors.primary) else BorderStroke(1.dp, colors.outline)
        ) {
            Row(
                modifier = Modifier.heightIn(min = 48.dp).padding(horizontal = 12.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Icon(painterResource(tab.icon), contentDescription = null, modifier = Modifier.size(20.dp))
                Text(stringResource(tab.title))
            }
        }
    }
}

@Composable
private fun SecureWindow() {
    val window = LocalActivity.current?.window ?: return
    DisposableEffect(window) {
        window.addFlags(WindowManager.LayoutParams.FLAG_SECURE)
        onDispose { window.clearFlags(WindowManager.LayoutParams.FLAG_SECURE) }
    }
}
