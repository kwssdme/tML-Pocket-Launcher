package app.com.tmlpocket.feature.launcher.ui

import app.com.tmlpocket.feature.launcher.CompactArtwork
import app.com.tmlpocket.feature.launcher.activeInterfaceLayout
import app.com.tmlpocket.feature.launcher.horizontalHotbar
import app.com.tmlpocket.feature.launcher.hotbarOverride
import kotlin.math.abs
import kotlin.math.ceil
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.min
import kotlin.math.round
import kotlin.math.sin
import org.json.JSONObject

// Index 36 stays unbound to preserve action IDs in saved layouts.
internal val gameActions =
    """Jump Grapple Heal Mana Buff Mount SmartInteract SmartCursor AimModeToggle TargetLockToggle Interact UseItem Inventory Map MapStyle Settings Chat ZoomIn ZoomOut QuickPotions Zoom RadialMenu Unbound SwapUseInteract CycleUseProfile QuickMount AutoSelect Loadout1 Loadout2 Loadout3 SwitchLoadout ModKeybind LauncherControl KeyboardKey ToggleGameControls MapAlphaCycle Unbound PerformanceDisplay ShowKeyboard PreviousHotbarSlot NextHotbarSlot MouseMiddle MouseLeftAndRight MapAlphaDown MapAlphaUp Dash KeyboardPanel MousePanel EditCurrentPage ToggleTouchpad"""
        .split(" ")
internal val actionLabels =
    "Jump|Grapple|Heal|Mana|Buff|Mount|Smart interact|Smart cursor|Aim mode|Lock on|Interact|Use item|Inventory|Map|Map style|Settings|Chat|Zoom in|Zoom out|Potion|Zoom|Radial menu|Unbound|Use / interact|Toggle use mode|Quick mount|Automatic|Loadout 1|Loadout 2|Loadout 3|Switch loadout|Mod keybind|Extended control|Keyboard key|Hide / show game controls|Cycle map opacity|Unbound|Performance display|Show keyboard|Scroll wheel up|Scroll wheel down|Middle mouse button|Both mouse buttons|Decrease map opacity|Increase map opacity|Dash|Keyboard panel|Mouse panel|Edit current page|Toggle touchpad"
        .split('|')
private val controlKinds = mapOf(
    "Joystick" to 0, "Button" to 1, "RadialMenu" to 2, "DPad" to 3,
    "Touchpad" to 4, "Mousewheel" to 5, "Text" to 6,
)
internal val stickRoles = listOf("Move", "Aim", "Grapple", "Unbound")

internal fun JSONObject.index(key: String, names: List<String>, fallback: Int = 0): Int =
    optString(key).let { it.toIntOrNull() ?: names.indexOf(it) }.takeIf { it in names.indices }
        ?: fallback

internal fun JSONObject.num(key: String, default: Float) =
    optDouble(key, default.toDouble()).toFloat().takeIf { it.isFinite() } ?: default

internal fun JSONObject.merged(vararg entries: Pair<String, Any?>): JSONObject =
    JSONObject().also { out ->
        keys().forEach { out.put(it, get(it)) }
        entries.forEach { (key, value) -> out.put(key, value) }
    }

internal val JSONObject.launcherData
    get() = optJSONObject("Launcher")?.optJSONObject("Data")
internal val JSONObject.paint
    get() = launcherData ?: optJSONObject("Appearance")?.optJSONObject("Data")
internal val JSONObject.kind
    get() = optString("Kind").let { controlKinds[it] ?: it.toIntOrNull()?.takeIf(controlKinds.values::contains) ?: 1 }

// Resolve factory paint only while drawing, so editors never save a theme into a preset.
internal fun JSONObject.compactPaint(source: String?): JSONObject? {
    if (source != "compact" || !isNull("Launcher") || !isNull("Appearance") ||
        (!isNull("CustomTexture") && optString("CustomTexture").isNotBlank())) return null
    val stick = kind == 0
    val binding = if (stick) stickRoles[index("JoystickRole", stickRoles)] else buttonBinding() ?: return null
    val face = CompactArtwork.style(binding, stick) ?: return null
    val texture = optString("TextureName")
    if (texture.isBlank() || texture == ControlLayoutRules.texture(binding)) return face
    return when (binding) {
        "Aim" -> face.takeIf { texture == "AttackAimOnly" }
        "Interact", "UseItem" -> face.takeIf { texture == "ItemButtonFrame" }
        "Chat" -> face.takeIf { texture == "ChatBubble" }
        else -> null
    }
}

internal fun JSONObject.modButtonName(): String? {
    if (kind != 1) return null
    val code = launcherData?.optString("keycode").orEmpty()
    val key = when {
        code.startsWith("TRIGGER_") && '/' in code -> code.removePrefix("TRIGGER_")
        gameActions[index("Action", gameActions)] == "ModKeybind" -> optString("ModKeybind")
        else -> return null
    }
    return (if (isNull("Name")) "" else getString("Name")).trim().ifBlank { key.substringAfter('/').ifBlank { key } }.takeIf(String::isNotBlank)
}

internal fun JSONObject.controlName(ui: ControlUi): String =
    launcherData?.takeIf { it.optString("type") == "text" }?.optString("displayText")?.takeIf(String::isNotBlank)
        ?: modButtonName() ?: launcherData?.optString("name")?.takeIf(String::isNotBlank)
        ?: optString("Name").takeUnless { isNull("Name") || it.isBlank() }
        ?: ui.t(
            when (kind) {
                0 -> listOf("Move", "Aim", "Grapple joystick", "Unbound joystick")[index("JoystickRole", stickRoles)]
                2 -> "Radial menu"
                3 -> "D-pad"
                4 -> "Touchpad"
                5 -> "Mouse wheel"
                6 -> "Text label"
                else -> actionLabels[index("Action", gameActions)]
            }
        )

internal data class ControlBounds(val x: Float, val y: Float, val width: Float, val height: Float)

private val toolbarActions = ControlLayoutRules.toolbar.toSet() + "EditCurrentPage"
private val hudActions = toolbarActions + setOf("Inventory", "Settings")

internal fun JSONObject.buttonBinding(): String? {
    if (kind != 1) return null
    val data = launcherData ?: return gameActions[index("Action", gameActions)]
    val key = data.optString("keycode")
    return when {
        key == "KEYBOARD_ESCAPE" -> "Settings"
        key.startsWith("ACTION_") -> key.removePrefix("ACTION_")
        else -> null
    }
}

internal val JSONObject.previewHudRatio: Float
    get() = ControlLayoutRules.hudRatio * num("UIScale", 1f).coerceIn(.5f, 1f)

internal fun customSizeRatio(control: JSONObject, controlScale: Float, uiScale: Float): Float =
    if (control.buttonBinding() in hudActions) uiScale.coerceIn(.5f, 2f) * (ControlLayoutRules.hudScale / ControlLayoutRules.freeScale)
    else controlScale / ControlLayoutRules.freeScale

private fun JSONObject.controlScale(freePlacement: Boolean) =
    num("ControlScale", if (freePlacement) ControlLayoutRules.freeScale else ControlLayoutRules.automaticScale).coerceIn(.6f, 2.5f)

internal fun controlBounds(control: JSONObject, profile: JSONObject, aspect: Float, uiScale: Float = 1f): ControlBounds {
    val mode = profile.index("ControlLayout", listOf("Simple", "Advanced", "Custom"), 1)
    val custom = profile.activeControls(mode)?.optBoolean("UseMobileLayoutPositions") == false
    return controlBounds(control, aspect, profile.controlScale(custom), uiScale, custom)
}

internal fun controlBounds(control: JSONObject, aspect: Float, controlScale: Float, uiScale: Float, custom: Boolean): ControlBounds {
    val data = control.launcherData
    val resolution = min(1f, aspect * 9f / 16f)
    val ratio = customSizeRatio(control, controlScale, uiScale)
    val baseScale = ControlLayoutRules.freeScale * resolution / 1080f
    val size = control.num("Size", 1f)
    val diameter = (if (control.kind == 0) ControlLayoutRules.stickDiameter else ControlLayoutRules.buttonDiameter) * baseScale
    val builtInFit = if (!custom && control.buttonBinding() !in hudActions)
        min(1f, aspect * 1080f / (4f * ControlLayoutRules.clusterHalfWidth * controlScale * resolution)) else 1f
    var w = (data?.let { it.num("width", .2f) * resolution } ?: diameter) * size * ratio * builtInFit / aspect
    var h = (data?.let { it.num("height", .2f) * resolution } ?: diameter) * size * ratio * builtInFit
    val x = control.num("X", .5f)
    val y = control.num("Y", .5f)
    if (control.has("previewHotbarSize")) {
        val side = control.num("previewHotbarSize", 1f) * ControlLayoutRules.buttonDiameter * baseScale * uiScale.coerceIn(.5f, 2f)
        val factor = side / max(w * aspect, h)
        return ControlBounds(x, y, w * factor, h * factor)
    }
    if (custom && data == null && control.buttonBinding() == "Inventory" && size < 1f) {
        w = diameter * ratio / aspect
        h = diameter * ratio
    }
    val angle = Math.toRadians((data?.num("rotation", 0f) ?: 0f).toDouble())
    val cos = abs(cos(angle)).toFloat()
    val sin = abs(sin(angle)).toFloat()
    val spanX = w * cos + h * sin / aspect
    val spanY = h * cos + w * sin * aspect
    val fit = if (data == null) 1f else 1f / max(1f, max(spanX, spanY))
    w *= fit
    h *= fit
    val halfX = min(.5f, spanX * fit / 2)
    val halfY = min(.5f, spanY * fit / 2)
    return ControlBounds(
        (if (data == null) x else x + w / 2).coerceIn(halfX, 1f - halfX),
        (if (data == null) y else y + h / 2).coerceIn(halfY, 1f - halfY), w, h,
    )
}

// Match the normalized row in MobileToolbarLayout.HasDefaultRow before applying the current UI scale.
private fun hasDefaultToolbar(saved: List<JSONObject>, edgePadding: Float): Boolean {
    val row = ControlLayoutRules.toolbar.asReversed().map { action ->
        saved.firstOrNull { it.launcherData == null && it.optString("Id") == "button-$action" && it.buttonBinding() == action }
    }
    val map = row[0] ?: return false
    val style = row[1] ?: return false
    if (row[2] == null || map.num("Y", 1f) > .1f) return false
    val pitch = map.num("X", 0f) - style.num("X", 0f)
    if (pitch <= 0 || pitch > .05f) return false
    val inset = 1 - map.num("X", 0f) - pitch / 2
    if (abs(inset - pitch * edgePadding / 72f) > .0015f) return false
    row.forEachIndexed { index, key ->
        if (key == null) return@forEachIndexed
        val expected = map.num("X", 0f) - index * pitch
        if (abs(key.num("X", 0f) - expected) > .00001f || key.num("Y", 1f) != map.num("Y", 1f) ||
            key.num("Size", 1f) != map.num("Size", 1f)) return false
    }
    return true
}

private fun customPreviewControls(
    saved: List<JSONObject>, builtIn: List<JSONObject>, profile: JSONObject, aspect: Float, uiScale: Float,
): List<JSONObject> {
    val result = saved.toMutableList()
    for (action in listOf("Inventory", "Settings")) {
        val candidates = saved.filter { it.buttonBinding() == action && it.launcherData?.optBoolean("isVisible", true) != false }
        val grouped = candidates.firstOrNull { it.optString("Id") == "button-$action" } ?: candidates.firstOrNull() ?: continue
        val slot = builtIn.first { it.optString("Id") == "button-$action" }
        result[saved.indexOf(grouped)] = grouped.merged("X" to slot.getDouble("X"), "Y" to slot.getDouble("Y"),
            "previewHotbarSize" to slot.getDouble("Size"))
    }
    val visible = saved.filter { it.launcherData?.optBoolean("isVisible", true) != false }
    val automatic = hasDefaultToolbar(saved, profile.num("EdgePadding", 18f))
    if (automatic) {
        for ((index, key) in saved.withIndex()) {
            if (key.buttonBinding() !in toolbarActions || key.launcherData != null) continue
            val slot = builtIn.firstOrNull { it.optString("Id") == key.optString("Id") } ?: continue
            result[index] = key.merged("X" to slot.getDouble("X"), "Y" to slot.getDouble("Y"), "Size" to slot.getDouble("Size"))
        }
    }
    if (visible.none { it.buttonBinding() == "PerformanceDisplay" }) {
        val performance = builtIn.first { it.buttonBinding() == "PerformanceDisplay" }
        val first = if (automatic) null else visible.asSequence()
            .filter { it.buttonBinding() in toolbarActions && it.buttonBinding() != "EditCurrentPage" }
            .map { controlBounds(it, profile, aspect, uiScale) }
            .filter { it.x >= .5f && it.y < .25f }
            .minByOrNull { it.x - it.width / 2 }
        result += if (first == null || first.x - first.width / 2 < first.height / aspect) performance else {
            val base = controlBounds(performance, profile, aspect, uiScale)
            performance.merged("X" to first.x - first.width / 2 - first.height / (2 * aspect), "Y" to first.y,
                "Size" to performance.num("Size", 1f) * first.height / base.height)
        }
    }
    return result
}

private fun JSONObject.activeControls(mode: Int) = when (mode) {
    0 -> optJSONObject("EditedSimple")
    1 -> optJSONObject("EditedAdvanced")
    else -> optJSONArray("CustomPresets")?.takeIf { it.length() > 0 }?.let {
        it.optJSONObject(optInt("ActiveCustomPresetIndex").coerceIn(0, it.length() - 1))
    }
}

private data class PreviewHotbar(
    val bounds: PadArea, val inventory: PadArea, val settings: PadArea,
    val pitch: Float, val inset: Float, val moved: Boolean,
)

private fun previewHotbar(profile: JSONObject, width: Float, resolution: Float, uiScale: Float): PreviewHotbar {
    val horizontal = profile.horizontalHotbar
    val padding = profile.num("EdgePadding", 18f)
    val bar = ControlLayoutRules.hotbar
    val fit = if (horizontal) min(width / bar.number("fitWidth"), 1080 / bar.number("fitHeight"))
        else width / bar.number("verticalFitWidth")
    val scale = min(ControlLayoutRules.hudScale * resolution * uiScale, fit)
    val inset = round((padding - 18).coerceIn(0f, 78f) * resolution)
    val grid = round(bar.number("gridPitch") * resolution * (uiScale / ControlLayoutRules.hudRatio))
    val pitch = max(1f, min(grid, ((width - 2 * inset) / bar.number("gridColumns")).toInt().toFloat()))
    val margin = min(((pitch - 1) / 2).toInt().toFloat(), max(1f, round(pitch / ControlLayoutRules.pitch)))
    val top = if (horizontal) max(4f, (bar.number("top") * scale).toInt().toFloat()) else margin
    val slot = if (horizontal) max(16f, (bar.number("slot") * scale).toInt().toFloat()) else pitch - 2 * margin
    val side = if (horizontal) max(1f, (slot * (bar.number("side") / bar.number("slot"))).toInt().toFloat()) else slot
    val gap = if (horizontal) max(2f, (bar.number("gap") * scale).toInt().toFloat()) else 2 * margin
    val offset = if (horizontal) slot + gap else 5 * slot + 4 * gap - side
    val w = side + (if (horizontal) 10 else 2) * (slot + gap)
    val h = offset + side
    val edge = if (horizontal) max(4f, (padding * scale / 2).toInt().toFloat()) else inset
    val left = if (horizontal) (width * bar.number("leftMargin")).toInt().toFloat() else inset + margin
    val saved = profile.activeInterfaceLayout()?.optJSONObject("Regions")
        ?.optJSONObject("Hotbar" + profile.hotbarOverride.orEmpty())
    val factor = saved?.num("Scale", 1f)?.coerceIn(.5f, minOf(2f, width / w, 1080 / h).coerceAtLeast(.5f)) ?: 1f
    val x = saved?.let { (it.num("CenterX", .5f) * width - w * factor / 2).coerceIn(0f, max(0f, width - w * factor)) }
        ?: left.coerceIn(edge, max(edge, width - edge - w))
    val y = saved?.let { (it.num("CenterY", .5f) * 1080 - h * factor / 2).coerceIn(0f, max(0f, 1080 - h * factor)) } ?: top
    fun rect(dy: Float, rw: Float, rh: Float): PadArea {
        val start = round(y + dy * factor)
        return PadArea(round(x), start, round(x + rw * factor) - round(x), round(y + (dy + rh) * factor) - start)
    }
    return PreviewHotbar(rect(0f, w, h), rect(0f, side, side), rect(offset, side, side), pitch, inset, saved != null)
}

private fun JSONObject.withSkin(skins: List<JSONObject>): JSONObject {
    val skin = skins.firstOrNull {
        it.kind == kind && when (kind) {
            0 -> it.index("JoystickRole", stickRoles) == index("JoystickRole", stickRoles)
            1 -> it.index("Action", gameActions, 22) == index("Action", gameActions)
            else -> false
        }
    } ?: return this
    return merged(
        "Id" to skin.optString("Id").ifBlank { getString("Id") },
        "TextureName" to skin.optString("TextureName").ifBlank { getString("TextureName") },
        "Name" to skin.opt("Name"), "Appearance" to skin.opt("Appearance"),
        "CustomTexture" to skin.opt("CustomTexture"), "HideModKeybindLabel" to skin.opt("HideModKeybindLabel"),
        "ShowInInventory" to skin.opt("ShowInInventory"), "ModUiLayer" to skin.opt("ModUiLayer"),
    )
}

internal fun visibleControls(
    profile: JSONObject, aspect: Float = 16f / 9, uiScale: Float = 1f, meterCenterY: Float? = null,
): List<JSONObject> {
    val rules = ControlLayoutRules
    val mode = profile.index("ControlLayout", listOf("Simple", "Advanced", "Custom"), 1)
    val preset = profile.activeControls(mode)
    val saved = preset?.optJSONArray("Controls").objects()
    val width = 1080f * aspect
    val resolution = min(width / 1920f, 1f)
    val free = preset?.optBoolean("UseMobileLayoutPositions") == false
    val requested = profile.controlScale(free) * resolution
    val scale = min(requested, width / (4 * rules.clusterHalfWidth))
    val mirrored = preset != null || mode == 1
    val unit = if (mirrored) rules.unit(scale) else scale
    val bar = previewHotbar(profile, width, resolution, uiScale)
    val hudDiameter = rules.buttonDiameter * rules.hudScale * resolution * uiScale
    val controls = mutableListOf<JSONObject>()
    fun add(binding: String, x: Float, y: Float, size: Float, stick: Boolean = false) {
        val id = if (stick) "joystick-" + binding.lowercase() else "button-$binding"
        controls += params(
            "Id" to id, "Kind" to if (stick) 0 else 1,
            (if (stick) "JoystickRole" else "Action") to (if (stick) stickRoles else gameActions).indexOf(binding),
            "X" to x / width, "Y" to y / 1080, "Size" to size, "TextureName" to rules.texture(binding),
        )
    }
    val move = rules.anchor(profile, true, mirrored, width, resolution, scale)
    val aim = rules.anchor(profile, false, mirrored, width, resolution, scale)
    val slots = rules.template(mirrored).getJSONArray("buttons").objects()
    fun shift(anchor: StickAnchor, left: Boolean): Float {
        if (bar.moved || free) return 0f
        var delta = 0f
        for (slot in slots) {
            if (!slot.has("diameter") || slot.optBoolean("left") != left) continue
            val diameter = slot.number("diameter") * unit
            val x = (anchor.x + slot.number("x") * unit - diameter / 2).toInt().toFloat()
            val y = (anchor.y + slot.number("y") * unit - diameter / 2).toInt().toFloat()
            val size = diameter.toInt().toFloat()
            if (bar.bounds.intersects(PadArea(x, y, size, size)))
                delta = max(delta, bar.bounds.bottom + max(2f, ceil(3 * scale)) - y)
        }
        return min(delta, max(0f, (1080 - anchor.y - anchor.clearance).toInt().toFloat()))
    }
    val leftY = move.y + shift(move, true)
    val rightY = aim.y + shift(aim, false)
    add("Move", move.x, leftY, 2 * move.radius / (rules.stickDiameter * scale), true)
    add("Aim", aim.x, rightY, 2 * aim.radius / (rules.stickDiameter * scale), true)
    for (slot in slots) {
        val action = slot.getString("action")
        if (action == "Inventory" || action == "Settings") {
            val box = if (action == "Inventory") bar.inventory else bar.settings
            add(action, box.left + box.width / 2, box.top + box.height / 2, box.width / hudDiameter)
        } else {
            val left = slot.optBoolean("left")
            add(action, (if (left) move.x else aim.x) + slot.number("x") * unit,
                (if (left) leftY else rightY) + slot.number("y") * unit,
                slot.number("diameter") * unit / (rules.buttonDiameter * scale))
        }
    }
    val toolbarUnit = rules.unit(rules.automaticScale * resolution * (uiScale / rules.hudRatio))
    val size = max(1f, round(rules.toolbarSize * toolbarUnit))
    val edge = max(4f, round(rules.toolbarInset * toolbarUnit * profile.num("EdgePadding", 18f) / 18f))
    // Without a live player the preview uses a two-row fancy life meter.
    val centerY = meterCenterY ?: 46f * 1.188f * min(1080f, width * 9 / 16) / 738f * uiScale
    val y = round(max(rules.toolbarInset * toolbarUnit, centerY - size / 2)) + size / 2
    rules.toolbar.forEachIndexed { i, action ->
        if (action == "PerformanceDisplay" || free || profile.optBoolean("ShowTopButtons", true))
            add(action, width - edge - size * (rules.toolbar.size - i) + size / 2, y, size / hudDiameter)
    }
    val keys = if (free) customPreviewControls(saved, controls, profile, aspect, uiScale)
        else controls.map { it.withSkin(saved) }
    return withTouchpadDefaults(keys, profile, aspect, uiScale, bar.pitch, bar.inset,
        if (free) requested else scale, bar.bounds, free && preset.optBoolean("TouchpadLayoutEdited"))
}
