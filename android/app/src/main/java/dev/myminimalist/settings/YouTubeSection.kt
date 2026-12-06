package dev.myminimalist.settings

import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import dev.myminimalist.core.Channels
import dev.myminimalist.core.YouTubeBlock
import dev.myminimalist.data.RuleStore
import dev.myminimalist.ui.Format

/**
 * Lifetime YouTube blocks. Deliberately one-way: Shorts has no “unblock”, channels have no delete.
 */
@Composable
fun YouTubeSection(block: YouTubeBlock) {
    val context = LocalContext.current
    var confirmShorts by remember { mutableStateOf(false) }
    var input by remember { mutableStateOf("") }
    var pending by remember { mutableStateOf<String?>(null) }
    var error by remember { mutableStateOf<String?>(null) }

    fun propose() {
        val name = Channels.parseInput(input)
        error = when {
            name == null -> "Type the channel's name as YouTube shows it, its @handle, or a youtube.com/@… link."
            block.hasChannel(name) -> "$name is already blocked."
            else -> null
        }
        if (error == null) pending = name
    }

    Row(Modifier.padding(vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text("Shorts", style = MaterialTheme.typography.titleSmall)
            Dim(
                if (block.shorts) "🔒 Blocked for good since ${Format.date(block.shortsSince)}."
                else "Leaves the Shorts player the moment it opens.",
            )
        }
        if (!block.shorts) TextButton(onClick = { confirmShorts = true }) { Text("Block forever") }
    }

    Spacer(Modifier.height(8.dp))
    Text("Channels", style = MaterialTheme.typography.titleSmall)
    if (block.channels.isEmpty()) {
        Dim("None yet. A blocked channel's videos and channel page close as soon as they open.")
    } else {
        for (name in block.channels) Text("🔒 $name", fontSize = 15.sp, modifier = Modifier.padding(vertical = 4.dp))
    }
    Row(verticalAlignment = Alignment.CenterVertically) {
        OutlinedTextField(
            value = input,
            onValueChange = {
                input = it
                error = null
            },
            placeholder = { Text("Channel name, e.g. Rick Astley") },
            singleLine = true,
            keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done),
            keyboardActions = KeyboardActions(onDone = { propose() }),
            modifier = Modifier.weight(1f),
        )
        TextButton(onClick = ::propose, enabled = input.isNotBlank()) { Text("Add") }
    }
    error?.let { Text(it, fontSize = 13.sp, color = MaterialTheme.colorScheme.error) }
    Spacer(Modifier.height(4.dp))
    Dim(
        "Type the channel's name as its channel page shows it: that's what the YouTube app reveals. " +
            "Add its @handle too to block its channel page in browsers. Case, spaces and accents don't matter.",
    )
    Spacer(Modifier.height(8.dp))
    Dim(
        "Checked in the YouTube app; other YouTube apps stay closed while these blocks exist. In browsers, " +
            "Shorts and channel pages are blocked, but a video's address doesn't say who made it. " +
            "To close that gap, add youtube.com to a lifetime rule.",
    )

    if (confirmShorts) {
        ForeverDialog(
            message = "YouTube Shorts will be blocked for good, in the app and in browsers. This can never be undone.",
            onCancel = { confirmShorts = false },
            onConfirm = {
                RuleStore.blockShorts(context)
                confirmShorts = false
            },
        )
    }

    pending?.let { name ->
        AlertDialog(
            onDismissRequest = { pending = null },
            title = { Text("Block $name forever?") },
            text = { Text("Channels can be added but never removed.") },
            confirmButton = {
                TextButton(onClick = {
                    when (RuleStore.addChannel(context, name)) {
                        is RuleStore.AddChannelResult.Added -> input = ""
                        RuleStore.AddChannelResult.Duplicate -> error = "$name is already blocked."
                        RuleStore.AddChannelResult.Invalid -> error = "That doesn't look like a channel name."
                    }
                    pending = null
                }) { Text("Block forever") }
            },
            dismissButton = { TextButton(onClick = { pending = null }) { Text("Cancel") } },
        )
    }
}
