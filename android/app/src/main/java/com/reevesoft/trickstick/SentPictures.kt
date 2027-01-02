package com.reevesoft.trickstick

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import java.io.File

/** Copies of the pictures sent to each Trickstick from this phone, kept separately for each one. */
class SentPictures(private val root: File) {
    private fun folder(stick: StickInfo) = File(root, stick.address.replace(":", ""))
    private fun file(stick: StickInfo, picture: Int) = File(folder(stick), "picture_%02d.png".format(java.util.Locale.ROOT, picture))

    /** Tricksticks used on this phone before, most recent first. */
    fun known(): List<StickInfo> = root.listFiles().orEmpty()
        .map { File(it, "name.txt") }.filter { it.isFile }
        .sortedByDescending { it.lastModified() }
        .map { StickInfo(it.parentFile!!.name.chunked(2).joinToString(":"), it.readText().trim()) }

    /** Remembers this stick as the last one used. */
    fun remember(stick: StickInfo) {
        folder(stick).mkdirs()
        File(folder(stick), "name.txt").writeText(stick.name)
    }

    fun get(stick: StickInfo, picture: Int): Bitmap? =
        file(stick, picture).takeIf { it.isFile }?.let { BitmapFactory.decodeFile(it.path) }

    fun save(stick: StickInfo, picture: Int, image: Bitmap) {
        folder(stick).mkdirs()
        file(stick, picture).outputStream().use { image.compress(Bitmap.CompressFormat.PNG, 100, it) }
    }

    /** Called before sending: once erasing starts, the old copy is no longer true. */
    fun forget(stick: StickInfo, picture: Int) { file(stick, picture).delete() }
}
