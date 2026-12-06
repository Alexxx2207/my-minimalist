package dev.myminimalist.guard

import android.content.Context
import android.content.Intent
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.systemBarsPadding
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import dev.myminimalist.ui.MinimalTheme

/** Full-screen "not now" page shown after leaving a blocked app or site. */
class BlockActivity : ComponentActivity() {

    private var message by mutableStateOf(BlockMessage("", "", ""))

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        message = read(intent)
        setContent {
            MinimalTheme {
                Column(
                    modifier = Modifier
                        .fillMaxSize()
                        .systemBarsPadding()
                        .padding(horizontal = 32.dp, vertical = 48.dp),
                    verticalArrangement = Arrangement.Center,
                ) {
                    Text("Not now.", fontSize = 44.sp, fontWeight = FontWeight.Light)
                    Spacer(Modifier.height(24.dp))
                    Text(message.title, style = MaterialTheme.typography.titleLarge)
                    Spacer(Modifier.height(12.dp))
                    Text(
                        message.detail,
                        style = MaterialTheme.typography.bodyLarge,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                    Spacer(Modifier.height(48.dp))
                    OutlinedButton(onClick = { finish() }) { Text("Okay") }
                }
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        message = read(intent)
    }

    private fun read(intent: Intent) = BlockMessage(
        key = intent.getStringExtra(EXTRA_KEY).orEmpty(),
        title = intent.getStringExtra(EXTRA_TITLE).orEmpty(),
        detail = intent.getStringExtra(EXTRA_DETAIL).orEmpty(),
    )

    companion object {
        private const val EXTRA_KEY = "key"
        private const val EXTRA_TITLE = "title"
        private const val EXTRA_DETAIL = "detail"

        fun intent(context: Context, message: BlockMessage): Intent =
            Intent(context, BlockActivity::class.java)
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP)
                .putExtra(EXTRA_KEY, message.key)
                .putExtra(EXTRA_TITLE, message.title)
                .putExtra(EXTRA_DETAIL, message.detail)
    }
}
