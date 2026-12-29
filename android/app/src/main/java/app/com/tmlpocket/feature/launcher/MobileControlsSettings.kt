package app.com.tmlpocket.feature.launcher

import app.com.tmlpocket.feature.installation.platform.GameInstances
import app.com.tmlpocket.feature.mods.ModRepository
import java.io.File
import org.json.JSONArray
import org.json.JSONObject

// HotbarOrientation is part of the pack. HotbarStyle belongs to the running instance.
internal val JSONObject.hotbarOverride: String?
    get() = when (optString("HotbarStyle")) {
        "1", "Vertical" -> "Vertical"
        "2", "Horizontal" -> "Horizontal"
        else -> null
    }

internal val JSONObject.horizontalHotbar: Boolean
    get() = hotbarOverride?.let { it == "Horizontal" } ?: (optString("HotbarOrientation") in listOf("Horizontal", "1"))

// Select before reducing a preview to one custom preset. The runtime accepts both enum names and numbers.
internal fun JSONObject.activeInterfaceLayout(): JSONObject? {
    val key = when (optString("ControlLayout").lowercase()) {
        "0", "simple" -> "Simple"
        "2", "custom" -> "Custom${optInt("ActiveCustomPresetIndex", 0).coerceIn(0, 3) + 1}"
        else -> "Advanced"
    }
    return optJSONObject("InterfaceLayouts")?.optJSONObject(key) ?: optJSONObject("InterfaceLayout")
}

internal class MobileControlsSettings(val userData: File) {
    private val target = File(userData, "MobileControls.json")
    private val legacy = File(userData, "ModConfigs/MobileJoystick_MobileJoystickConfig.json")
    fun read(): JSONObject = withoutRemovedControls(snapshot())

    fun snapshot(): JSONObject {
        val file = if (target.isFile) target else legacy
        if (!file.isFile) return JSONObject()
        require(file.length() <= MAX_BYTES) { "The touch configuration file is too large" }
        return JSONObject(file.readText().removePrefix("\uFEFF")).apply {
            remove("SingleTapLeftClick")
            remove("EnableTouchInput")
            remove("EnableMouseFallback")
            remove("ShowMouseCursor")
        }
    }

    fun save(value: JSONObject): JSONObject {
        val current = read()
        val category = value.getString("category")
        val changes = value.getJSONObject("settings")
        val allowed = when (category) {
            "controls" -> CONTROL_FIELDS
            "interface" -> INTERFACE_FIELDS
            "layout" -> CONTROL_FIELDS + INTERFACE_FIELDS
            else -> error("Unknown touch settings category")
        }
        require(changes.keys().asSequence().all { it in allowed }) { "Invalid touch settings fields" }
        changes.keys().forEach { key -> current.put(key, changes.get(key)) }
        withoutRemovedControls(current)
        ControlLayoutArchive.validateTextures(current)
        ModRepository.write(target, boundedJson(current))
        return current
    }

    fun backupRetiredLayout(settings: JSONObject) {
        val backup = File(userData, "MobileControls.retired.json")
        val json = boundedJson(settings)
        if (!backup.exists()) ModRepository.write(backup, json)
        else if (backup.length() > MAX_BYTES || backup.readText() != json) {
            val extra = File(userData, "MobileControls.retired-${java.util.UUID.randomUUID()}.json")
            ModRepository.write(extra, json)
        }
    }

    fun applyPack(profile: JSONObject, id: String, textureSource: String? = null, automatic: Boolean = false) {
        val settings = snapshot()
        for (key in LAYOUT_FIELDS) {
            if (profile.has(key)) settings.put(key, profile.get(key)) else settings.remove(key)
        }
        // The managed config preserves extension data when the in-game editor saves.
        settings.put(ACTIVE_PACK, id)
        settings.put(AUTOMATIC_LAYOUT, automatic)
        val json = boundedJson(settings)
        // Updates without an explicit theme keep the user's current in-game override.
        if (textureSource == null) return ModRepository.write(target, json)
        require(textureSource in GameInstances.CONTROL_TEXTURE_SOURCES)
        val file = GameInstances.controlTextureSourceFile(userData)
        val previous = file.takeIf { it.isFile && it.length() <= 64 }?.readText()
        if (previous == textureSource) return ModRepository.write(target, json)
        ModRepository.write(file, textureSource)
        try {
            ModRepository.write(target, json)
        } catch (failure: Exception) {
            runCatching {
                if (previous == null) java.nio.file.Files.deleteIfExists(file.toPath())
                else ModRepository.write(file, previous)
            }.exceptionOrNull()?.let(failure::addSuppressed)
            throw failure
        }
    }

    private fun withoutRemovedControls(profile: JSONObject): JSONObject {
        val presets = buildList {
            val custom = profile.optJSONArray("CustomPresets")
            for (index in 0 until (custom?.length() ?: 0)) custom?.optJSONObject(index)?.let { add(it) }
            profile.optJSONObject("EditedSimple")?.let { add(it) }
            profile.optJSONObject("EditedAdvanced")?.let { add(it) }
        }
        for (preset in presets) {
            val controls = preset.optJSONArray("Controls") ?: continue
            val supported = JSONArray()
            var legacyDeviceShortcuts = 0
            for (position in 0 until controls.length()) {
                val control = controls.optJSONObject(position) ?: continue
                val kind = control.optString("Kind", "0").lowercase()
                if (kind !in SUPPORTED_KINDS) continue
                val launcher = control.optJSONObject("Launcher")
                val action = control.optString("Action")
                if (action in RETIRED_ACTIONS) control.put("Action", 22)
                control.optJSONArray("RadialActions")?.let { actions ->
                    for (slot in 0 until actions.length()) {
                        if (actions.optString(slot) in RETIRED_ACTIONS) actions.put(slot, 22)
                    }
                }
                if (launcher == null && kind in setOf("1", "button") &&
                    when (control.optString("Id")) {
                        "button-KeyboardPanel" -> action == "KeyboardPanel" || action == "46"
                        "button-MousePanel" -> action == "MousePanel" || action == "47"
                        "button-EditCurrentPage" -> action == "EditCurrentPage" || action == "48"
                        else -> false
                    }
                ) {
                    legacyDeviceShortcuts++
                    continue
                }
                val data = launcher?.optJSONObject("Data")
                if (launcher != null && (data == null || data.optString("type") !in SUPPORTED_TYPES)) continue
                launcher?.remove("Assets")
                data?.remove("texture")
                if (data != null) {
                    clearRemovedBinding(data)
                    data.optJSONArray("sectors")?.let { sectors ->
                        for (index in 0 until sectors.length()) {
                            val sector = sectors.optJSONObject(index) ?: continue
                            sector.remove("iconPath")
                            clearRemovedBinding(sector)
                        }
                    }
                    data.optJSONArray("joystickKeys")?.let { keys ->
                        for (index in 0 until keys.length()) {
                            if (keys.optString(index) in REMOVED_BINDINGS) keys.put(index, "UNKNOWN")
                        }
                    }
                }
                supported.put(control)
            }
            // The gameplay loader repairs a retired-only preset in its original slot.
            // Keep the original entries until then so an intentionally empty preset stays distinct.
            if (supported.length() > 0 || controls.length() == 0)
                preset.put("Controls", supported)
        }
        return profile
    }

    private fun clearRemovedBinding(data: JSONObject) {
        for (field in listOf("keycode", "upKeycode", "downKeycode", "leftKeycode", "rightKeycode"))
            if (data.optString(field) in REMOVED_BINDINGS) data.put(field, "UNKNOWN")
    }

    companion object {
        const val MAX_BYTES = 2 * 1024 * 1024
        fun boundedJson(profile: JSONObject): String = profile.toString().also {
            require(it.toByteArray(Charsets.UTF_8).size <= MAX_BYTES) { "The touch profile exceeds 2 MiB." }
        }
        private val SUPPORTED_TYPES = setOf(
            "joystick", "button", "radialmenu", "touchpad", "dpad", "mousewheel", "text",
        )
        private val SUPPORTED_KINDS = SUPPORTED_TYPES + setOf("0", "1", "2", "3", "4", "5", "6")
        private val RETIRED_ACTIONS = setOf("36", "TogglePointerMode")
        private val REMOVED_BINDINGS = setOf("ACTION_TogglePointerMode")
        private val CONTROL_FIELDS = setOf(
            "ControlLayout", "ActiveCustomPresetIndex", "CustomPresets", "EditedSimple", "EditedAdvanced", "ControlScale",
            "LeftStickOffsetX", "LeftStickOffsetY", "RightStickOffsetX", "RightStickOffsetY",
            "Opacity", "JoystickDeadzone", "JoystickUpJumps", "MoveStickAim", "EnablePinchZoom", "ShowTopButtons",
            "HideGameControls",
            "AutoHideControlsForKeyboardMouse", "ShowModHotkeyWheel",
        )
        private val INTERFACE_FIELDS = setOf("UIFontScale", "HotbarOrientation", "InterfaceLayout", "InterfaceLayouts", "EdgePadding")
        const val AUTOMATIC_LAYOUT = "LauncherAutomaticLayout"
        const val ACTIVE_PACK = "LauncherActiveLayoutPack"
        private val LAYOUT_FIELDS = INTERFACE_FIELDS + setOf(
            "ControlLayout", "ActiveCustomPresetIndex", "CustomPresets", "EditedSimple", "EditedAdvanced", "ControlScale", "Opacity",
            "ShowTopButtons", "LeftStickOffsetX", "LeftStickOffsetY", "RightStickOffsetX", "RightStickOffsetY",
        )
        fun layoutOf(settings: JSONObject) = JSONObject().also { layout ->
            for (key in LAYOUT_FIELDS) if (settings.has(key)) layout.put(key, settings.get(key))
        }
    }
}
