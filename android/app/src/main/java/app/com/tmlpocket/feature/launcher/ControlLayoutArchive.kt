package app.com.tmlpocket.feature.launcher

import android.graphics.BitmapFactory
import android.util.JsonReader
import android.util.JsonToken
import app.com.tmlpocket.feature.installation.platform.GameInstances
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.InputStream
import java.io.OutputStream
import java.util.Base64
import java.util.zip.CRC32
import java.util.zip.ZipEntry
import java.util.zip.ZipFile
import java.util.zip.ZipOutputStream
import org.json.JSONArray
import org.json.JSONObject

/** The live profile embeds PNGs. On disk a ZIP stores each distinct image once. */
internal object ControlLayoutArchive {
    const val MAX_ARCHIVE_BYTES = 4 * 1024 * 1024
    private const val MAX_IMAGE_BYTES = 128 * 1024
    private const val PNG_PREFIX = "data:image/png;base64,"
    private const val FORMAT = "tml-pocket-controls"
    private val assetName = Regex("""assets/[0-9]{1,4}\.png""")

    // White and Glass are legacy aliases read as Transparent by the game.
    private val panelColors = setOf("Black", "Rgb", "Transparent", "White", "Glass")
    private const val MANIFEST_BYTES = 32 * 1024
    data class Metadata(val name: String, val author: String, val layoutVersion: String,
                        val description: String, val skippedControls: Int = 0, val textureSource: String? = null) {
        fun json() = JSONObject().put("name", name).put("author", author)
            .put("layoutVersion", layoutVersion).put("description", description).put("skippedControls", skippedControls)
            .put("textureSource", textureSource)
    }
    data class Pack(val metadata: Metadata, val profile: JSONObject) {
        val textureSource: String get() = metadata.textureSource ?: "drawn"
    }

    fun metadata(json: JSONObject, versionKey: String = "layoutVersion"): Metadata {
        fun field(key: String, max: Int, fallback: String = ""): String {
            if (json.isNull(key)) return fallback
            val text = (json.get(key) as? String ?: error("Invalid layout pack field: $key")).trim()
            require(text.length <= max && text.none { it.isISOControl() && !(key == "description" && it in "\n\r\t") }) {
                "Layout pack field too long or invalid: $key"
            }
            return text
        }
        return Metadata(name(field("name", 80)), field("author", 128), field(versionKey, 64, "1.0"),
            field("description", 4096), json.optInt("skippedControls", 0).coerceIn(0, 256),
            json.optString("textureSource").takeIf { it in GameInstances.CONTROL_TEXTURE_SOURCES })
    }

    fun name(value: String): String = value.trim().also {
        require(it.length in 1..80 && it.none(Char::isISOControl)) { "Enter a layout pack name between 1 and 80 characters." }
    }

    fun filename(name: String): String {
        val safe = name.take(80).map { if (it in "\\/:*?\"<>|" || it.isISOControl()) '_' else it }
            .joinToString("").trim(' ', '.')
        val stem = if (safe.endsWith(".zip", ignoreCase = true)) safe.dropLast(4) else safe
        return stem.ifBlank { "Control Layout" } + ".zip"
    }

    fun write(file: File, pack: Pack) {
        val profile = JSONObject(MobileControlsSettings.boundedJson(MobileControlsSettings.layoutOf(pack.profile)))
        validateProfile(profile)
        val assets = mutableMapOf<String, String>()
        ZipOutputStream(file.outputStream().buffered()).use { zip ->
            fun entry(path: String, bytes: ByteArray) {
                zip.putNextEntry(ZipEntry(path))
                zip.write(bytes)
                zip.closeEntry()
            }
            val manifest = pack.metadata.json().put("format", FORMAT).put("version", 1)
            entry("manifest.json", manifest.toString().toByteArray())
            for ((owner, key) in textureFields(profile)) {
                val uri = owner.getString(key)
                val path = assets.getOrPut(uri) {
                    val path = "assets/${assets.size}.png"
                    entry(path, decodeTexture(uri))
                    path
                }
                owner.put(key, path)
            }
            entry("profile.json", profile.toString().toByteArray())
        }
    }

    fun read(file: File): Pack {
        require(file.length() <= MAX_ARCHIVE_BYTES) { "The layout pack is too large." }
        return ZipFile(file).use { zip ->
            require(zip.size() <= 4 * 256 + 256 + 1024 + 2) { "The layout pack contains too many files." }
            val paths = mutableSetOf<String>()
            var total = 0L
            for (entry in zip.entries()) {
                val limit = when (entry.name) {
                    "manifest.json" -> MANIFEST_BYTES
                    "profile.json" -> MobileControlsSettings.MAX_BYTES
                    else -> {
                        require(assetName.matches(entry.name)) { "Invalid path in the layout pack." }
                        MAX_IMAGE_BYTES
                    }
                }
                require(paths.add(entry.name) && entry.size in 0..limit.toLong()) { "A layout pack file is duplicated or too large." }
                total += entry.size
                require(total <= MAX_ARCHIVE_BYTES) { "The extracted layout pack exceeds the size limit." }
            }
            val metadata = manifest(zip)
            val profile = readJson(bytes(zip, "profile.json", MobileControlsSettings.MAX_BYTES))
            validateProfile(profile)
            val assets = mutableMapOf<String, String>()
            var expandedBytes = profile.toString().toByteArray().size
            for ((owner, key) in textureFields(profile)) {
                val path = owner.getString(key)
                require(assetName.matches(path)) { "Invalid texture path." }
                val uri = assets.getOrPut(path) {
                    val png = bytes(zip, path, MAX_IMAGE_BYTES)
                    validateImage(png)
                    PNG_PREFIX + Base64.getEncoder().encodeToString(png)
                }
                expandedBytes += uri.length - path.length
                require(expandedBytes <= MobileControlsSettings.MAX_BYTES) { "The touch profile exceeds 2 MiB." }
                owner.put(key, uri)
            }
            require(paths.size == assets.size + 2) { "The layout pack contains unused files." }
            MobileControlsSettings.boundedJson(profile)
            Pack(metadata, MobileControlsSettings.layoutOf(profile))
        }
    }

    fun hasLegacyManifest(zip: ZipFile) = !readManifest(zip).has("layoutVersion")

    fun manifest(zip: ZipFile) = metadata(readManifest(zip))

    private fun readManifest(zip: ZipFile): JSONObject {
        val manifest = readJson(bytes(zip, "manifest.json", MANIFEST_BYTES))
        require(manifest.opt("format") == FORMAT && manifest.opt("version") == 1L) { "Unsupported layout pack format or version." }
        return manifest
    }

    fun validateTextures(profile: JSONObject) {
        val checked = mutableSetOf<String>()
        for ((owner, key) in textureFields(profile)) {
            val uri = owner.getString(key)
            if (checked.add(uri)) decodeTexture(uri)
        }
    }

    // Validate fields consumed directly by the launcher UI. Unknown properties
    // stay in the profile for other runtime versions.
    private fun validateProfile(profile: JSONObject) {
        for (key in listOf("ControlLayout", "HotbarOrientation")) {
            if (profile.has(key)) require(profile.get(key) is String || profile.get(key) is Number) { "Invalid layout option: $key" }
        }
        requireIntegerIn(profile, "ActiveCustomPresetIndex", 0L..3L)
        for (key in listOf("Opacity", "ControlScale", "JoystickDeadzone", "UIFontScale", "EdgePadding",
                "LeftStickOffsetX", "LeftStickOffsetY", "RightStickOffsetX", "RightStickOffsetY")) {
            if (profile.has(key)) require(profile.get(key) is Number) { "Invalid layout value: $key" }
        }
    }

    private fun interfaceLayouts(profile: JSONObject): Sequence<JSONObject> = sequence {
        if (!profile.isNull("InterfaceLayout")) yield(profile.getJSONObject("InterfaceLayout"))
        if (profile.isNull("InterfaceLayouts")) return@sequence
        val overrides = profile.getJSONObject("InterfaceLayouts")
        for (key in overrides.keys()) {
            require(key in setOf("Simple", "Advanced", "Custom1", "Custom2", "Custom3", "Custom4")) { "Invalid interface preset: $key" }
            yield(overrides.getJSONObject(key))
        }
    }

    private fun validateControl(control: JSONObject) {
        for (key in listOf("Id", "TextureName", "KeyboardKey", "ModKeybind")) {
            if (!control.isNull(key)) require(control.get(key) is String) { "Invalid control text: $key" }
        }
        fun validateModKeys(keys: JSONArray) {
            require((0 until keys.length()).all { keys.get(it) is String }) { "Mod keybind ID" }
        }
        if (!control.isNull("AdditionalModKeybinds")) validateModKeys(control.getJSONArray("AdditionalModKeybinds"))
        if (!control.isNull("RadialAdditionalModKeybinds")) {
            val slots = control.getJSONArray("RadialAdditionalModKeybinds")
            require(slots.length() <= 12) { "Invalid radial menu sector count." }
            for (i in 0 until slots.length()) if (!slots.isNull(i)) validateModKeys(slots.getJSONArray(i))
        }
        if (control.has("HideModKeybindLabel")) require(control.get("HideModKeybindLabel") is Boolean) { "Hide shortcut text" }
        for (key in listOf("X", "Y", "Size")) {
            if (control.has(key)) require(control.get(key) is Number) { "Invalid control value: $key" }
        }
        if (control.isNull("Launcher")) return
        val data = control.getJSONObject("Launcher").getJSONObject("Data")
        for (key in listOf("type", "name", "keycode", "shape", "mode", "nativeTexture")) {
            if (!data.isNull(key)) require(data.get(key) is String) { "Invalid control field: $key" }
        }
        requireIntegerIn(data, "sectorCount", 4L..12L)
        if (!data.isNull("sectors")) {
            val sectors = data.getJSONArray("sectors")
            require(sectors.length() <= 12) { "Invalid radial menu sector count." }
            for (i in 0 until sectors.length()) {
                val sector = sectors.getJSONObject(i)
                for (key in listOf("keycode", "label")) {
                    if (!sector.isNull(key)) require(sector.get(key) is String) { "Invalid radial menu sector." }
                }
            }
        }
        if (!data.isNull("joystickKeys")) {
            val keys = data.getJSONArray("joystickKeys")
            require(keys.length() <= 4 && (0 until keys.length()).all { keys.get(it) is String }) { "Invalid joystick binding." }
        }
    }

    private fun requireIntegerIn(objectValue: JSONObject, key: String, range: LongRange) {
        if (!objectValue.has(key)) return
        val number = objectValue.get(key)
        require((number is Int || number is Long) && objectValue.getLong(key) in range) { "Value out of range: $key" }
    }

    private fun controls(profile: JSONObject): Sequence<JSONObject> = sequence {
        val layouts = buildList {
            if (!profile.isNull("CustomPresets")) {
                val presets = profile.getJSONArray("CustomPresets")
                require(presets.length() <= 4) { "Too many touch presets." }
                for (slot in 0 until presets.length()) {
                    if (!presets.isNull(slot)) add(presets.getJSONObject(slot))
                }
            }
            for (key in listOf("EditedSimple", "EditedAdvanced"))
                if (!profile.isNull(key)) add(profile.getJSONObject(key))
        }
        for (preset in layouts) {
            if (!preset.isNull("Name")) require(preset.get("Name") is String) { "Invalid preset name." }
            for (key in listOf("KeyboardPanelScale", "MousePanelScale")) {
                if (!preset.isNull(key)) require(preset.get(key) is Number) { "Invalid preset scale: $key" }
            }
            requireIntegerIn(preset, "MousePanelSensitivity", 1L..200L)
            requireIntegerIn(preset, "KeyboardPanelOpacity", 0L..100L)
            requireIntegerIn(preset, "MousePanelOpacity", 0L..100L)
            for (key in listOf("KeyboardPanelRgb", "MousePanelRgb")) {
                if (preset.has(key)) require(preset.get(key) is Boolean) { "Invalid preset panel color: $key" }
            }
            for (key in listOf("KeyboardPanelColor", "MousePanelColor")) {
                if (preset.has(key)) {
                    val color = preset.get(key)
                    require(color is String && color in panelColors) { "Invalid preset panel color: $key" }
                }
            }
            if (preset.isNull("Controls")) continue
            val controls = preset.getJSONArray("Controls")
            require(controls.length() <= 256) { "Each preset supports up to 256 controls." }
            for (index in 0 until controls.length()) yield(controls.getJSONObject(index))
        }
    }

    private fun textureFields(profile: JSONObject): Sequence<Pair<JSONObject, String>> = sequence {
        for (control in controls(profile)) {
            validateControl(control)
            for (field in listOf("CustomTexture", "PressedCustomTexture", "ToggledCustomTexture")) {
                if (control.isNull(field)) continue
                val value = control.get(field) as? String ?: error("Invalid custom texture.")
                if (value.isNotEmpty()) yield(control to field)
            }
        }
        for (layout in interfaceLayouts(profile)) yieldAll(interfaceTextures(layout))
    }

    private fun interfaceTextures(layout: JSONObject): Sequence<Pair<JSONObject, String>> = sequence {
        if (!layout.isNull("Regions")) layout.getJSONObject("Regions")
        if (!layout.isNull("InventoryElements")) {
            val elements = layout.getJSONObject("InventoryElements")
            require(elements.length() <= 1024) { "Too many inventory elements." }
            for (id in elements.keys()) {
                require(validElementId(id)) { "Invalid inventory element ID." }
                val placement = elements.getJSONObject(id)
                for (property in listOf("CenterX", "CenterY", "Scale")) {
                    require((placement.opt(property) as? Number)?.toDouble()?.isFinite() == true) { "Invalid inventory element position." }
                }
            }
        }
        for (field in listOf("InventoryTextures", "InventoryElementTextures")) {
            if (layout.isNull(field)) continue
            val inventory = layout.getJSONObject(field)
            val limit = if (field == "InventoryTextures") 256 else 1024
            require(inventory.length() <= limit) { "Too many inventory textures." }
            for (key in inventory.keys()) {
                require(validElementId(key) && inventory.get(key) is String) { "Invalid inventory texture field." }
                yield(inventory to key)
            }
        }
    }

    private fun validElementId(key: String) = key.length in 1..64 && key.all {
        it in 'A'..'Z' || it in 'a'..'z' || it in '0'..'9' || it == '_'
    }

    private fun decodeTexture(uri: String): ByteArray {
        require(uri.startsWith(PNG_PREFIX) && uri.length <= PNG_PREFIX.length + 4 * ((MAX_IMAGE_BYTES + 2) / 3)) { "The custom PNG texture is invalid or too large." }
        return Base64.getDecoder().decode(uri.substring(PNG_PREFIX.length)).also(::validateImage)
    }

    private fun validateImage(bytes: ByteArray) {
        require(bytes.size in 24..MAX_IMAGE_BYTES) { "Invalid PNG texture dimensions." }
        val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
        require(bounds.outMimeType == "image/png" && bounds.outWidth in 1..256 && bounds.outHeight in 1..256) {
            "Choose a PNG no larger than 256 × 256 pixels."
        }
        requireNotNull(BitmapFactory.decodeByteArray(bytes, 0, bytes.size)) { "The PNG texture is damaged." }.recycle()
    }

    internal fun bytes(zip: ZipFile, path: String, limit: Int): ByteArray {
        val entry = zip.getEntry(path) ?: error("Missing layout pack file: $path")
        require(entry.size in 0..limit.toLong()) { "A layout pack file is too large." }
        val output = ByteArrayOutputStream()
        zip.getInputStream(entry).use { copyBounded(it, output, limit) }
        val bytes = output.toByteArray()
        require(bytes.size.toLong() == entry.size && CRC32().apply { update(bytes) }.value == entry.crc) { "A layout pack file is damaged." }
        return bytes
    }

    fun copyBounded(input: InputStream, output: OutputStream, limit: Int) {
        val buffer = ByteArray(8192)
        var remaining = limit
        while (true) {
            val count = input.read(buffer)
            if (count < 0) return
            remaining -= count
            require(remaining >= 0) { "A layout pack file is too large." }
            output.write(buffer, 0, count)
        }
    }

    internal fun readJson(bytes: ByteArray): JSONObject = JsonReader(bytes.toString(Charsets.UTF_8).removePrefix("\uFEFF").reader()).use { reader ->
        fun value(depth: Int): Any {
            require(depth <= 40) { "The layout pack JSON is nested too deeply." }
            return when (reader.peek()) {
                JsonToken.BEGIN_OBJECT -> JSONObject().apply {
                    reader.beginObject()
                    while (reader.hasNext()) {
                        val key = reader.nextName()
                        require(!has(key)) { "The layout pack JSON has duplicate fields." }
                        put(key, value(depth + 1))
                    }
                    reader.endObject()
                }
                JsonToken.BEGIN_ARRAY -> JSONArray().apply {
                    reader.beginArray()
                    while (reader.hasNext()) put(value(depth + 1))
                    reader.endArray()
                }
                JsonToken.STRING -> reader.nextString()
                JsonToken.NUMBER -> reader.nextString().let { it.toLongOrNull() ?: it.toDouble() }
                JsonToken.BOOLEAN -> reader.nextBoolean()
                JsonToken.NULL -> { reader.nextNull(); JSONObject.NULL }
                else -> error("Invalid layout pack JSON.")
            }
        }
        val result = value(0) as? JSONObject ?: error("The layout pack JSON is missing an object.")
        require(reader.peek() == JsonToken.END_DOCUMENT) { "Invalid layout pack JSON." }
        result
    }
}
