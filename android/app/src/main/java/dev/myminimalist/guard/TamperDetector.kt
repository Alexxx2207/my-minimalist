package dev.myminimalist.guard

import android.annotation.SuppressLint
import android.content.Context
import android.view.accessibility.AccessibilityNodeInfo
import dev.myminimalist.R

/**
 * Recognises system screens that would switch off or remove this app: its App info page (force stop,
 * uninstall, disable, clear storage), its accessibility toggle, its device-admin deactivation page and the
 * uninstall dialog. Ordinary settings pages, even ones that merely list the app, stay usable.
 */
class TamperDetector(context: Context) {

    private val label = context.getString(R.string.app_name).lowercase()

    /** Action words as the phone's own Settings app spells them, in the phone's language, plus English. */
    private val dangerWords: Set<String> = buildSet {
        addAll(ENGLISH_DANGER_WORDS)
        addAll(localizedSettingsStrings(context))
    }

    fun isSettingsLike(pkg: String): Boolean =
        pkg in SETTINGS_PACKAGES || SETTINGS_HINTS.any { pkg.contains(it, ignoreCase = true) }

    fun isTampering(
        pkg: String,
        root: AccessibilityNodeInfo,
        windowTitle: CharSequence?,
        activityClass: String?,
        adminActive: Boolean,
    ): Boolean {
        val title = windowTitle?.toString()?.lowercase().orEmpty()
        val texts = collectTexts(root)
        val labelShown = title.contains(label) || texts.any { it.contains(label) }
        if (!labelShown) return false

        // The device-admin page both activates (allowed, needed for setup) and deactivates (blocked).
        if (activityClass?.contains("DeviceAdminAdd") == true) return adminActive
        // Granting the battery exemption only strengthens the guard.
        if (activityClass?.contains("IgnoreBatteryOptimizations") == true) return false
        if (pkg.contains("packageinstaller", ignoreCase = true)) return true
        if (pkg in ACCESSIBILITY_PACKAGES) return true
        if (title.contains(label)) return true
        // "Use my minimalist", "Stop my minimalist?", "Uninstall my minimalist?", "my minimalist shortcut"…
        if (texts.any { it != label && it.contains(label) && it.length <= label.length + 32 }) return true
        return texts.any { it in dangerWords }
    }

    private fun collectTexts(root: AccessibilityNodeInfo): List<String> {
        val out = ArrayList<String>()
        val queue = ArrayDeque<AccessibilityNodeInfo>()
        queue.addLast(root)
        var visited = 0
        while (queue.isNotEmpty() && visited < 500) {
            val node = queue.removeFirst()
            visited++
            node.text?.toString()?.trim()?.lowercase()?.takeIf { it.isNotEmpty() }?.let(out::add)
            node.contentDescription?.toString()?.trim()?.lowercase()?.takeIf { it.isNotEmpty() }?.let(out::add)
            for (i in 0 until node.childCount) node.getChild(i)?.let(queue::addLast)
        }
        return out
    }

    @SuppressLint("DiscouragedApi")
    private fun localizedSettingsStrings(context: Context): Set<String> = try {
        val res = context.packageManager.getResourcesForApplication(SETTINGS)
        SETTINGS_STRING_NAMES.mapNotNullTo(HashSet()) { name ->
            val id = res.getIdentifier(name, "string", SETTINGS)
            if (id == 0) null else res.getString(id).trim().lowercase().takeIf { it.isNotEmpty() && !it.contains('%') }
        }
    } catch (e: Exception) {
        emptySet()
    }

    private companion object {
        const val SETTINGS = "com.android.settings"

        val SETTINGS_PACKAGES = setOf(
            SETTINGS,
            "com.samsung.accessibility",
            "com.android.packageinstaller",
            "com.google.android.packageinstaller",
            "com.samsung.android.packageinstaller",
            "com.miui.securitycenter",
            "com.miui.packageinstaller",
            "com.coloros.safecenter",
            "com.oplus.safecenter",
            "com.huawei.systemmanager",
        )
        val SETTINGS_HINTS = listOf("settings", "packageinstaller", "securitycenter", "safecenter")
        val ACCESSIBILITY_PACKAGES = setOf("com.samsung.accessibility")

        /** Names of the AOSP Settings strings used on the screens that matter. */
        val SETTINGS_STRING_NAMES = listOf(
            "force_stop",
            "uninstall_text",
            "disable_text",
            "clear_user_data_text",
            "remove_device_admin",
            "remove_and_uninstall_device_admin",
        )

        val ENGLISH_DANGER_WORDS = setOf(
            "force stop",
            "uninstall",
            "disable",
            "clear storage",
            "clear data",
            "deactivate",
            "deactivate this device admin app",
            "turn off",
        )
    }
}
