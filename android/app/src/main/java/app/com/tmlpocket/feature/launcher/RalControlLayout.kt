package app.com.tmlpocket.feature.launcher

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.InputStream
import java.util.Base64
import java.util.zip.ZipFile
import org.json.JSONArray
import org.json.JSONObject

/** RAL archives may put the manifest, layout and assets inside a common directory. */
internal object RalControlLayout {
    const val MAX_BYTES = 64 * 1024 * 1024

    fun read(file: File): ControlLayoutArchive.Pack = ZipFile(file).use { zip ->
        require(file.length() <= MAX_BYTES && zip.size() <= 1026) { "The layout pack contains an oversized file or too many files." }
        val entries = mutableMapOf<String, String>()
        var total = 0L
        for (entry in zip.entries()) {
            val path = entry.name.replace('\\', '/').removeSuffix("/")
            require(path.isNotEmpty() && path.split('/').none { it.isEmpty() || it == "." || it == ".." } &&
                path.none { it == ':' || it.isISOControl() }) { "Invalid path in the layout pack." }
            require(entry.size in 0..16L * 1024 * 1024) { "A layout pack file is too large." }
            total += entry.size
            require(total <= MAX_BYTES && entries.put(path, entry.name) == null) { "A layout pack file is duplicated or too large." }
        }
        val manifestPath = entries.keys.singleOrNull { it.substringAfterLast('/') == "manifest.json" }
            ?: error("The layout pack must contain exactly one manifest.json.")
        val prefix = manifestPath.removeSuffix("manifest.json")
        fun json(path: String, limit: Int): JSONObject {
            val entry = entries[prefix + path] ?: error("Missing layout pack file: $path")
            return ControlLayoutArchive.readJson(ControlLayoutArchive.bytes(zip, entry, limit))
        }
        val manifest = json("manifest.json", 1024 * 1024)
        require(!manifest.has("format")) { "Unsupported layout pack format." }
        val metadata = ControlLayoutArchive.metadata(manifest, "version")
        val layout = json("layout.json", 2_000_000)
        convert(layout, metadata) { path ->
            entries[prefix + "assets/" + path]?.let { pngTexture(zip, it) }
        }
    }

    fun readLayout(input: InputStream, filename: String): ControlLayoutArchive.Pack {
        val bytes = ByteArrayOutputStream().also { ControlLayoutArchive.copyBounded(input, it, 2_000_000) }
        val layout = ControlLayoutArchive.readJson(bytes.toByteArray())
        val name = layout.optString("name").ifBlank { filename.substringBeforeLast('.') }
        val metadata = ControlLayoutArchive.metadata(JSONObject().put("name", name))
        return convert(layout, metadata) { null }
    }

    private fun convert(
        layout: JSONObject,
        metadata: ControlLayoutArchive.Metadata,
        loadTexture: (String) -> String?,
    ): ControlLayoutArchive.Pack {
        require(layout.optInt("version", 1) in 1..3) { "Unsupported layout pack version." }
        val raw = layout.getJSONArray("controls")
        require(raw.length() in 1..256) { "Layout packs must contain between 1 and 256 controls." }
        val controls = JSONArray()
        val textures = mutableMapOf<String, String?>()
        var embeddedLength = 0
        for (i in 0 until raw.length()) {
            val data = raw.getJSONObject(i)
            val kind = when (data.getString("type")) {
                "button" -> "Button"
                "joystick" -> "Joystick"
                "radialmenu" -> "RadialMenu"
                "touchpad" -> "Touchpad"
                "dpad" -> "DPad"
                "mousewheel" -> "Mousewheel"
                "text" -> "Text"
                else -> continue
            }
            val mode = data.optString("mode", "KEYBOARD")
            if (mode != "KEYBOARD" && !(kind == "Joystick" && mode == "MOUSE")) continue
            val texture = data.remove("texture") as? JSONObject
            data.remove("isRightStick")
            // No virtual gamepad output exists; skip Xbox-bound controls.
            val bindings = listOf("keycode", "upKeycode", "downKeycode", "leftKeycode", "rightKeycode")
                .map { data.optString(it) } +
                (data.optJSONArray("joystickKeys")?.let { keys -> List(keys.length()) { keys.optString(it) } } ?: emptyList()) +
                (data.optJSONArray("sectors")?.let { sectors ->
                    List(sectors.length()) { sectors.optJSONObject(it)?.optString("keycode").orEmpty() }
                } ?: emptyList())
            if (bindings.any { it.startsWith("XBOX_") }) continue
            restoreLegacyOpacity(data)
            data.optJSONArray("sectors")?.let { sectors ->
                for (s in 0 until sectors.length()) sectors.getJSONObject(s).remove("iconPath")
            }
            val width = data.optDouble("width", .16)
            val height = data.optDouble("height", .16)
            // Some published packs keep zero-size placeholder controls.
            if (width !in .005..3.0 || height !in .005..3.0) continue
            val x = data.optDouble("x", 0.0).coerceIn(0.0, 1.0)
            val y = data.optDouble("y", 0.0).coerceIn(0.0, 1.0)
            data.put("x", x).put("y", y)
            val control = JSONObject().put("Id", "ral-$i").put("Kind", kind)
                .put("X", x).put("Y", y).put("Size", 1).put("Action", "LauncherControl")
                .put("JoystickRole", "Unbound").put("Multitouch", data.optBoolean("multitouch", true))
                .put("Launcher", JSONObject().put("Data", data))
            // RAL texture slots: button normal/pressed/toggled, joystick
            // background (+pressed), background for touchpad/mousewheel/text,
            // radial center. Other slots have no runtime surface here.
            fun slot(field: String, vararg names: String) {
                val config = names.firstNotNullOfOrNull {
                    texture?.optJSONObject(it)?.takeIf { slot -> slot.optBoolean("enabled") }
                } ?: return
                val texturePath = config.optString("path").removePrefix("assets/")
                if (!texturePath.endsWith(".png", ignoreCase = true)) return
                val uri = textures.getOrPut(texturePath) { loadTexture(texturePath) } ?: return
                embeddedLength += uri.length
                require(embeddedLength <= MobileControlsSettings.MAX_BYTES) { "The touch profile exceeds 2 MiB." }
                control.put(field, uri)
            }
            slot("CustomTexture", "normal", "background", "centerBackground")
            slot("PressedCustomTexture", "pressed", "backgroundPressed")
            slot("ToggledCustomTexture", "toggled")
            controls.put(control)
        }
        require(controls.length() > 0) { "No usable keyboard or mouse controls in this layout pack." }
        val preset = JSONObject().put("Name", metadata.name).put("Controls", controls)
        val profile = JSONObject().put("ControlLayout", "Custom").put("ActiveCustomPresetIndex", 0)
            .put("CustomPresets", JSONArray().put(preset))
        return ControlLayoutArchive.Pack(metadata.copy(skippedControls = raw.length() - controls.length()), profile)
    }

    private fun restoreLegacyOpacity(data: JSONObject) {
        // Older RAL layouts encoded all three opacities in the ARGB colors.
        if (listOf("opacity", "borderOpacity", "textOpacity").any {
                data.has(it) && data.optDouble(it, 0.0) >= 0.02
            }) return
        fun restore(field: String, color: String, fallback: Double) {
            val alpha = (data.optLong(color).toInt() ushr 24) / 255.0
            data.put(field, if (alpha > 0.02) alpha else fallback)
        }
        restore("opacity", "bgColor", 0.35)
        restore("borderOpacity", "strokeColor", 0.5)
        restore("textOpacity", "textColor", 0.9)
    }

    private fun pngTexture(zip: ZipFile, path: String): String? {
        val bytes = ControlLayoutArchive.bytes(zip, path, 16 * 1024 * 1024)
        val options = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        BitmapFactory.decodeByteArray(bytes, 0, bytes.size, options)
        if (options.outMimeType != "image/png" || options.outWidth <= 0 || options.outHeight <= 0) return null
        val largest = maxOf(options.outWidth, options.outHeight)
        if (largest <= 256 && bytes.size <= 128 * 1024)
            return "data:image/png;base64," + Base64.getEncoder().encodeToString(bytes)
        options.inJustDecodeBounds = false
        options.inSampleSize = Integer.highestOneBit((largest / 128).coerceAtLeast(1))
        val bitmap = BitmapFactory.decodeByteArray(bytes, 0, bytes.size, options) ?: return null
        try {
            val scale = minOf(1.0, 128.0 / maxOf(bitmap.width, bitmap.height))
            val icon = Bitmap.createScaledBitmap(bitmap, maxOf(1, (bitmap.width * scale).toInt()),
                maxOf(1, (bitmap.height * scale).toInt()), true)
            try {
                val output = ByteArrayOutputStream()
                if (!icon.compress(Bitmap.CompressFormat.PNG, 100, output)) return null
                return "data:image/png;base64," + Base64.getEncoder().encodeToString(output.toByteArray())
            } finally { if (icon !== bitmap) icon.recycle() }
        } finally { bitmap.recycle() }
    }
}
