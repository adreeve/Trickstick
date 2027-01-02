package com.reevesoft.trickstick

import android.Manifest
import android.app.Activity
import android.bluetooth.BluetoothAdapter
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Bundle
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.activity.result.contract.ActivityResultContracts.PickVisualMedia
import androidx.compose.runtime.LaunchedEffect

class MainActivity : ComponentActivity() {
    private val model get() = (application as App).model
    private var waiting: (() -> Unit)? = null

    private val picker = registerForActivityResult(PickVisualMedia()) { uri -> uri?.let(model::open) }
    private val permission = registerForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { answers ->
        if (answers.values.all { it }) withBluetooth(waiting ?: {})
        else model.say("The app needs the Nearby devices permission to talk to the Trickstick. You can allow it in the phone's settings, under Apps.")
    }
    private val turnOn = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { result ->
        if (result.resultCode == Activity.RESULT_OK) waiting?.invoke()
        else model.say("Bluetooth needs to be on to talk to the Trickstick.")
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        if (savedInstanceState == null) openShared(intent)
        setContent {
            LaunchedEffect(model.busy) {
                val flag = WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON
                if (model.busy) window.addFlags(flag) else window.clearFlags(flag)
            }
            MainScreen(model, ::withBluetooth) { picker.launch(PickVisualMediaRequest(PickVisualMedia.ImageOnly)) }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        openShared(intent)
    }

    override fun onDestroy() {
        if (isFinishing) model.disconnect()
        super.onDestroy()
    }

    /** Opens a picture sent from another app's Share menu. */
    private fun openShared(intent: Intent) {
        if (intent.action != Intent.ACTION_SEND || intent.flags and Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY != 0) return
        @Suppress("DEPRECATION")   // the replacement is unreliable on Android 13
        intent.getParcelableExtra<Uri>(Intent.EXTRA_STREAM)?.let(model::open)
    }

    /** Runs the action once the app may use Bluetooth and it is turned on, asking if needed. */
    private fun withBluetooth(action: () -> Unit) {
        waiting = action
        val needed = arrayOf(Manifest.permission.BLUETOOTH_SCAN, Manifest.permission.BLUETOOTH_CONNECT)
        when {
            needed.any { checkSelfPermission(it) != PackageManager.PERMISSION_GRANTED } -> permission.launch(needed)
            !model.bluetoothOn -> turnOn.launch(Intent(BluetoothAdapter.ACTION_REQUEST_ENABLE))
            else -> action()
        }
    }
}
