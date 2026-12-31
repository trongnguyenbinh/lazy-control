package io.github.hlgaukll.lazycontrol.content

import android.content.ContentResolver
import android.net.Uri
import io.github.hlgaukll.lazycontrol.files.FileSource
import io.github.hlgaukll.lazycontrol.files.FileStamp
import io.github.hlgaukll.lazycontrol.files.SourceEntry
import java.nio.ByteBuffer

class PickedFiles private constructor(private val reader: ContentReader, private val addresses: List<Uri>, override val name: String) :
    FileSource {
    override val count: Int get() = addresses.size

    override suspend fun list(): List<SourceEntry> = onStorage { addresses.map(::entryOf) }

    override suspend fun stampOf(entry: Int): FileStamp = onStorage { reader.stamp(addresses[entry]) }

    override suspend fun read(entry: Int, position: Long, target: ByteBuffer) = onStorage { reader.read(addresses[entry], position, target) }

    override fun close() = reader.close()

    private fun entryOf(address: Uri): SourceEntry {
        val described = orNull { reader.describe(address) } ?: return SourceEntry(null, false, null, null)
        val size = described.size?.takeIf { reader.canSeek(address) }
        return SourceEntry(described.name, false, size, described.modified)
    }

    companion object {
        suspend fun namesOf(resolver: ContentResolver, addresses: List<Uri>): List<String> = onStorage {
            ContentReader(resolver).use { reader -> addresses.mapNotNull { orNull { reader.describe(it).name }?.ifBlank { null } } }
        }

        suspend fun of(resolver: ContentResolver, addresses: List<Uri>): PickedFiles = onStorage {
            val reader = ContentReader(resolver)
            PickedFiles(reader, addresses, orNull { reader.describe(addresses.first()).name }.orEmpty())
        }
    }
}
