package com.reevesoft.trickstick

import android.app.Application
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.graphics.Bitmap
import android.graphics.ColorSpace
import android.graphics.ImageDecoder
import android.net.Uri
import android.util.Log
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.MainScope
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import kotlin.math.roundToInt

class App : Application() {
    /** Lives as long as the app does, so closing or rotating the screen doesn't interrupt sending. */
    val model by lazy { Model(this) }
}

/** Keeps the app running while a picture is sent, even if you switch to another app. */
class SendService : Service() {
    override fun onBind(intent: Intent?) = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        getSystemService(NotificationManager::class.java)
            .createNotificationChannel(NotificationChannel("send", "Sending pictures", NotificationManager.IMPORTANCE_LOW))
        val open = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        val note = Notification.Builder(this, "send").setSmallIcon(R.drawable.ic_wand)
            .setContentTitle("Sending a picture to your Trickstick").setContentIntent(open).build()
        try { startForeground(1, note, ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE) }
        catch (e: IllegalStateException) { Log.w("Trickstick", "service refused", e); stopSelf() }
        return START_NOT_STICKY
    }
}

/** Everything the screen shows, and the actions behind its buttons. Used on the main thread. */
class Model(private val context: Context) {
    private val scope: CoroutineScope = MainScope()
    private val sent = SentPictures(File(context.filesDir, "Sent"))
    private val client = StickClient(context) { scope.launch { linkLost() } }

    var sticks by mutableStateOf(sent.known()); private set
    var stick by mutableStateOf(sticks.firstOrNull()); private set
    var connected by mutableStateOf(false); private set
    var busy by mutableStateOf(false); private set
    /** 0 to 1 while a picture is being sent, otherwise null. */
    var progress by mutableStateOf<Float?>(null); private set
    var status by mutableStateOf("To connect: with the Trickstick off, hold the bottom button (nearest the grip), then press the top button too, so the blue light comes on."); private set
    var framing by mutableStateOf<Framing?>(null)
    var place by mutableIntStateOf(1)
    /** Slider positions. The stick can't report its own settings, so these start at the usual ones. */
    var brightness by mutableFloatStateOf(31f)
    var stretch by mutableFloatStateOf(5f)
    var widerStretch by mutableStateOf(false)
    /** Pictures sent from this phone to the chosen stick. Item 0 is place 1. */
    val thumbs = mutableStateListOf<Bitmap?>().apply { addAll(loadThumbs()) }

    val bluetoothOn get() = client.isOn

    fun say(text: String) { status = text }

    fun open(uri: Uri) {
        scope.launch {
            try {
                framing = withContext(Dispatchers.IO) { Framing.of(decode(uri)) }
                if (!busy) say("Drag to move the picture and pinch to zoom.")
            } catch (e: Exception) {   // providers can throw almost anything
                Log.w("Trickstick", "open failed", e)
                if (!busy) say("That picture couldn't be opened. Try a different one.")
            }
        }
    }

    /** Applies the camera's rotation tag, and shrinks large photos to save memory. */
    private fun decode(uri: Uri): Bitmap =
        ImageDecoder.decodeBitmap(ImageDecoder.createSource(context.contentResolver, uri)) { decoder, info, _ ->
            decoder.allocator = ImageDecoder.ALLOCATOR_SOFTWARE
            decoder.setTargetColorSpace(ColorSpace.get(ColorSpace.Named.SRGB))
            val shrink = 2048f / maxOf(info.size.width, info.size.height)
            if (shrink < 1) decoder.setTargetSize(
                (info.size.width * shrink).roundToInt().coerceAtLeast(1), (info.size.height * shrink).roundToInt().coerceAtLeast(1))
        }

    fun find() = work("Looking for Tricksticks...") {
        val found = client.findAll()
        sticks = found
        if (found.size == 1) {
            choose(found[0])
            connect()
            "Connected to ${found[0].name}."
        } else {
            if (stick !in found) choose(null)
            "Found ${found.size} Tricksticks. Tap the name at the top to choose one."
        }
    }

    fun select(chosen: StickInfo) {
        if (busy) return
        choose(chosen)
        work("Connecting to ${chosen.name}...") { connect(); "Connected to ${chosen.name}." }
    }

    fun sendPicture() {
        val image = framing?.render() ?: return
        val n = place
        val target = stick ?: return
        work("Connecting to ${target.name}...") {
            connect()
            say("Sending picture $n. This takes about a minute. Keep the Trickstick close and still.")
            progress = 0f
            val service = Intent(context, SendService::class.java)
            // Refused if the app was left while connecting. Sending can still work, just without that protection.
            // Not startForegroundService, which crashes the app if sending fails before the service is up.
            try { context.startService(service) } catch (e: IllegalStateException) { Log.w("Trickstick", "service refused", e) }
            try {
                sent.forget(target, n); thumbs[n - 1] = null
                val pixels = IntArray(image.width * image.height)
                image.getPixels(pixels, 0, image.width, 0, 0, image.width, image.height)
                client.upload(StickImage.encode(pixels), StickImage.slotFor(n)) { progress = it }
                sent.save(target, n, image); thumbs[n - 1] = image
            } finally {
                progress = null
                context.stopService(service)
            }
            "Picture $n sent. Wave the Trickstick to see it!"
        }
    }

    fun setting(done: String, vararg command: Int) = withStick { client.send(*command); done }

    fun saveSettings() = withStick { client.saveSettings(); "Settings saved on the Trickstick." }

    /** Lets go of the stick, so that another phone or PC can use it. */
    fun disconnect() {
        if (busy) return
        client.close()
        connected = false
    }

    private fun withStick(action: suspend () -> String) =
        work(if (connected) null else "Connecting to ${stick?.name}...") { connect(); action() }

    private fun choose(chosen: StickInfo?) {
        if (chosen == stick) return
        stick = chosen
        connected = client.isConnectedTo(chosen)
        loadThumbs().forEachIndexed { i, image -> thumbs[i] = image }
    }

    private fun loadThumbs() = List(StickImage.PICTURE_COUNT) { i -> stick?.let { sent.get(it, i + 1) } }

    private suspend fun connect() {
        val target = stick ?: throw StickException("Tap Find to look for your Trickstick first.")
        client.connect(target)
        sent.remember(target)
        connected = client.isConnectedTo(target)
    }

    private fun linkLost() {
        connected = client.isConnectedTo(stick)
        if (!busy && !connected) say("The Trickstick disconnected. It turns itself off when idle.")
    }

    private fun work(starting: String?, action: suspend () -> String) {
        if (busy) return
        busy = true
        starting?.let(::say)
        scope.launch {
            try {
                say(action())
            } catch (e: StickException) {
                say(e.message!!)
            } catch (e: Exception) {
                Log.e("Trickstick", "failed", e)
                say("Something went wrong: ${e.message}")
            } finally {
                busy = false
                connected = client.isConnectedTo(stick)
            }
        }
    }
}
