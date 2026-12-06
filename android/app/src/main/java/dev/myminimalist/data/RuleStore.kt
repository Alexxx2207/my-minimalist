package dev.myminimalist.data

import android.annotation.SuppressLint
import android.content.Context
import android.content.SharedPreferences
import dev.myminimalist.core.Policy
import dev.myminimalist.core.Channels
import dev.myminimalist.core.Rule
import dev.myminimalist.core.YouTubeBlock
import dev.myminimalist.guard.Enforcer
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import java.time.LocalDateTime

/**
 * The single source of truth for rules and YouTube blocks. Every rule write goes through [Policy.canReplace] /
 * [Policy.canDelete], so a running (or lifetime) rule can never be removed or loosened from the UI. YouTube
 * blocks have no remove or switch-off operation at all: Shorts can only be blocked, channels only added.
 */
object RuleStore {

    private const val FILE = "rules"
    private const val KEY = "rules_v1"
    private const val YOUTUBE_KEY = "youtube_v1"

    private lateinit var prefs: SharedPreferences
    private val _rules = MutableStateFlow<List<Rule>>(emptyList())
    val rules: StateFlow<List<Rule>> get() = _rules
    private val _youtube = MutableStateFlow(YouTubeBlock())
    val youtube: StateFlow<YouTubeBlock> get() = _youtube

    @Synchronized
    fun init(context: Context) {
        if (::prefs.isInitialized) return
        prefs = context.applicationContext.getSharedPreferences(FILE, Context.MODE_PRIVATE)
        _rules.value = RuleJson.decode(prefs.getString(KEY, null))
        _youtube.value = RuleJson.decodeYouTube(prefs.getString(YOUTUBE_KEY, null))
    }

    fun policy(context: Context, now: LocalDateTime = LocalDateTime.now()): Policy {
        init(context)
        return Policy(_rules.value, now, ClockGuard.isTrusted(context), _youtube.value)
    }

    sealed interface SaveResult {
        data object Saved : SaveResult
        data object Empty : SaveResult
        data object Locked : SaveResult
    }

    @Synchronized
    fun save(context: Context, rule: Rule): SaveResult {
        init(context)
        if (rule.isEmpty) return SaveResult.Empty
        val current = _rules.value
        val existing = current.firstOrNull { it.id == rule.id }
        if (existing != null && !policy(context).canReplace(existing, rule)) return SaveResult.Locked
        val updated = if (existing == null) current + rule else current.map { if (it.id == rule.id) rule else it }
        write(context, updated)
        return SaveResult.Saved
    }

    @Synchronized
    fun delete(context: Context, id: String): Boolean {
        init(context)
        val rule = _rules.value.firstOrNull { it.id == id } ?: return false
        if (!policy(context).canDelete(rule)) return false
        write(context, _rules.value.filterNot { it.id == id })
        return true
    }

    /** Blocks YouTube Shorts for good. There is no way to undo it. */
    @Synchronized
    fun blockShorts(context: Context) {
        init(context)
        val current = _youtube.value
        if (current.shorts) return
        writeYouTube(context, current.copy(shorts = true, shortsSince = System.currentTimeMillis()))
    }

    sealed interface AddChannelResult {
        data class Added(val name: String) : AddChannelResult
        data object Invalid : AddChannelResult
        data object Duplicate : AddChannelResult
    }

    /** Blocks a YouTube channel for good. There is no way to remove it again. */
    @Synchronized
    fun addChannel(context: Context, input: String): AddChannelResult {
        init(context)
        val name = Channels.parseInput(input) ?: return AddChannelResult.Invalid
        val current = _youtube.value
        if (current.hasChannel(name)) return AddChannelResult.Duplicate
        writeYouTube(context, current.copy(channels = current.channels + name))
        return AddChannelResult.Added(name)
    }

    @SuppressLint("ApplySharedPref")
    private fun writeYouTube(context: Context, block: YouTubeBlock) {
        check(_youtube.value.canBecome(block)) { "YouTube blocks can only grow" }
        prefs.edit().putString(YOUTUBE_KEY, RuleJson.encodeYouTube(block)).commit()
        _youtube.value = block
        Enforcer.sync(context)
    }

    @SuppressLint("ApplySharedPref") // a rule must be on disk before the UI says it's saved
    private fun write(context: Context, rules: List<Rule>) {
        prefs.edit().putString(KEY, RuleJson.encode(rules)).commit()
        _rules.value = rules
        Enforcer.sync(context)
    }
}
