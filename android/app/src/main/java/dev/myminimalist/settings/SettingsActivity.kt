package dev.myminimalist.settings

import android.app.KeyguardManager
import android.content.Intent
import android.hardware.biometrics.BiometricManager.Authenticators
import android.hardware.biometrics.BiometricPrompt
import android.os.Build
import android.os.Bundle
import android.os.CancellationSignal
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.systemBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import dev.myminimalist.core.Policy
import dev.myminimalist.core.Rule
import dev.myminimalist.core.RuleKind
import dev.myminimalist.data.Prefs
import dev.myminimalist.data.RuleStore
import dev.myminimalist.guard.DeviceOwner
import dev.myminimalist.guard.SelfHeal
import dev.myminimalist.guard.Setup
import dev.myminimalist.guard.SetupStatus
import dev.myminimalist.ui.Format
import dev.myminimalist.ui.MinimalTheme
import kotlinx.coroutines.delay

/**
 * Rules, YouTube blocks, setup checklist and home-screen options.
 *
 * What is blocked stays hidden until the phone's screen lock is confirmed (fingerprint, PIN, pattern or
 * password), and hides again whenever this screen leaves view: going home, switching apps, screen off.
 */
class SettingsActivity : ComponentActivity() {

    private var revealed by mutableStateOf(false)

    private val confirmCredential =
        registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { result ->
            if (result.resultCode == RESULT_OK) revealed = true
        }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        revealed = savedInstanceState?.getBoolean(KEY_REVEALED) == true
        enableEdgeToEdge()
        setContent {
            MinimalTheme {
                val rules by RuleStore.rules.collectAsStateWithLifecycle()
                val youtube by RuleStore.youtube.collectAsStateWithLifecycle()
                val hidden = !revealed && (rules.isNotEmpty() || youtube.isActive)
                var editing by remember { mutableStateOf<String?>(null) }
                when (val id = editing) {
                    null -> SettingsScreen(hidden, onReveal = ::reveal, onEdit = { editing = it }, onClose = ::finish)
                    else -> {
                        BackHandler { editing = null }
                        RuleEditor(
                            ruleId = id.takeIf { it != NEW_RULE },
                            cover = if (hidden) ({ HiddenEditor(onReveal = ::reveal) }) else null,
                            onDone = { editing = null },
                        )
                    }
                }
            }
        }
    }

    override fun onStop() {
        super.onStop()
        if (!isChangingConfigurations) revealed = false
    }

    override fun onSaveInstanceState(outState: Bundle) {
        super.onSaveInstanceState(outState)
        // Survives a rotation, never a return to the app.
        outState.putBoolean(KEY_REVEALED, revealed && isChangingConfigurations)
    }

    /** Asks for the phone's screen lock, then shows what is blocked. */
    private fun reveal() {
        val keyguard = getSystemService(KeyguardManager::class.java)
        if (keyguard == null || !keyguard.isDeviceSecure) {
            revealed = true // No screen lock to ask for.
            return
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            BiometricPrompt.Builder(this)
                .setTitle(PROMPT_TITLE)
                .setSubtitle(PROMPT_SUBTITLE)
                .setAllowedAuthenticators(Authenticators.BIOMETRIC_STRONG or Authenticators.DEVICE_CREDENTIAL)
                .build()
                .authenticate(
                    CancellationSignal(),
                    mainExecutor,
                    object : BiometricPrompt.AuthenticationCallback() {
                        override fun onAuthenticationSucceeded(result: BiometricPrompt.AuthenticationResult) {
                            revealed = true
                        }
                    },
                )
        } else {
            // Before Android 11 this is the only check that accepts a PIN, pattern or password.
            @Suppress("DEPRECATION")
            val intent = keyguard.createConfirmDeviceCredentialIntent(PROMPT_TITLE, PROMPT_SUBTITLE)
            if (intent != null) confirmCredential.launch(intent) else revealed = true
        }
    }

    companion object {
        const val NEW_RULE = "new"
        private const val KEY_REVEALED = "revealed"
        private const val PROMPT_TITLE = "Show what's blocked"
        private const val PROMPT_SUBTITLE = "Your blocked sites, apps and channels"
    }
}

/** Recomputes the policy every 30 s so lock states and "until" times stay current. */
@Composable
fun rememberPolicy(): Policy {
    val context = LocalContext.current
    val rules by RuleStore.rules.collectAsStateWithLifecycle()
    val youtube by RuleStore.youtube.collectAsStateWithLifecycle()
    var tick by remember { mutableIntStateOf(0) }
    LaunchedEffect(Unit) {
        while (true) {
            delay(30_000)
            tick++
        }
    }
    return remember(rules, youtube, tick) { RuleStore.policy(context) }
}

@Composable
private fun SettingsScreen(hidden: Boolean, onReveal: () -> Unit, onEdit: (String) -> Unit, onClose: () -> Unit) {
    val context = LocalContext.current
    val policy = rememberPolicy()
    var status by remember { mutableStateOf(Setup.status(context)) }
    LifecycleResumeEffect(Unit) {
        status = Setup.status(context)
        onPauseOrDispose { }
    }
    val open: (Intent) -> Unit = { intent -> runCatching { context.startActivity(intent) } }

    Column(
        Modifier
            .fillMaxSize()
            .systemBarsPadding()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 24.dp, vertical = 16.dp),
    ) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("focus", fontSize = 34.sp, fontWeight = FontWeight.Light, modifier = Modifier.weight(1f))
            TextButton(onClick = onClose) { Text("done") }
        }
        Spacer(Modifier.height(8.dp))

        Section("Rules")
        if (hidden) {
            HiddenNotice("🔒 Your blocked sites, apps and channels are hidden.", onReveal)
        } else {
            if (policy.rules.isEmpty()) {
                Dim("No rules yet. A rule blocks sites and apps on a daily schedule or for good.")
            }
            for (rule in policy.rules) {
                RuleRow(rule, policy) { onEdit(rule.id) }
                HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
            }
            Spacer(Modifier.height(12.dp))
            OutlinedButton(onClick = { onEdit(SettingsActivity.NEW_RULE) }) { Text("New rule") }
        }

        Section("YouTube")
        if (hidden) Dim("🔒 Hidden with your rules.") else YouTubeSection(policy.youtube)

        Section("Setup")
        SetupChecklist(status, open)

        Section("Home screen")
        HomeOptions(status)

        Section("Maximum protection (optional)")
        MaximumProtection(status, policy) { status = Setup.status(context) }

        Spacer(Modifier.height(32.dp))
        Dim("This app has no internet permission. Nothing you set or browse leaves this phone.")
        Spacer(Modifier.height(24.dp))
    }
}

/** Stands in for the rule editor when this screen was left with it open. Its unsaved changes are kept. */
@Composable
private fun HiddenEditor(onReveal: () -> Unit) {
    Column(
        Modifier
            .fillMaxSize()
            .systemBarsPadding()
            .padding(horizontal = 24.dp, vertical = 16.dp),
    ) {
        Text("focus", fontSize = 34.sp, fontWeight = FontWeight.Light)
        Spacer(Modifier.height(24.dp))
        HiddenNotice("🔒 Hidden while you were away. Your unsaved changes are kept.", onReveal)
    }
}

@Composable
private fun HiddenNotice(message: String, onReveal: () -> Unit) {
    val context = LocalContext.current
    var screenLock by remember { mutableStateOf(true) }
    LifecycleResumeEffect(Unit) {
        screenLock = context.getSystemService(KeyguardManager::class.java)?.isDeviceSecure == true
        onPauseOrDispose { }
    }
    Dim(message)
    if (!screenLock) {
        Dim("This phone has no screen lock, so anyone can show them. Set a PIN, pattern or password to keep them hidden.")
    }
    Spacer(Modifier.height(8.dp))
    OutlinedButton(onClick = onReveal) { Text("Show") }
}

@Composable
private fun RuleRow(rule: Rule, policy: Policy, onClick: () -> Unit) {
    val context = LocalContext.current
    val state = when {
        rule.kind == RuleKind.LIFETIME -> "locked for good"
        !policy.clockTrusted -> "on · auto time is off"
        policy.isActive(rule) -> policy.activeUntil(rule)?.let { "on until ${Format.moment(context, it, policy.now)}" } ?: "on"
        else -> rule.schedule?.nextStart(policy.now)?.let { "starts ${Format.moment(context, it, policy.now)}" } ?: "off"
    }
    val timing = when (rule.kind) {
        RuleKind.LIFETIME -> "Lifetime · since ${Format.date(rule.createdAt)}"
        RuleKind.SCHEDULE -> Format.schedule(context, rule.schedule!!)
    }
    Column(
        Modifier
            .fillMaxWidth()
            .clickable(onClick = onClick)
            .padding(vertical = 14.dp),
    ) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(rule.name, style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
            Text(
                (if (policy.isLocked(rule)) "🔒 " else "") + state,
                fontSize = 13.sp,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
        Dim(timing)
        Dim(targetSummary(rule))
    }
}

private fun targetSummary(rule: Rule): String {
    val sites = rule.domains.sorted()
    val siteText = when {
        sites.isEmpty() -> null
        sites.size <= 3 -> sites.joinToString(", ")
        else -> sites.take(3).joinToString(", ") + " +${sites.size - 3}"
    }
    val appText = when (rule.packages.size) {
        0 -> null
        1 -> "1 app"
        else -> "${rule.packages.size} apps"
    }
    return listOfNotNull(siteText, appText).joinToString(" · ")
}

@Composable
private fun SetupChecklist(status: SetupStatus, open: (Intent) -> Unit) {
    val context = LocalContext.current
    SetupRow(
        done = status.guardEnabled && status.guardRunning,
        title = "Guard",
        detail = when {
            status.guardEnabled && !status.guardRunning -> "Switched on but not running. Restart the phone."
            else -> "Turn on “my minimalist” under Accessibility → Installed apps. It watches which app or site is " +
                "on screen. If the switch is greyed out (Android 13+): App info → ⋮ → Allow restricted settings."
        },
        actions = listOf(
            "Accessibility" to { open(Setup.accessibilityIntent()) },
            "App info" to { open(Setup.appInfoIntent(context)) },
        ),
    )
    SetupRow(
        done = status.adminActive,
        title = "Uninstall protection",
        detail = "Device admin: Android won't uninstall the app while it is on.",
        actions = listOf("Turn on" to { open(Setup.adminIntent(context)) }),
    )
    SetupRow(
        done = status.defaultHome,
        title = "Home screen",
        detail = "Make this the default home app.",
        actions = listOf("Set" to { open(Setup.homeIntent(context)) }),
    )
    SetupRow(
        done = status.batteryUnrestricted,
        title = "Battery",
        detail = "Lets the guard and schedules run without being put to sleep.",
        actions = listOf("Allow" to { open(Setup.batteryIntent(context)) }),
    )
    SetupRow(
        done = status.autoTime,
        title = "Automatic date & time",
        detail = "Schedules trust the clock only while date, time and time zone are automatic. " +
            "While either is off, every schedule is enforced all day.",
        actions = listOf("Open" to { open(Setup.dateIntent()) }),
    )
}

@Composable
private fun SetupRow(done: Boolean, title: String, detail: String, actions: List<Pair<String, () -> Unit>>) {
    Row(Modifier.padding(vertical = 10.dp)) {
        Text(
            if (done) "✓" else "○",
            fontSize = 18.sp,
            color = if (done) MaterialTheme.colorScheme.onBackground else MaterialTheme.colorScheme.error,
            modifier = Modifier.width(28.dp),
        )
        Column(Modifier.weight(1f)) {
            Text(title, style = MaterialTheme.typography.titleSmall)
            Dim(detail)
            if (!done) {
                Row {
                    for ((label, action) in actions) TextButton(onClick = action) { Text(label) }
                }
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun HomeOptions(status: SetupStatus) {
    val context = LocalContext.current
    val pauseApps by Prefs.pauseApps.collectAsStateWithLifecycle()
    var seconds by remember { mutableIntStateOf(Prefs.pauseSeconds) }
    var gray by remember { mutableStateOf(SelfHeal.isGrayscale(context)) }

    Text("Pause before distracting apps", style = MaterialTheme.typography.titleSmall)
    Dim(
        "Long-press an app on the home screen and choose “Pause before opening”. " +
            "${pauseApps.size} app(s) have a pause.",
    )
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        for (s in listOf(5, 10, 20, 30)) {
            FilterChip(
                selected = seconds == s,
                onClick = {
                    seconds = s
                    Prefs.pauseSeconds = s
                },
                label = { Text("${s}s") },
            )
        }
    }
    Spacer(Modifier.height(12.dp))
    Row(verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text("Grayscale screen", style = MaterialTheme.typography.titleSmall)
            Dim(if (status.selfHeal) "Colour makes apps more tempting." else "Needs the self-heal permission below.")
        }
        Switch(
            checked = gray,
            enabled = status.selfHeal,
            onCheckedChange = { on -> if (SelfHeal.setGrayscale(context, on)) gray = on },
        )
    }
}

@Composable
private fun MaximumProtection(status: SetupStatus, policy: Policy, onChanged: () -> Unit) {
    val context = LocalContext.current
    Dim(
        "The guard above stops the usual ways around a block. These two optional steps, done once from a " +
            "computer with USB debugging, close the rest.",
    )
    Spacer(Modifier.height(8.dp))
    CommandRow(
        done = status.deviceOwner,
        title = "Device owner",
        detail = "While rules or YouTube blocks exist: no safe mode, no new users or guests, no work profiles, no changing date & time, " +
            "no uninstalling; blocked apps disappear completely while blocked. Android only accepts this when no " +
            "accounts are on the phone, so remove them first and add them back afterwards.",
        command = Setup.deviceOwnerCommand(context),
    )
    if (status.deviceOwner) {
        if (!policy.protectionActive) {
            TextButton(onClick = {
                DeviceOwner.release(context)
                onChanged()
            }) { Text("Release device owner") }
        } else {
            Dim("Device owner can be released once no rules or YouTube blocks exist.")
        }
    }
    CommandRow(
        done = status.selfHeal,
        title = "Self-heal",
        detail = "If the guard is ever switched off, it is switched straight back on. Also enables grayscale.",
        command = Setup.selfHealCommand(context),
    )
}

@Composable
private fun CommandRow(done: Boolean, title: String, detail: String, command: String) {
    val clipboard = LocalClipboardManager.current
    Row(Modifier.padding(vertical = 10.dp)) {
        Text(if (done) "✓" else "○", fontSize = 18.sp, modifier = Modifier.width(28.dp))
        Column(Modifier.weight(1f)) {
            Text(title, style = MaterialTheme.typography.titleSmall)
            Dim(detail)
            if (!done) {
                SelectionContainer {
                    Text(command, fontFamily = FontFamily.Monospace, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
                }
                TextButton(onClick = { clipboard.setText(AnnotatedString(command)) }) { Text("Copy command") }
            }
        }
    }
}

@Composable
fun Section(title: String) {
    Spacer(Modifier.height(28.dp))
    Text(title.uppercase(), fontSize = 12.sp, letterSpacing = 1.5.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
    Spacer(Modifier.height(6.dp))
}

@Composable
fun Dim(text: String) {
    Text(text, fontSize = 13.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
}
