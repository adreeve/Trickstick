# How to use your Trickstick

An unofficial guide for Trickstick owners. The original maker never published a manual, so this was worked out by trying things on a real Trickstick. Yours may behave a little differently.

## What it does

The Trickstick is a light wand. Wave it in a dim room and its line of lights draws a picture in the air.

## The buttons

The **top** button is the one farther from the grip. The **bottom** button is the one closer to the grip.

| Do this | What happens |
|---|---|
| Press the top button when the wand is off | A light runs from the handle to the tip, and the wand turns on |
| Press the top button briefly | Next picture |
| Press the bottom button briefly | Previous picture |
| Hold the top button | Starts a light test: low, medium and high white, then green. Press the bottom button to leave it. |
| With the wand off, hold the bottom button, then press the top button too | A blue light appears, and Bluetooth is on |

To turn the wand off, use the bottom button (probably by holding it down; still being checked). A light runs from the tip to the handle.

The wand starts on the first picture each time you turn it on. Going back from the first picture takes you to the last one.

The wand turns itself off after about 30 seconds without use.

## Showing a picture

1. Go somewhere dim. Bright light washes the picture out.
2. Turn the wand on with the top button.
3. Hold it by the grip, upright, with the lights facing the people watching.
4. Wave it back and forth from side to side, in a smooth, steady motion.

The wand has a single line of lights, so it shows the picture one thin upright strip at a time. Waving it spreads the strips out, and your eyes blend them into a picture. If you hold it still, you only see flickering lights.

The wand senses its own movement, so how you hold and wave it matters. The angle seems to affect which part of the picture it shows. A tap can also set it off.

To photograph the picture, use a dark room and a long exposure of about 1 to 2 seconds.

## Pictures

| | |
|---|---|
| Picture size | 160 pixels wide by 128 pixels high |
| Lights | 128, one for each row of the picture |
| Colors | About 16.7 million per pixel (256 levels each of red, green and blue) |
| Number of pictures | 50 |

The color figure is what each picture file can hold. The lights may not show every shade as a visibly different color.

Black pixels are simply unlit, so bright shapes on a black background should show up best.

## Connecting to a computer or phone

You only need this to send new pictures or change settings.

1. Turn the wand off.
2. Press and hold the bottom button.
3. While holding it, press the top button too. The blue light appears.
4. Keep the wand close to your computer or phone.

The order matters. If the top button goes down first, even by a moment, the wand turns on normally. If you don't see the blue light, turn the wand off and try again.

You don't need to pair it in your Bluetooth settings. It appears in apps as **TRICKSTICK-** followed by four letters or numbers.

The blue light flashes while a picture is being sent.

To go back to normal use, turn the wand off, then turn it on with just the top button.

**If it doesn't show up:**

- Check that the blue light is on.
- Move the wand closer.
- Disconnect it from any other phone, computer or app.

## Charging

Charge the wand with any micro-USB 5V charger. The box claims up to 18 hours of typical use per charge. The port seems to be for charging only, so your computer won't show the wand as a USB device.

If the wand has been stored for a long time, stay nearby for the first few charges. Unplug it and stop using it if it gets hot, swells or smells odd.

## Sending new pictures

The original phone app is no longer in the Google Play store. **Trickstick Loader** is an unofficial replacement for 64-bit Windows 10 and 11. There is nothing to install.

1. Turn on Bluetooth on your PC.
2. Turn on Bluetooth mode on the wand, so the blue light shows. See [Connecting to a computer or phone](#connecting-to-a-computer-or-phone).
3. Open **TrickstickLoader.exe** and click **Find Tricksticks**. If it finds one, it connects by itself. If it finds several, choose yours from the list at the top.
4. Open a picture, or drop one onto the window. Drag to move it, and scroll to zoom. The app shows it at the wand's own resolution. Untick **Show as the Trickstick will** to see the original.
5. Choose a place from 1 to 50. The new picture replaces whatever is there.
6. Click **Send to Trickstick**. It takes about a minute. Keep the wand close and still.
7. Wave the wand to see your picture.

The app shows the pictures you have sent or read on that PC, with a separate list for each Trickstick.

If sending fails, turn the wand off, turn Bluetooth mode back on, and send the picture again.

## Reading pictures back (experimental)

The app can copy pictures from the wand to your PC. The original app never offered this. Reading doesn't change anything on the wand.

- **Read this picture** copies the selected place. It takes up to a minute.
- **Read all** checks all 50 places. It takes 25 to 50 minutes, and you can stop at any time.
- **Save to PC** saves the selected picture as an image file.

The blue light stays steady while the app reads. It only flashes when a picture is being sent to the wand. Watch the progress bar in the app instead.

If your wand still has the pictures it came with, read and save them before you replace them.

The copies aren't perfect. The wand can't send a narrow strip near the middle, about 5% of the width, so the app fills it in from the colors on either side. The right edge may also be wrong. The picture on the wand itself isn't affected.

## Settings

Settings apply to every picture on the wand. You can change them on the app's **Settings** tab.

| Setting | What it does |
|---|---|
| Brightness | Makes the lights brighter or dimmer. The difference is modest. |
| Stretch | Makes the picture wider or narrower. 1 is the narrowest, about 5 is normal, and 10 is the most we recommend when waving by hand. |
| Only when moved | The picture plays when you wave or tap the wand. This is the normal setting. |
| Always on | The picture plays over and over, even when the wand is still. |
| Solid light | Lights the whole wand in one color. |

Changes take effect right away, but the wand forgets them when you turn it off, unless you click **Save settings on the Trickstick**. If you don't like a change you haven't saved, just turn the wand off and on again.

## For developers

The Bluetooth commands are described in [PROTOCOL.md](PROTOCOL.md).
