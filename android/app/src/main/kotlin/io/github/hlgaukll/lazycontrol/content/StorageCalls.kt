package io.github.hlgaukll.lazycontrol.content

import android.system.ErrnoException
import android.system.OsConstants
import io.github.hlgaukll.lazycontrol.files.StorageFullException
import java.io.IOException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

internal suspend fun <T> onStorage(action: () -> T): T = withContext(Dispatchers.IO) {
    try {
        action()
    } catch (error: ErrnoException) {
        val isFull = error.errno == OsConstants.ENOSPC || error.errno == OsConstants.EDQUOT
        throw if (isFull) StorageFullException() else IOException("The storage has failed.")
    } catch (_: IOException) {
        throw IOException("The content is not available.")
    } catch (_: RuntimeException) {
        throw IOException("The call was refused.")
    }
}

internal fun <T : Any> orNull(action: () -> T?): T? = try {
    action()
} catch (_: ErrnoException) {
    null
} catch (_: IOException) {
    null
} catch (_: RuntimeException) {
    null
}
