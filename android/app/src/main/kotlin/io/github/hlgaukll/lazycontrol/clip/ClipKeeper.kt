package io.github.hlgaukll.lazycontrol.clip

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent
import io.github.hlgaukll.lazycontrol.clipboard.ClipboardReceiver
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch

class ClipKeeper(
    private val scope: CoroutineScope, private val place: ClipPlace, private val isAllowed: (String) -> Boolean
) : ClipboardReceiver {
    private val shown = MutableStateFlow<ClipNote?>(null)

    val note: StateFlow<ClipNote?> = shown.asStateFlow()

    override fun received(pcId: String, content: ClipboardContent) {
        scope.launch {
            if (isAllowed(pcId)) shown.value = ClipNote.of(content) ?: ClipNote.REFUSED.takeUnless { place.set(pcId, content) }
        }
    }

    fun hideNote() {
        shown.value = null
    }
}
