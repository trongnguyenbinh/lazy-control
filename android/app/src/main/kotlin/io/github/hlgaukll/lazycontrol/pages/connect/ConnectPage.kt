package io.github.hlgaukll.lazycontrol.pages.connect

import androidx.annotation.StringRes
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.LifecycleStartEffect
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.NearbyPc
import io.github.hlgaukll.lazycontrol.pages.Banner
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.InfoRow
import io.github.hlgaukll.lazycontrol.pages.MainButton
import io.github.hlgaukll.lazycontrol.pages.PageList
import io.github.hlgaukll.lazycontrol.pages.PageTitle
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.RoundIcon
import io.github.hlgaukll.lazycontrol.pages.Rows
import io.github.hlgaukll.lazycontrol.pages.SectionTitle
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.SwitchRow
import io.github.hlgaukll.lazycontrol.pages.Tone
import io.github.hlgaukll.lazycontrol.pages.askForNotices
import io.github.hlgaukll.lazycontrol.pages.control.ControlState
import io.github.hlgaukll.lazycontrol.pages.control.textOf
import io.github.hlgaukll.lazycontrol.pages.notices.MirrorState
import io.github.hlgaukll.lazycontrol.pages.notices.textOf
import io.github.hlgaukll.lazycontrol.pages.photos.PhotosState
import io.github.hlgaukll.lazycontrol.pages.photos.textOf

internal class PcPages(val control: (String) -> Unit, val mirror: (String) -> Unit, val photos: (String) -> Unit)

@Composable
internal fun ConnectPage(
    state: ConnectState, control: ControlState, mirror: MirrorState, photos: PhotosState, actions: ConnectActions, open: PcPages,
    padding: PaddingValues
) {
    val askForNotices = askForNotices(actions::noticesRefused)
    LifecycleStartEffect(actions) {
        actions.openPairing(true)
        onStopOrDispose { actions.openPairing(false) }
    }
    PageList(padding) {
        item { PageTitle(stringResource(R.string.page_connect)) }
        reasonOf(state.readiness)?.let { reason ->
            item { Banner(stringResource(reason), if (state.readiness == Readiness.FAILED) Tone.ERROR else Tone.WARNING) }
        }
        item { SectionTitle(stringResource(R.string.connect_paired)) }
        if (state.paired.isEmpty()) item { Hint(stringResource(R.string.connect_no_paired)) }
        items(state.paired, key = { it.id }) { pc ->
            PairedPcCard(pc, state.isFilesOn, actions, askForNotices) {
                InfoRow(R.drawable.ic_control, stringResource(R.string.control_title), stringResource(textOf(control.statusOf(pc)))) { open.control(pc.id) }
                InfoRow(R.drawable.ic_notices, stringResource(R.string.mirror_title), stringResource(textOf(mirror.statusOf(pc)))) { open.mirror(pc.id) }
                InfoRow(R.drawable.ic_photos, stringResource(R.string.photos_title), stringResource(textOf(photos.statusOf(pc)))) { open.photos(pc.id) }
            }
        }
        if (state.paired.any { it.getsClipboard }) item { TileCard(actions) }
        item {
            Panel {
                CardTitle(R.drawable.ic_connect, stringResource(R.string.connect_nearby))
                if (state.nearby.isEmpty()) Hint(stringResource(R.string.connect_no_nearby))
                Rows(state.nearby) { NearbyPcEntry(it, state.readiness == Readiness.READY, actions) }
            }
        }
        if (state.offersCable) item { CableCard() }
        item { AddressCard(state, actions) }
        item {
            Panel {
                val label = stringResource(R.string.connect_stay)
                SwitchRow(R.drawable.ic_stay_connected, label, state.isStayingConnected, stringResource(R.string.connect_stay_hint)) {
                    if (it) askForNotices()
                    actions.setStayingConnected(it)
                }
            }
        }
    }
    PairingDialog(state, actions)
    state.offer?.let { OfferDialog(it, actions, askForNotices) }
}

@StringRes
private fun reasonOf(readiness: Readiness): Int? = when (readiness) {
    Readiness.FAILED -> R.string.connect_failed
    Readiness.NO_NETWORK -> R.string.connect_no_network
    Readiness.STOPPED -> R.string.connect_stopped
    Readiness.READY -> null
}

@Composable
private fun NearbyPcEntry(pc: NearbyPc, isReady: Boolean, actions: ConnectActions) {
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) {
        RoundIcon(R.drawable.ic_pc, true)
        Text(pc.name, Modifier.weight(1f), style = MaterialTheme.typography.titleMedium)
        MainButton(R.drawable.ic_connect, stringResource(R.string.connect_pair), isEnabled = isReady) { actions.pair(pc.id) }
    }
}

@Composable
private fun AddressCard(state: ConnectState, actions: ConnectActions) = Panel {
    var address by rememberSaveable { mutableStateOf("") }
    val canPair = state.readiness == Readiness.READY && address.isNotBlank()
    CardTitle(R.drawable.ic_address, stringResource(R.string.connect_address))
    Hint(stringResource(R.string.connect_not_found))
    if (state.tetherAddresses.isNotEmpty()) Hint(stringResource(R.string.cable_own_address, state.tetherAddresses.joinToString()))
    OutlinedTextField(
        value = address,
        onValueChange = { address = it },
        modifier = Modifier.fillMaxWidth(),
        label = { Text(stringResource(R.string.connect_address_field)) },
        supportingText = {
            Text(stringResource(if (state.isAddressWrong) R.string.connect_address_wrong else R.string.connect_address_hint))
        },
        isError = state.isAddressWrong,
        singleLine = true,
        colors = OutlinedTextFieldDefaults.colors(
            focusedBorderColor = MaterialTheme.colorScheme.secondary,
            focusedLabelColor = MaterialTheme.colorScheme.secondary,
            cursorColor = MaterialTheme.colorScheme.secondary
        ),
        keyboardOptions = KeyboardOptions(autoCorrectEnabled = false, keyboardType = KeyboardType.Uri, imeAction = ImeAction.Go),
        keyboardActions = KeyboardActions(onGo = { if (canPair) actions.pairAt(address) })
    )
    Column(Modifier.fillMaxWidth(), horizontalAlignment = Alignment.End) {
        SideButton(R.drawable.ic_address, stringResource(R.string.connect_pair), isEnabled = canPair) { actions.pairAt(address) }
    }
}
