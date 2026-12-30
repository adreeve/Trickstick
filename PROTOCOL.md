# Trickstick Bluetooth protocol

Unofficial reference for developers writing software for the Trickstick LED wand (Electricks, Kickstarter 2016). It was worked out by reading version 1.1 of the Android app and testing against a real Trickstick. For buttons, charging and everyday use, see [USER_GUIDE.md](USER_GUIDE.md).

Each part is marked:

- **Confirmed**: seen working on a real Trickstick.
- **From app**: what the original app sends, not yet tested on hardware.

Last updated: 2026-12-29

## Entering Bluetooth mode (confirmed)

The stick was found over BLE only after being powered on in Bluetooth mode (blue light on). To enter it from off, hold the bottom button, then press the top button as well. The order matters: pressing the top button first, even slightly, turns the wand on normally. Scans after a normal power-on did not find it, so tell users to do this before scanning. No OS-level pairing or bonding is needed.

## Connection (confirmed)

The Trickstick uses Bluetooth Low Energy (BLE). USB appears to be for charging only.

| Item | Value |
|---|---|
| Advertised name | `TRICKSTICK-` plus the last four digits of its Bluetooth address |
| Service | `49535343-FE7D-4AE5-8FA9-9FAFD205E455` |
| Characteristic | `49535343-1E4D-4BD9-BA61-23C647249616` |
| Characteristic properties | write, write without response, notify, indicate |

Commands and replies use the same characteristic. Enable notifications, then write commands *with response*, waiting for each write to finish before the next.

The original app requests an MTU of 144. Image packets are 64 bytes, so the MTU must be at least 67.

The service has two more characteristics that the original app never uses:

- `49535343-8841-43F4-A8D4-ECBE34729BB3` (write, write without response)
- `49535343-4C8A-39B3-2F49-511CFF073B7E` (notify, write)

The UUIDs match Microchip's "Transparent UART" service, and the wand contains a Microchip Bluetooth chip (see Hardware). The wand's processor therefore almost certainly receives a plain serial stream.

## Settings commands

Values are hexadecimal. `nn` is one raw byte.

| Setting | Bytes | Notes | Status |
|---|---|---|---|
| Flash on | `43 BB RR GG 46` | Color order is blue, **red**, green | Confirmed |
| Flash off | `66` | | Confirmed |
| Brightness | `42 nn` | 0 to 31 (`00` to `1F`). By eye, 0 is only somewhat dimmer than 31, and is not off. | Confirmed |
| Stretch | `4E nn` | 1 to 31 (`01` to `1F`). Lower is faster and gives a narrower picture. Waved by hand, 10 was the widest comfortable setting; 12 and up were too wide to read. The default appears to be about 5. | Confirmed |
| Trigger: accelerometer | `73 62` | Plays the picture when the wand is moved or tapped. This is the normal setting. | Accepted by the wand; switching back from continuous was not observed separately from a restart |
| Trigger: continuous | `73 63` | Plays the picture over and over, even when held still | Confirmed |
| Save configuration | `53` | Stick replies `OK\r\n`. Saved settings survive a restart. | Confirmed |

Only the save command gets a reply. They apply to the whole wand, not to one image, and take effect right away. Unsaved changes are lost when the wand is turned off (confirmed with stretch).

One "flash off" sent right after "flash on" and just before disconnecting seemed to be missed, leaving the light on. Sending it again cleared it. The cause is not known.

## Uploading an image

**Confirmed**: a full upload to slot 254 ended with `Upload Complete`, and the wand then displayed the picture with the correct orientation and colors. It did so while still in Bluetooth mode, with no restart and without step 9.

| Step | Send | Then |
|---|---|---|
| 1 | `7C` | Stick replies `OK\r\n`; app waits 1 second |
| 2 | `53` | Stick replies `OK\r\n`; app waits 1 second |
| 3 | `41` | No reply; wait 1 second |
| 4 | Slot number, one raw byte | No reply; wait 1 second |
| 5 | `45` (probably "erase") | Wait for `OK\r\n` (took 0.7 seconds) |
| 6 | `57` (probably "write") | Wait for `:` |
| 7 | Image name, 16 ASCII characters | No reply; continue when the write finishes |
| 8 | 61,440 image bytes, as 960 packets of 64 bytes | No reply per packet; wait for `Upload Complete\r\n` at the end |
| 9 | `72` (probably "run") | App sends this only if another `OK` or `:` arrives. None did in testing, so it was not sent. |

The original app accepts either `OK` or `:` at steps 5 and 6. Sending the image data took 58 seconds with write-with-response.

**Slots:** use even numbers from **0 to 98**, giving the 50 pictures promised on the box. Slot 100 also worked. Do not use higher numbers:

- **Slots 128 and up overwrite lower ones.** The number wraps at 128, so slot 128 replaces slot 0 and slot 200 replaces slot 72. The original app wrongly offers 0 to 254.
- **Slots 124 and 126 cannot be reached with the buttons.** Uploads to them complete, and the image shows only until the wand is restarted. Slots 102 to 122 have not been tested.
- Never use odd numbers. They would overwrite the second half of a picture.

**Name:** the app uses 16 random characters from `0-9` and `a-z`.

**Warning:** uploading replaces the image in that slot. The app has no command to read images back or list the slots in use. It also warns that the stick restarts itself after a failed upload, and waits 20 seconds.

### Image format (confirmed)

- 160 pixels wide by 128 high, matching the wand's 128 LEDs
- 3 bytes per pixel, in **blue, green, red** order (not the same as the flash command)
- No header, padding or checksum
- Columns are sent right to left, and each column top to bottom

```
for x = 159 down to 0:
    for y = 0 to 127:
        send blue, green, red of pixel (x, y)
```

## Reading an image back (confirmed)

The original app never does this. `app/StickClient.cs` (reading) and `app/StoredPicture.cs` (decoding) are a working example.

1. Send `7C`, `53`, `41` and the slot number, as for an upload.
2. Send `52` (`R`). The wand sends 61,440 bytes in about 23 seconds.
3. Repeat with slot number + 1 for the rest of the image.

What comes back is the wand's own converted copy, not the bytes that were uploaded:

- 16 bytes: the image name.
- 160 columns of 576 bytes, in upload order (right to left).
- Each column is 12 layers of 48 bytes, one bit per light, faintest layer first. Bits run from high to low in each byte.
- Bit number within a layer = 12 x (LED mod 32) + 4 x color + (LED div 32), where color is 0 blue, 1 red, 2 green, and LED 0 is the top.
- The 12 bits give a brightness from 0 to 4095. The wand converts each uploaded level with a fixed curve (`LEVELS` in the tool).

Limits:

- `R` stops at 61,440 bytes and the next block starts at 65,536, so 4,096 bytes can't be read. This affects 8 columns (x = 46 to 53). A second `R` starts again from the beginning.
- The first stored column (x = 159, the right edge) did not match the uploaded image. The cause is not known.

The blue light flashes during an upload but stays steady during a read.

Telling what a slot holds:

- **Empty:** the 16-byte name is all `FF`. An unused slot read as `FF` throughout (confirmed on slot 18). Check the name, not the image data, because a white image also contains many `FF` bytes.
- **Filled:** the name is the one sent in step 7 of the upload (confirmed on slots 2, 16 and 124). Software that remembers the names it sent can recognize its own images from the first block alone.
- **Incomplete:** after an interrupted upload, the name should be present but the end of the image still `FF`. This is expected from how flash memory works, but has not been tested.

Reading one block takes about 28 seconds including the setup steps, so an empty slot takes about 28 seconds and a full image about a minute.

### Which image is displayed (confirmed)

- A newly uploaded image is shown right away, whatever its slot.
- After power-on, the wand starts on slot 0 (tested only with slot 0 filled).
- The top and bottom buttons step to the next and previous used slot, wrapping at each end.
- Empty slots are skipped. With slots 0 to 16 and 20 filled, stepping back from 0 gave 20, then 16.

## Hardware

| Part | Marking | Notes |
|---|---|---|
| Processor (largest chip, nearest the USB port) | `dsPIC33EP32MC202-I/SS`, `1633CJW` | Microchip 16-bit controller, 32 KB program memory, 4 KB RAM, no USB interface. `1633` is the date code: week 33 of 2016. |
| Image memory (next chip toward the buttons) | `Spansion FL164KIF01`, `703JJ048 A`, `(c)12` | S25FL164K serial flash, 64 Mbit (8 MB) |
| Third chip from the USB port (about 16 pins) | `HG2ZV`, `V595` (uncertain) | Probably a 74-series 595 shift register, an 8-bit output expander. Role not known. |
| 8-pin chip just past the top button, right side | `S413`; a symbol, `AB`, a triangle; `W71M` | Probably a Vishay SiS413DN, a P-channel power switch. It may switch power to the LEDs. |
| Bluetooth module (chip on its own small board) | `IS1871SF`; then `102` and `1602K3H` (last two lines uncertain) | Microchip IS1871SF Bluetooth LE chip, as used in the BM71 module |
| LED drivers (24 chips along the LEDs) | `MBI5124GM`, `A1XP 42C 1MA` (second line uncertain) | Macroblock 16-channel constant-current LED drivers |
| Very small chip near the Bluetooth module | Square dot-pattern code and a row of tiny characters, not yet read | Not identified. Possibly the motion sensor. |

One image is 61,440 bytes, more than the processor can hold, so images must be stored in the flash chip.

The slot byte is the top byte of the flash address, in steps of 64 KB (128 x 64 KB = 8 MB), which is why slot numbers wrap at 128. A stored image takes 92,176 bytes, so it needs two blocks. That is why only even slots are used, and why an odd slot must never be used for an upload. The flash therefore has room for 64 images.

The 24 LED drivers provide 24 x 16 = 384 outputs, exactly one for each red, green and blue element of the 128 LEDs. That is also the size of one image column (384 bytes).

The processor creates shades by switching the LEDs rapidly, using the 12 stored layers. Of the 256 levels per color in an uploaded image, 251 are stored as different brightnesses.

The Bluetooth chip fits the rest of this document. Microchip's BM71 is a Bluetooth 4.2 LE module with a built-in "Transparent UART" service, which passes data straight to a serial port. That matches the service UUIDs above and the "Bluetooth 4.2" on the box.

A row of five plated holes near the USB port may be a programming header. This has not been checked.

## Still unknown

- The exact highest slot the buttons can reach. It is at least 100 and below 124.
- Whether a slot can be selected for display over Bluetooth
- Whether images can be deleted without replacing them
- What the two unused characteristics do
