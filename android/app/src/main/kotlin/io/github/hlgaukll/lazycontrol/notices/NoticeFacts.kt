package io.github.hlgaukll.lazycontrol.notices

import android.app.Notification

data class NoticeFacts(
    val flags: Int = 0,
    val visibility: Int = Notification.VISIBILITY_PRIVATE,
    val rankVisibility: Int? = null,
    val channelVisibility: Int? = null,
    val category: String? = null,
    val template: String? = null,
    val isOwn: Boolean = false,
    val isOfOtherUser: Boolean = false,
    val hasProgress: Boolean = false,
    val hasPlayer: Boolean = false
) {
    val mayLeave: Boolean
        get() = !isOwn && !isOfOtherUser && !hasProgress && !hasPlayer && flags and KEPT_FLAGS == 0 &&
            Notification.VISIBILITY_SECRET !in listOf(visibility, rankVisibility, channelVisibility) && category !in keptCategories && keptTemplates.none { template.orEmpty().endsWith(it) }

    companion object {
        private const val KEPT_FLAGS = Notification.FLAG_ONGOING_EVENT or Notification.FLAG_FOREGROUND_SERVICE or
            Notification.FLAG_LOCAL_ONLY or Notification.FLAG_GROUP_SUMMARY
        private val keptCategories = setOf(
            Notification.CATEGORY_CALL, Notification.CATEGORY_TRANSPORT, Notification.CATEGORY_PROGRESS, Notification.CATEGORY_SERVICE
        )
        private val keptTemplates = listOf("MediaStyle", "MediaCustomViewStyle", "CallStyle", "ProgressStyle")

        fun textOf(text: CharSequence?, longText: CharSequence?, lines: List<CharSequence?>): String? =
            listOf(text, longText, lines.filterNotNull().joinToString("\n")).firstOrNull { !it.isNullOrBlank() }?.toString()
    }
}
