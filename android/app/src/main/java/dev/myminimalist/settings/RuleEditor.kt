package dev.myminimalist.settings

import android.text.format.DateFormat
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
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.systemBarsPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TimePicker
import androidx.compose.material3.rememberTimePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import dev.myminimalist.core.Domains
import dev.myminimalist.core.Presets
import dev.myminimalist.core.Rule
import dev.myminimalist.core.RuleKind
import dev.myminimalist.core.Schedule
import dev.myminimalist.data.RuleStore
import dev.myminimalist.launcher.AppsRepository
import dev.myminimalist.ui.Format
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.time.LocalDateTime
import java.util.UUID

private enum class Confirm { NONE, LIFETIME, STARTS_NOW }

/**
 * @param cover shown instead of the editor while what is blocked is hidden. The draft is kept meanwhile, so
 * hiding never loses unsaved changes.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun RuleEditor(ruleId: String?, cover: (@Composable () -> Unit)?, onDone: () -> Unit) {
    val context = LocalContext.current
    val policy = rememberPolicy()
    val existing = remember(ruleId) { ruleId?.let { id -> RuleStore.rules.value.firstOrNull { it.id == id } } }
    val locked = existing != null && policy.isLocked(existing)
    val lockedDomains = if (locked) existing!!.domains else emptySet()
    val lockedPackages = if (locked) existing!!.packages else emptySet()

    var name by remember { mutableStateOf(existing?.name.orEmpty()) }
    var kind by remember { mutableStateOf(existing?.kind ?: RuleKind.SCHEDULE) }
    var days by remember { mutableStateOf(existing?.schedule?.days ?: Schedule.WEEKDAYS) }
    var start by remember { mutableIntStateOf(existing?.schedule?.startMinute ?: (9 * 60)) }
    var end by remember { mutableIntStateOf(existing?.schedule?.endMinute ?: (17 * 60)) }
    var domains by remember { mutableStateOf(existing?.domains ?: emptySet()) }
    var packages by remember { mutableStateOf(existing?.packages ?: emptySet()) }

    var domainInput by remember { mutableStateOf("") }
    var domainError by remember { mutableStateOf<String?>(null) }
    var error by remember { mutableStateOf<String?>(null) }
    var pickingTime by remember { mutableStateOf<String?>(null) }
    var pickingApps by remember { mutableStateOf(false) }
    var confirm by remember { mutableStateOf(Confirm.NONE) }
    var installed by remember { mutableStateOf<Map<String, String>>(emptyMap()) }

    LaunchedEffect(Unit) {
        installed = withContext(Dispatchers.Default) {
            AppsRepository(context).load().associate { it.packageName to it.label }
        }
    }

    if (cover != null) {
        cover()
        return
    }

    fun build(): Rule {
        val presetNames = Presets.ALL.filter { p -> p.domains.all { it in domains } }.map { it.name }
        val fallbackName = presetNames.take(2).joinToString(" & ").ifEmpty { "Focus" }
        return Rule(
            id = existing?.id ?: UUID.randomUUID().toString(),
            name = name.trim().ifEmpty { fallbackName },
            kind = kind,
            schedule = if (kind == RuleKind.SCHEDULE) Schedule(days, start, end) else null,
            domains = domains,
            packages = packages,
            createdAt = existing?.createdAt ?: System.currentTimeMillis(),
        )
    }

    fun commit() {
        confirm = Confirm.NONE
        when (RuleStore.save(context, build())) {
            RuleStore.SaveResult.Saved -> onDone()
            RuleStore.SaveResult.Empty -> error = "Add at least one site or app."
            RuleStore.SaveResult.Locked -> error = "This rule is locked right now and can only be tightened."
        }
    }

    fun attemptSave() {
        error = null
        val rule = build()
        when {
            rule.isEmpty -> error = "Add at least one site or app."
            kind == RuleKind.SCHEDULE && days.isEmpty() -> error = "Pick at least one day."
            kind == RuleKind.LIFETIME && (existing == null || existing != rule) -> confirm = Confirm.LIFETIME
            kind == RuleKind.SCHEDULE && !locked && rule.schedule!!.isActive(LocalDateTime.now()) -> confirm = Confirm.STARTS_NOW
            else -> commit()
        }
    }

    Column(
        Modifier
            .fillMaxSize()
            .systemBarsPadding()
            .imePadding()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 24.dp, vertical = 16.dp),
    ) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(
                if (existing == null) "New rule" else "Edit rule",
                fontSize = 30.sp,
                fontWeight = FontWeight.Light,
                modifier = Modifier.weight(1f),
            )
            TextButton(onClick = onDone) { Text("cancel") }
        }

        if (locked) {
            Spacer(Modifier.height(8.dp))
            val until = existing?.let(policy::activeUntil)
            Text(
                when {
                    existing?.kind == RuleKind.LIFETIME -> "🔒 Locked for good."
                    until != null -> "🔒 Locked until ${Format.moment(context, until, policy.now)}."
                    else -> "🔒 Locked while automatic time is off."
                } + " You can add sites and apps, but not remove them or change the timing.",
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }

        Spacer(Modifier.height(16.dp))
        OutlinedTextField(
            value = name,
            onValueChange = { name = it },
            label = { Text("Name") },
            placeholder = { Text("e.g. Work focus") },
            singleLine = true,
            modifier = Modifier.fillMaxWidth(),
        )

        Section("When")
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            FilterChip(
                selected = kind == RuleKind.SCHEDULE,
                enabled = !locked,
                onClick = { kind = RuleKind.SCHEDULE },
                label = { Text("Daily schedule") },
            )
            FilterChip(
                selected = kind == RuleKind.LIFETIME,
                enabled = !locked,
                onClick = { kind = RuleKind.LIFETIME },
                label = { Text("Lifetime") },
            )
        }
        if (kind == RuleKind.LIFETIME) {
            Dim("Blocked forever. A lifetime rule can never be removed or weakened.")
        } else {
            Spacer(Modifier.height(8.dp))
            FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                for (d in 1..7) {
                    FilterChip(
                        selected = d in days,
                        enabled = !locked,
                        onClick = { days = if (d in days) days - d else days + d },
                        label = { Text(Format.dayShort(d)) },
                    )
                }
            }
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                OutlinedButton(enabled = !locked, onClick = { pickingTime = "start" }) {
                    Text("From ${Format.minute(context, start)}")
                }
                OutlinedButton(enabled = !locked, onClick = { pickingTime = "end" }) {
                    Text("To ${Format.minute(context, end)}")
                }
            }
            Dim(
                when {
                    start == end -> "24 hours from the start time."
                    end < start -> "Runs past midnight into the next day."
                    else -> ""
                },
            )
            if (!locked) {
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    QuickSchedule("Work hours") { days = Schedule.WEEKDAYS; start = 9 * 60; end = 17 * 60 }
                    QuickSchedule("Evenings") { days = Schedule.EVERY_DAY; start = 20 * 60; end = 7 * 60 }
                    QuickSchedule("All day") { days = Schedule.EVERY_DAY; start = 0; end = 0 }
                }
            }
        }

        Section("Sites & apps")
        Dim("Each preset covers the website (all its subdomains) and its apps.")
        Spacer(Modifier.height(6.dp))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            for (preset in Presets.ALL) {
                val selected = preset.domains.all { it in domains }
                val lockedPreset = preset.domains.any { it in lockedDomains } || preset.packages.any { it in lockedPackages }
                FilterChip(
                    selected = selected,
                    enabled = !(selected && lockedPreset),
                    onClick = {
                        if (selected) {
                            domains = domains - (preset.domains - lockedDomains)
                            packages = packages - (preset.packages - lockedPackages)
                        } else {
                            domains = domains + preset.domains
                            packages = packages + preset.packages
                        }
                    },
                    label = { Text(preset.name) },
                )
            }
        }

        Spacer(Modifier.height(12.dp))
        Row(verticalAlignment = Alignment.CenterVertically) {
            OutlinedTextField(
                value = domainInput,
                onValueChange = {
                    domainInput = it
                    domainError = null
                },
                label = { Text("Add a website") },
                placeholder = { Text("news.example.com") },
                singleLine = true,
                isError = domainError != null,
                supportingText = domainError?.let { { Text(it) } },
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri, imeAction = ImeAction.Done),
                keyboardActions = KeyboardActions(onDone = {
                    val d = Domains.normalizeEntry(domainInput)
                    if (d == null) domainError = "That doesn't look like a web address." else {
                        domains = domains + d
                        domainInput = ""
                    }
                }),
                modifier = Modifier.weight(1f),
            )
            TextButton(onClick = {
                val d = Domains.normalizeEntry(domainInput)
                if (d == null) domainError = "That doesn't look like a web address." else {
                    domains = domains + d
                    domainInput = ""
                }
            }) { Text("Add") }
        }
        for (d in domains.sorted()) {
            TargetRow(d, removable = d !in lockedDomains) { domains = domains - d }
        }

        Spacer(Modifier.height(12.dp))
        OutlinedButton(onClick = { pickingApps = true }) { Text("Choose apps") }
        val shown = packages.filter { it in installed }.sortedBy { installed[it]!!.lowercase() }
        for (pkg in shown) {
            TargetRow(installed[pkg]!!, removable = pkg !in lockedPackages) { packages = packages - pkg }
        }
        val notInstalled = packages.size - shown.size
        if (notInstalled > 0) {
            Dim("+ $notInstalled app variant(s) from presets that aren't installed. They're blocked if ever installed.")
        }

        error?.let {
            Spacer(Modifier.height(12.dp))
            Text(it, color = MaterialTheme.colorScheme.error)
        }
        Spacer(Modifier.height(20.dp))
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Button(onClick = { attemptSave() }) { Text("Save") }
            if (existing != null && policy.canDelete(existing)) {
                TextButton(onClick = {
                    if (RuleStore.delete(context, existing.id)) onDone() else error = "This rule is locked right now."
                }) { Text("Delete rule") }
            }
        }
        Spacer(Modifier.height(32.dp))
    }

    pickingTime?.let { which ->
        TimePickDialog(
            initialMinute = if (which == "start") start else end,
            onDismiss = { pickingTime = null },
            onPick = { minute ->
                if (which == "start") start = minute else end = minute
                pickingTime = null
            },
        )
    }

    if (pickingApps) {
        AppPickerDialog(
            selected = packages,
            locked = lockedPackages,
            onDismiss = { pickingApps = false },
            onConfirm = {
                packages = it
                pickingApps = false
            },
        )
    }

    when (confirm) {
        Confirm.LIFETIME -> LifetimeConfirmDialog(onCancel = { confirm = Confirm.NONE }, onConfirm = ::commit)
        Confirm.STARTS_NOW -> {
            val until = build().schedule?.activeUntil(LocalDateTime.now())
            AlertDialog(
                onDismissRequest = { confirm = Confirm.NONE },
                title = { Text("This starts right now") },
                text = {
                    Text(
                        "The rule is active immediately" +
                            (until?.let { " and stays locked until ${Format.moment(context, it)}" } ?: "") +
                            ". You won't be able to remove it before then.",
                    )
                },
                confirmButton = { TextButton(onClick = ::commit) { Text("Start now") } },
                dismissButton = { TextButton(onClick = { confirm = Confirm.NONE }) { Text("Cancel") } },
            )
        }
        Confirm.NONE -> Unit
    }
}

@Composable
private fun QuickSchedule(label: String, onClick: () -> Unit) {
    TextButton(onClick = onClick) { Text(label, fontSize = 13.sp) }
}

@Composable
private fun TargetRow(text: String, removable: Boolean, onRemove: () -> Unit) {
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
        Text(text, modifier = Modifier.weight(1f))
        if (removable) {
            TextButton(onClick = onRemove) { Text("remove") }
        } else {
            Text("🔒", modifier = Modifier.padding(12.dp))
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun TimePickDialog(initialMinute: Int, onDismiss: () -> Unit, onPick: (Int) -> Unit) {
    val context = LocalContext.current
    val state = rememberTimePickerState(
        initialHour = initialMinute / 60,
        initialMinute = initialMinute % 60,
        is24Hour = DateFormat.is24HourFormat(context),
    )
    AlertDialog(
        onDismissRequest = onDismiss,
        confirmButton = { TextButton(onClick = { onPick(state.hour * 60 + state.minute) }) { Text("OK") } },
        dismissButton = { TextButton(onClick = onDismiss) { Text("Cancel") } },
        text = { TimePicker(state = state) },
    )
}

@Composable
private fun LifetimeConfirmDialog(onCancel: () -> Unit, onConfirm: () -> Unit) = ForeverDialog(
    message = "A lifetime rule can never be removed or weakened, not even by you later. While it exists, " +
        "this app can't be switched off or uninstalled.",
    onCancel = onCancel,
    onConfirm = onConfirm,
)

/** Asks for “forever” to be typed before something permanent. */
@Composable
fun ForeverDialog(message: String, onCancel: () -> Unit, onConfirm: () -> Unit) {
    var typed by remember { mutableStateOf("") }
    AlertDialog(
        onDismissRequest = onCancel,
        title = { Text("Block forever?") },
        text = {
            Column {
                Text("$message Type “forever” to confirm.")
                Spacer(Modifier.height(12.dp))
                OutlinedTextField(value = typed, onValueChange = { typed = it }, singleLine = true)
            }
        },
        confirmButton = {
            TextButton(enabled = typed.trim().equals("forever", ignoreCase = true), onClick = onConfirm) {
                Text("Block forever")
            }
        },
        dismissButton = { TextButton(onClick = onCancel) { Text("Cancel") } },
    )
}

private data class PickableApp(val packageName: String, val label: String)

@Composable
private fun AppPickerDialog(
    selected: Set<String>,
    locked: Set<String>,
    onDismiss: () -> Unit,
    onConfirm: (Set<String>) -> Unit,
) {
    val context = LocalContext.current
    var apps by remember { mutableStateOf<List<PickableApp>?>(null) }
    var chosen by remember { mutableStateOf(selected) }
    var query by remember { mutableStateOf("") }

    LaunchedEffect(Unit) {
        apps = withContext(Dispatchers.Default) {
            val never = AppsRepository.unblockable(context)
            AppsRepository(context).load()
                .filter { it.packageName !in never }
                .distinctBy { it.packageName }
                .map { PickableApp(it.packageName, it.label) }
        }
    }

    Dialog(onDismissRequest = onDismiss, properties = DialogProperties(usePlatformDefaultWidth = false)) {
        Surface(Modifier.fillMaxSize()) {
            Column(
                Modifier
                    .systemBarsPadding()
                    .imePadding()
                    .padding(horizontal = 24.dp, vertical = 16.dp),
            ) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text("Apps to block", fontSize = 24.sp, fontWeight = FontWeight.Light, modifier = Modifier.weight(1f))
                    TextButton(onClick = { onConfirm(chosen) }) { Text("Done") }
                }
                OutlinedTextField(
                    value = query,
                    onValueChange = { query = it },
                    placeholder = { Text("search") },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                Spacer(Modifier.height(8.dp))
                val list = apps
                if (list == null) {
                    Dim("Loading…")
                } else {
                    val filtered = list.filter { query.isBlank() || it.label.contains(query.trim(), ignoreCase = true) }
                    LazyColumn(Modifier.weight(1f)) {
                        items(filtered, key = { it.packageName }) { app ->
                            val isLocked = app.packageName in locked
                            val checked = app.packageName in chosen
                            Row(
                                Modifier
                                    .fillMaxWidth()
                                    .clickable(enabled = !isLocked) {
                                        chosen = if (checked) chosen - app.packageName else chosen + app.packageName
                                    }
                                    .padding(vertical = 4.dp),
                                verticalAlignment = Alignment.CenterVertically,
                            ) {
                                Checkbox(
                                    checked = checked,
                                    enabled = !isLocked,
                                    onCheckedChange = {
                                        chosen = if (checked) chosen - app.packageName else chosen + app.packageName
                                    },
                                )
                                Text(app.label, modifier = Modifier.weight(1f))
                                if (isLocked) Text("🔒")
                            }
                        }
                    }
                }
            }
        }
    }
}
