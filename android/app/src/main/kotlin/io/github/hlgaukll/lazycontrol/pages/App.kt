package io.github.hlgaukll.lazycontrol.pages

import androidx.activity.compose.BackHandler
import androidx.annotation.DrawableRes
import androidx.annotation.StringRes
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.NavigationBarItemDefaults
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalResources
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.repeatOnLifecycle
import io.github.hlgaukll.lazycontrol.Messages
import io.github.hlgaukll.lazycontrol.Parts
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.SendClipboardActivity
import io.github.hlgaukll.lazycontrol.pages.connect.ConnectPage
import io.github.hlgaukll.lazycontrol.pages.connect.PcPages
import io.github.hlgaukll.lazycontrol.pages.control.ControlPage
import io.github.hlgaukll.lazycontrol.pages.files.FilesPage
import io.github.hlgaukll.lazycontrol.pages.general.GeneralPage
import io.github.hlgaukll.lazycontrol.pages.home.HomeActions
import io.github.hlgaukll.lazycontrol.pages.home.HomePage
import io.github.hlgaukll.lazycontrol.pages.notices.MirrorPages
import io.github.hlgaukll.lazycontrol.pages.notices.NoticePages
import io.github.hlgaukll.lazycontrol.pages.photos.PhotosPage
import io.github.hlgaukll.lazycontrol.pages.remote.RemotePage

private enum class Tab(@param:StringRes val title: Int, @param:DrawableRes val icon: Int) {
    HOME(R.string.page_home, R.drawable.ic_home),
    CONNECT(R.string.page_connect, R.drawable.ic_connect),
    FILES(R.string.page_files, R.drawable.ic_files),
    GENERAL(R.string.page_general, R.drawable.ic_general)
}

@Composable
internal fun App(parts: Parts) = LazyControlTheme {
    var tab by rememberSaveable { mutableStateOf(Tab.HOME) }
    var isShowingLicences by rememberSaveable { mutableStateOf(false) }
    var controlPcId by rememberSaveable { mutableStateOf<String?>(null) }
    var isShowingRemote by rememberSaveable { mutableStateOf(false) }
    var mirrorPcId by rememberSaveable { mutableStateOf<String?>(null) }
    var photosPcId by rememberSaveable { mutableStateOf<String?>(null) }
    var isShowingNotices by rememberSaveable { mutableStateOf(false) }
    val isShowingInnerPage =
        isShowingRemote || isShowingLicences || isShowingNotices || controlPcId != null || mirrorPcId != null || photosPcId != null
    val open = { next: Tab ->
        tab = next
        isShowingLicences = false
        controlPcId = null
        mirrorPcId = null
        photosPcId = null
        isShowingNotices = false
        if (isShowingRemote) parts.steering.close()
        isShowingRemote = false
    }
    BackHandler(tab != Tab.HOME || isShowingInnerPage) { open(if (isShowingInnerPage) tab else Tab.HOME) }
    MessageScaffold(parts.messages, { if (!isShowingRemote) Tabs(tab, open) }) { padding ->
        when {
            isShowingRemote -> {
                val state by parts.steering.state.collectAsStateWithLifecycle()
                RemotePage(state, parts.steering, { open(Tab.HOME) }, padding)
            }
            isShowingLicences -> LicencesPage({ isShowingLicences = false }, padding)
            isShowingNotices -> NoticePages(parts, { isShowingNotices = false }, padding)
            tab == Tab.HOME -> {
                val state by parts.home.state.collectAsStateWithLifecycle()
                val context = LocalContext.current
                val sendClipboard = { context.startActivity(SendClipboardActivity.intent(context)) }
                val players by parts.playing.rows.collectAsStateWithLifecycle()
                val actions = homeActions({ open(Tab.CONNECT) }, { open(Tab.FILES) }, sendClipboard, { isShowingNotices = true }) { isShowingRemote = true }
                HomePage(state, players, actions, parts.home, parts.playing, padding)
            }
            tab == Tab.CONNECT -> {
                val state by parts.connect.state.collectAsStateWithLifecycle()
                val control by parts.control.state.collectAsStateWithLifecycle()
                val mirror by parts.mirroring.state.collectAsStateWithLifecycle()
                val photos by parts.photos.state.collectAsStateWithLifecycle()
                val controlled = control.pcs.find { it.id == controlPcId }
                val mirrored = mirror.pcs.find { it.id == mirrorPcId }
                val seeing = photos.pcs.find { it.id == photosPcId }
                when {
                    controlled != null -> ControlPage(controlled, control, parts.control, { controlPcId = null }, padding)
                    mirrored != null -> MirrorPages(parts, mirrored, mirror, { mirrorPcId = null }, padding)
                    seeing != null -> PhotosPage(seeing, photos, parts.photos, { photosPcId = null }, padding)
                    else -> {
                        val open = PcPages({ controlPcId = it }, { mirrorPcId = it }, { photosPcId = it })
                        ConnectPage(state, control, mirror, photos, parts.connect, open, padding)
                    }
                }
            }
            tab == Tab.GENERAL -> {
                val state by parts.general.state.collectAsStateWithLifecycle()
                GeneralPage(state, parts.general, { isShowingLicences = true }, padding)
            }
            else -> {
                val state by parts.files.state.collectAsStateWithLifecycle()
                FilesPage(state, parts.files, { open(Tab.CONNECT) }, padding)
            }
        }
    }
}

@Composable
internal fun MessageScaffold(messages: Messages, bottom: @Composable () -> Unit = {}, content: @Composable (PaddingValues) -> Unit) {
    val snackbars = remember { SnackbarHostState() }
    val resources = LocalResources.current
    val lifecycle = LocalLifecycleOwner.current.lifecycle
    LaunchedEffect(messages, lifecycle, resources) {
        lifecycle.repeatOnLifecycle(Lifecycle.State.STARTED) {
            messages.all.collect { snackbars.showSnackbar(resources.getString(it), withDismissAction = true) }
        }
    }
    Scaffold(
        modifier = Modifier.glowingPage(),
        bottomBar = bottom,
        snackbarHost = { SnackbarHost(snackbars) },
        containerColor = Color.Transparent,
        contentColor = MaterialTheme.colorScheme.onBackground,
        content = content
    )
}

@Composable
private fun Tabs(current: Tab, open: (Tab) -> Unit) = NavigationBar(containerColor = LocalTones.current.panel) {
    val colors = NavigationBarItemDefaults.colors(
        selectedIconColor = MaterialTheme.colorScheme.secondary,
        indicatorColor = LocalTones.current.soft
    )
    for (tab in Tab.entries) {
        NavigationBarItem(
            selected = tab == current,
            onClick = { open(tab) },
            icon = { Icon(painterResource(tab.icon), contentDescription = null) },
            label = { Text(stringResource(tab.title)) },
            colors = colors
        )
    }
}

private fun homeActions(
    connect: () -> Unit, files: () -> Unit, clipboard: () -> Unit, notices: () -> Unit, remote: () -> Unit
) = object : HomeActions {
    override fun openConnect() = connect()

    override fun openFiles() = files()

    override fun openClipboard() = clipboard()

    override fun openNotices() = notices()

    override fun openRemote() = remote()
}
