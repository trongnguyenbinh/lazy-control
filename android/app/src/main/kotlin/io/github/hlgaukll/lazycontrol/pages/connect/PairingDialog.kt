package io.github.hlgaukll.lazycontrol.pages.connect

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.DialogProperties
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.pages.QuietButton

private const val HALF = 3

@Composable
internal fun PairingDialog(state: ConnectState, actions: ConnectActions) {
    val step = state.pairing
    if (step == null && !state.isConnecting) return
    val name = step?.name
    val digits = step?.digits
    AlertDialog(
        onDismissRequest = actions::cancelPairing,
        properties = DialogProperties(dismissOnClickOutside = false),
        title = {
            Text(if (name == null) stringResource(R.string.pairing_connecting) else stringResource(R.string.pairing_title, name))
        },
        text = if (digits == null) null else ({ Digits(digits, step.isConfirmed) }),
        confirmButton = {
            if (digits != null && !step.isConfirmed) {
                Button({ actions.confirmPairing(digits) }) { Text(stringResource(R.string.pairing_same)) }
            }
        },
        dismissButton = { QuietButton(stringResource(R.string.cancel), press = actions::cancelPairing) }
    )
}

@Composable
private fun Digits(digits: String, isConfirmed: Boolean) {
    Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Text(
            digits.chunked(HALF).joinToString(" "),
            Modifier.fillMaxWidth().semantics { contentDescription = digits.toList().joinToString(" ") },
            fontFamily = FontFamily.Monospace,
            textAlign = TextAlign.Center,
            style = MaterialTheme.typography.displaySmall
        )
        Text(
            stringResource(if (isConfirmed) R.string.pairing_waiting else R.string.pairing_check),
            Modifier.semantics { liveRegion = LiveRegionMode.Polite }
        )
    }
}

@Composable
internal fun OfferDialog(pc: PairedPc, actions: ConnectActions, askForNotices: () -> Unit) = AlertDialog(
    onDismissRequest = actions::refuseOffer,
    title = { Text(stringResource(R.string.connect_offer_title, pc.name)) },
    text = { Text(stringResource(R.string.connect_offer_text)) },
    confirmButton = {
        Button({
            askForNotices()
            actions.acceptOffer(pc.id)
        }) { Text(stringResource(R.string.connect_offer_accept)) }
    },
    dismissButton = { QuietButton(stringResource(R.string.connect_offer_refuse), press = actions::refuseOffer) }
)
