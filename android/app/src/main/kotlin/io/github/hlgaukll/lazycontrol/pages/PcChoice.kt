package io.github.hlgaukll.lazycontrol.pages

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R

data class Receiver(val id: String, val name: String)

@Composable
internal fun PcChoice(
    receivers: List<Receiver>,
    chosen: Receiver?,
    title: String = stringResource(R.string.files_receiver),
    choose: (Receiver) -> Unit
) {
    Column(Modifier.selectableGroup()) {
        Text(title, style = MaterialTheme.typography.titleSmall)
        for (receiver in receivers) {
            Row(
                modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp)
                    .selectable(receiver == chosen, role = Role.RadioButton) { choose(receiver) },
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                RadioButton(selected = receiver == chosen, onClick = null)
                Text(receiver.name)
            }
        }
    }
}
