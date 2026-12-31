package io.github.hlgaukll.lazycontrol.notices

sealed interface Posting {
    val pcId: String
    val pcName: String
    val key: String

    data class Text(
        override val pcId: String, override val pcName: String, val notice: Notice, val isAnnounced: Boolean, val hasIcon: Boolean,
        val isSecret: Boolean
    ) : Posting {
        override val key: String get() = keyOf(pcId, notice.id)
    }

    data class Summary(override val pcId: String, override val pcName: String, val count: Int) : Posting {
        override val key: String get() = "$pcId/summary"
    }

    data class Cover(override val pcId: String, override val pcName: String, val count: Int, val apps: List<String>) : Posting {
        override val key: String get() = "$pcId/cover"

        override fun toString() = "Cover"
    }

    companion object {
        fun keyOf(pcId: String, id: Int) = "$pcId/$id"
    }
}
