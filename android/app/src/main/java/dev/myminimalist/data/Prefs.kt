package dev.myminimalist.data

import android.content.Context
import android.content.SharedPreferences
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import java.time.LocalDate

/** Home-screen preferences and small counters. None of these weaken any restriction. */
object Prefs {

    private lateinit var prefs: SharedPreferences

    private val _favorites = MutableStateFlow<List<String>>(emptyList())
    /** Ordered app keys (see AppEntry.key) shown on the home screen. */
    val favorites: StateFlow<List<String>> get() = _favorites

    private val _pauseApps = MutableStateFlow<Set<String>>(emptySet())
    /** Packages that make you wait and breathe before they open. */
    val pauseApps: StateFlow<Set<String>> get() = _pauseApps

    private val _pickups = MutableStateFlow(0)
    val pickupsToday: StateFlow<Int> get() = _pickups

    const val MAX_FAVORITES = 7

    @Synchronized
    fun init(context: Context) {
        if (::prefs.isInitialized) return
        prefs = context.applicationContext.getSharedPreferences("prefs", Context.MODE_PRIVATE)
        _favorites.value = prefs.getString("favorites", "")!!.split('\n').filter { it.isNotBlank() }
        _pauseApps.value = prefs.getStringSet("pause_apps", emptySet())!!.toSet()
        _pickups.value = readPickups()
    }

    fun setFavorites(keys: List<String>) {
        val clean = keys.distinct().take(MAX_FAVORITES)
        prefs.edit().putString("favorites", clean.joinToString("\n")).apply()
        _favorites.value = clean
    }

    fun toggleFavorite(key: String): Boolean {
        val current = _favorites.value
        return when {
            key in current -> { setFavorites(current - key); true }
            current.size >= MAX_FAVORITES -> false
            else -> { setFavorites(current + key); true }
        }
    }

    fun togglePause(pkg: String) {
        val updated = _pauseApps.value.let { if (pkg in it) it - pkg else it + pkg }
        prefs.edit().putStringSet("pause_apps", updated).apply()
        _pauseApps.value = updated
    }

    var pauseSeconds: Int
        get() = prefs.getInt("pause_seconds", 10)
        set(value) = prefs.edit().putInt("pause_seconds", value).apply()

    @Synchronized
    fun recordPickup() {
        val today = LocalDate.now().toString()
        val count = if (prefs.getString("pickups_day", null) == today) prefs.getInt("pickups_count", 0) + 1 else 1
        prefs.edit().putString("pickups_day", today).putInt("pickups_count", count).apply()
        _pickups.value = count
    }

    fun refreshPickups() {
        _pickups.value = readPickups()
    }

    private fun readPickups(): Int =
        if (prefs.getString("pickups_day", null) == LocalDate.now().toString()) prefs.getInt("pickups_count", 0) else 0

    /** Packages this app has hidden as device owner, so they can be restored later. */
    var deviceOwnerHidden: Set<String>
        get() = prefs.getStringSet("do_hidden", emptySet())!!.toSet()
        set(value) = prefs.edit().putStringSet("do_hidden", value).apply()
}
