package dev.myminimalist.launcher

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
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
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import dev.myminimalist.core.RuleKind
import dev.myminimalist.data.Prefs
import dev.myminimalist.data.RuleStore
import dev.myminimalist.guard.GuardService
import dev.myminimalist.ui.Format
import kotlinx.coroutines.delay
import java.time.LocalDateTime

@Composable
fun LauncherScreen(model: LauncherModel, openSettings: () -> Unit) {
    val rules by RuleStore.rules.collectAsStateWithLifecycle()
    val youtube by RuleStore.youtube.collectAsStateWithLifecycle()
    val favoriteKeys by Prefs.favorites.collectAsStateWithLifecycle()
    val pickups by Prefs.pickupsToday.collectAsStateWithLifecycle()

    // Minute ticker; onResume also refreshes, since timers pause while the phone sleeps.
    LaunchedEffect(Unit) {
        while (true) {
            val current = LocalDateTime.now()
            model.now = current
            delay((60_000L - current.second * 1_000L - current.nano / 1_000_000L).coerceAtLeast(250L))
        }
    }
    LaunchedEffect(model.now, rules) { model.refreshPolicy() }

    Box(
        Modifier
            .fillMaxSize()
            .background(Color.Black),
    ) {
        if (model.drawerOpen) {
            AppDrawer(model)
        } else {
            val byKey = model.apps.associateBy { it.key }
            HomePage(
                model = model,
                favorites = favoriteKeys.mapNotNull { byKey[it] },
                pickups = pickups,
                hasRules = rules.isNotEmpty() || youtube.isActive,
                openSettings = openSettings,
            )
        }

        model.notice?.let { notice ->
            LaunchedEffect(notice) {
                delay(3_000)
                model.notice = null
            }
            Text(
                notice,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .systemBarsPadding()
                    .padding(bottom = 96.dp, start = 24.dp, end = 24.dp),
            )
        }

        model.pauseApp?.let { app ->
            PauseOverlay(
                app = app,
                seconds = Prefs.pauseSeconds,
                onCancel = { model.pauseApp = null },
                onOpen = { model.start(app) },
            )
        }

        model.menuApp?.let { app -> AppMenu(model, app, favoriteKeys) }
    }
}

@Composable
private fun HomePage(
    model: LauncherModel,
    favorites: List<AppEntry>,
    pickups: Int,
    hasRules: Boolean,
    openSettings: () -> Unit,
) {
    val context = LocalContext.current
    val dim = MaterialTheme.colorScheme.onSurfaceVariant
    var drag by remember { mutableFloatStateOf(0f) }

    Column(
        Modifier
            .fillMaxSize()
            .systemBarsPadding()
            .padding(horizontal = 28.dp, vertical = 16.dp)
            .pointerInput(Unit) {
                detectVerticalDragGestures(
                    onDragStart = { drag = 0f },
                    onDragEnd = {
                        when {
                            drag < -150f -> model.openDrawer()
                            drag > 150f -> GuardService.instance?.openNotifications()
                        }
                    },
                    onVerticalDrag = { _, dy -> drag += dy },
                )
            },
    ) {
        Spacer(Modifier.height(56.dp))
        Text(
            Format.clock(context, model.now.toLocalTime()),
            fontSize = 80.sp,
            fontWeight = FontWeight.Thin,
            letterSpacing = (-2).sp,
        )
        Text(Format.today(), color = dim, fontSize = 16.sp)
        Spacer(Modifier.height(20.dp))

        if (hasRules && !model.guardEnabled) {
            Text(
                "guard is off · tap to fix",
                color = MaterialTheme.colorScheme.error,
                modifier = Modifier.clickable(onClick = openSettings).padding(vertical = 4.dp),
            )
        }
        focusLine(model)?.let { Text(it, color = dim, fontSize = 14.sp) }
        if (pickups > 0) {
            Text(
                if (pickups == 1) "1 pickup today" else "$pickups pickups today",
                color = dim,
                fontSize = 14.sp,
            )
        }

        Spacer(Modifier.weight(1f))
        if (favorites.isEmpty() && model.apps.isNotEmpty()) {
            Text(
                "Swipe up for apps. Long-press one to keep it here.",
                color = dim,
                fontSize = 14.sp,
            )
        }
        for (app in favorites) {
            AppText(
                app = app,
                blocked = model.isBlocked(app),
                fontSize = 26,
                onClick = { model.launch(app) },
                onLongClick = { model.menuApp = app },
            )
        }
        Spacer(Modifier.weight(1f))

        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            Text(
                "apps",
                color = dim,
                modifier = Modifier
                    .clickable { model.openDrawer() }
                    .padding(vertical = 12.dp, horizontal = 4.dp),
            )
            Text(
                "focus",
                color = dim,
                modifier = Modifier
                    .clickable(onClick = openSettings)
                    .padding(vertical = 12.dp, horizontal = 4.dp),
            )
        }
    }
}

/** "focus until 17:00", "next focus tomorrow 09:00", or a clock warning. */
@Composable
private fun focusLine(model: LauncherModel): String? {
    val context = LocalContext.current
    val p = model.policy
    val schedules = p.rules.filter { it.kind == RuleKind.SCHEDULE }
    if (schedules.isNotEmpty() && !p.clockTrusted) return "automatic time is off · all schedules enforced"
    val activeSchedules = p.activeRules.filter { it.kind == RuleKind.SCHEDULE }
    if (activeSchedules.isNotEmpty()) {
        val until = activeSchedules.mapNotNull { p.activeUntil(it) }.maxOrNull()
        return if (until != null) "focus until ${Format.moment(context, until, p.now)}" else "focus on"
    }
    val next = schedules.mapNotNull { it.schedule?.nextStart(p.now) }.minOrNull()
    if (next != null) return "next focus ${Format.moment(context, next, p.now)}"
    if (p.rules.any { it.kind == RuleKind.LIFETIME }) return "lifetime rules on"
    return null
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun AppText(
    app: AppEntry,
    blocked: Boolean,
    fontSize: Int,
    onClick: () -> Unit,
    onLongClick: () -> Unit,
) {
    val color = if (blocked) MaterialTheme.colorScheme.outline else MaterialTheme.colorScheme.onBackground
    Text(
        text = app.label + if (app.isWork) " · work" else "",
        fontSize = fontSize.sp,
        fontWeight = FontWeight.Light,
        color = color,
        modifier = Modifier
            .fillMaxWidth()
            .combinedClickable(onClick = onClick, onLongClick = onLongClick)
            .padding(vertical = 10.dp),
    )
}

@Composable
private fun AppDrawer(model: LauncherModel) {
    val focus = remember { FocusRequester() }
    val dim = MaterialTheme.colorScheme.onSurfaceVariant
    val policy = model.policy
    val query = model.query
    val visible = remember(model.apps, query, policy) {
        model.apps.filter { !model.isBlocked(it, policy) && (query.isBlank() || it.label.contains(query.trim(), ignoreCase = true)) }
    }
    val hidden = remember(model.apps, policy) { model.apps.count { model.isBlocked(it, policy) } }

    Column(
        Modifier
            .fillMaxSize()
            .systemBarsPadding()
            .imePadding()
            .padding(horizontal = 28.dp),
    ) {
        Spacer(Modifier.height(24.dp))
        BasicTextField(
            value = query,
            onValueChange = { model.query = it },
            singleLine = true,
            textStyle = TextStyle(color = MaterialTheme.colorScheme.onBackground, fontSize = 22.sp),
            cursorBrush = SolidColor(Color.White),
            keyboardOptions = KeyboardOptions(imeAction = ImeAction.Go),
            keyboardActions = KeyboardActions(onGo = { visible.singleOrNull()?.let(model::launch) }),
            modifier = Modifier
                .fillMaxWidth()
                .focusRequester(focus)
                .padding(vertical = 12.dp),
            decorationBox = { inner ->
                Box {
                    if (query.isEmpty()) Text("search", color = dim, fontSize = 22.sp)
                    inner()
                }
            },
        )
        LazyColumn(Modifier.weight(1f)) {
            items(visible, key = { it.key }) { app ->
                AppText(
                    app = app,
                    blocked = false,
                    fontSize = 20,
                    onClick = { model.launch(app) },
                    onLongClick = { model.menuApp = app },
                )
            }
            if (hidden > 0) {
                item {
                    Text(
                        if (hidden == 1) "1 app hidden while it's blocked" else "$hidden apps hidden while they're blocked",
                        color = dim,
                        fontSize = 13.sp,
                        modifier = Modifier.padding(vertical = 24.dp),
                    )
                }
            }
        }
    }
    // Opening the drawer brings up the keyboard: finding an app takes intent, not a thumb flick.
    LaunchedEffect(Unit) { focus.requestFocus() }
}

@Composable
private fun PauseOverlay(app: AppEntry, seconds: Int, onCancel: () -> Unit, onOpen: () -> Unit) {
    var left by remember(app) { mutableIntStateOf(seconds) }
    LaunchedEffect(app) {
        while (left > 0) {
            delay(1_000)
            left--
        }
    }
    Column(
        Modifier
            .fillMaxSize()
            .background(Color.Black)
            .systemBarsPadding()
            .padding(32.dp),
        verticalArrangement = Arrangement.Center,
    ) {
        Text("Breathe.", fontSize = 44.sp, fontWeight = FontWeight.Light)
        Spacer(Modifier.height(16.dp))
        Text(
            "Do you really want to open ${app.label} right now?",
            style = MaterialTheme.typography.titleMedium,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )
        Spacer(Modifier.height(40.dp))
        Text(if (left > 0) "$left" else " ", fontSize = 64.sp, fontWeight = FontWeight.Thin)
        Spacer(Modifier.height(40.dp))
        OutlinedButton(onClick = onCancel) { Text("Not now") }
        TextButton(onClick = onOpen, enabled = left == 0) {
            Text(if (left > 0) "Open ${app.label} in ${left}s" else "Open ${app.label}")
        }
    }
}

@Composable
private fun AppMenu(model: LauncherModel, app: AppEntry, favorites: List<String>) {
    val pauses by Prefs.pauseApps.collectAsStateWithLifecycle()
    val isFavorite = app.key in favorites
    val hasPause = app.packageName in pauses
    AlertDialog(
        onDismissRequest = { model.menuApp = null },
        title = { Text(app.label) },
        text = {
            Column {
                MenuItem(if (isFavorite) "Remove from home" else "Add to home") {
                    if (!Prefs.toggleFavorite(app.key)) model.notice = "Home holds ${Prefs.MAX_FAVORITES} apps at most."
                    model.menuApp = null
                }
                MenuItem(if (hasPause) "Open without a pause" else "Pause before opening") {
                    Prefs.togglePause(app.packageName)
                    model.menuApp = null
                }
                MenuItem("App info") { model.openAppInfo(app) }
            }
        },
        confirmButton = { TextButton(onClick = { model.menuApp = null }) { Text("Close") } },
    )
}

@Composable
private fun MenuItem(text: String, onClick: () -> Unit) {
    Text(
        text,
        style = MaterialTheme.typography.bodyLarge,
        modifier = Modifier
            .fillMaxWidth()
            .clickable(onClick = onClick)
            .padding(vertical = 14.dp),
    )
}
