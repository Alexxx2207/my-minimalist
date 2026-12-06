package dev.myminimalist.guard

import android.content.Context
import dev.myminimalist.core.Policy
import dev.myminimalist.core.Rule
import dev.myminimalist.core.RuleKind
import dev.myminimalist.core.YouTubeHit
import dev.myminimalist.ui.Format

/** What the block screen says. [key] de-duplicates repeated triggers. */
data class BlockMessage(val key: String, val title: String, val detail: String)

object BlockMessages {

    fun ruleDetail(context: Context, rule: Rule, p: Policy): String = when {
        rule.kind == RuleKind.LIFETIME ->
            "Lifetime rule “${rule.name}”, set on ${Format.date(rule.createdAt)}. It stays on for good."
        !p.clockTrusted ->
            "Automatic date & time is off, so every schedule is enforced around the clock. " +
                "Switch automatic date, time and time zone back on to return to your schedules."
        else -> p.activeUntil(rule)?.let { "“${rule.name}” until ${Format.moment(context, it)}." }
            ?: "“${rule.name}” is on."
    }

    fun app(context: Context, pkg: String, rule: Rule, p: Policy) = BlockMessage(
        key = "app:$pkg",
        title = "${Format.appLabel(context, pkg)} is blocked",
        detail = ruleDetail(context, rule, p),
    )

    fun site(context: Context, host: String, rule: Rule, p: Policy) = BlockMessage(
        key = "site:$host",
        title = "${host.removePrefix("www.")} is blocked",
        detail = ruleDetail(context, rule, p),
    )

    fun otherBrowser(context: Context, pkg: String) = BlockMessage(
        key = "browser:$pkg",
        title = "${Format.appLabel(context, pkg)} is paused",
        detail = "Website or YouTube blocks are on and this browser can't be checked. " +
            "Use ${Browsers.HEADLINE.joinToString(", ")} instead.",
    )

    fun webApp() = BlockMessage(
        key = "webapp",
        title = "Web apps are paused",
        detail = "Installed web apps hide their address, so they're paused while website or YouTube blocks are on.",
    )

    fun tamper() = BlockMessage(
        key = "tamper",
        title = "This is locked",
        detail = "While you have rules or YouTube blocks, this app can't be stopped, reset or uninstalled. " +
            "Scheduled rules can be removed outside their hours. Lifetime rules and YouTube blocks can't be removed.",
    )

    fun youtube(hit: YouTubeHit) = when (hit) {
        YouTubeHit.Shorts -> BlockMessage(
            key = "youtube:shorts",
            title = "Shorts are blocked",
            detail = "Blocked for good. The rest of YouTube still works.",
        )
        is YouTubeHit.Channel -> BlockMessage(
            key = "youtube:${hit.key}",
            title = "${hit.name} is blocked",
            detail = "You blocked this channel for good.",
        )
    }

    fun otherYouTubeApp(context: Context, pkg: String) = BlockMessage(
        key = "youtube-app:$pkg",
        title = "${Format.appLabel(context, pkg)} is paused",
        detail = "Your YouTube blocks can only be checked in the YouTube app, so other YouTube apps stay closed.",
    )
}
