using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Terraria;

namespace MobileJoystick;

internal sealed class LauncherControlPack
{
	internal MobileCustomPreset Preset { get; private set; }
	internal readonly List<string> Warnings = new();
	internal static bool IsAndroidHost => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TML_ANDROID_GAME_ROOT"));
	internal static string ImportRoot => Path.Combine(Main.SavePath, "ModConfigs", "MobileJoystick", "ControlPacks");
	private static bool IsArchive(string path) => Path.GetExtension(path).ToLowerInvariant() is ".zip" or ".ralpack";
	internal static string[] Sources()
	{
		Directory.CreateDirectory(ImportRoot);
		return Directory.GetFiles(ImportRoot).Where(path => (IsArchive(path) || Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase)) && !Path.GetFileName(path).Equals("manifest.json", StringComparison.OrdinalIgnoreCase))
			.Concat(Directory.GetDirectories(ImportRoot).Where(path => File.Exists(Path.Combine(path, "layout.json"))))
			.OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase).ToArray();
	}
	internal static void OpenDirectory()
	{
		Directory.CreateDirectory(ImportRoot);
		Utils.OpenFolder(ImportRoot);
	}
	internal static LauncherControlPack Read(string path)
	{
		if (File.Exists(path) && IsArchive(path)) {
			using var archive = new LauncherControlPackArchive(File.OpenRead(path));
			return Parse(archive.ReadFile("layout.json", 2_000_000), archive.ReadFile("manifest.json", 1_000_000),
				name => archive.ReadFile(name, MaxTextureBytes));
		}
		string folder = Directory.Exists(path) ? path : Path.GetDirectoryName(Path.GetFullPath(path));
		string layout = Directory.Exists(path) ? Path.Combine(path, "layout.json") : path;
		string manifest = Path.Combine(folder, "manifest.json");
		byte[] ReadAsset(string relative)
		{
			string full = Path.GetFullPath(Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar)));
			if (!full.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal)
				|| new FileInfo(full).Length > MaxTextureBytes)
				throw new InvalidDataException(MobileControlsText.Get("PackInvalidPath"));
			return ReadBounded(full, MaxTextureBytes);
		}
		return Parse(ReadBounded(layout, 2_000_000), File.Exists(manifest) ? ReadBounded(manifest, 1_000_000) : null, ReadAsset);
	}

	internal static JObject Json(byte[] bytes)
	{
		using var reader = new JsonTextReader(new StringReader(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'))) { MaxDepth = 40, DateParseHandling = DateParseHandling.None };
		JObject result = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
		if (reader.Read()) throw new InvalidDataException(MobileControlsText.Get("PackTrailingJson"));
		return result;
	}
	private const int MaxTextureBytes = 128 * 1024;
	private const int MaxEmbeddedTextureChars = 1024 * 1024;

	private static string ReadTexture(JToken reference, Func<string, byte[]> readAsset)
	{
		if (readAsset == null || reference?.Type != JTokenType.String) return null;
		string name = reference.Value<string>().Replace('\\', '/');
		if (!name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || name.Contains(':') || name.Contains('\0')
			|| name.Split('/').Any(part => part is "" or "." or "..")) return null;
		byte[] png;
		try { png = readAsset(name); }
		catch (Exception error) when (error is InvalidDataException or IOException) { return null; }
		if (png.Length is < 33 or > MaxTextureBytes) return null;
		uint HeaderAt(int offset) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset, 4));
		if (HeaderAt(0) != 0x89504e47 || HeaderAt(4) != 0x0d0a1a0a || HeaderAt(8) != 13
			|| HeaderAt(12) != 0x49484452 || HeaderAt(16) is < 1 or > 256 || HeaderAt(20) is < 1 or > 256) return null;
		return "data:image/png;base64," + Convert.ToBase64String(png);
	}

	internal static LauncherControlPack Parse(byte[] layoutBytes, byte[] manifestBytes, Func<string, byte[]> readAsset = null)
	{
		if (layoutBytes.Length > 2_000_000 || manifestBytes?.Length > 1_000_000) throw new InvalidDataException(MobileControlsText.Get("PackJsonSize"));
		JObject layout = Json(layoutBytes);
		int version = layout.Value<int?>("version") ?? 1;
		if (version < 1 || version > 3) throw new InvalidDataException(MobileControlsText.Get("PackUnsupportedVersion", version));
		JObject manifest = manifestBytes == null ? null : Json(manifestBytes);
		if (layout["controls"] is not JArray controls || controls.Count == 0 || controls.Count > 256) throw new InvalidDataException(MobileControlsText.Get("PackControlCount"));
		var pack = new LauncherControlPack { Preset = new MobileCustomPreset { Name = manifest?.Value<string>("name") ?? layout.Value<string>("name") ?? "RotatingartLauncher" } };
		int embeddedTextureChars = 0;
		var textures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (JToken token in controls) {
			if (token is not JObject raw) throw new InvalidDataException(MobileControlsText.Get("PackInvalidControl"));
			var data = (JObject)raw.DeepClone();
			// No virtual gamepad output exists; skip those controls like the
			// launcher importer instead of rejecting the whole pack.
			if (!MobileLauncherControl.SupportsMode(data)
				|| LauncherControlBindings.ControlKeys(data).Any(LauncherControlBindings.RemovedBinding)) {
				pack.Warnings.Add((data.Value<string>("name") ?? data.Value<string>("type")) + ": GAMEPAD");
				continue;
			}
			string customTexture = data["CustomTexture"]?.Type == JTokenType.String ? data.Value<string>("CustomTexture") : null;
			data.Remove("CustomTexture");
			MobileLauncherControl.Validate(data);
			float x = data.Value<float?>("x") ?? 0, y = data.Value<float?>("y") ?? 0;
			if (!float.IsFinite(x) || !float.IsFinite(y) || x < 0 || x > 1 || y < 0 || y > 1) throw new InvalidDataException(MobileControlsText.Get("PackInvalidPosition"));
			var control = new MobileCustomControl {
				Id = "ral-" + Guid.NewGuid().ToString("N"), Kind = MobileLauncherControl.Kind(data.Value<string>("type")),
				X = x, Y = y, Size = 1, Action = MobileControlAction.LauncherControl,
				ShowInInventory = data["showInInventory"]?.Type == JTokenType.Boolean ? data.Value<bool?>("showInInventory") : null,
				JoystickRole = MobileJoystickRole.Unbound, Multitouch = data.Value<bool?>("multitouch") ?? true,
				CustomTexture = customTexture, Launcher = new MobileLauncherControl { Data = data }
			};
			// Validation removes the source reference; only retain artwork resolved inside the pack.
			// RAL texture slots: button normal/pressed/toggled, joystick background
			// (+pressed), background for touchpad/mousewheel/text, radial center.
			string ResolveTexture(JToken reference)
			{
				if (readAsset == null || reference?.Type != JTokenType.String
					|| embeddedTextureChars >= MaxEmbeddedTextureChars) return null;
				string name = reference.Value<string>();
				if (!textures.TryGetValue(name, out string texture)) {
					string path = name.Replace('\\', '/');
					if (!path.StartsWith("assets/", StringComparison.OrdinalIgnoreCase)) path = "assets/" + path;
					textures[name] = texture = ReadTexture(path, readAsset);
				}
				if (texture == null || texture.Length > MaxEmbeddedTextureChars - embeddedTextureChars) return null;
				embeddedTextureChars += texture.Length;
				return texture;
			}
			if (raw["texture"] is JToken reference && reference.Type == JTokenType.String)
				control.CustomTexture = ResolveTexture(reference) ?? control.CustomTexture;
			else if (raw["texture"] is JObject slots) {
				JToken Slot(params string[] names)
				{
					foreach (string slot in names)
						if (slots[slot] is JObject config && config.Value<bool?>("enabled") == true)
							return config["path"];
					return null;
				}
				control.CustomTexture = ResolveTexture(Slot("normal", "background", "centerBackground")) ?? control.CustomTexture;
				control.PressedCustomTexture = ResolveTexture(Slot("pressed", "backgroundPressed"));
				control.ToggledCustomTexture = ResolveTexture(Slot("toggled"));
			}
			foreach (string key in LauncherControlBindings.ControlKeys(data).Distinct())
				if (!LauncherControlBindings.Supported(key)) pack.Warnings.Add(control.Launcher.String("name") + ": " + key);
			pack.Preset.Controls.Add(control);
		}
		MobileCustomControls.Validate(pack.Preset);
		if (pack.Preset.Controls.Count == 0) throw new InvalidDataException(MobileControlsText.Get("PackNoSupportedControls"));
		return pack;
	}
	private static byte[] ReadBounded(string path, int maximum)
	{
		using var stream = File.OpenRead(path);
		if (stream.Length > maximum) throw new InvalidDataException(MobileControlsText.Get("PackOversizedFile", Path.GetFileName(path)));
		byte[] bytes = new byte[(int)stream.Length]; stream.ReadExactly(bytes); return bytes;
	}
	internal void Install(int slot)
	{
		MobileJoystickConfig config = MobileJoystickConfig.Instance;
		if (slot < 0 || slot >= MobileCustomControls.PresetCount) throw new ArgumentOutOfRangeException(nameof(slot));
		MobileCustomControls.EnsureInitialized(config);
		var previous = config.CustomPresets[slot];
		var mode = config.ControlLayout; int selected = config.ActiveCustomPresetIndex;
		try {
			config.CustomPresets[slot] = MobileCustomControls.Clone(Preset);
			config.ActiveCustomPresetIndex = slot;
			config.ControlLayout = MobileControlLayoutMode.Custom;
			config.SaveFromMobileMenu();
			MobileJoystickInput.Reset();
		}
		catch { config.CustomPresets[slot] = previous; config.ActiveCustomPresetIndex = selected; config.ControlLayout = mode; throw; }
	}
}
