package dev.myminimalist.data

import dev.myminimalist.core.Rule
import dev.myminimalist.core.RuleKind
import dev.myminimalist.core.Schedule
import dev.myminimalist.core.YouTubeBlock
import org.json.JSONArray
import org.json.JSONObject

object RuleJson {

    fun encode(rules: List<Rule>): String {
        val array = JSONArray()
        for (rule in rules) {
            val o = JSONObject()
            o.put("id", rule.id)
            o.put("name", rule.name)
            o.put("kind", rule.kind.name)
            o.put("createdAt", rule.createdAt)
            o.put("domains", JSONArray(rule.domains.sorted()))
            o.put("packages", JSONArray(rule.packages.sorted()))
            rule.schedule?.let { s ->
                o.put(
                    "schedule",
                    JSONObject()
                        .put("days", JSONArray(s.days.sorted()))
                        .put("start", s.startMinute)
                        .put("end", s.endMinute),
                )
            }
            array.put(o)
        }
        return array.toString()
    }

    fun decode(json: String?): List<Rule> {
        if (json.isNullOrBlank()) return emptyList()
        val array = JSONArray(json)
        val out = ArrayList<Rule>(array.length())
        for (i in 0 until array.length()) {
            val o = array.getJSONObject(i)
            val schedule = o.optJSONObject("schedule")?.let { s ->
                Schedule(
                    days = s.getJSONArray("days").toIntSet(),
                    startMinute = s.getInt("start"),
                    endMinute = s.getInt("end"),
                )
            }
            out += Rule(
                id = o.getString("id"),
                name = o.optString("name"),
                kind = RuleKind.valueOf(o.getString("kind")),
                schedule = schedule,
                domains = o.getJSONArray("domains").toStringSet(),
                packages = o.getJSONArray("packages").toStringSet(),
                createdAt = o.optLong("createdAt"),
            )
        }
        return out
    }

    fun encodeYouTube(block: YouTubeBlock): String = JSONObject()
        .put("shorts", block.shorts)
        .put("shortsSince", block.shortsSince)
        .put("channels", JSONArray(block.channels))
        .toString()

    fun decodeYouTube(json: String?): YouTubeBlock {
        if (json.isNullOrBlank()) return YouTubeBlock()
        val o = JSONObject(json)
        val channels = o.optJSONArray("channels") ?: JSONArray()
        return YouTubeBlock(
            shorts = o.optBoolean("shorts"),
            shortsSince = o.optLong("shortsSince"),
            channels = (0 until channels.length()).map { channels.getString(it) },
        )
    }

    private fun JSONArray.toStringSet(): Set<String> = (0 until length()).mapTo(LinkedHashSet()) { getString(it) }
    private fun JSONArray.toIntSet(): Set<Int> = (0 until length()).mapTo(LinkedHashSet()) { getInt(it) }
}
