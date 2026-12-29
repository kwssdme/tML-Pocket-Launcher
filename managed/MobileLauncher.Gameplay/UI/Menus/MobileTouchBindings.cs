using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Newtonsoft.Json.Linq;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ModLoader;

namespace MobileJoystick;

public partial class MobileMenuSystem
{
	private static (MobileControlAction Action, string Key) EditorBinding(MobileCustomControl control, int slot)
	{
		if (control.Launcher != null) {
			var data = control.Launcher.Data;
			string code = slot < 0 ? control.Launcher.String("keycode", "UNKNOWN")
				: control.Launcher.Type == "joystick" ? data["joystickKeys"]?.ElementAtOrDefault(slot)?.ToString()
				: control.Launcher.Type == "dpad" && slot < 4 ? control.Launcher.String(LauncherControlBindings.DPadFields[slot], "UNKNOWN")
				: data["sectors"]?.ElementAtOrDefault(slot)?["keycode"]?.ToString();
			code ??= "UNKNOWN";
			if (code.StartsWith("ACTION_", StringComparison.Ordinal) && Enum.TryParse(code[7..], out MobileControlAction bound)) return (bound, "");
			if (MobileModKeybinds.IsModTrigger(code)) return (MobileControlAction.ModKeybind, code[8..]);
			if (code.StartsWith(MobileKeyboardBindings.LauncherPrefix, StringComparison.Ordinal)) return (MobileControlAction.KeyboardKey, code[MobileKeyboardBindings.LauncherPrefix.Length..]);
			if (code.StartsWith("KEYBOARD_", StringComparison.Ordinal) && LauncherControlBindings.InputName(code) is string name) return (MobileControlAction.KeyboardKey, name);
			return code == "UNKNOWN" ? (MobileControlAction.Unbound, "") : (MobileControlAction.LauncherControl, code);
		}
		MobileControlAction action = slot < 0 ? control.Action : control.RadialActions[slot];
		return (action, action switch {
			MobileControlAction.KeyboardKey => slot < 0 ? control.KeyboardKey : control.RadialKeyboardKeys.ElementAtOrDefault(slot),
			MobileControlAction.ModKeybind => slot < 0 ? control.ModKeybind : control.RadialModKeybinds.ElementAtOrDefault(slot),
			_ => ""
		});
	}

	private static List<List<BindingCell>> GroupBindingPages(IEnumerable<string> keys, Func<string, string> displayName)
	{
		var pages = new List<List<BindingCell>> { new() };
		int row = 0;
		var groups = keys.Where(key => !string.IsNullOrEmpty(key)).Distinct(StringComparer.Ordinal)
			.OrderBy(key => key, StringComparer.Ordinal).GroupBy(key => key.Split('/', 2)[0], StringComparer.Ordinal);
		foreach (var group in groups) {
			string heading = displayName(group.Key);
			using var entries = group.GetEnumerator();
			bool hasKey = entries.MoveNext();
			while (hasKey) {
				// Keep the heading and its first row together, including on continuation pages.
				if (BindingRows - row < 2) { pages.Add(new()); row = 0; }
				var page = pages[^1];
				page.Add(new(row++, 0, null, heading));
				while (hasKey && row < BindingRows) {
					for (int column = 0; column < 2 && hasKey; column++) {
						page.Add(new(row, column, entries.Current, null));
						hasKey = entries.MoveNext();
					}
					row++;
				}
			}
		}
		return pages;
	}

	private List<List<BindingCell>> ModBindingPages => modBindingPages ??= GroupBindingPages(
		MobileModKeybinds.Registered.Concat(selectedModKeys), name => ModLoader.TryGetMod(name, out var mod) ? ModDisplayName(mod) : name);

	private void OpenBindingPicker(int radialSlot)
	{
		selectedRadialSlot = radialSlot;
		modBindingPages = null;
		bindingCategory = BindingCategory.Basic;
		bindingPage = 0;
		selectedModKeys.Clear();
		StartKeyboardDraft(null);
		if (SelectedCustomControl() is { } selected) {
			var (action, key) = selected.Launcher == null && selected.Kind == MobileCustomControlKind.Joystick && radialSlot >= 0
				? (MobileControlAction.Unbound, "") : EditorBinding(selected, radialSlot);
			if (action == MobileControlAction.KeyboardKey) {
				bindingCategory = BindingCategory.Keyboard;
				StartKeyboardDraft(key);
			}
			else if (action == MobileControlAction.ModKeybind) {
				bindingCategory = BindingCategory.Mod;
				if (!string.IsNullOrEmpty(key)) selectedModKeys.Add(key);
				if (selected.AdditionalKeys(radialSlot) is { } additional) selectedModKeys.AddRange(additional);
				bindingPage = Math.Max(0, ModBindingPages.FindIndex(page => page.Any(cell => cell.Key != null && cell.Key == key)));
			}
			else bindingPage = Math.Max(0, Array.IndexOf(BindingActions, action)) / BindingsPerPage;
		}
		pickerReturnView = touchEditorView;
		touchEditorView = TouchEditorView.ActionPicker;
	}

	private void SetCustomBinding(MobileControlAction action, string key)
	{
		MobileCustomControl selected = SelectedCustomControl();
		if (selected == null) return;
		if (selected.Kind == MobileCustomControlKind.Joystick && selectedRadialSlot >= 0) {
			var launch = EditableLauncher(selected, PlayerInput.RealScreenWidth, PlayerInput.RealScreenHeight);
			launch.Data["mode"] = "KEYBOARD";
			if (launch.Data["joystickKeys"] is not JArray { Count: 4 })
				launch.Data["joystickKeys"] = MobileLauncherControl.Defaults("joystick")["joystickKeys"];
		}
		if (selectedRadialSlot < 0 && EditorBinding(selected, -1) != (action, key))
			selected.ModIconItem = string.Empty;
		selected.SetAdditionalKeys(selectedRadialSlot, action == MobileControlAction.ModKeybind ? selectedModKeys.Skip(1).ToList() : new());
		if (selected.Launcher != null) {
			var data = selected.Launcher.Data;
			string code = PropertyKey(action, key);
			if (selectedRadialSlot >= 0 && selected.Launcher.Type == "joystick")
				data["joystickKeys"][selectedRadialSlot] = code;
			else if (selectedRadialSlot is >= 0 and < 4 && selected.Launcher.Type == "dpad")
				data[LauncherControlBindings.DPadFields[selectedRadialSlot]] = code;
			else if (selectedRadialSlot >= 0 && selected.Launcher.Type == "radialmenu")
				data["sectors"][selectedRadialSlot]["keycode"] = code;
			else {
				bool native = code.StartsWith("ACTION_", StringComparison.Ordinal) && !selected.Launcher.Flag("isToggle");
				selected.Action = native ? action : MobileControlAction.LauncherControl;
				data["nativeButton"] = native;
				data["keycode"] = code;
			}
		}
		else if (selectedRadialSlot >= 0) {
			selected.RadialActions ??= new List<MobileControlAction>();
			while (selected.RadialActions.Count < 4) selected.RadialActions.Add(MobileControlAction.Unbound);
			selected.RadialActions[selectedRadialSlot] = action;
			selected.RadialModKeybinds ??= new();
			while (selected.RadialModKeybinds.Count < 4) selected.RadialModKeybinds.Add(string.Empty);
			selected.RadialModKeybinds[selectedRadialSlot] = action == MobileControlAction.ModKeybind ? key : string.Empty;
			selected.RadialKeyboardKeys ??= new();
			while (selected.RadialKeyboardKeys.Count < 4) selected.RadialKeyboardKeys.Add(string.Empty);
			selected.RadialKeyboardKeys[selectedRadialSlot] = action == MobileControlAction.KeyboardKey ? key : string.Empty;
		}
		else {
			if (selected.Action != action) selected.TextureName = MobileJoystickLayout.GetDefaultTexture(action);
			selected.Action = action;
			selected.ModKeybind = action == MobileControlAction.ModKeybind ? key : string.Empty;
			selected.KeyboardKey = action == MobileControlAction.KeyboardKey ? key : string.Empty;
		}
		RecordCustomEdit();
		selectedRadialSlot = -1;
		touchEditorView = pickerReturnView;
	}

	private static string CustomBindingLabel(MobileControlAction action, string modKey, string keyboardKey, IReadOnlyList<string> additional = null) => action switch {
		MobileControlAction.KeyboardKey => MobileKeyboardBindings.Label(keyboardKey),
		MobileControlAction.ModKeybind => MobileModKeybinds.Label(modKey) + (additional is { Count: > 0 } ? " +" + additional.Count : ""),
		MobileControlAction.Unbound => T("Unbound"),
		_ => ActionLabel(action)
	};

	private void DrawActionPicker(SpriteBatch sb, int width, int height)
	{
		if (bindingCategory == BindingCategory.Keyboard) { DrawKeyboardPicker(sb, width, height); return; }
		Rectangle panel = new((width - (int)(590 * layout.Scale)) / 2, (height - (int)(450 * layout.Scale)) / 2,
			(int)(590 * layout.Scale), (int)(450 * layout.Scale));
		sb.Draw(TextureAssets.MagicPixel.Value, new Rectangle(0, 0, width, height), Color.Black * .28f);
		DrawEditorPanel(sb, panel);
		Label(sb, T("ChooseAction"), PropertyAt(panel, 8, 4, 574, 38), .82f, true, display: true);
		DrawBindingCategory(sb, panel, BindingCategory.Basic, "BasicActions");
		DrawBindingCategory(sb, panel, BindingCategory.Mod, "ModKeybinds");
		DrawBindingCategory(sb, panel, BindingCategory.Keyboard, "FullKeyboard");
		var modPages = bindingCategory == BindingCategory.Mod ? ModBindingPages : null;
		if (bindingCategory == BindingCategory.Keyboard) return;
		// The last action needs its own button so it remains tappable while editing.
		int total = bindingCategory == BindingCategory.Basic ? BindingActions.Length - (selectedRadialSlot >= 0 ? 1 : 0) : 0;
		int pages = modPages?.Count ?? Math.Max(1, (total + BindingsPerPage - 1) / BindingsPerPage);
		if (released && !consumed && pages > 1 && panel.Contains(clickPressPosition.ToPoint())) {
			Vector2 swipe = clickReleasePosition - clickPressPosition;
			if (Math.Abs(swipe.Y) > 32 * layout.Scale && Math.Abs(swipe.Y) > Math.Abs(swipe.X)) {
				bindingPage += swipe.Y > 0 ? 1 : -1;
				consumed = true;
			}
		}
		bindingPage = Math.Clamp(bindingPage, 0, pages - 1);
		const int gridWidth = 566, columnGap = 7;
		int offset = bindingPage * BindingsPerPage;
		var cells = modPages?[bindingPage];
		int count = cells?.Count ?? Math.Min(BindingsPerPage, total - offset);
		if (bindingCategory == BindingCategory.Mod && count == 0) Label(sb, T("NoModKeybindsAreLoaded"), PropertyAt(panel, 10, 110, 570, 60), .75f, true);
		MobileCustomControl selected = SelectedCustomControl();
		if (selected == null) return;
		var (selectedAction, selectedKey) = EditorBinding(selected, selectedRadialSlot);
		int columns = BindingColumns;
		float columnStep = (gridWidth + columnGap) / (float)columns;
		for (int i = 0; i < count; i++) {
			int row = cells?[i].Row ?? i / columns;
			int column = cells?[i].Column ?? i % columns;
			if (cells?[i].Heading is string heading) {
				Label(sb, heading, PropertyAt(panel, 8, 83 + row * 40, gridWidth, 36), .73f, true, Color.Gold);
				continue;
			}
			Rectangle option = PropertyAt(panel, 8 + column * columnStep, 83 + row * 40, columnStep - columnGap, 36);
			MobileControlAction action = bindingCategory == BindingCategory.Mod ? MobileControlAction.ModKeybind : BindingActions[offset + i];
			string key = cells?[i].Key ?? string.Empty;
			bool active = action == MobileControlAction.ModKeybind ? selectedModKeys.Contains(key) : selectedAction == action && key == selectedKey;
			string material = action is MobileControlAction.Grapple or MobileControlAction.QuickMount ? "EditorActionGreen"
				: action == MobileControlAction.Unbound ? "EditorActionUnbound"
				: column == 0 ? UiTextureAssets.UseMobileTextures ? "EditorSelected" : "EditorButton" : "EditorActionTeal";
			MobileMenuFrame.Draw(sb, Texture(active || EditorPressed(option) ? "EditorPressed" : material), option, Color.White, layout.Scale, 8,
				UiTextureAssets.UseMobileTextures || MobileInterfaceSkin.Active ? new Color(185, 185, 215) : null);
			if (action == MobileControlAction.KeyboardKey) Label(sb, MobileKeyboardBindings.Label(key), option, .67f, true);
			else {
				Texture2D icon = ControlTexture(MobileJoystickLayout.GetDefaultTexture(action));
				if (!MobileControlArtwork.DrawActionIcon(sb, action, new Vector2(option.X + 20 * layout.Scale, option.Center.Y), 27 * layout.Scale, Color.White) && icon != null) {
					int size = Math.Max(17, (int)(27 * layout.Scale));
					sb.Draw(icon, new Rectangle(option.X + (int)(7 * layout.Scale), option.Center.Y - size / 2, size, size), Color.White);
				}
				Label(sb, action == MobileControlAction.ModKeybind ? MobileModKeybinds.FunctionName(key) : ActionLabel(action),
					new Rectangle(option.X + (int)(38 * layout.Scale), option.Y, option.Width - (int)(48 * layout.Scale), option.Height), .64f, right: true);
			}
			if (Hit(option)) {
				if (action == MobileControlAction.ModKeybind) {
					if (!selectedModKeys.Remove(key)) selectedModKeys.Add(key);
				} else SetCustomBinding(action, key);
				return;
			}
		}
		if (bindingCategory == BindingCategory.Mod) {
			Rectangle apply = PropertyAt(panel, 142, 405, 120, 34);
			DrawEditorSurface(sb, apply, EditorPressed(apply));
			Label(sb, T("Apply") + " (" + selectedModKeys.Count + ")", apply, .68f, true);
			if (Hit(apply)) {
				SetCustomBinding(selectedModKeys.Count == 0 ? MobileControlAction.Unbound : MobileControlAction.ModKeybind,
					selectedModKeys.FirstOrDefault() ?? string.Empty);
				return;
			}
		}
		if (pages > 1) {
			Rectangle previous = PropertyAt(panel, 268, 405, 84, 34), next = PropertyAt(panel, 498, 405, 84, 34);
			DrawEditorSurface(sb, previous, EditorPressed(previous));
			DrawEditorSurface(sb, next, EditorPressed(next));
			Label(sb, "<", previous, .7f, true, bindingPage == 0 ? Color.Gray : Color.White);
			Label(sb, ">", next, .7f, true, bindingPage == pages - 1 ? Color.Gray : Color.White);
			Label(sb, $"{bindingPage + 1} / {pages}", PropertyAt(panel, 354, 405, 142, 34), .7f, true);
			if (Hit(previous)) bindingPage = Math.Max(0, bindingPage - 1);
			if (Hit(next)) bindingPage = Math.Min(pages - 1, bindingPage + 1);
		}
		Rectangle cancel = PropertyAt(panel, 8, 405, 130, 34);
		DrawEditorFooterButton(sb, cancel, "Back", T("Back"));
		if (Hit(cancel)) { selectedRadialSlot = -1; touchEditorView = pickerReturnView; }
	}

	private void DrawBindingCategory(SpriteBatch sb, Rectangle panel, BindingCategory category, string labelKey)
	{
		Rectangle tab = PropertyAt(panel, 8 + (int)category * 191, 43, 184, 35);
		DrawEditorSurface(sb, tab, category == bindingCategory);
		Label(sb, T(labelKey), tab, .66f, true);
		if (Hit(tab) && category != bindingCategory) {
			bindingCategory = category;
			bindingPage = 0;
		}
	}

	private static readonly InputPanelColor[] PanelColors = { InputPanelColor.Black, InputPanelColor.Rgb, InputPanelColor.Transparent };

	private static string PanelColorLabel(InputPanelColor color) => T(color switch {
		InputPanelColor.Rgb => "PanelColorRgb", InputPanelColor.Transparent => "PanelColorTransparent",
		_ => "PanelColorBlack"
	});

	private void DrawPanelColorPicker(SpriteBatch sb, int width, int height)
	{
		if (SelectedCustomControl() is not { } control || DevicePanelAction(control) is not { } device) {
			touchEditorView = TouchEditorView.Edit;
			return;
		}
		bool keyboard = device == MobileControlAction.KeyboardPanel;
		var current = editorDraft.GetPanelColor(keyboard);
		int w = (int)(360 * layout.Scale), h = (int)(220 * layout.Scale);
		Rectangle panel = new((width - w) / 2, (height - h) / 2, w, h);
		sb.Draw(TextureAssets.MagicPixel.Value, new Rectangle(0, 0, width, height), Color.Black * .28f);
		Nine(sb, "Panel", panel, Color.White, 12);
		Label(sb, T(keyboard ? "KeyboardPanelColor" : "MousePanelColor"), PropertyAt(panel, 10, 6, 340, 40), .82f, true, display: true);
		for (int i = 0; i < PanelColors.Length; i++) {
			var color = PanelColors[i];
			Rectangle option = PropertyAt(panel, 12 + (i % 2) * 172, 52 + (i / 2) * 54, i == 2 ? 336 : 164, 46);
			DrawEditorSurface(sb, option, current == color);
			Label(sb, PanelColorLabel(color), option, .76f, true);
			if (!Hit(option)) continue;
			if (color != current) {
				editorDraft.SetPanelColor(keyboard, color);
				RecordCustomEdit();
			}
			touchEditorView = TouchEditorView.Edit;
			return;
		}
		Rectangle back = PropertyAt(panel, 100, 164, 160, 44);
		DrawEditorFooterButton(sb, back, "Back", T("Back"));
		if (Hit(back) || (released && !consumed && !panel.Contains(clickPressPosition.ToPoint()) && !panel.Contains(clickReleasePosition.ToPoint()))) {
			touchEditorView = TouchEditorView.Edit;
			consumed = true;
		}
	}

	private void DrawCopyPicker(SpriteBatch sb, int width, int height)
	{
		Rectangle panel = new((width - (int)(380 * layout.Scale)) / 2, (height - (int)(230 * layout.Scale)) / 2,
			(int)(380 * layout.Scale), (int)(230 * layout.Scale));
		sb.Draw(TextureAssets.MagicPixel.Value, new Rectangle(0, 0, width, height), Color.Black * .28f);
		Nine(sb, "Panel", panel, Color.White, 12);
		Label(sb, T("CopyToPreset"), PropertyAt(panel, 8, 4, 364, 38), .82f, true, display: true);
		for (int i = 0; i < MobileCustomControls.PresetCount; i++) {
			Rectangle option = PropertyAt(panel, 10 + (i % 2) * 181, 48 + (i / 2) * 60, 174, 52);
			DrawEditorSurface(sb, option, i == selectedCustomPreset);
			Texture2D icon = Texture("WorldName");
			sb.Draw(icon, new Rectangle(option.X + (int)(8 * layout.Scale), option.Center.Y - (int)(14 * layout.Scale), (int)(28 * layout.Scale), (int)(28 * layout.Scale)), Color.White);
			MobileJoystickConfig config = MobileJoystickConfig.Instance;
			string name = config?.CustomPresets != null && i < config.CustomPresets.Count ? config.CustomPresets[i].Name : "Custom " + (i + 1);
			Label(sb, CustomPresetLabel(i, name), new Rectangle(option.X + (int)(40 * layout.Scale), option.Y, option.Width - (int)(44 * layout.Scale), option.Height), .68f, true);
			if (!Hit(option)) continue;
			if (i != selectedCustomPreset && editorDraft != null) {
				MobileCustomPreset copy = MobileCustomControls.Clone(editorDraft);
				copy.Name = name;
				pendingPresetCopies[i] = copy;
				RecordCustomEdit();
			}
			touchEditorView = pickerReturnView;
			return;
		}
		Rectangle cancel = PropertyAt(panel, 125, 176, 130, 36);
		DrawEditorFooterButton(sb, cancel, "Back", T("Cancel"));
		if (Hit(cancel)) touchEditorView = pickerReturnView;
	}

	internal static string ActionLabel(MobileControlAction action) => action switch {
		MobileControlAction.Interact => T("MouseRightClick"),
		MobileControlAction.SwapUseInteract => T("SwapUseInteract"),
		MobileControlAction.SmartCursor => T("SmartCursor"),
		MobileControlAction.SmartInteract => T("SmartInteract"),
		MobileControlAction.AimModeToggle => T("AimMode"),
		MobileControlAction.Jump => T("Jump"),
		MobileControlAction.UseItem => T("UseItem"),
		MobileControlAction.Inventory => T("InventorySlots"),
		MobileControlAction.TargetLockToggle => T("Lock"),
		MobileControlAction.Buff => T("QuickBuff"),
		MobileControlAction.Settings => T("Menu"),
		MobileControlAction.CycleUseProfile => T("CycleUseProfile"),
		MobileControlAction.Heal => T("QuickHeal"),
		MobileControlAction.Grapple => T("Grapple"),
		MobileControlAction.Loadout1 => T("Loadout1"),
		MobileControlAction.Mana => T("QuickMana"),
		MobileControlAction.QuickMount => T("QuickMount"),
		MobileControlAction.Loadout2 => T("Loadout2"),
		MobileControlAction.AutoSelect => T("AutoSelect"),
		MobileControlAction.ZoomIn => T("ZoomIn"),
		MobileControlAction.Loadout3 => T("Loadout3"),
		MobileControlAction.Unbound => T("Unbind"),
		MobileControlAction.ZoomOut => T("ZoomOut"),
		MobileControlAction.SwitchLoadout => T("SwitchLoadout"),
		MobileControlAction.PreviousHotbarSlot => T("PreviousHotbarSlot"),
		MobileControlAction.NextHotbarSlot => T("NextHotbarSlot"),
		MobileControlAction.ToggleGameControls => T("ToggleGameControls"),
		MobileControlAction.ToggleTouchpad => T("ToggleTouchpad"),
		MobileControlAction.PerformanceDisplay => T("PerformanceDisplay"),
		MobileControlAction.ShowKeyboard => T("ShowKeyboard"),
		MobileControlAction.KeyboardPanel => T("KeyboardPanel"),
		MobileControlAction.MousePanel => T("MousePanel"),
		MobileControlAction.EditCurrentPage => T("EditCurrentPage"),
		MobileControlAction.MouseMiddle => T("MouseMiddleClick"),
		MobileControlAction.MouseLeftAndRight => T("MouseLeftAndRightClick"),
		MobileControlAction.Dash => T("Dash"),
		MobileControlAction.Mount => T("QuickMount"),
		MobileControlAction.QuickPotions => T("QuickPotions"),
		MobileControlAction.Zoom => T("Zoom"),
		MobileControlAction.Map => T("Map"),
		MobileControlAction.MapStyle => T("MapStyle"),
		MobileControlAction.Chat => T("Chat"),
		MobileControlAction.ModKeybind => T("ModKeybind"),
		MobileControlAction.LauncherControl => T("LauncherControl"),
		MobileControlAction.MapAlphaCycle => T("MapAlphaCycle"),
		MobileControlAction.KeyboardKey => T("FullKeyboard"),
		MobileControlAction.RadialMenu => T("RadialMenuAction"),
		_ => action.ToString()
	};
}
