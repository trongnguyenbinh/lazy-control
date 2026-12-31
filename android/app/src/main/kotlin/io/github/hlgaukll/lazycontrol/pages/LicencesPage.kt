package io.github.hlgaukll.lazycontrol.pages

import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.produceState
import androidx.compose.ui.platform.LocalResources
import androidx.compose.ui.res.stringResource
import io.github.hlgaukll.lazycontrol.R
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

@Composable
internal fun LicencesPage(close: () -> Unit, padding: PaddingValues) {
    val resources = LocalResources.current
    val text by produceState(emptyList<String>(), resources) {
        value = withContext(Dispatchers.IO) {
            licences.flatMap { file -> resources.openRawResource(file).bufferedReader().use { it.readText() }.trim().split(paragraph) }
        }
    }
    PageList(padding) {
        item { PageTitle(stringResource(R.string.page_licences)) }
        item { SideButton(R.drawable.ic_back, stringResource(R.string.back), press = close) }
        items(text) { Text(it, style = MaterialTheme.typography.bodySmall) }
    }
}

private val licences = listOf(R.raw.notices, R.raw.lucide_licence, R.raw.gpl_3, R.raw.apache_2)
private val paragraph = Regex("\\r?\\n\\s*?\\n")
