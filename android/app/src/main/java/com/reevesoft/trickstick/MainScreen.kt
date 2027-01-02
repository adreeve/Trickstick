package com.reevesoft.trickstick

import android.graphics.Bitmap
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectTransformGestures
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyHorizontalGrid
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.ImageShader
import androidx.compose.ui.graphics.ShaderBrush
import androidx.compose.ui.graphics.TileMode
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import androidx.core.graphics.createBitmap
import kotlin.math.hypot
import kotlin.math.roundToInt

@Composable
fun MainScreen(model: Model, withBluetooth: (() -> Unit) -> Unit, pickPicture: () -> Unit) {
    val context = LocalContext.current
    MaterialTheme(if (isSystemInDarkTheme()) dynamicDarkColorScheme(context) else dynamicLightColorScheme(context)) {
        var tab by rememberSaveable { mutableIntStateOf(0) }
        Scaffold(
            topBar = {
                Surface { Column(Modifier.windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Top + WindowInsetsSides.Horizontal))) {
                    StickBar(model, withBluetooth)
                    PrimaryTabRow(tab) {
                        Tab(tab == 0, { tab = 0 }, text = { Text("Pictures") })
                        Tab(tab == 1, { tab = 1 }, text = { Text("Settings") })
                    }
                } }
            },
            bottomBar = { BottomBar(model, showSend = tab == 0, withBluetooth) },
            contentWindowInsets = WindowInsets.safeDrawing
        ) { padding ->
            Column(Modifier.padding(padding).fillMaxSize().verticalScroll(rememberScrollState()).padding(16.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp)) {
                if (tab == 0) PicturePage(model, pickPicture) else SettingsPage(model, withBluetooth)
            }
        }
    }
}

@Composable
private fun StickBar(model: Model, withBluetooth: (() -> Unit) -> Unit) {
    var open by remember { mutableStateOf(false) }
    Row(Modifier.fillMaxWidth().padding(16.dp, 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.weight(1f)) {
            Column(Modifier.clickable(enabled = !model.busy && model.sticks.isNotEmpty()) { open = true }.padding(vertical = 4.dp)) {
                Text(model.stick?.name ?: if (model.sticks.isEmpty()) "No Trickstick yet" else "Choose a Trickstick \u25BE",
                    style = MaterialTheme.typography.titleMedium)
                if (model.stick != null) Text(if (model.connected) "Connected" else "Not connected", style = MaterialTheme.typography.bodySmall,
                    color = if (model.connected) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant)
            }
            DropdownMenu(open, { open = false }) {
                model.sticks.forEach { s -> DropdownMenuItem({ Text(s.name) }, { open = false; withBluetooth { model.select(s) } }) }
            }
        }
        OutlinedButton({ withBluetooth(model::find) }, enabled = !model.busy) { Text("Find") }
    }
}

@Composable
private fun BottomBar(model: Model, showSend: Boolean, withBluetooth: (() -> Unit) -> Unit) {
    Surface(tonalElevation = 3.dp) {
        Column(Modifier.fillMaxWidth().windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Bottom + WindowInsetsSides.Horizontal))
            .padding(16.dp, 10.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Text(model.status, style = MaterialTheme.typography.bodyMedium)
            val progress = model.progress
            if (progress != null) LinearProgressIndicator({ progress }, Modifier.fillMaxWidth())
            else if (model.busy) LinearProgressIndicator(Modifier.fillMaxWidth())
            if (showSend) Button({ withBluetooth(model::sendPicture) }, Modifier.fillMaxWidth(),
                enabled = !model.busy && model.stick != null && model.framing != null) {
                Text(if (progress != null) "Sending... ${(progress * 100).toInt()}%" else "Send to place ${model.place}")
            }
        }
    }
}

@Composable
private fun PicturePage(model: Model, pickPicture: () -> Unit) {
    var wandView by rememberSaveable { mutableStateOf(true) }
    PictureFrame(model, wandView, pickPicture)
    val framing = model.framing
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        FilledTonalButton(pickPicture) { Text("Choose picture") }
        if (framing != null) {
            OutlinedButton({ model.framing = framing.rotate() }) { Text("Rotate") }
            OutlinedButton({ model.framing = framing.mirror() }) { Text("Mirror") }
            OutlinedButton({ model.framing = framing.fit() }) { Text("Show all") }
            OutlinedButton({ model.framing = framing.fill() }) { Text("Fill") }
            FilterChip(wandView, { wandView = !wandView }, { Text("Show as the wand will") }, Modifier.align(Alignment.CenterVertically))
        }
    }
    Text("Choose where to put it. This replaces what's there.", style = MaterialTheme.typography.titleSmall)
    LazyHorizontalGrid(GridCells.Fixed(2), Modifier.fillMaxWidth().height(176.dp),
        horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        items(StickImage.PICTURE_COUNT) { i -> Place(i + 1, model.thumbs[i], model.place == i + 1, !model.busy) { model.place = i + 1 } }
    }
    Text("Gray places haven't been sent from this phone, but the wand may still have pictures there.",
        style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
}

@Composable
private fun Place(number: Int, image: Bitmap?, selected: Boolean, enabled: Boolean, choose: () -> Unit) {
    val shape = RoundedCornerShape(6.dp)
    Column(Modifier.width(74.dp).selectable(selected, enabled, Role.RadioButton, onClick = choose), horizontalAlignment = Alignment.CenterHorizontally) {
        Box(Modifier.fillMaxWidth().aspectRatio(1.25f).clip(shape).background(MaterialTheme.colorScheme.surfaceVariant)
            .border(if (selected) 3.dp else 0.dp, if (selected) MaterialTheme.colorScheme.primary else Color.Transparent, shape)) {
            if (image != null) Image(remember(image) { image.asImageBitmap() }, null, Modifier.fillMaxSize().padding(if (selected) 3.dp else 0.dp), contentScale = ContentScale.Fit)
        }
        Text("$number", style = MaterialTheme.typography.labelMedium)
    }
}

/** The wand's 5:4 frame. Drag to move, pinch to zoom. */
@Composable
private fun PictureFrame(model: Model, wandView: Boolean, pickPicture: () -> Unit) {
    BoxWithConstraints(Modifier.fillMaxWidth(), contentAlignment = Alignment.Center) {
        val density = LocalDensity.current
        // Whole screen pixels for each wand pixel, so the dots are even. Kept under 480 dp wide for landscape and tablets.
        val cell = with(density) { (minOf(maxWidth, 480.dp).toPx() / StickImage.WIDTH).toInt().coerceAtLeast(1) }
        val size = with(density) { Modifier.size((cell * StickImage.WIDTH).toDp(), (cell * StickImage.HEIGHT).toDp()) }
        val framing = model.framing
        if (framing == null) {
            Box(size.background(Color.Black).clickable(onClick = pickPicture), contentAlignment = Alignment.Center) {
                Text("Tap to choose a picture", color = Color.LightGray, textAlign = TextAlign.Center)
            }
            return@BoxWithConstraints
        }
        val image = remember(framing, wandView, cell) { framing.render(if (wandView) 1 else cell).asImageBitmap() }
        val dots = remember(cell) { ShaderBrush(ImageShader(dotMask(cell).asImageBitmap(), TileMode.Repeated, TileMode.Repeated)) }
        Canvas(size.semantics { contentDescription = "Picture preview" }.pointerInput(cell) {
            detectTransformGestures { center, pan, zoom, _ ->
                model.framing = model.framing?.moved(center.x / cell, center.y / cell, pan.x / cell, pan.y / cell, zoom)
            }
        }) {
            drawImage(image, dstSize = IntSize(this.size.width.roundToInt(), this.size.height.roundToInt()), filterQuality = FilterQuality.None)
            if (wandView && cell >= 3) drawRect(dots)
        }
    }
}

/** Black with a round hole, to make each pixel look like one of the wand's lights. */
private fun dotMask(cell: Int): Bitmap {
    val mask = createBitmap(cell, cell)
    for (y in 0 until cell) for (x in 0 until cell) {
        val distance = hypot(x + 0.5f - cell / 2f, y + 0.5f - cell / 2f)
        val cover = (distance - cell * 0.45f + 0.5f).coerceIn(0f, 1f)
        mask.setPixel(x, y, (cover * 255).roundToInt() shl 24)
    }
    return mask
}

private val flashColors = listOf(
    "White" to Color.White, "Red" to Color.Red, "Orange" to Color(0xFFFF6000), "Yellow" to Color.Yellow,
    "Green" to Color.Green, "Cyan" to Color.Cyan, "Blue" to Color.Blue, "Purple" to Color(0xFFA000FF), "Pink" to Color(0xFFFF2080)
)

@Composable
private fun SettingsPage(model: Model, withBluetooth: (() -> Unit) -> Unit) {
    val enabled = !model.busy && model.stick != null
    fun set(done: String, vararg command: Int) = withBluetooth { model.setting(done, *command) }

    // The sliders stay clear of the screen edge, where a drag would count as the Back gesture.
    Text("Brightness: ${model.brightness.roundToInt() * 100 / 31}%", style = MaterialTheme.typography.titleSmall)
    Slider(model.brightness, { model.brightness = it }, Modifier.padding(horizontal = 32.dp), enabled = enabled, valueRange = 0f..31f,
        onValueChangeFinished = { set("Brightness set.", 'B'.code, model.brightness.roundToInt()) })

    val s = model.stretch.roundToInt()
    Text("Stretch: $s" + if (s == 1) " (narrowest)" else if (s > 10) " (too wide to read by hand)" else "", style = MaterialTheme.typography.titleSmall)
    Slider(model.stretch, { model.stretch = it }, Modifier.padding(horizontal = 32.dp), enabled = enabled, valueRange = 1f..(if (model.widerStretch) 31f else 10f),
        onValueChangeFinished = { set("Stretch set.", 'N'.code, model.stretch.roundToInt()) })
    Row(Modifier.selectable(model.widerStretch, role = Role.Checkbox) { model.widerStretch = !model.widerStretch; if (!model.widerStretch) model.stretch = minOf(model.stretch, 10f) },
        verticalAlignment = Alignment.CenterVertically) {
        Checkbox(model.widerStretch, null)
        Text("Allow wider stretch, for long-exposure photos", Modifier.padding(start = 8.dp))
    }

    Text("Play picture", style = MaterialTheme.typography.titleSmall)
    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        OutlinedButton({ set("The picture will play when the Trickstick is moved.", 's'.code, 'b'.code) }, enabled = enabled) { Text("Only when moved") }
        OutlinedButton({ set("The picture will play all the time. To stop it, turn the Trickstick off and on.", 's'.code, 'c'.code) }, enabled = enabled) { Text("Always on") }
    }

    Text("Solid light", style = MaterialTheme.typography.titleSmall)
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        flashColors.forEach { (name, color) ->
            fun part(v: Float) = (v * 255).roundToInt()
            Box(Modifier.size(48.dp).clip(CircleShape).background(color.copy(alpha = if (enabled) 1f else 0.3f)).border(1.dp, MaterialTheme.colorScheme.outline, CircleShape)
                .semantics { contentDescription = name }
                // Blue, red, green: not the same order as pictures.
                .clickable(enabled, role = Role.Button) { set("Solid light on.", 'C'.code, part(color.blue), part(color.red), part(color.green), 'F'.code) })
        }
        OutlinedButton({ set("Solid light off.", 'f'.code) }, enabled = enabled) { Text("Off") }
    }

    Button({ withBluetooth(model::saveSettings) }, Modifier.fillMaxWidth(), enabled = enabled) { Text("Save settings on the Trickstick") }
    Text("Changes take effect right away, but the Trickstick forgets them when it's turned off unless you save them. " +
        "It can't report its current settings, so these controls may not match it until you change them.",
        style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
}
