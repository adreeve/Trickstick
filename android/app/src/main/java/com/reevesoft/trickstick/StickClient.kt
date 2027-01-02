package com.reevesoft.trickstick

import android.annotation.SuppressLint
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothGatt
import android.bluetooth.BluetoothGattCallback
import android.bluetooth.BluetoothGattCharacteristic
import android.bluetooth.BluetoothGattDescriptor
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothProfile
import android.bluetooth.BluetoothStatusCodes
import android.bluetooth.le.ScanCallback
import android.bluetooth.le.ScanResult
import android.bluetooth.le.ScanSettings
import android.content.Context
import android.os.Build
import android.util.Log
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withTimeoutOrNull
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap

class StickException(message: String) : Exception(message)

/** One Trickstick, identified by its Bluetooth address. */
data class StickInfo(val address: String, val name: String)

private const val TAG = "Trickstick"
private const val PACKET_SIZE = 64
private const val HOW_TO_TURN_ON = "With it off, hold the bottom button (nearest the grip), then press the top button too. The blue light should come on."
private val SERVICE: UUID = UUID.fromString("49535343-fe7d-4ae5-8fa9-9fafd205e455")
private val CHARACTERISTIC: UUID = UUID.fromString("49535343-1e4d-4bd9-ba61-23c647249616")
private val NOTIFY_SETUP: UUID = UUID.fromString("00002902-0000-1000-8000-00805f9b34fb")

/** Bluetooth LE connection to a Trickstick. See PROTOCOL.md. Callers must hold the Nearby devices permission. */
@SuppressLint("MissingPermission")
class StickClient(private val context: Context, private val onLost: () -> Unit) {
    private val adapter = context.getSystemService(BluetoothManager::class.java)?.adapter
    private val gate = Mutex()
    @Volatile private var link: Link? = null

    val isOn get() = adapter?.isEnabled == true

    fun isConnectedTo(stick: StickInfo?) = stick != null && link?.let { it.alive && it.stick == stick } == true

    /** Finds every Trickstick in range. Waits up to 30 seconds for the first, then a little longer for others. */
    suspend fun findAll(): List<StickInfo> = gate.withLock {
        val found = ConcurrentHashMap<String, StickInfo>()
        link?.takeIf { it.alive }?.let { found[it.stick.address] = it.stick }   // a connected stick stops advertising
        val first = CompletableDeferred<Unit>()
        if (found.isNotEmpty()) first.complete(Unit)
        scanning({ stick, _ -> found[stick.address] = stick; first.complete(Unit) }, { first.completeExceptionally(it) }) {
            withTimeoutOrNull(30_000) { first.await() } ?: throw StickException("Couldn't find a Trickstick. $HOW_TO_TURN_ON")
            delay(4_000)
        }
        found.values.sortedBy { it.name }
    }

    /** Connects to one particular Trickstick, never a different one. */
    suspend fun connect(stick: StickInfo) = gate.withLock {
        if (isConnectedTo(stick)) return@withLock
        close()
        val seen = CompletableDeferred<BluetoothDevice>()
        val device = scanning({ s, d -> if (s.address == stick.address) seen.complete(d) }, { seen.completeExceptionally(it) }) {
            withTimeoutOrNull(30_000) { seen.await() } ?: throw StickException("Couldn't find ${stick.name}. $HOW_TO_TURN_ON")
        }
        for (attempt in 1..3) {
            val new = Link(stick)
            try {
                new.open(device)
                link = new
                return@withLock
            } catch (e: StickException) {
                Log.w(TAG, "connect attempt $attempt failed: ${e.message}")
                delay(1_000)
            } finally {
                if (link !== new) new.close()   // also when cancelled
            }
        }
        throw StickException("Found ${stick.name}, but couldn't connect to it. Move it closer to the phone and try again.")
    }

    /** Sends one settings command. */
    suspend fun send(vararg command: Int) = gate.withLock { current().write(bytes(*command)) }

    /** Saves the current settings so they survive a restart. The stick confirms with OK. */
    suspend fun saveSettings() = gate.withLock {
        val link = current()
        link.clearReplies()
        link.write(bytes('S'.code))
        if (!link.waitFor(5_000, "OK"))
            throw StickException("The Trickstick didn't confirm that it saved the settings. Please try again.")
    }

    /** Replaces the picture in a slot. Progress is 0 to 1. */
    suspend fun upload(image: ByteArray, slot: Int, progress: (Float) -> Unit) = gate.withLock {
        require(image.size == StickImage.BYTE_COUNT)
        require(slot in 0..98 && slot % 2 == 0)
        val link = current()
        if (link.mtu < PACKET_SIZE + 3)
            throw StickException("This phone's Bluetooth connection only allows very small packets, so the picture can't be sent.")
        for (b in intArrayOf('|'.code, 'S'.code, 'A'.code, slot)) {
            link.write(bytes(b))
            delay(1_000)
        }
        link.clearReplies()
        link.write(bytes('E'.code))
        if (!link.waitFor(30_000, "OK", ":"))
            throw StickException("The Trickstick didn't get ready for the picture. Turn it off, turn Bluetooth mode back on, and try again.")
        delay(500)
        link.clearReplies()
        link.write(bytes('W'.code))
        if (!link.waitFor(10_000, "OK", ":"))
            throw StickException("The Trickstick didn't accept the picture. Turn it off, turn Bluetooth mode back on, and try again.")
        link.write(UUID.randomUUID().toString().replace("-", "").take(16).toByteArray(Charsets.US_ASCII))
        link.clearReplies()
        for (i in image.indices step PACKET_SIZE) {
            link.write(image.copyOfRange(i, i + PACKET_SIZE))
            progress((i + PACKET_SIZE).toFloat() / image.size)
        }
        if (!link.waitFor(20_000, "Upload Complete"))
            throw StickException("The whole picture was sent, but the Trickstick didn't confirm it. Please send it again.")
    }

    fun close() {
        link?.close()
        link = null
    }

    private fun bytes(vararg values: Int) = ByteArray(values.size) { values[it].toByte() }

    private fun current() = link?.takeIf { it.alive } ?: throw StickException("The connection to the Trickstick was lost.")

    /** Listens for Tricksticks while the block runs. */
    private suspend fun <T> scanning(
        heard: (StickInfo, BluetoothDevice) -> Unit, failed: (StickException) -> Unit, block: suspend () -> T
    ): T {
        val scanner = adapter?.bluetoothLeScanner?.takeIf { isOn }
            ?: throw StickException("Bluetooth is turned off on this phone. Turn it on and try again.")
        val callback = object : ScanCallback() {
            override fun onScanResult(type: Int, result: ScanResult) {
                val name = result.scanRecord?.deviceName ?: return
                if (name.contains("TRICKSTICK", ignoreCase = true)) heard(StickInfo(result.device.address, name.trim()), result.device)
            }

            override fun onScanFailed(code: Int) {
                Log.w(TAG, "scan failed: $code")
                failed(StickException("The phone couldn't search for Bluetooth devices. Wait half a minute and try again."))
            }
        }
        scanner.startScan(null, ScanSettings.Builder().setScanMode(ScanSettings.SCAN_MODE_LOW_LATENCY).build(), callback)
        try {
            return block()
        } finally {
            // Throws if Bluetooth was turned off meanwhile; the scan is then over anyway.
            try { scanner.stopScan(callback) } catch (e: IllegalStateException) { Log.w(TAG, "stop scan: ${e.message}") }
        }
    }

    /** One connection. Never reused after it drops, because the stick forgets our notification setup. */
    private inner class Link(val stick: StickInfo) : BluetoothGattCallback() {
        private val replies = Channel<String>(Channel.UNLIMITED)
        private var gatt: BluetoothGatt? = null
        private var characteristic: BluetoothGattCharacteristic? = null
        /** The one operation in progress. Android allows only one at a time. Completed with its status. */
        @Volatile private var pending: CompletableDeferred<Int>? = null
        @Volatile private var ready = false
        @Volatile private var ended = false
        @Volatile var mtu = 23
            private set

        val alive get() = ready && !ended

        suspend fun open(device: BluetoothDevice) {
            check(run(20_000) {
                gatt = device.connectGatt(context, false, this, BluetoothDevice.TRANSPORT_LE)
                gatt != null
            }, "connect")
            val gatt = gatt!!
            // The original app asks for 144. A refusal is not fatal here; upload checks the size.
            run(10_000) { gatt.requestMtu(144) }
            check(run(20_000) { gatt.discoverServices() }, "discover services")
            val c = gatt.getService(SERVICE)?.getCharacteristic(CHARACTERISTIC) ?: throw StickException("service missing")
            val setup = c.getDescriptor(NOTIFY_SETUP) ?: throw StickException("notification setup missing")
            if (!gatt.setCharacteristicNotification(c, true)) throw StickException("notifications refused")
            check(run(10_000) { writeSetup(gatt, setup) }, "turn on notifications")
            characteristic = c
            delay(500)
            if (ended) throw StickException("dropped while connecting")
            ready = true
            Log.i(TAG, "connected to ${stick.name}, packet size $mtu")
        }

        suspend fun write(data: ByteArray) {
            val status = if (alive) run(15_000) { writeData(gatt!!, characteristic!!, data) } else null
            if (status == BluetoothGatt.GATT_SUCCESS) return
            Log.w(TAG, "write failed: $status")
            close()
            throw StickException("The connection to the Trickstick was lost.")
        }

        suspend fun waitFor(timeout: Long, vararg tokens: String): Boolean {
            var text = ""
            return withTimeoutOrNull(timeout) {
                while (tokens.none { it in text }) text += replies.receiveCatching().getOrNull() ?: throw StickException("The connection to the Trickstick was lost.")
                true
            } ?: false
        }

        fun clearReplies() { while (replies.tryReceive().isSuccess) Unit }

        fun close() {
            ended = true
            pending?.complete(-1)
            replies.close()
            gatt?.disconnect()
            gatt?.close()
        }

        private fun check(status: Int?, what: String) {
            if (status != BluetoothGatt.GATT_SUCCESS) throw StickException("$what: $status")
        }

        /** Starts an operation and waits for its callback. Null if it couldn't start or timed out. */
        private suspend fun run(timeout: Long, start: () -> Boolean): Int? {
            val done = CompletableDeferred<Int>()
            pending = done
            if (ended) return null
            var tries = 0
            while (!start()) {   // Android can be briefly busy just after the previous operation
                if (ended || ++tries == 10) return null
                delay(50)
            }
            return withTimeoutOrNull(timeout) { done.await() }
        }

        override fun onConnectionStateChange(g: BluetoothGatt, status: Int, state: Int) {
            if (state == BluetoothProfile.STATE_CONNECTED && status == BluetoothGatt.GATT_SUCCESS) {
                pending?.complete(status)
            } else if (state == BluetoothProfile.STATE_DISCONNECTED || status != BluetoothGatt.GATT_SUCCESS) {
                Log.i(TAG, "link dropped: $status")
                val wasAlive = alive
                ended = true
                pending?.complete(if (status == BluetoothGatt.GATT_SUCCESS) -1 else status)
                replies.close()
                g.close()
                if (wasAlive) onLost()
            }
        }

        override fun onMtuChanged(g: BluetoothGatt, size: Int, status: Int) {
            if (status == BluetoothGatt.GATT_SUCCESS) mtu = size
            pending?.complete(status)
        }

        override fun onServicesDiscovered(g: BluetoothGatt, status: Int) { pending?.complete(status) }
        override fun onDescriptorWrite(g: BluetoothGatt, d: BluetoothGattDescriptor, status: Int) { pending?.complete(status) }
        override fun onCharacteristicWrite(g: BluetoothGatt, c: BluetoothGattCharacteristic, status: Int) { pending?.complete(status) }

        // Android 13 and later call the first of these; Android 12 calls the second.
        override fun onCharacteristicChanged(g: BluetoothGatt, c: BluetoothGattCharacteristic, value: ByteArray) {
            replies.trySend(value.toString(Charsets.ISO_8859_1))
        }

        @Suppress("DEPRECATION")
        @Deprecated("Used by Android 12")
        override fun onCharacteristicChanged(g: BluetoothGatt, c: BluetoothGattCharacteristic) {
            replies.trySend(c.value.toString(Charsets.ISO_8859_1))
        }
    }

    @Suppress("DEPRECATION")
    private fun writeData(g: BluetoothGatt, c: BluetoothGattCharacteristic, data: ByteArray): Boolean {
        val type = BluetoothGattCharacteristic.WRITE_TYPE_DEFAULT   // with response
        if (Build.VERSION.SDK_INT >= 33) return g.writeCharacteristic(c, data, type) == BluetoothStatusCodes.SUCCESS
        c.writeType = type
        c.value = data
        return g.writeCharacteristic(c)
    }

    @Suppress("DEPRECATION")
    private fun writeSetup(g: BluetoothGatt, d: BluetoothGattDescriptor): Boolean {
        val on = BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE
        if (Build.VERSION.SDK_INT >= 33) return g.writeDescriptor(d, on) == BluetoothStatusCodes.SUCCESS
        d.value = on
        return g.writeDescriptor(d)
    }
}
