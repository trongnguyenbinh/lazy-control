package io.github.hlgaukll.lazycontrol.pages.files

import android.content.ActivityNotFoundException
import androidx.activity.compose.ManagedActivityResultLauncher
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.Banner
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.MainButton
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.PcChoice
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.Tone

private val anyType = arrayOf("*/*")

@Composable
internal fun SendPanel(state: FilesState, actions: FilesActions, openConnect: () -> Unit) = Panel {
    var chosenId by rememberSaveable { mutableStateOf<String?>(null) }
    var sendingTo by rememberSaveable { mutableStateOf<String?>(null) }
    val files = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { addresses ->
        val pcId = sendingTo
        if (pcId == null || addresses.isEmpty()) actions.nothingChosen() else actions.sendFiles(pcId, addresses)
    }
    val folder = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocumentTree()) { tree ->
        val pcId = sendingTo
        if (pcId == null || tree == null) actions.nothingChosen() else actions.sendFolder(pcId, tree)
    }
    val receiver = state.receivers.find { it.id == chosenId } ?: state.receivers.firstOrNull()
    CardTitle(R.drawable.ic_send, stringResource(R.string.files_send))
    when {
        !state.isOn -> Hint(stringResource(R.string.files_off))
        receiver == null -> Banner(stringResource(R.string.files_no_receiver), Tone.WARNING) {
            SideButton(R.drawable.ic_connect, stringResource(R.string.home_open_connect), press = openConnect)
        }
        state.receivers.size == 1 -> Text(stringResource(R.string.files_to, receiver.name))
        else -> PcChoice(state.receivers, receiver) { chosenId = it.id }
    }
    val canSend = state.isOn && receiver != null
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        MainButton(R.drawable.ic_files, stringResource(R.string.files_choose_files), isEnabled = canSend) {
            sendingTo = receiver?.id
            choose(files, anyType, actions)
        }
        SideButton(R.drawable.ic_folder, stringResource(R.string.files_choose_folder), isEnabled = canSend) {
            sendingTo = receiver?.id
            choose(folder, null, actions)
        }
    }
}

private fun <T> choose(launcher: ManagedActivityResultLauncher<T, *>, input: T, actions: FilesActions) {
    actions.beforeChoosing()
    try {
        launcher.launch(input)
    } catch (_: ActivityNotFoundException) {
        actions.nothingChosen()
    }
}
