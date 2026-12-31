package io.github.hlgaukll.lazycontrol.notices

import android.content.Context
import android.content.res.Configuration
import io.github.hlgaukll.lazycontrol.R
import java.util.Locale

private val languages = listOf("en", "vi")

internal fun codeWordsOf(context: Context): List<String> = languages.flatMap { language ->
    val configuration = Configuration(context.resources.configuration)
    configuration.setLocale(Locale.forLanguageTag(language))
    context.createConfigurationContext(configuration).resources.getStringArray(R.array.code_words).toList()
}.distinct()
