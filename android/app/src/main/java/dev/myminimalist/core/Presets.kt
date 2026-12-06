package dev.myminimalist.core

/** A ready-made group of a site's domains and its apps (including "lite" variants). */
data class Preset(val name: String, val domains: Set<String>, val packages: Set<String>)

object Presets {
    val ALL: List<Preset> = listOf(
        Preset(
            "Facebook",
            setOf("facebook.com", "fb.com", "fb.me", "fb.watch"),
            setOf("com.facebook.katana", "com.facebook.lite"),
        ),
        Preset(
            "Instagram",
            setOf("instagram.com", "instagr.am", "ig.me"),
            setOf("com.instagram.android", "com.instagram.lite"),
        ),
        Preset(
            "Messenger",
            setOf("messenger.com", "m.me"),
            setOf("com.facebook.orca", "com.facebook.mlite"),
        ),
        Preset(
            "LinkedIn",
            setOf("linkedin.com", "lnkd.in"),
            setOf("com.linkedin.android", "com.linkedin.android.lite"),
        ),
        Preset(
            "X / Twitter",
            setOf("x.com", "twitter.com", "t.co"),
            setOf("com.twitter.android", "com.twitter.android.lite"),
        ),
        Preset(
            "TikTok",
            setOf("tiktok.com"),
            setOf("com.zhiliaoapp.musically", "com.ss.android.ugc.trill", "com.zhiliaoapp.musically.go"),
        ),
        Preset(
            "YouTube",
            setOf("youtube.com", "youtu.be"),
            setOf("com.google.android.youtube"),
        ),
        Preset(
            "Reddit",
            setOf("reddit.com", "redd.it"),
            setOf("com.reddit.frontpage"),
        ),
        Preset(
            "Threads",
            setOf("threads.net", "threads.com"),
            setOf("com.instagram.barcelona"),
        ),
        Preset(
            "Snapchat",
            setOf("snapchat.com"),
            setOf("com.snapchat.android"),
        ),
        Preset(
            "Pinterest",
            setOf("pinterest.com", "pin.it"),
            setOf("com.pinterest"),
        ),
    )
}
