package app.com.tmlpocket.feature.game

import app.com.tmlpocket.feature.launcher.ui.*

import android.graphics.BitmapFactory
import android.util.Base64
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.rememberScrollState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.platform.LocalContext
import java.io.ByteArrayOutputStream
import kotlin.math.roundToInt
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject

@Composable
internal fun ControlProperties(
    ui: ControlUi,
    c: JSONObject,
    bounds: ControlBounds,
    aspect: Float,
    sizeRatio: Float,
    grouped: Boolean,
    modKeys: List<String> = emptyList(),
    update: (JSONObject) -> Unit,
) {
    val saved = c.launcherData
    val style = c.paint ?: JSONObject().apply {
        if (c.kind == 1) {
            put("gameArtwork", true)
            put("bgColor", -1)
            put("opacity", 1.0)
            put("textOpacity", 1.0)
        }
    }
    val size = c.num("Size", 1f).coerceAtLeast(.01f)
    val kind = c.kind
    val type = when (kind) {
        0 -> "joystick"
        2 -> "radialmenu"
        3 -> "dpad"
        4 -> "touchpad"
        5 -> "mousewheel"
        6 -> "text"
        else -> "button"
    }
    val data =
        saved
            ?: style.merged(
                "type" to type,
                "name" to c.controlName(ui),
                "shape" to style.optString("shape", "CIRCLE"),
                "width" to bounds.width * aspect / (size * sizeRatio),
                "height" to bounds.height / (size * sizeRatio),
            )
    fun change(vararg values: Pair<String, Any?>) = update(c.merged(*values))
    fun withLauncher(vararg changes: Pair<String, Any?>): JSONObject {
        val next = data.merged(*changes)
        val binding = next.optString("keycode")
        val action = gameActions.indexOf(binding.removePrefix("ACTION_"))
        val nativeButton = kind == 1 && action >= 0 && !next.optBoolean("isToggle")
        next.put("nativeButton", nativeButton)
        return c.merged(
            "Action" to if (nativeButton) action else 32,
            "Launcher" to (c.optJSONObject("Launcher") ?: JSONObject()).merged("Data" to next),
            "X" to
                if (saved == null) (bounds.x - bounds.width / 2).coerceIn(0f, 1f)
                else c.num("X", .5f),
            "Y" to
                if (saved == null) (bounds.y - bounds.height / 2).coerceIn(0f, 1f)
                else c.num("Y", .5f),
        )
    }
    fun launcher(vararg changes: Pair<String, Any?>) = update(withLauncher(*changes))
    fun paint(vararg values: Pair<String, Any?>) {
        if (saved != null) launcher(*values)
        else
            change(
                "Appearance" to
                    (c.optJSONObject("Appearance") ?: JSONObject()).merged(
                        "Data" to data.merged(*values)
                    ),
            )
    }
    fun nativeBinding(action: Int, key: String, mod: String): String =
        when (gameActions.getOrNull(action)) {
            "KeyboardKey" -> "NATIVE_KEYBOARD_" + key
            "ModKeybind" -> if (mod.isEmpty()) "ACTION_ModKeybind" else "TRIGGER_" + mod
            "Unbound",
            null -> "UNKNOWN"
            else -> "ACTION_" + gameActions[action]
        }
    val binding =
        saved?.optString("keycode")
            ?: nativeBinding(
                c.index("Action", gameActions),
                c.optString("KeyboardKey"),
                c.optString("ModKeybind"),
            )
    if (saved == null) data.put("keycode", binding)
    fun bind(value: String) {
        val next = when {
            saved != null -> withLauncher("keycode" to value)
            value.startsWith("NATIVE_KEYBOARD_") ->
                c.merged("Action" to 33, "KeyboardKey" to value.removePrefix("NATIVE_KEYBOARD_"))
            value.startsWith("ACTION_") ->
                c.merged("Action" to gameActions.indexOf(value.removePrefix("ACTION_")))
            value == "UNKNOWN" -> c.merged("Action" to 22)
            else -> withLauncher("keycode" to value)
        }
        update(next.merged("AdditionalModKeybinds" to null))
    }
    HorizontalDivider()
    val modButton = kind == 1 && (isModTrigger(binding) || binding == "ACTION_ModKeybind")
    val displayName = if (modButton) c.optString("Name").takeUnless { c.isNull("Name") }.orEmpty() else c.controlName(ui)
    var nameField by remember(c.optString("Id")) {
        mutableStateOf(androidx.compose.ui.text.input.TextFieldValue(displayName))
    }
    OutlinedTextField(value = nameField, label = { Text(ui.t("Control name")) },
        placeholder = { Text(c.controlName(ui)) }, singleLine = true, modifier = Modifier.fillMaxWidth(), onValueChange = {
        if (it.text.length <= 64) {
            nameField = it
            if (it.text != displayName) {
                if (saved == null) change("Name" to it.text)
                else change("Name" to it.text, "Launcher" to c.getJSONObject("Launcher").merged("Data" to saved.merged("name" to it.text)))
            }
        }
    })
    if (kind == 1) {
        ControlKeyMapping(ui, ui.t("Key mapping"), binding, ::bind)
        ModBindingPicker(ui, modKeys, binding, c.optJSONArray("AdditionalModKeybinds").storeStrings()) { selected ->
            val primary = selected.firstOrNull()
            val next = if (saved == null) c.merged("Action" to if (primary == null) 22 else 31, "ModKeybind" to primary.orEmpty())
                else withLauncher("keycode" to (primary?.let { "TRIGGER_" + it } ?: "UNKNOWN"))
            update(next.merged("AdditionalModKeybinds" to JSONArray(selected.drop(1))))
        }
        if (modButton) {
            ControlToggle(ui.t("Hide shortcut text"), c.optBoolean("HideModKeybindLabel")) {
                change("HideModKeybindLabel" to it)
            }
        }
        LibraryChoice(
            ui.t("Shape"),
            if (data.optBoolean("gameArtwork") && !data.optBoolean("customShape")) "DEFAULT" else data.optString("shape", "RECTANGLE"),
            buildList {
                if (data.optBoolean("gameArtwork")) add("DEFAULT" to ui.t("Default"))
                addAll(listOf("RECTANGLE" to ui.t("Rectangle"), "CIRCLE" to ui.t("Round"), "POLYGON" to ui.t("Polygon")))
            },
        ) { shape ->
            if (shape == "DEFAULT") paint("shape" to "CIRCLE", "customShape" to false)
            else if (shape == "POLYGON" && data.optJSONArray("polygonPoints").objects().size < 3)
                paint(
                    "shape" to shape,
                    "customShape" to true,
                    "polygonPoints" to
                        JSONArray(
                            listOf(
                                params("x" to .5, "y" to 0),
                                params("x" to 1, "y" to .5),
                                params("x" to .5, "y" to 1),
                                params("x" to 0, "y" to .5),
                            )
                        ),
                )
            else paint("shape" to shape, "customShape" to true)
        }
        if (data.optString("shape") == "POLYGON") {
            val points = data.optJSONArray("polygonPoints").objects()
            points.forEachIndexed { index, point ->
                listOf("x", "y").forEach { axis ->
                    ControlRange(
                        ui.t("Vertex {number} {axis}")
                            .replace("{number}", "${index+1}")
                            .replace("{axis}", axis),
                        point.num(axis, .5f),
                        0f..1f,
                    ) { v ->
                        paint(
                            "polygonPoints" to
                                JSONArray(
                                    points.mapIndexed { i, p ->
                                        if (i == index) p.merged(axis to v) else p
                                    }
                                )
                        )
                    }
                }
                LibraryButton(ui.t("Delete"), points.size > 3) {
                    paint("polygonPoints" to JSONArray(points.filterIndexed { i, _ -> i != index }))
                }
            }
            LibraryButton(ui.t("Add vertex"), points.size < 64) {
                paint("polygonPoints" to JSONArray(points + params("x" to .5, "y" to .5)))
            }
        }
    }
    if (!grouped && (kind == 1 || kind == 4)) {
        for ((field, label) in listOf("width" to "Width", "height" to "Height")) {
            ControlRange(ui.t(label), data.num(field, .16f), .02f..1f) { value ->
                if (data.optBoolean("isSizeRatioLocked", true)) {
                    val other = if (field == "width") "height" else "width"
                    launcher(
                        field to value,
                        other to
                            (value * data.num(other, .16f) /
                                    data.num(field, .16f).coerceAtLeast(.005f))
                                .coerceIn(.005f, 3f),
                    )
                } else launcher(field to value)
            }
        }
        ControlToggle(ui.t("Lock aspect ratio"), data.optBoolean("isSizeRatioLocked", true)) {
            launcher("isSizeRatioLocked" to it)
        }
    }
    if (kind == 1 || kind == 4) {
        ControlRange(ui.t("Rotation"), data.num("rotation", 0f), -180f..180f) {
            launcher("rotation" to it)
        }
        if (data.optString("shape", "RECTANGLE") == "RECTANGLE") {
            LibraryChoice(ui.t("Rounded corners"), data.optString("cornerSide", "ALL"),
                listOf("ALL" to ui.t("All corners"), "LEFT" to ui.t("Left only"), "RIGHT" to ui.t("Right only"),
                    "TOP" to ui.t("Top only"), "BOTTOM" to ui.t("Bottom only"))) {
                paint("cornerSide" to it, "customShape" to true)
            }
            ControlRange(ui.t("Corner radius"), data.num("cornerRadius", 8f), 0f..80f) {
                paint("cornerRadius" to it, "customShape" to true)
            }
        }
        ControlToggle(ui.t("Visible in game"), data.optBoolean("isVisible", true)) {
            launcher("isVisible" to it)
        }
        if (kind == 1) {
            LibraryChoice(
                ui.t("Visibility with inventory open"),
                when (c.opt("ShowInInventory")) {
                    true -> "show"
                    false -> "hide"
                    else -> "default"
                },
                listOf(
                    "default" to ui.t("Use preset default"),
                    "show" to ui.t("Display"),
                    "hide" to ui.t("Hide"),
                ),
            ) { choice ->
                when (choice) {
                    "show" -> change("ShowInInventory" to true)
                    "hide" -> change("ShowInInventory" to false)
                    "default" -> update(c.merged("ShowInInventory" to JSONObject.NULL).apply {
                        remove("ShowInInventory")
                    })
                }
            }
            ControlToggle(ui.t("Tap to toggle pressed state"), data.optBoolean("isToggle", false)) {
                launcher("isToggle" to it)
            }
        }
    }
    if (kind == 0) {
        if (saved == null) {
            LibraryChoice(
                ui.t("Joystick action"),
                stickRoles[c.index("JoystickRole", stickRoles)],
                stickRoles.zip(listOf("Move", "Aim", "Grapple", "Unbound").map(ui::t)),
            ) {
                change("JoystickRole" to stickRoles.indexOf(it), "TextureName" to "")
            }
        }
        if (data.optString("mode") != "MOUSE") {
            val directions =
                listOf("KEYBOARD_W", "KEYBOARD_D", "KEYBOARD_S", "KEYBOARD_A").mapIndexed { i, k ->
                    data.optJSONArray("joystickKeys")?.optString(i, k) ?: k
                }
            directions.forEachIndexed { i, key ->
                ControlKeyMapping(ui, ui.t(listOf("Up", "Right", "Down", "Left")[i]), key) { value ->
                    launcher(
                        "joystickKeys" to
                            JSONArray(directions.mapIndexed { j, k -> if (i == j) value else k })
                    )
                }
            }
        }
        ControlRange(ui.t("Stick cap size"), data.num("stickKnobSize", .36f), .05f..1f) {
            paint("stickKnobSize" to it)
        }
        ControlRange(ui.t("Stick cap opacity"), data.num("stickOpacity", .75f), 0f..1f) {
            paint("stickOpacity" to it)
        }
    }
    if (kind == 2) {
        val count = data.optInt("sectorCount", if (saved == null) 4 else 8).coerceIn(4, 12)
        val sectors =
            List(count) { i ->
                data.optJSONArray("sectors")?.optJSONObject(i)
                    ?: params(
                        "label" to "${i+1}",
                        "keycode" to
                            if (saved != null) "KEYBOARD_${i+1}"
                            else {
                                val actions = c.optJSONArray("RadialActions")
                                val act =
                                    actions?.opt(i)?.let {
                                        params("action" to it).index("action", gameActions, 22)
                                    } ?: 22
                                nativeBinding(
                                    act,
                                    c.optJSONArray("RadialKeyboardKeys")?.optString(i).orEmpty(),
                                    c.optJSONArray("RadialModKeybinds")?.optString(i).orEmpty(),
                                )
                            },
                    )
            }
        ControlRange(ui.t("Radial menu sectors"), count.toFloat(), 4f..12f) {
            launcher("sectorCount" to it.roundToInt(), "sectors" to JSONArray(sectors))
        }
        sectors.forEachIndexed { index, sector ->
            val additional = c.optJSONArray("RadialAdditionalModKeybinds")
            fun bindSector(code: String, extra: List<String>) {
                val entries = JSONArray(sectors.mapIndexed { i, entry -> if (i == index) entry.merged("keycode" to code) else entry })
                val next = withLauncher("sectorCount" to count, "sectors" to entries)
                val groups = JSONArray(List(additional?.length() ?: 0) { additional!!.get(it) })
                groups.put(index, JSONArray(extra))
                update(next.merged("RadialAdditionalModKeybinds" to groups))
            }
            ControlKeyMapping(
                ui,
                ui.t("Sector {number} binding").replace("{number}", "${index+1}"),
                sector.optString("keycode"),
            ) { value ->
                bindSector(value, emptyList())
            }
            ModBindingPicker(ui, modKeys, sector.optString("keycode"), additional?.optJSONArray(index).storeStrings()) { selected ->
                bindSector(selected.firstOrNull()?.let { "TRIGGER_" + it } ?: "UNKNOWN", selected.drop(1))
            }
        }
        ControlToggle(ui.t("Hide shortcut text"), c.optBoolean("HideModKeybindLabel")) { change("HideModKeybindLabel" to it) }
    }
    if (kind != 2) {
        ControlRange(ui.t("Border width"), data.num("strokeWidth", 1.5f), 0f..12f) {
            paint("strokeWidth" to it)
        }
        listOf(
                Triple("opacity", "Background opacity", .35f),
                Triple("borderOpacity", "Border opacity", .5f),
                Triple("textOpacity", "Text opacity", .9f),
            )
            .forEach { (key, label, initial) ->
                ControlRange(ui.t(label), data.num(key, initial), 0f..1f) { paint(key to it) }
            }
        listOf(
                Triple("bgColor", "Background color", 0xff2a2a2a),
                Triple("strokeColor", "Border color", 0xffaaaaaa),
                Triple("textColor", "Text color", 0xffffffff),
            )
            .forEach { (key, label, initial) ->
                val current = data.optLong(key, initial) and 0xffffff
                var hex by remember(current) { mutableStateOf("#%06X".format(current)) }
                LibraryField(ui.t(label), hex) { input ->
                    hex = input.take(7)
                    hex.removePrefix("#")
                        .takeIf { it.length == 6 }
                        ?.toLongOrNull(16)
                        ?.let { value -> paint(key to (0xff000000 or value).toInt()) }
                }
            }
    }
    if (!grouped) {
        LibraryActions {
            for (factor in listOf(1, 2)) LibraryButton("${factor}×") { change("Size" to factor) }
        }
        ControlRange(ui.t("Selected control size"), size, .35f..3.5f) { change("Size" to it) }
        ControlRange(ui.t("Control horizontal position"), c.num("X", .5f), 0f..1f) { change("X" to it) }
        ControlRange(ui.t("Control vertical position"), c.num("Y", .5f), 0f..1f) { change("Y" to it) }
    }
    ControlTexturePicker(ui) { image ->
        if (saved == null) change("CustomTexture" to image)
        else
            change(
                "CustomTexture" to image,
                "Launcher" to
                    c.getJSONObject("Launcher")
                        .merged("Data" to saved.merged("paintOverTexture" to false)),
            )
    }

}

private fun isModTrigger(code: String) = code.startsWith("TRIGGER_") && '/' in code

@Composable
private fun ModBindingPicker(ui: ControlUi, registered: List<String>, binding: String, extra: List<String>, save: (List<String>) -> Unit) {
    val initial = if (isModTrigger(binding)) (listOf(binding.removePrefix("TRIGGER_")) + extra).distinct() else emptyList()
    var open by remember { mutableStateOf(false) }
    val title = ui.t("Mod keybinds to trigger together")
    LibraryButton(if (initial.isEmpty()) title else title + " · " + initial.joinToString(" + ") { it.substringAfter('/') }) { open = true }
    if (open) ControlPanel(ui, title, { open = false }) {
        var selected by remember { mutableStateOf(initial) }
        if (registered.isEmpty()) {
            var entry by remember { mutableStateOf("") }
            LibraryField(ui.t("Mod keybind ID"), entry) { entry = it }
            val key = entry.trim()
            LibraryButton(ui.t("Add"), key.substringBefore('/').isNotBlank() && key.substringAfter('/', "").isNotBlank() && key !in selected) {
                selected = selected + key
                entry = ""
            }
        }
        (registered + initial + selected).distinct().forEach { key ->
            ControlToggle(key, key in selected) { enabled -> selected = if (enabled) selected + key else selected - key }
        }
        LibraryButton(ui.t("OK"), initial.isNotEmpty() || selected.isNotEmpty()) { save(selected); open = false }
    }
}

@Composable
private fun ControlTexturePicker(ui: ControlUi, onChoose: (String) -> Unit) {
    val context = LocalContext.current
    val choose by rememberUpdatedState(onChoose)
    val picker =
        rememberLauncherForActivityResult(ActivityResultContracts.GetContent()) { uri ->
            if (uri != null)
                ui.run {
                    val data =
                        withContext(Dispatchers.IO) {
                            val error = ui.t("Could not read this texture. Choose a PNG within the size limits.")
                            val bytes =
                                context.contentResolver.openInputStream(uri)?.use { input ->
                                    val out = ByteArrayOutputStream()
                                    val buffer = ByteArray(8192)
                                    while (true) {
                                        val count = input.read(buffer)
                                        if (count < 0) break
                                        require(out.size() + count <= 128 * 1024) { error }
                                        out.write(buffer, 0, count)
                                    }
                                    out.toByteArray()
                                } ?: error(error)
                            val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
                            BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
                            require(
                                bounds.outMimeType == "image/png" &&
                                    bounds.outWidth in 1..256 &&
                                    bounds.outHeight in 1..256
                            ) {
                                error
                            }
                            "data:image/png;base64," + Base64.encodeToString(bytes, Base64.NO_WRAP)
                        }
                    choose(data)
                }
        }
    Text(ui.t("PNG up to 256 × 256 pixels and 128 KiB"), style = MaterialTheme.typography.bodySmall)
    LibraryButton(ui.t("Choose PNG")) { picker.launch("image/png") }
}

private val typingKeys =
    listOf(
        "Escape F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12",
        "OemTilde D1 D2 D3 D4 D5 D6 D7 D8 D9 D0 OemMinus OemPlus Back",
        "Tab Q W E R T Y U I O P OemOpenBrackets OemCloseBrackets OemPipe",
        "CapsLock A S D F G H J K L OemSemicolon OemQuotes Enter",
        "LeftShift Z X C V B N M OemComma OemPeriod OemQuestion RightShift",
        "LeftControl LeftWindows LeftAlt Space RightAlt RightWindows Apps RightControl",
    )
private val navigationKeys =
    listOf(
        "PrintScreen Scroll Pause",
        "Insert Home PageUp",
        "Delete End PageDown",
        "Up Left Down Right",
        "NumLock Divide Multiply Subtract",
        "NumPad7 NumPad8 NumPad9 Add",
        "NumPad4 NumPad5 NumPad6",
        "NumPad1 NumPad2 NumPad3 Enter",
        "NumPad0 Decimal",
    )

@Composable
private fun ControlKeyMapping(
    ui: ControlUi,
    label: String,
    value: String,
    change: (String) -> Unit,
) {
    var open by remember { mutableStateOf(false) }
    var page by remember { mutableIntStateOf(0) }
    val action = gameActions.indexOf(value.removePrefix("ACTION_"))
    LibraryButton(
        label +
            " · " +
            if (action >= 0) ui.t(actionLabels[action]) else value.removePrefix("NATIVE_KEYBOARD_")
    ) {
        page = 0
        open = true
    }
    if (open)
        ControlPanel(ui, label, { open = false }) {
            LibraryActions {
                listOf("Keyboard", "Navigation & numpad", "Game & mouse").forEachIndexed { i, name ->
                    FilterChip(
                        selected = page == i,
                        onClick = { page = i },
                        label = { Text(ui.t(name)) },
                    )
                }
            }
            if (page < 2) {
                (if (page == 0) typingKeys else navigationKeys).forEach { row ->
                    LibraryActions {
                        row.split(" ").forEach { key ->
                            TextButton(
                                onClick = {
                                    change("NATIVE_KEYBOARD_" + key)
                                    open = false
                                }
                            ) {
                                Text(key)
                            }
                        }
                    }
                    HorizontalDivider()
                }
            } else
                LibraryActions {
                    val options =
                        listOf(
                            "UNKNOWN" to "Unbound",
                            "MOUSE_LEFT" to "Left mouse button",
                            "MOUSE_RIGHT" to "Right mouse button",
                            "MOUSE_MIDDLE" to "Middle mouse button",
                        ) +
                            gameActions.mapIndexedNotNull { i, name ->
                                if (name in setOf("RadialMenu", "Unbound", "LauncherControl", "KeyboardKey", "MapAlphaDown", "MapAlphaUp", "Dash")) null
                                else ("ACTION_" + name) to actionLabels[i]
                            }
                    options.forEach { (code, text) ->
                        LibraryButton(ui.t(text)) {
                            change(code)
                            open = false
                        }
                    }
                }
        }
}

@Composable
internal fun ControlPanel(
    ui: ControlUi,
    title: String,
    close: () -> Unit,
    content: @Composable ColumnScope.() -> Unit,
) {
    LauncherPopup(onDismissRequest = close) {
        Surface(shape = MaterialTheme.shapes.large) {
            Column(Modifier.fillMaxWidth().padding(16.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(title, Modifier.weight(1f), style = MaterialTheme.typography.titleLarge)
                    TextButton(onClick = close) { Text(ui.t("Close")) }
                }
                Column(
                    Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState()),
                    verticalArrangement = Arrangement.spacedBy(8.dp),
                    content = content,
                )
            }
        }
    }
}

@Composable
internal fun ControlRange(
    label: String,
    value: Float,
    range: ClosedFloatingPointRange<Float>,
    change: (Float) -> Unit,
) {
    var displayed by remember(value) { mutableFloatStateOf(value.coerceIn(range)) }
    Text(label + " · " + "%.2f".format(displayed))
    Slider(
        displayed,
        { displayed = it },
        valueRange = range,
        onValueChangeFinished = { change(displayed) },
    )
}
