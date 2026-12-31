package io.github.hlgaukll.lazycontrol.storage

import java.io.IOException
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

class Settings(private val file: ChoicesFile) {
    private val current = MutableStateFlow(file.load())

    val choices: StateFlow<Choices> = current.asStateFlow()

    @Synchronized
    fun change(change: (Choices) -> Choices): Boolean {
        val changed = change(current.value)
        return try {
            if (changed != current.value) file.save(changed)
            current.value = changed
            true
        } catch (_: IOException) {
            false
        }
    }
}
