using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;

namespace MobileJoystick;

public enum MobileCustomControlKind
{
	Joystick,
	Button,
	RadialMenu,
	// Preserve serialized kind values, including retired controls.
	DPad,
	Touchpad,
	Mousewheel,
	Text
}

public enum MobileJoystickRole
{
	Move,
	Aim,
	Grapple,
	Unbound
}

public sealed class MobileCustomControl
{
	public string Name { get; set; }
	[Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
	public MobileLauncherControl Appearance { get; set; }
	public MobileLauncherControl Launcher { get; set; }
	public string Id { get; set; } = string.Empty;
	public MobileCustomControlKind Kind { get; set; }
	public MobileJoystickRole JoystickRole { get; set; }
	public MobileControlAction Action { get; set; } = MobileControlAction.Unbound;
	public string ModKeybind { get; set; } = string.Empty;
	public string ModIconItem { get; set; } = string.Empty;
	public List<string> RadialModKeybinds { get; set; } = new();
	[Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
	public List<string> AdditionalModKeybinds { get; set; }
	[Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
	public List<List<string>> RadialAdditionalModKeybinds { get; set; }
	[Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
	public bool HideModKeybindLabel { get; set; }

	internal List<string> AdditionalKeys(int slot) => slot < 0 ? AdditionalModKeybinds : RadialAdditionalModKeybinds?.ElementAtOrDefault(slot);

	internal void SetAdditionalKeys(int slot, List<string> keys)
	{
		if (slot < 0) AdditionalModKeybinds = keys.Count > 0 ? keys : null;
		else {
			if (keys.Count == 0 && AdditionalKeys(slot) == null) return;
			RadialAdditionalModKeybinds ??= new();
			while (RadialAdditionalModKeybinds.Count <= slot) RadialAdditionalModKeybinds.Add(null);
			RadialAdditionalModKeybinds[slot] = keys;
		}
	}
	public string KeyboardKey { get; set; } = string.Empty;
	public List<string> RadialKeyboardKeys { get; set; } = new();
	public string TextureName { get; set; } = string.Empty;
	[Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
	public string CustomTexture { get; set; }
	[Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
	public string PressedCustomTexture { get; set; }
	[Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
	public string ToggledCustomTexture { get; set; }
	public float X { get; set; }
	public float Y { get; set; }
	public float Size { get; set; } = 1f;
	public bool Multitouch { get; set; } = true;
	// Missing values keep the original visibility of the preset's control slot.
	[Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
	public bool? ShowInInventory { get; set; }
	[Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
	public ModUiLayerPreference ModUiLayer { get; set; }
	public List<MobileControlAction> RadialActions { get; set; } = new();
}

internal enum InputPanelColor { Black, Rgb, Transparent }

public sealed class MobileCustomPreset
{
	public bool UseMobileLayoutPositions { get; set; }
	[Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
	public bool TouchpadLayoutEdited { get; set; }
	public float? KeyboardPanelScale { get; set; } = 1f;
	public float? MousePanelScale { get; set; } = 1f;
	[System.ComponentModel.DefaultValue(100)]
	public int MousePanelSensitivity { get; set; } = 100;
	[System.ComponentModel.DefaultValue(100)]
	public int KeyboardPanelOpacity { get; set; } = 100;
	[System.ComponentModel.DefaultValue(100)]
	public int MousePanelOpacity { get; set; } = 100;
	public bool KeyboardPanelRgb { get; set; }
	public bool MousePanelRgb { get; set; }
	[Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
	public string KeyboardPanelColor { get; set; }
	[Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
	public string MousePanelColor { get; set; }
	public string Name { get; set; } = string.Empty;
	public List<MobileCustomControl> Controls { get; set; } = new();

	internal InputPanelColor GetPanelColor(bool keyboard)
	{
		// An explicit theme takes precedence. Older profiles store only the RGB flag.
		return (keyboard ? KeyboardPanelColor : MousePanelColor) switch {
			nameof(InputPanelColor.Black) => InputPanelColor.Black,
			nameof(InputPanelColor.Rgb) => InputPanelColor.Rgb,
			nameof(InputPanelColor.Transparent) or "White" or "Glass" => InputPanelColor.Transparent,
			_ => (keyboard ? KeyboardPanelRgb : MousePanelRgb) ? InputPanelColor.Rgb : InputPanelColor.Black
		};
	}

	internal void SetPanelColor(bool keyboard, InputPanelColor color)
	{
		// Black and RGB retain their original representation on disk.
		string theme = color == InputPanelColor.Transparent ? nameof(InputPanelColor.Transparent) : null;
		if (keyboard) {
			KeyboardPanelRgb = color == InputPanelColor.Rgb;
			KeyboardPanelColor = theme;
		} else {
			MousePanelRgb = color == InputPanelColor.Rgb;
			MousePanelColor = theme;
		}
	}
}

internal static class MobileCustomControls
{
	public const int PresetCount = 4;
	public const float MinimumSize = 0.35f;
	public const float MaximumSize = 3.5f;

	public static List<MobileCustomPreset> CreateDefaults(MobileJoystickConfig config)
	{
		var controls = Snapshot(config.ForDefaultLayout(), 1920, 1080).Controls;
		List<MobileCustomPreset> presets = new(PresetCount);
		for (int i = 0; i < PresetCount; i++) {
			presets.Add(new MobileCustomPreset {
				Name = "Custom " + (i + 1),
				UseMobileLayoutPositions = true,
				Controls = controls.Select(CloneControl).ToList()
			});
		}
		return presets;
	}

	internal static MobileCustomPreset Snapshot(MobileJoystickConfig config, int width, int height)
	{
		var layout = MobileJoystickLayout.CreateControlsLayout(config, width, height, includeOverlayControls: false);

		// Automatic clusters can shrink to fit. The free editor multiplies by the requested scale.
		float controlScale = MobileJoystickLayout.GetControlScale(config, width, height);
		List<MobileCustomControl> controls = new() {
			CreateJoystick("move", MobileJoystickRole.Move, layout.JoystickCenter, layout.JoystickRadius, controlScale, width, height),
			CreateJoystick("aim", MobileJoystickRole.Aim, layout.AttackCenter, layout.AttackRadius, controlScale, width, height)
		};
		foreach (MobileControlButton button in layout.Buttons) {
			if (button.Launcher?.Type == "touchpad") {
				controls.Add(MobileTouchpadLayout.EditablePad(button, config, width, height));
				continue;
			}
			controls.Add(new MobileCustomControl {
				Id = "button-" + button.Action,
				Kind = button.RadialModKeybinds == null ? MobileCustomControlKind.Button : MobileCustomControlKind.RadialMenu,
				Action = button.Action,
				RadialActions = button.RadialActions?.ToList() ?? new(),
				RadialModKeybinds = button.RadialModKeybinds?.ToList() ?? new(),
				TextureName = button.TextureName,
				X = button.Center.X / (float)width,
				Y = button.Center.Y / (float)height,
				Size = button.Radius / (ControlLayoutRules.Shared.ButtonDiameter * .5f * (MobileJoystickLayout.IsHudAction(button.Action)
					? MobileJoystickLayout.GetHudScale(width, height) : controlScale))
			});
		}

		return new MobileCustomPreset { Name = config.ControlLayout.ToString(), Controls = controls };
	}

	public static void EnsureInitialized(MobileJoystickConfig config)
	{
		if (config == null) return;
		List<MobileCustomPreset> defaults = CreateDefaults(config);
		List<MobileCustomPreset> existing = config.CustomPresets ?? new List<MobileCustomPreset>();
		List<MobileCustomPreset> presets = new(PresetCount);
		for (int i = 0; i < PresetCount; i++) {
			MobileCustomPreset preset = i < existing.Count ? Clone(existing[i]) : null;
			if (preset == null) {
				preset = Clone(defaults[i]);
			}
			else {
				if (string.IsNullOrWhiteSpace(preset.Name)) preset.Name = defaults[i].Name;
				// Older default presets saved the automatic mod wheel as an empty button.
				var oldWheel = preset.Controls?.Find(c => c?.Id == "button-RadialMenu" && c.Kind == MobileCustomControlKind.Button
					&& c.Action == MobileControlAction.RadialMenu && c.Launcher == null && c.RadialActions is not { Count: > 0 });
				if (oldWheel != null && defaults[i].Controls.Find(c => c.Id == oldWheel.Id && c.Kind == MobileCustomControlKind.RadialMenu) is { } wheel) {
					oldWheel.Kind = MobileCustomControlKind.RadialMenu;
					oldWheel.RadialActions = wheel.RadialActions.ToList();
					oldWheel.RadialModKeybinds = wheel.RadialModKeybinds.ToList();
				}
				int before = preset.Controls?.Count(control => !IsLegacyDeviceShortcut(control)) ?? 0;
				Validate(preset);
				if (before > 0 && preset.Controls.Count == 0)
					preset.Controls = defaults[i].Controls; // Keep the selected slot and name usable.
			}
			presets.Add(preset);
		}
		config.CustomPresets = presets;
		config.ActiveCustomPresetIndex = Math.Clamp(config.ActiveCustomPresetIndex, 0, PresetCount - 1);
	}

	public static MobileCustomPreset Clone(MobileCustomPreset preset)
	{
		if (preset == null) return null;
		var clone = new MobileCustomPreset {
			UseMobileLayoutPositions = preset.UseMobileLayoutPositions,
			TouchpadLayoutEdited = preset.TouchpadLayoutEdited,
			KeyboardPanelScale = preset.KeyboardPanelScale,
			MousePanelScale = preset.MousePanelScale,
			MousePanelSensitivity = preset.MousePanelSensitivity,
			KeyboardPanelOpacity = preset.KeyboardPanelOpacity,
			MousePanelOpacity = preset.MousePanelOpacity,
			Name = preset.Name ?? string.Empty,
			Controls = preset.Controls?.Select(CloneControl).ToList() ?? new List<MobileCustomControl>()
		};
		clone.SetPanelColor(true, preset.GetPanelColor(true));
		clone.SetPanelColor(false, preset.GetPanelColor(false));
		return clone;
	}

	public static void Validate(MobileCustomPreset preset)
	{
		if (preset == null) return;
		if (string.IsNullOrWhiteSpace(preset.Name)) preset.Name = "Custom 1";
		preset.Name = preset.Name.Trim();
		preset.KeyboardPanelScale = InputDeviceHud.GetPanelScale(preset, keyboard: true);
		preset.MousePanelScale = InputDeviceHud.GetPanelScale(preset, keyboard: false);
		preset.MousePanelSensitivity = Math.Clamp(preset.MousePanelSensitivity, 1, 200);
		preset.KeyboardPanelOpacity = Math.Clamp(preset.KeyboardPanelOpacity, 0, 100);
		preset.MousePanelOpacity = Math.Clamp(preset.MousePanelOpacity, 0, 100);
		if (preset.Controls == null) preset.Controls = new List<MobileCustomControl>();

		HashSet<string> ids = new(StringComparer.Ordinal);
		List<MobileCustomControl> valid = new();
		foreach (MobileCustomControl control in preset.Controls) {
			if (control == null || !Enum.IsDefined(control.Kind)) continue;
			if (IsLegacyDeviceShortcut(control)) continue;
			if (control.Launcher is { Data: null }) continue;
			if (control.Appearance is { Data: null }) control.Appearance = null;
			// Imported kinds only exist as launcher controls; a native slot of
			// these kinds has no runtime behavior and is dropped.
			if (control.Kind is MobileCustomControlKind.Touchpad or MobileCustomControlKind.DPad
				or MobileCustomControlKind.Mousewheel or MobileCustomControlKind.Text
				&& control.Launcher?.Type != MobileLauncherControl.TypeName(control.Kind)) continue;
			if (control.Kind == MobileCustomControlKind.Joystick) {
				if (!Enum.IsDefined(control.JoystickRole)) continue;
			}
			else if (control.Kind == MobileCustomControlKind.Button && !Enum.IsDefined(control.Action)) {
				continue;
			}

			if (string.IsNullOrWhiteSpace(control.Id) || !ids.Add(control.Id)) control.Id = "control-" + Guid.NewGuid().ToString("N");
			if (control.ModUiLayer?.Target is { Valid: false }) control.ModUiLayer = null;
			control.X = ClampFinite(control.X, 0f, 1f, 0.5f);
			control.Y = ClampFinite(control.Y, 0f, 1f, 0.5f);
			control.Size = ClampFinite(control.Size, MinimumSize, MaximumSize, 1f);
			control.TextureName ??= string.Empty;
			control.ModKeybind ??= string.Empty;
			control.AdditionalModKeybinds = CleanModKeys(control.AdditionalModKeybinds);
			control.RadialAdditionalModKeybinds = control.RadialAdditionalModKeybinds?.Take(12).Select(CleanModKeys).ToList();
			control.KeyboardKey = MobileKeyboardBindings.Validate(control.KeyboardKey);
			if (control.Action == MobileControlAction.KeyboardKey && control.KeyboardKey.Length == 0) control.Action = MobileControlAction.Unbound;
			if (control.Appearance != null) {
				try { MobileLauncherControl.Validate(control.Appearance.Data); }
				catch (Exception error) when (error is System.IO.InvalidDataException or Newtonsoft.Json.JsonException
					or ArgumentException or InvalidCastException or InvalidOperationException or OverflowException) {
					control.Appearance = null;
				}
			}
			if (control.Launcher != null) {
				try { MobileLauncherControl.Validate(control.Launcher.Data); }
				catch (Exception error) when (error is System.IO.InvalidDataException or Newtonsoft.Json.JsonException
					or ArgumentException or InvalidCastException or InvalidOperationException or OverflowException) {
					MobileControlsSession.Logger.Warn($"Skipping invalid control {control.Id}", error);
					continue;
				}
			}
			if (control.Kind == MobileCustomControlKind.RadialMenu) {
				control.RadialActions ??= new List<MobileControlAction>();
				control.RadialActions = control.RadialActions.Take(4)
					.Select(action => Enum.IsDefined(action) && action is not (MobileControlAction.QuickPotions or MobileControlAction.Zoom)
						? action : MobileControlAction.Unbound).ToList();
				control.RadialModKeybinds = (control.RadialModKeybinds ?? new()).Take(4).Select(key => key ?? string.Empty).ToList();
				while (control.RadialModKeybinds.Count < 4) control.RadialModKeybinds.Add(string.Empty);
				while (control.RadialActions.Count < 4) control.RadialActions.Add(MobileControlAction.Unbound);
				control.RadialKeyboardKeys = (control.RadialKeyboardKeys ?? new()).Take(4).Select(MobileKeyboardBindings.Validate).ToList();
				while (control.RadialKeyboardKeys.Count < 4) control.RadialKeyboardKeys.Add(string.Empty);
				for (int slot = 0; slot < 4; slot++)
					if (control.RadialActions[slot] == MobileControlAction.KeyboardKey && control.RadialKeyboardKeys[slot].Length == 0)
						control.RadialActions[slot] = MobileControlAction.Unbound;
			}
			else {
				control.RadialActions = new List<MobileControlAction>();
			}
			valid.Add(control);
		}
		preset.Controls = valid;
	}

	// Older preset templates saved the default shortcuts with fixed IDs.
	private static bool IsLegacyDeviceShortcut(MobileCustomControl control)
		=> control is { Kind: MobileCustomControlKind.Button, Launcher: null,
			Action: MobileControlAction.KeyboardPanel or MobileControlAction.MousePanel or MobileControlAction.EditCurrentPage }
			&& control.Id == "button-" + control.Action;

	private static List<string> CleanModKeys(List<string> keys)
	{
		if (keys == null) return null;
		var valid = keys.Where(key => key?.IndexOf('/') is > 0 && !key.EndsWith('/')).Distinct(StringComparer.Ordinal).ToList();
		return valid.Count == 0 ? null : valid;
	}

	private static MobileCustomControl CreateJoystick(string id, MobileJoystickRole role, Vector2 center, float radius, float scale, int width, int height)
		=> new() {
			Id = "joystick-" + id,
			Kind = MobileCustomControlKind.Joystick,
			JoystickRole = role,
			TextureName = ControlLayoutRules.Shared.Textures[role.ToString()],
			X = center.X / width,
			Y = center.Y / height,
			Size = radius / (ControlLayoutRules.Shared.StickDiameter * .5f * scale)
		};

	private static MobileCustomControl CloneControl(MobileCustomControl control)
	{
		if (control == null) return null;
		return new MobileCustomControl {
			Name = control.Name,
			Launcher = control.Launcher?.Clone(),
			Appearance = control.Appearance?.Clone(),
			Id = control.Id,
			Kind = control.Kind,
			JoystickRole = control.JoystickRole,
			Action = control.Action,
			ModKeybind = control.ModKeybind,
			ModIconItem = control.ModIconItem,
			AdditionalModKeybinds = control.AdditionalModKeybinds?.ToList(),
			RadialAdditionalModKeybinds = control.RadialAdditionalModKeybinds?.Select(keys => keys?.ToList()).ToList(),
			HideModKeybindLabel = control.HideModKeybindLabel,
			RadialModKeybinds = control.RadialModKeybinds?.ToList() ?? new(),
			KeyboardKey = control.KeyboardKey,
			RadialKeyboardKeys = control.RadialKeyboardKeys?.ToList() ?? new(),
			TextureName = control.TextureName,
			CustomTexture = control.CustomTexture,
			PressedCustomTexture = control.PressedCustomTexture,
			ToggledCustomTexture = control.ToggledCustomTexture,
			X = control.X,
			Y = control.Y,
			Size = control.Size,
			Multitouch = control.Multitouch,
			ShowInInventory = control.ShowInInventory,
			ModUiLayer = control.ModUiLayer,
			RadialActions = control.RadialActions?.ToList() ?? new List<MobileControlAction>()
		};
	}

	private static float ClampFinite(float value, float min, float max, float fallback)
		=> float.IsFinite(value) ? MathHelper.Clamp(value, min, max) : fallback;
}

internal sealed class MobileControlEditorHistory
{
	private sealed class Snapshot
	{
		public MobileCustomPreset Preset { get; init; }
		public Dictionary<int, MobileCustomPreset> Copies { get; init; }
		public MobileInterfaceLayoutProfile HotbarProfile { get; init; }
	}

	private readonly List<Snapshot> snapshots = new();
	private int cursor;

	public MobileControlEditorHistory(MobileCustomPreset initial, MobileInterfaceLayoutProfile hotbarProfile = null)
	{
		snapshots.Add(new Snapshot { Preset = MobileCustomControls.Clone(initial) ?? new MobileCustomPreset(), Copies = new(), HotbarProfile = hotbarProfile?.Clone() });
	}

	public bool CanUndo => cursor > 0;
	public bool CanRedo => cursor < snapshots.Count - 1;
	public MobileCustomPreset Current => MobileCustomControls.Clone(snapshots[cursor].Preset);
	public Dictionary<int, MobileCustomPreset> CurrentCopies => CloneCopies(snapshots[cursor].Copies);
	public MobileInterfaceLayoutProfile CurrentHotbarProfile => snapshots[cursor].HotbarProfile?.Clone();

	public void Record(MobileCustomPreset preset) => Record(preset, null);

	public void Record(MobileCustomPreset preset, IReadOnlyDictionary<int, MobileCustomPreset> copies, MobileInterfaceLayoutProfile hotbarProfile = null)
	{
		while (snapshots.Count > cursor + 1) snapshots.RemoveAt(snapshots.Count - 1);
		snapshots.Add(new Snapshot {
			Preset = MobileCustomControls.Clone(preset) ?? new MobileCustomPreset(),
			Copies = CloneCopies(copies),
			HotbarProfile = hotbarProfile?.Clone()
		});
		cursor = snapshots.Count - 1;
	}

	public MobileCustomPreset Undo()
	{
		if (CanUndo) cursor--;
		return Current;
	}

	public MobileCustomPreset Redo()
	{
		if (CanRedo) cursor++;
		return Current;
	}

	private static Dictionary<int, MobileCustomPreset> CloneCopies(IReadOnlyDictionary<int, MobileCustomPreset> copies)
	{
		Dictionary<int, MobileCustomPreset> result = new();
		if (copies == null) return result;
		foreach (KeyValuePair<int, MobileCustomPreset> pair in copies)
			result[pair.Key] = MobileCustomControls.Clone(pair.Value);
		return result;
	}
}
