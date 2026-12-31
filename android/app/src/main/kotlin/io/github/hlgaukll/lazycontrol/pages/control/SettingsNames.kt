package io.github.hlgaukll.lazycontrol.pages.control

import androidx.annotation.StringRes
import io.github.hlgaukll.lazycontrol.R

private const val SAMSUNG_MANUFACTURER = "samsung"

internal enum class SettingsNames(@param:StringRes val openLabel: Int, @param:StringRes val listStep: Int) {
    ANDROID(R.string.control_open_service, R.string.control_step_list),
    SAMSUNG(R.string.control_open_service_samsung, R.string.control_step_list_samsung)
}

internal fun settingsNamesOf(manufacturer: String): SettingsNames =
    if (manufacturer.equals(SAMSUNG_MANUFACTURER, ignoreCase = true)) SettingsNames.SAMSUNG else SettingsNames.ANDROID
