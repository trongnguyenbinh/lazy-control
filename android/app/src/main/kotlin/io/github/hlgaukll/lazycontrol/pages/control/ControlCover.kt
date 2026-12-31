package io.github.hlgaukll.lazycontrol.pages.control

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.saveable.rememberSaveableStateHolder
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.LazyControlTheme
import io.github.hlgaukll.lazycontrol.pages.MainButton
import io.github.hlgaukll.lazycontrol.pages.RoundIcon
import io.github.hlgaukll.lazycontrol.pages.glowingPage
import io.github.hlgaukll.lazycontrol.remote.RemoteControl

@Composable
internal fun CoveredWhileControlled(remote: RemoteControl, covered: (Boolean) -> Unit, content: @Composable () -> Unit) {
    val view by remote.view.collectAsStateWithLifecycle()
    val pages = rememberSaveableStateHolder()
    val controller = view.controller
    if (controller == null) {
        pages.SaveableStateProvider(PAGES) { content() }
    } else {
        LazyControlTheme { ControlCover(controller.name, remote::stop) }
        DisposableEffect(covered) {
            covered(true)
            onDispose { covered(false) }
        }
    }
}

@Composable
private fun ControlCover(name: String, stop: () -> Unit) = Box(
    modifier = Modifier.fillMaxSize().glowingPage().safeDrawingPadding().padding(24.dp),
    contentAlignment = Alignment.Center
) {
    CompositionLocalProvider(LocalContentColor provides MaterialTheme.colorScheme.onBackground) {
        Column(
            modifier = Modifier.widthIn(max = 420.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            RoundIcon(R.drawable.ic_control, true)
            Text(stringResource(R.string.control_sign, name), textAlign = TextAlign.Center, style = MaterialTheme.typography.titleMedium)
            Hint(stringResource(R.string.control_cover), align = TextAlign.Center)
            MainButton(R.drawable.ic_cancel, stringResource(R.string.control_stop), press = stop)
        }
    }
}

private const val PAGES = "pages"
