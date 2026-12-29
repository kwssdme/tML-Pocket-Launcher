using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameInput;

namespace MobileJoystick;

internal readonly record struct MobileHotbarMode(MobileHotbarStyle Style, MobileHotbarOrientation PackOrientation)
{
	internal MobileHotbarOrientation Orientation => Style switch {
		MobileHotbarStyle.Vertical => MobileHotbarOrientation.Vertical,
		MobileHotbarStyle.Horizontal => MobileHotbarOrientation.Horizontal,
		_ => PackOrientation
	};

	internal MobileInterfaceRegion Region => Style switch {
		MobileHotbarStyle.Vertical => MobileInterfaceRegion.HotbarVertical,
		MobileHotbarStyle.Horizontal => MobileInterfaceRegion.HotbarHorizontal,
		_ => MobileInterfaceRegion.Hotbar
	};

	internal MobileInterfaceRegionLayout Placement(MobileInterfaceLayoutProfile profile) =>
		profile?.Has(Region) == true ? profile.Get(Region) : null;
}

internal readonly struct MobileHotbarLayout
{
	public const int SlotCount = 10;
	private readonly Rectangle defaultBounds;
	private readonly Vector2 groupCenter;
	private readonly float groupScale;
	private readonly MobileHotbarOrientation orientation;
	private readonly Rectangle inventoryBounds, settingsBounds;
	private readonly bool hasInventory, hasSettings;

	public MobileHotbarLayout(float scale, int slotSize, int padding, int startX, int startY, int sideButtonSize,
		MobileInterfaceRegionLayout placement = null, int width = 0, int height = 0,
		Rectangle? usableBoundsOverride = null, MobileHotbarOrientation orientation = MobileHotbarOrientation.Vertical,
		bool hasInventory = true, bool hasSettings = true)
	{
		this.hasInventory = hasInventory;
		this.hasSettings = hasSettings;
		Scale = scale;
		SlotSize = slotSize;
		Padding = padding;
		StartX = startX;
		StartY = startY;
		SideButtonSize = sideButtonSize;
		this.orientation = orientation;
		var viewport = new Rectangle(0, 0, width, height);
		int left = startX - padding - sideButtonSize;
		inventoryBounds = new Rectangle(left, startY, sideButtonSize, sideButtonSize);
		Rectangle lastSlot = GetBaseSlot(orientation == MobileHotbarOrientation.Horizontal ? SlotCount - 1 : 1);
		int settingsY = orientation == MobileHotbarOrientation.Horizontal ? lastSlot.Bottom + padding : lastSlot.Bottom - sideButtonSize;
		settingsBounds = new Rectangle(left, settingsY, sideButtonSize, sideButtonSize);
		defaultBounds = Rectangle.Union(Rectangle.Union(inventoryBounds, settingsBounds), lastSlot);
		(groupCenter, groupScale) = placement != null
			? MobileInterfaceLayoutProfile.Placement(placement, defaultBounds, viewport,
				usableBoundsOverride ?? viewport)
			: (BaseCenter, 1f);
	}

	public float Scale { get; }

	public int SlotSize { get; }

	public int Padding { get; }

	public int StartX { get; }

	public int StartY { get; }

	public int SideButtonSize { get; }
	public int Rows => orientation == MobileHotbarOrientation.Horizontal ? 1 : 5;

	internal static Vector2 ButtonCenter(Rectangle bounds) => new(bounds.X + bounds.Width * .5f, bounds.Y + bounds.Height * .5f);
	public Rectangle InventoryButton => hasInventory ? Apply(inventoryBounds) : Rectangle.Empty;
	public Rectangle SettingsButton => hasSettings ? Apply(settingsBounds) : Rectangle.Empty;
	private Vector2 BaseCenter => new(defaultBounds.X + defaultBounds.Width * .5f, defaultBounds.Y + defaultBounds.Height * .5f);
	internal Vector2 Center => groupCenter;
	public Rectangle Bounds => Apply(defaultBounds);
	public Rectangle GetSlot(int slotIndex) => Apply(GetBaseSlot(slotIndex));

	private Rectangle GetBaseSlot(int slotIndex)
	{
		var (column, row) = orientation == MobileHotbarOrientation.Horizontal ? (slotIndex, 0) : VerticalCell(slotIndex);
		return new Rectangle(StartX + column * (SlotSize + Padding), StartY + row * (SlotSize + Padding), SlotSize, SlotSize);
	}

	// The two vertical hotbar columns fill in pairs from the bottom, including in the open bag.
	internal static (int Column, int Row) VerticalCell(int slot) => (slot % 2, 4 - slot / 2);

	public float EffectiveScale => GetSlot(0).Width / 50f;

	private Rectangle Apply(Rectangle rectangle)
	{
		Vector2 origin = BaseCenter;
		// Round shared edges identically, including the bottom of Settings and the last slot.
		int left = (int)MathF.Round(groupCenter.X + (rectangle.Left - origin.X) * groupScale);
		int top = (int)MathF.Round(groupCenter.Y + (rectangle.Top - origin.Y) * groupScale);
		int right = (int)MathF.Round(groupCenter.X + (rectangle.Right - origin.X) * groupScale);
		int bottom = (int)MathF.Round(groupCenter.Y + (rectangle.Bottom - origin.Y) * groupScale);
		return new Rectangle(left, top, right - left, bottom - top);
	}
}

internal static class MobileJoystickLayout
{
	internal static float GetHudScale(int width, int height)
		=> ControlLayoutRules.Shared.HudScale * MobileControlViewport.Resolution(width, height) * MobileUiScale.HudRatio;

	public static float GetControlScale(MobileJoystickConfig config)
		=> GetControlScale(config, PlayerInput.RealScreenWidth, PlayerInput.RealScreenHeight);

	internal static float GetControlScale(MobileJoystickConfig config, int width, int height)
	{
		float screenScale = MobileControlViewport.Resolution(width, height);
		return (config?.ControlScale ?? ControlLayoutRules.Shared.FreeScale) * screenScale;
	}

	public static MobileHotbarLayout CreateHotbarLayout(MobileJoystickConfig config)
		=> CreateHotbarLayout(config, PlayerInput.RealScreenWidth, PlayerInput.RealScreenHeight);

	internal static MobileHotbarLayout CreateHotbarLayout(MobileJoystickConfig config, int width, int height)
		=> CreateHotbarLayout(config, width, height, true);

	internal static MobileHotbarLayout CreateHotbarLayout(MobileJoystickConfig config, int width, int height, bool applyInterfaceLayout)
		=> CreateHotbarLayout(config, width, height, applyInterfaceLayout, null);

	internal static MobileHotbarLayout CreateHotbarLayout(MobileJoystickConfig config, int width, int height,
		bool applyInterfaceLayout, MobileInterfaceLayoutProfile profileOverride)
		=> CreateHotbarLayout(config, width, height, applyInterfaceLayout, profileOverride, null);

	internal static MobileHotbarLayout CreateHotbarLayout(MobileJoystickConfig config, int width, int height,
		bool applyInterfaceLayout, MobileInterfaceLayoutProfile profileOverride, Rectangle? usableBoundsOverride, MobileCustomPreset preset = null)
	{
		var mode = config?.HotbarMode ?? default;
		bool horizontal = mode.Orientation == MobileHotbarOrientation.Horizontal;
		var profile = profileOverride ?? MobileMenuSystem.InterfaceLayoutDraft ?? config?.InterfaceLayout;
		var rules = ControlLayoutRules.Shared.Hotbar;
		float fit = horizontal ? Math.Min(width / rules.FitWidth, height / rules.FitHeight) : width / rules.VerticalFitWidth;
		float scale = Math.Min(GetHudScale(width, height), fit);
		int slotSize = Math.Max(16, (int)(rules.Slot * scale));
		int padding = Math.Max(2, (int)(rules.Gap * scale));
		int sideButtonSize = Math.Max(1, (int)(slotSize * (rules.Side / rules.Slot)));
		int edge = Math.Max(4, (int)((config?.EdgePadding ?? 18) * scale * 0.5f));
		int startX = Math.Max(edge, (int)(width * rules.LeftMargin)) + sideButtonSize + padding;
		int startY = Math.Max(4, (int)(rules.Top * scale));
		preset ??= MobileMenuSystem.TouchPreviewPreset ?? MobileMenuSystem.InterfaceControlDraft ?? GetCustomPreset(config);
		bool useCustomButtons = preset != null && !preset.UseMobileLayoutPositions;
		var (inventory, settings) = useCustomButtons ? FindHotbarButtons(preset) : (null, null);

		if (!horizontal) {
			var grid = new MobileInventoryGrid(width, height, config?.EdgePadding ?? 18);
			slotSize = sideButtonSize = grid.Size;
			padding = grid.Pitch - slotSize;
			startX = grid.Inset + grid.Margin + grid.Pitch;
			startY = grid.Margin;
			edge = grid.Inset;
		}
		int columns = horizontal ? 10 : 2;
		startX = Math.Clamp(startX, edge + sideButtonSize + padding,
			Math.Max(edge + sideButtonSize + padding, width - edge - columns * (slotSize + padding) + padding));
		return new MobileHotbarLayout(scale, slotSize, padding, startX, startY, sideButtonSize,
			applyInterfaceLayout ? mode.Placement(profile) : null, width, height,
			usableBoundsOverride,
			mode.Orientation, !useCustomButtons || inventory != null, !useCustomButtons || settings != null);
	}

	private static (MobileCustomControl Inventory, MobileCustomControl Settings) FindHotbarButtons(MobileCustomPreset preset)
		=> (FindHotbarButton(preset, MobileControlAction.Inventory), FindHotbarButton(preset, MobileControlAction.Settings));

	private static MobileCustomControl FindHotbarButton(MobileCustomPreset preset, MobileControlAction action)
	{
		MobileCustomControl first = null;
		string defaultId = action switch {
			MobileControlAction.Inventory => "button-Inventory",
			MobileControlAction.Settings => "button-Settings",
			_ => "button-" + action
		};
		string launcherBinding = action switch {
			MobileControlAction.Inventory => "ACTION_Inventory",
			MobileControlAction.Settings => "ACTION_Settings",
			_ => "ACTION_" + action
		};
		foreach (var control in preset.Controls) {
			if (control.Kind != MobileCustomControlKind.Button) continue;
			if (control.Launcher == null ? control.Action != action
				: control.Launcher.Type != "button" || !control.Launcher.Flag("isVisible", true)
					|| (control.Launcher.String("keycode") != launcherBinding
						&& !(action == MobileControlAction.Settings && control.Launcher.String("keycode") == "KEYBOARD_ESCAPE"))) continue;
			if (control.Id == defaultId) return control;
			first ??= control;
		}
		return first;
	}

	internal static bool IsHotbarButton(MobileCustomPreset preset, MobileCustomControl control)
		=> preset != null && control != null && (FindHotbarButton(preset, MobileControlAction.Inventory) == control
			|| FindHotbarButton(preset, MobileControlAction.Settings) == control);

	internal static MobileCustomPreset GetCustomPreset(MobileJoystickConfig config)
	{
		if (config?.EditedLayout(config.ControlLayout) is { } edited) return edited;
		if (config?.ControlLayout == MobileControlLayoutMode.Custom
			&& config.CustomPresets != null && config.CustomPresets.Count > 0) {
			int selectedPreset = Math.Clamp(config.ActiveCustomPresetIndex, 0, config.CustomPresets.Count - 1);
			return config.CustomPresets[selectedPreset];
		}
		return null;
	}

	// The HUD layout is rebuilt by several callers every frame; reuse it until any input to it changes.
	private readonly record struct ControlsLayoutKey(MobileJoystickConfig Config, int Width, int Height, MobileCustomPreset Preset,
		List<MobileCustomControl> PresetControls, bool PresetUsesMobilePositions, int PresetControlCount, float ControlScale, int EdgePadding,
		float LeftOffsetX, float LeftOffsetY, float RightOffsetX, float RightOffsetY, MobileControlLayoutMode Mode, bool ShowTopButtons,
		bool ShowModHotkeyWheel, int ModWheelCount, MobileHotbarMode Hotbar, float UiScaleWanted, float ToolbarY,
		MobileInterfaceLayoutProfile Profile, int ProfileVersion, bool OverlayButtons);

	private static bool hasCachedControlsLayout;
	private static ControlsLayoutKey cachedControlsLayoutKey;
	private static MobileControlLayout cachedControlsLayout;

	internal static bool OverlayMapVisible => Main.mapEnabled && Main.mapStyle == 2 && !Main.mapFullscreen && !Main.gameMenu;

	public static MobileControlLayout CreateControlsLayout(MobileJoystickConfig config, int width, int height, MobileCustomPreset customPreset = null,
		bool includeOverlayControls = true)
	{
		if (MobileMenuSystem.EditingCustomControls || MobileMenuSystem.DrawingEditorScene) {
			hasCachedControlsLayout = false;
			return BuildControlsLayout(config, width, height, customPreset);
		}
		if (customPreset != null)
			return BuildControlsLayout(config, width, height, customPreset);

		MobileCustomPreset preset = GetCustomPreset(config);
		MobileInterfaceLayoutProfile profile = MobileMenuSystem.InterfaceLayoutDraft ?? config?.InterfaceLayout;
		MobileJoystickConfig active = config ?? MobileJoystickConfig.Instance;
		var key = new ControlsLayoutKey(active, width, height, preset, preset?.Controls, preset?.UseMobileLayoutPositions ?? false, preset?.Controls?.Count ?? 0,
			config?.ControlScale ?? ControlLayoutRules.Shared.FreeScale, config?.EdgePadding ?? 18,
			active?.LeftStickOffsetX ?? 0f, active?.LeftStickOffsetY ?? 0f, active?.RightStickOffsetX ?? 0f, active?.RightStickOffsetY ?? 0f,
			config?.ControlLayout ?? default, config?.ShowTopButtons ?? false, config?.ShowModHotkeyWheel ?? false, MobileModKeybinds.WheelSignature,
			config?.HotbarMode ?? default,
			Main.UIScaleWanted, MobileResourceLayoutSystem.ToolbarCenterY(width, height), profile, profile?.Version ?? 0,
			includeOverlayControls && OverlayMapVisible);
		if (hasCachedControlsLayout && key.Equals(cachedControlsLayoutKey)) return cachedControlsLayout;

		MobileControlLayout layout = BuildControlsLayout(config, width, height, null);
		if (key.OverlayButtons) layout = MobileToolbarLayout.AddMapOpacityButtons(layout, width, height);
		cachedControlsLayoutKey = key;
		cachedControlsLayout = layout;
		hasCachedControlsLayout = true;
		return layout;
	}

	private static MobileControlLayout BuildControlsLayout(MobileJoystickConfig config, int width, int height, MobileCustomPreset customPreset)
	{
		customPreset ??= MobileMenuSystem.InterfaceControlDraft ?? GetCustomPreset(config);
		var layout = BuildBaseLayout(config, width, height, customPreset);
		return MobileTouchpadLayout.Complete(layout, config, customPreset, width, height);
	}

	private static MobileControlLayout BuildBaseLayout(MobileJoystickConfig config, int width, int height, MobileCustomPreset customPreset)
	{
		float scale = GetControlScale(config, width, height);
		if (customPreset != null && !customPreset.UseMobileLayoutPositions)
			return CreateCustomControlsLayout(customPreset, width, height, scale, config);

		scale = MobileControlViewport.ClusterScale(scale, width);
		float edge = (config?.EdgePadding ?? 18) * scale * .5f;
		MobileHotbarLayout hotbar = CreateHotbarLayout(config, width, height, true, null, null, customPreset);
		MobileJoystickConfig activeConfig = config ?? MobileJoystickConfig.Instance;
		bool mirrored = customPreset != null || config.ControlLayout == MobileControlLayoutMode.Advanced;
		Vector2 move = MobileControlViewport.StickCenter(true, width, height, scale, edge,
			new(activeConfig?.LeftStickOffsetX ?? 0f, activeConfig?.LeftStickOffsetY ?? 0f), mirrored);
		Vector2 attack = MobileControlViewport.StickCenter(false, width, height, scale, edge,
			new(activeConfig?.RightStickOffsetX ?? 0f, activeConfig?.RightStickOffsetY ?? 0f), mirrored);
		var rules = ControlLayoutRules.Shared;
		var template = rules.Template(mirrored);
		float unit = mirrored ? rules.Unit(scale) : scale;
		var buttons = new List<MobileControlButton>(template.Buttons.Length + rules.Toolbar.Length + 1);
		foreach (var slot in template.Buttons) {
			var action = slot.Action;
			string texture = rules.Textures[action.ToString()];
			if (action is MobileControlAction.Inventory or MobileControlAction.Settings) {
				var bounds = action == MobileControlAction.Inventory ? hotbar.InventoryButton : hotbar.SettingsButton;
				buttons.Add(new(action, texture, MobileHotbarLayout.ButtonCenter(bounds), bounds.Width * .5f) { PartOfHotbar = true });
				continue;
			}
			float diameter = slot.Diameter * unit;
			buttons.Add(new(action, texture, slot.Center(move, attack, unit), diameter / 2, dimensions: new Vector2(diameter)));
		}

		if (config.ShowModHotkeyWheel) {
			IReadOnlyList<string> wheelKeys = MobileModKeybinds.WheelSlots;
			if (wheelKeys.Count > 0) {
				var radialActions = new MobileControlAction[4];
				var radialKeys = new string[4];
				for (int i = 0; i < 4; i++) {
					if (i < wheelKeys.Count) {
						radialActions[i] = MobileControlAction.ModKeybind;
						radialKeys[i] = wheelKeys[i];
					}
					else {
						radialActions[i] = MobileControlAction.Unbound;
						radialKeys[i] = string.Empty;
					}
				}
				var wheel = template.Wheel;
				buttons.Add(new MobileControlButton(
					MobileControlAction.RadialMenu,
					"DirectionalArrowsOriginal",
					wheel.Center(move, attack, scale),
					wheel.Diameter * scale * .5f,
					id: "builtin-mod-hotkey-wheel",
					radialActions: radialActions,
					radialModKeybinds: radialKeys));
			}
		}

		// Keep each built-in stick and its buttons together. Individually placed controls
		// use CreateCustomControlsLayout and saved hotbar positions always win.
		var profile = MobileMenuSystem.InterfaceLayoutDraft ?? config.InterfaceLayout;
		if (profile?.Has(config.HotbarMode.Region) != true) {
			var bar = hotbar.Bounds;
			int gap = Math.Max(2, (int)MathF.Ceiling(3 * scale));
			int left = 0, right = 0;
			foreach (var button in buttons) {
				if (button.PartOfHotbar || !button.Bounds.Intersects(bar)) continue;
				ref int delta = ref (button.Center.X < width * .5f ? ref left : ref right);
				delta = Math.Max(delta, bar.Bottom + gap - button.Bounds.Top);
			}
			if (left != 0 || right != 0) {
				left = Math.Min(left, Math.Max(0, (int)(height - move.Y - template.Move.Clearance * scale)));
				right = Math.Min(right, Math.Max(0, (int)(height - attack.Y - template.Aim.Clearance * scale)));
				move.Y += left;
				attack.Y += right;
				for (int i = 0; i < buttons.Count; i++) {
					var button = buttons[i];
					if (!button.PartOfHotbar)
						buttons[i] = button with { Center = button.Center + new Vector2(0, button.Center.X < width * .5f ? left : right) };
				}
			}
		}
		for (int i = 0; i < rules.Toolbar.Length; i++) {
			var action = rules.Toolbar[i];
			if (!config.ShowTopButtons && action != MobileControlAction.PerformanceDisplay) continue;
			Rectangle bounds = GetToolbarButton(config, i - 1, width, height);
			string texture = rules.Textures[action.ToString()];
			buttons.Add(new(action, texture, MobileHotbarLayout.ButtonCenter(bounds), bounds.Width * .5f));
		}

		var skins = customPreset?.Controls;
		if (skins != null) {
			for (int i = 0; i < buttons.Count; i++) {
				var button = buttons[i];
				var skin = skins.Find(c => c.Kind == MobileCustomControlKind.Button && c.Action == button.Action);
				if (skin == null) continue;
				buttons[i] = new(button.Action, SkinTexture(skin, button.TextureName), button.Center, button.Radius,
					skin.Id, button.RadialActions, button.ModKeybind, button.RadialModKeybinds,
					dimensions: button.Dimensions, customTexture: skin.CustomTexture, appearance: skin.Appearance,
					name: skin.Name, showInInventory: skin.ShowInInventory, customControl: skin) {
					PartOfHotbar = button.PartOfHotbar, UsesSlotGeometry = true
				};
			}
		}
		MobileControlStick Stick(MobileJoystickRole role, Vector2 center, float radius)
		{
			var skin = skins?.Find(c => c.Kind == MobileCustomControlKind.Joystick && c.JoystickRole == role);
			return new(skin?.Id, role, center, radius, SkinTexture(skin, rules.Textures[role.ToString()]),
				skin?.CustomTexture, skin?.Appearance, skin?.ShowInInventory);
		}
		var movement = Stick(MobileJoystickRole.Move, move, template.Move.Radius * unit);
		var aiming = Stick(MobileJoystickRole.Aim, attack, template.Aim.Radius * unit);
		return new(move, movement.Radius, attack, aiming.Radius, buttons.ToArray(), scale, new[] { movement, aiming });
	}

	private static string SkinTexture(MobileCustomControl skin, string fallback)
	{
		return string.IsNullOrWhiteSpace(skin?.TextureName) ? fallback : skin.TextureName;
	}

	private static MobileControlLayout CreateCustomControlsLayout(MobileCustomPreset preset, int width, int height, float scale, MobileJoystickConfig config)
	{
		Vector2 move = Vector2.Zero;
		Vector2 aim = Vector2.Zero;
		float moveRadius = 0f;
		float aimRadius = 0f;
		List<MobileControlButton> buttons = new();
		List<MobileControlStick> sticks = new();
		var (inventory, settings) = FindHotbarButtons(preset);
		var hotbar = CreateHotbarLayout(config, width, height, true, null, null, preset);
		bool defaultToolbar = MobileToolbarLayout.HasDefaultRow(preset, config.EdgePadding);
		foreach (MobileCustomControl control in preset.Controls) {
			Vector2 dimensions = GetCustomControlDimensions(control, config, width, height);
			float radius = Math.Max(dimensions.X, dimensions.Y) * .5f;
			Vector2 center;
			bool partOfHotbar = control == inventory || control == settings;
			if (partOfHotbar) {
				Rectangle bounds = control == inventory ? hotbar.InventoryButton : hotbar.SettingsButton;
				center = MobileHotbarLayout.ButtonCenter(bounds);
				radius = bounds.Width * .5f;
				if (control.Launcher != null) dimensions *= bounds.Width / Math.Max(dimensions.X, dimensions.Y);
			}
			else if (defaultToolbar && MobileToolbarLayout.Slot(control) is int slot) {
				var bounds = GetToolbarButton(config, slot, width, height);
				center = MobileHotbarLayout.ButtonCenter(bounds);
				radius = bounds.Width * .5f;
			}
			else center = GetCustomControlCenter(control, width, height, dimensions);
			if (control.Launcher != null) {
				// The editor can rebind an imported native button without updating its old Action.
				// Only native actions use that input path. A TRIGGER_ binding goes through HoldLauncherKey.
				string code = control.Launcher.String("keycode");
				var actionForButton = control.Launcher.Flag("nativeButton") && control.Launcher.Type == "button"
					&& !control.Launcher.Flag("isToggle") && code.StartsWith("ACTION_", StringComparison.Ordinal)
					&& Enum.TryParse<MobileControlAction>(code.AsSpan(7), out var nativeAction) && Enum.IsDefined(nativeAction)
					? nativeAction : MobileControlAction.LauncherControl;
				if (control.Launcher.Flag("isVisible", true)) buttons.Add(new MobileControlButton(actionForButton, "", center, radius, control.Id,
					modKeybind: control.ModKeybind, keyboardKey: control.KeyboardKey,
					launcher: control.Launcher, dimensions: dimensions, customTexture: control.CustomTexture, name: control.Name,
					showInInventory: control.ShowInInventory, customControl: control,
					pressedCustomTexture: control.PressedCustomTexture, toggledCustomTexture: control.ToggledCustomTexture) { PartOfHotbar = partOfHotbar });
				continue;
			}
			if (control.Kind == MobileCustomControlKind.Joystick) {
				sticks.Add(new(control.Id, control.JoystickRole, center, radius, control.TextureName, control.CustomTexture, control.Appearance, control.ShowInInventory));
				if (control.JoystickRole == MobileJoystickRole.Grapple) {
					bool useDefault = NativeControlTheme.UsesDefaultKnob(control.JoystickRole, control.TextureName);
					buttons.Add(new(MobileControlAction.Grapple, useDefault ? "GrappleHook" : control.TextureName,
						center, radius, control.Id, customTexture: control.CustomTexture,
						appearance: control.Appearance is { GameSurface: false } ? control.Appearance : null,
						showInInventory: control.ShowInInventory, customControl: control));
				}
				if (control.JoystickRole == MobileJoystickRole.Move && moveRadius == 0f) {
					move = center;
					moveRadius = radius;
				}
				else if (control.JoystickRole == MobileJoystickRole.Aim && aimRadius == 0f) {
					aim = center;
					aimRadius = radius;
				}
				continue;
			}

			MobileControlAction action = control.Kind == MobileCustomControlKind.RadialMenu
				? MobileControlAction.RadialMenu : control.Action;
			string textureName = SkinTexture(control, GetDefaultTexture(action));
			buttons.Add(new MobileControlButton(action, textureName, center, radius, control.Id,
				control.Kind == MobileCustomControlKind.RadialMenu ? control.RadialActions : null, control.ModKeybind, control.RadialModKeybinds,
				keyboardKey: control.KeyboardKey, radialKeyboardKeys: control.RadialKeyboardKeys, customTexture: control.CustomTexture,
				appearance: control.Appearance, name: control.Name, showInInventory: control.ShowInInventory, customControl: control) { PartOfHotbar = partOfHotbar });
		}

		MobileToolbarLayout.AddMissingPerformanceButton(buttons, config, width, height);
		return new MobileControlLayout(move, moveRadius, aim, aimRadius, buttons.ToArray(), scale, sticks);
	}

	internal static void SetCustomControlCenter(MobileJoystickConfig config, MobileCustomPreset preset, MobileCustomControl control,
		int width, int height, Vector2 screenCenter)
	{
		if (IsHotbarButton(preset, control)) return;
		Vector2 dimensions = GetCustomControlDimensions(control, config, width, height);
		Vector2 position = ConstrainCenter(control, screenCenter, width, height, dimensions);
		if (control.Launcher != null) position -= dimensions * .5f;
		control.X = Math.Clamp(position.X / width, 0f, 1f);
		control.Y = Math.Clamp(position.Y / height, 0f, 1f);
	}

	internal static Vector2 GetCustomControlCenter(MobileCustomControl control, int width, int height, Vector2 dimensions)
	{
		Vector2 center = new(control.X * width, control.Y * height);
		if (control.Launcher != null) center += dimensions * .5f;
		return ConstrainCenter(control, center, width, height, dimensions);
	}

	private static Vector2 ConstrainCenter(MobileCustomControl control, Vector2 center, int width, int height, Vector2 size)
	{
		if (control.Launcher == null) return ClampCustomControlCenter(center, size.X * .5f, width, height);
		Vector2 half = Vector2.Min(new Vector2(width, height),
			MobileControlViewport.RotatedSize(size, control.Launcher.Number("rotation"))) * .5f;
		return Vector2.Clamp(center, half, new Vector2(width, height) - half);
	}

	internal static bool IsHudAction(MobileControlAction action) => action is MobileControlAction.PerformanceDisplay or MobileControlAction.EditCurrentPage
		or MobileControlAction.Chat or MobileControlAction.MapStyle or MobileControlAction.Map or MobileControlAction.Inventory or MobileControlAction.Settings;

	private static bool UsesHudScale(MobileCustomControl control)
	{
		if (control.Kind != MobileCustomControlKind.Button) return false;
		if (control.Launcher == null) return IsHudAction(control.Action);
		return control.Launcher.String("keycode") is "ACTION_PerformanceDisplay" or "ACTION_EditCurrentPage" or "ACTION_Chat" or "ACTION_MapStyle"
			or "ACTION_Map" or "ACTION_Inventory" or "ACTION_Settings" or "KEYBOARD_ESCAPE";
	}

	internal static float CustomControlScale(MobileCustomControl control, MobileJoystickConfig config, int width, int height)
		=> UsesHudScale(control) ? GetHudScale(width, height) : GetControlScale(config, width, height);

	// Imported widths and heights are fractions of the reference 1080-high landscape canvas.
	internal static float LauncherDimensionUnit(MobileCustomControl control, MobileJoystickConfig config, int width, int height)
		=> (1080f / ControlLayoutRules.Shared.FreeScale) * CustomControlScale(control, config, width, height) * control.Size;

	internal static Vector2 GetCustomControlDimensions(MobileCustomControl control, MobileJoystickConfig config, int width, int height)
	{
		float scale = CustomControlScale(control, config, width, height);
		if (control.Launcher != null) {
			float unit = LauncherDimensionUnit(control, config, width, height);
			return MobileControlViewport.FitSize(control.Launcher.Dimensions(unit), control.Launcher.Number("rotation"), width, height);
		}
		float size = control.Kind == MobileCustomControlKind.Button && control.Action == MobileControlAction.Inventory
			? Math.Max(1f, control.Size) : control.Size;
		return new Vector2(ControlLayoutRules.Shared.Diameter(control.Kind) * scale * size);
	}

	internal static Vector2 ClampCustomControlCenter(Vector2 center, float radius, int width, int height, MobileJoystickConfig config = null)
	{
		float insetX = Math.Min(radius, width * .5f);
		float insetY = Math.Min(radius, height * .5f);
		return new Vector2(Math.Clamp(center.X, insetX, width - insetX), Math.Clamp(center.Y, insetY, height - insetY));
	}

	internal static string GetDefaultTexture(MobileControlAction action) => action switch {
		MobileControlAction.Jump => "Jump",
		MobileControlAction.Grapple => "GrappleHook",
		MobileControlAction.Heal => "Heal",
		MobileControlAction.Mana => "Mana",
		MobileControlAction.Buff => "Buff",
		MobileControlAction.Mount => "Mount",
		MobileControlAction.SmartCursor or MobileControlAction.SmartInteract => "SmartCursor",
		MobileControlAction.AimModeToggle => "AimUseMode",
		MobileControlAction.TargetLockToggle => "TargetLockOn",
		MobileControlAction.Interact or MobileControlAction.UseItem => "ItemButtonFrame",
		MobileControlAction.Inventory => "BackpackIcon",
		MobileControlAction.Map => "Map",
		MobileControlAction.MapStyle or MobileControlAction.MapAlphaCycle => "MapStyle",
		MobileControlAction.Settings or MobileControlAction.ToggleGameControls => "Settings",
		MobileControlAction.PerformanceDisplay or MobileControlAction.ShowKeyboard
			or MobileControlAction.KeyboardPanel or MobileControlAction.MousePanel or MobileControlAction.EditCurrentPage
			or MobileControlAction.PreviousHotbarSlot or MobileControlAction.NextHotbarSlot or MobileControlAction.MouseMiddle or MobileControlAction.MouseLeftAndRight
			or MobileControlAction.Dash or MobileControlAction.ToggleTouchpad => "PhoneTealCircle",
		MobileControlAction.Chat => "ChatBubble",
		MobileControlAction.ZoomIn => "ZoomIn",
		MobileControlAction.ZoomOut => "ZoomOut",
		MobileControlAction.QuickPotions => "QuickPotions",
		MobileControlAction.Zoom => "ZoomPair",
		MobileControlAction.RadialMenu => "DirectionalArrowsOriginal",
		MobileControlAction.SwapUseInteract => "ItemButtonFrame",
		MobileControlAction.CycleUseProfile or MobileControlAction.AutoSelect => "SmartCursor",
		MobileControlAction.QuickMount => "Mount",
		MobileControlAction.Loadout1 or MobileControlAction.Loadout2 or MobileControlAction.Loadout3 or MobileControlAction.SwitchLoadout => "BackpackIcon",
		_ => "ItemButtonFrame"
	};

	internal static bool IsToolbarButton(MobileControlButton button) => button.Action is MobileControlAction.Chat
		or MobileControlAction.Map or MobileControlAction.MapStyle or MobileControlAction.PerformanceDisplay or MobileControlAction.EditCurrentPage
		or MobileControlAction.MapAlphaDown or MobileControlAction.MapAlphaUp
		|| button.Launcher?.String("keycode") is "ACTION_Chat" or "ACTION_Map" or "ACTION_MapStyle" or "ACTION_PerformanceDisplay" or "ACTION_EditCurrentPage";

	public static Rectangle GetToolbarButton(MobileJoystickConfig config, int index, int width, int height)
	{
		var rules = ControlLayoutRules.Shared;
		float unit = rules.Unit(rules.AutomaticScale * MobileControlViewport.Resolution(width, height) * MobileUiScale.SliderValue);
		int size = Math.Max(1, (int)MathF.Round(rules.ToolbarSize * unit));
		int edge = Math.Max(4, (int)MathF.Round(rules.ToolbarInset * unit * config.EdgePadding / 18f));
		int top = (int)MathF.Round(Math.Max(rules.ToolbarInset * unit, MobileResourceLayoutSystem.ToolbarCenterY(width, height) - size * .5f));
		return new Rectangle(width - edge - (rules.Toolbar.Length - 1 - index) * size, top, size, size);
	}

	public static Rectangle GetMinimapBounds(MobileJoystickConfig config, int width, int height)
	{
		var layout = new MobileInventoryLayout(width, height, config?.EdgePadding ?? 18, MobileMenuSystem.InterfaceLayoutDraft ?? config?.InterfaceLayout);
		return layout.PlacedBounds(MobileInterfaceRegion.Minimap);
	}

	internal static Rectangle DefaultMinimapBounds(MobileJoystickConfig config, int width, int height)
	{
		float scale = GetHudScale(width, height);
		Point size = MobileMinimapSystem.LogicalFrameSize;
		// At 100% the native map has Terraria's own logical dimensions at the current UI scale.
		Point mapSize = config?.LargeMinimap == true ? MobileUiScale.NativeMinimapSize(size, Main.UIScale, Main.MapScale)
			: MobileUiScale.CompactMinimapSize(width, height, Main.MapScale);
		int mapWidth = mapSize.X, mapHeight = mapSize.Y;
		bool compact = config?.LargeMinimap == false;
		if (compact) {
			mapWidth = Math.Max(1, (int)MathF.Round(mapWidth * .866f));
			mapHeight = Math.Max(1, (int)MathF.Round(mapHeight * .866f));
		}
		int edge = Math.Max(4, (int)((config?.EdgePadding ?? 18) * scale * .5f));
		var bounds = new Rectangle(width - edge - (int)(40f * scale) - mapWidth, (int)(64f * scale), mapWidth, mapHeight);
		int gap = Math.Max(1, (int)MathF.Round((compact ? 19f : 3f) * scale));
		return MobileResourceLayoutSystem.PlaceMinimap(bounds, width, height, gap);
	}
}
