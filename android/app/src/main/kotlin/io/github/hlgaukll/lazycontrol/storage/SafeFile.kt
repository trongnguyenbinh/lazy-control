package io.github.hlgaukll.lazycontrol.storage

import java.io.File
import java.io.FileOutputStream
import java.io.IOException
import java.nio.file.Files
import java.nio.file.StandardCopyOption

class SafeFile(private val file: File) {
    fun read(): String? = if (file.exists()) file.readText() else null

    fun write(content: String) {
        val temporary = File(file.path + TEMPORARY)
        FileOutputStream(temporary).use {
            it.write(content.encodeToByteArray())
            it.fd.sync()
        }
        Files.move(temporary.toPath(), file.toPath(), StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE)
    }

    fun keepDamaged() {
        try {
            file.copyTo(File(file.path + DAMAGED), overwrite = true)
        } catch (_: IOException) {
            return
        }
    }

    private companion object {
        const val TEMPORARY = ".new"
        const val DAMAGED = ".damaged"
    }
}
