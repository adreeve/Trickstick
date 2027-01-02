package com.reevesoft.trickstick

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Test

class StickImageTest {
    @Test fun sendsColumnsRightToLeftAsBlueGreenRed() {
        val pixels = IntArray(160 * 128)
        pixels[159] = 0xFF112233.toInt()              // top right: sent first
        pixels[160 + 159] = 0xFF445566.toInt()        // one below it: sent second
        pixels[127 * 160] = 0xFFAABBCC.toInt()        // bottom left: sent last
        val data = StickImage.encode(pixels)
        assertEquals(61_440, data.size)
        assertArrayEquals(byteArrayOf(0x33, 0x22, 0x11, 0x66, 0x55, 0x44), data.copyOfRange(0, 6))
        assertArrayEquals(byteArrayOf(0xCC.toByte(), 0xBB.toByte(), 0xAA.toByte()), data.copyOfRange(61_437, 61_440))
    }

    @Test fun usesOnlyEvenSlotsUpTo98() {
        assertEquals((0..98 step 2).toList(), (1..50).map(StickImage::slotFor))
        assertThrows(IllegalArgumentException::class.java) { StickImage.slotFor(0) }
        assertThrows(IllegalArgumentException::class.java) { StickImage.slotFor(51) }
    }
}
