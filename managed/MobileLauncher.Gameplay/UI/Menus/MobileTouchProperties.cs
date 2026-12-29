using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria.GameInput;
using Terraria.ModLoader;

namespace MobileJoystick;

public partial class MobileMenuSystem
{
	private Rectangle EditorScreenAt(float x, float y, float width, float height)
	{
		return new(touchEditorPanel.X + (int)(x * toolbarPixels), touchEditorPanel.Y + (int)(y * toolbarPixels),
			Math.Max(1, (int)(width * toolbarPixels)), Math.Max(1, (int)(height * toolbarPixels)));
	}

	private MobileCustomControl SelectedCustomControl()
		=> editorDraft?.Controls?.FirstOrDefault(control => control.Id == selectedControlId);

	private Vector2? propertyPosition;

	private static MobileControlAction? DevicePanelAction(MobileCustomControl control)
	{
		if (control.Kind != MobileCustomControlKind.Button) return null;
		var action = EditorBinding(control, -1).Action;
		return action is MobileControlAction.KeyboardPanel or MobileControlAction.MousePanel ? action : null;
	}

	private Rectangle CustomPropertyBounds(MobileCustomControl control) => CustomPropertyBounds(control, out _);

	private Rectangle CustomPropertyBounds(MobileCustomControl control, out float s)
	{
		const int designWidth = ControlPropertyLayout.Width;
		int designHeight = new ControlPropertyLayout(control, DevicePanelAction(control), ModNameKey(control) != null).Height;
		int gap = PropertyEdgeGap();
		int availableWidth = Math.Max(1, PlayerInput.RealScreenWidth - 2 * gap);
		int availableHeight = Math.Max(1, PlayerInput.RealScreenHeight - 2 * gap);
		s = Math.Min(layout.Scale, Math.Min(availableWidth / (float)designWidth, availableHeight / (float)designHeight));
		int width = Math.Clamp((int)(designWidth * s), 1, availableWidth);
		int height = Math.Clamp((int)(designHeight * s), 1, availableHeight);
		if (editorSizing) return propertyStartPanel;
		if (!editorControls.TryGetValue(control.Id, out var button)) return Rectangle.Empty;
		float radius = button.Radius * (control.Kind == MobileCustomControlKind.RadialMenu ? 2.8f : 1f);
		if (propertyPosition is Vector2 location) {
			int travelX = Math.Max(0, PlayerInput.RealScreenWidth - width - 2 * gap);
			int travelY = Math.Max(0, PlayerInput.RealScreenHeight - height - 2 * gap);
			return new Rectangle(gap + (int)MathF.Round(location.X * travelX), gap + (int)MathF.Round(location.Y * travelY), width, height);
		}
		int reach = (int)MathF.Ceiling(radius) + gap;
		var occupied = new Rectangle((int)button.Center.X - reach, (int)button.Center.Y - reach, 2 * reach, 2 * reach);
		var toolbar = EditorScreenAt(-120, 0, 742, 244);
		toolbar.Inflate(gap, gap);
		return ControlPropertyLayout.Place(new Rectangle(gap, gap, availableWidth, availableHeight), occupied, toolbar, width, height);
	}

	private Rectangle PropertyAt(Rectangle panel, float x, float y, float width, float height)
		=> PropertyAt(panel, x, y, width, height, layout.Scale);

	private static Rectangle PropertyAt(Rectangle panel, float x, float y, float width, float height, float scale) => new(
		panel.X + (int)(x * scale), panel.Y + (int)(y * scale),
		Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)));

	private int PropertyEdgeGap() => Math.Min(Math.Max(4, (int)(8 * layout.Scale)),
		Math.Max(0, (Math.Min(PlayerInput.RealScreenWidth, PlayerInput.RealScreenHeight) - 1) / 2));

	private static string JoystickRoleLabel(MobileJoystickRole role) => role switch {
		MobileJoystickRole.Move => T("Move"), MobileJoystickRole.Aim => T("Aim"),
		MobileJoystickRole.Grapple => T("GrappleAim"), _ => T("Unbound") };

	private void DrawCustomProperties(SpriteBatch sb, int width, int height)
	{
		MobileCustomControl control = SelectedCustomControl();
		if (control == null || touchEditorView != TouchEditorView.Edit) return;
		Rectangle panel = CustomPropertyBounds(control, out float propertyScale);
		var normalLayout = layout;
		layout = new MobileMenuLayout(normalLayout, propertyScale);
		try { DrawCustomPropertyPanel(sb, width, height, control, panel); }
		finally { layout = normalLayout; }
	}

	private float DrawPropertyTrack(SpriteBatch sb, Rectangle panel, int y, string key, float value, float min, float max)
	{
		Rectangle track = PropertyAt(panel, 122, y, 214, 32);
		Rectangle rail = new(track.X, track.Center.Y - (int)(7 * layout.Scale), track.Width, (int)(14 * layout.Scale));
		MobileMenuFrame.Draw(sb, Texture("EditorSliderTrack"), rail, Color.White, layout.Scale, 6);
		int w = Math.Max(1, (int)(25 * layout.Scale)), h = Math.Max(1, (int)(32 * layout.Scale));
		float amount = max > min ? Math.Clamp((value - min) / (max - min), 0f, 1f) : 0f;
		Rectangle knob = new(track.X + (int)(amount * track.Width) - w / 2, track.Center.Y - h / 2, w, h);
		if (PropertySliderHeld(key, track, knob)) {
			amount = Math.Clamp((PropertyPointer.X - track.X) / track.Width, 0f, 1f);
			value = MathHelper.Lerp(min, max, amount);
			knob.X = track.X + (int)(amount * track.Width) - w / 2;
			consumed = true;
		}
		sb.Draw(Texture("PlayerSliderKnob"), knob, Color.White);
		return value;
	}

	private int DrawPercentPropertyRow(SpriteBatch sb, Rectangle panel, int y, string key, int value, int min, int max)
	{
		DrawEditorSurface(sb, PropertyAt(panel, 10, y, 420, 42), true);
		int next = (int)MathF.Round(DrawPropertyTrack(sb, panel, y + 5, key, value, min, max));
		Label(sb, T(key), PropertyAt(panel, 10, y, 102, 42), .68f, true);
		Label(sb, $"{next}%", PropertyAt(panel, 350, y, 80, 42), .68f, true);
		if (next != value) propertyValueChanged = true;
		return next;
	}

	private void DrawCustomPropertyPanel(SpriteBatch sb, int width, int height, MobileCustomControl control, Rectangle panel)
	{
		DrawEditorPanel(sb, panel);
		if (DrawPropertyHeader(sb, panel, control)) return;
		int header = (int)(ControlPropertyLayout.Header * layout.Scale);
		panel.Y += header;
		panel.Height -= header;
		DrawEditorSurface(sb, PropertyAt(panel, 10, 8, 420, 46), true);
		var (value, minimum, maximum) = EditorSizeRange(control, width, height);
		Rectangle doubleSize = PropertyAt(panel, 350, 8, 80, 46);
		DrawEditorSurface(sb, doubleSize, EditorPressed(doubleSize));
		Label(sb, "1× / 2×", doubleSize, .65f, true);
		if (Hit(doubleSize)) {
			float target = Math.Clamp(value < 1.99f ? 2f : 1f, minimum, maximum);
			if (MobileJoystickLayout.IsHotbarButton(editorDraft, control)) {
				PlaceEditorHotbar(MobileJoystickLayout.CreateHotbarLayout(MobileJoystickConfig.Instance, width, height).Center, target, width, height);
			} else control.Size = target;
			ConstrainCustomControl(control, width, height);
			RecordCustomEdit();
		}
		bool wasSizing = editorSizing;
		float size = DrawPropertyTrack(sb, panel, 15, "Size", value, minimum, maximum);
		bool hotbar = MobileJoystickLayout.IsHotbarButton(editorDraft, control);
		if (!wasSizing && editorSizing) editorControlStartCenter = hotbar
			? MobileJoystickLayout.CreateHotbarLayout(MobileJoystickConfig.Instance, width, height).Center : editorControls[control.Id].Center;
		if (Math.Abs(value - size) > .001f) {
			if (hotbar) PlaceEditorHotbar(editorControlStartCenter, size, width, height);
			else {
				control.Size = size;
				MobileJoystickLayout.SetCustomControlCenter(MobileJoystickConfig.Instance, editorDraft, control, width, height, editorControlStartCenter);
			}
			propertyValueChanged = true;
			value = size;
		}
		Label(sb, T("SizeLabel") + $" {value:0.##}×", PropertyAt(panel, 10, 8, 102, 46), .68f, true);

		var deviceAction = DevicePanelAction(control);
		string modKey = ModNameKey(control);
		var rows = new ControlPropertyLayout(control, deviceAction, modKey != null);
		if (deviceAction is { } device) {
			bool keyboard = device == MobileControlAction.KeyboardPanel;
			string key = keyboard ? "KeyboardPanelSize" : "MousePanelSize";
			float current = InputDeviceHud.GetPanelScale(editorDraft, keyboard);
			DrawEditorSurface(sb, PropertyAt(panel, 10, 58, 420, 42), true);
			float next = DrawPropertyTrack(sb, panel, 63, key, current, minimum, maximum);
			Label(sb, T(key), PropertyAt(panel, 10, 58, 102, 42), .68f, true);
			Label(sb, $"{next:0.##}×", PropertyAt(panel, 350, 58, 80, 42), .68f, true);
			if (Math.Abs(next - current) > .001f) {
				if (keyboard) editorDraft.KeyboardPanelScale = next;
				else editorDraft.MousePanelScale = next;
				propertyValueChanged = true;
			}
			if (keyboard) {
				editorDraft.KeyboardPanelOpacity = DrawPercentPropertyRow(sb, panel, 106, "KeyboardPanelOpacity", editorDraft.KeyboardPanelOpacity, 0, 100);
			} else {
				editorDraft.MousePanelSensitivity = DrawPercentPropertyRow(sb, panel, 106, "MousePanelSensitivity", editorDraft.MousePanelSensitivity, 1, 200);
				editorDraft.MousePanelOpacity = DrawPercentPropertyRow(sb, panel, 154, "MousePanelOpacity", editorDraft.MousePanelOpacity, 0, 100);
			}
			var panelColor = editorDraft.GetPanelColor(keyboard);
			int colorY = keyboard ? 154 : 202;
			Rectangle colorRow = PropertyAt(panel, 10, colorY, 420, 42);
			DrawPropertyRow(sb, panel, colorY, 42, T(keyboard ? "KeyboardPanelColor" : "MousePanelColor"));
			Label(sb, PanelColorLabel(panelColor), PropertyAt(panel, 212, colorY, 160, 42), .68f, right: true);
			DrawEditorDropdownArrow(sb, colorRow);
			if (Hit(colorRow)) touchEditorView = TouchEditorView.PanelColorPicker;
		}
		if (modKey != null) DrawModNameRow(sb, control, modKey, panel);
		if (modKey != null || control.Kind == MobileCustomControlKind.RadialMenu) {
			bool hide = DrawCustomToggleRow(sb, panel, rows.InventoryY - 48, "HideModKeybindLabel", "Settings", control.HideModKeybindLabel);
			if (hide != control.HideModKeybindLabel) { control.HideModKeybindLabel = hide; RecordCustomEdit(); }
		}
		bool showInInventory = MobileJoystickInput.InventoryVisibilitySetting(control);
		bool show = DrawCustomToggleRow(sb, panel, rows.InventoryY, "ShowInInventory", "BackpackIcon", showInInventory);
		if (show != showInInventory) {
			control.ShowInInventory = show;
			RecordCustomEdit();
		}

		int firstRow = rows.BindingY;
		if (control.Launcher != null) {
			if (control.Launcher.Type == "button") {
				var (action, key) = EditorBinding(control, -1);
				Rectangle binding = PropertyAt(panel, 10, firstRow, 420, 42);
				string label = action == MobileControlAction.LauncherControl ? key : CustomBindingLabel(action, key, key, control.AdditionalModKeybinds);
				DrawPropertyActionRow(sb, binding, label, action);
				if (Hit(binding)) OpenBindingPicker(-1);
			}
			else if (control.Launcher.Type == "dpad") {
				for (int i = 0; i < 4; i++) {
					var (action, key) = EditorBinding(control, i);
					Rectangle binding = PropertyAt(panel, 10, firstRow + i * 42, 420, 38);
					string label = action == MobileControlAction.LauncherControl ? key
						: CustomBindingLabel(action, key, key, control.AdditionalKeys(i));
					DrawPropertyActionRow(sb, binding, label, action, i + 1);
					if (Hit(binding)) OpenBindingPicker(i);
				}
			}
			DrawCustomDeleteRow(sb, panel, rows.DeleteY, 42);
		}
		else if (control.Kind == MobileCustomControlKind.Button) {
			Rectangle action = PropertyAt(panel, 10, firstRow, 420, 42);
			DrawPropertyActionRow(sb, action, CustomBindingLabel(control.Action, control.ModKeybind, control.KeyboardKey, control.AdditionalModKeybinds), control.Action);
			if (Hit(action)) OpenBindingPicker(-1);
			DrawCustomDeleteRow(sb, panel, rows.DeleteY, 42);
		}
		else if (control.Kind == MobileCustomControlKind.Joystick) {
			Rectangle role = PropertyAt(panel, 10, firstRow, 420, 42);
			DrawPropertyRow(sb, panel, firstRow, 42, T("JoystickRole"));
			Label(sb, JoystickRoleLabel(control.JoystickRole),
				PropertyAt(panel, 260, firstRow, 158, 42), .7f, true, Color.White);
			if (Hit(role)) {
				bool usesDefaultKnob = NativeControlTheme.UsesDefaultKnob(control.JoystickRole, control.TextureName);
				control.JoystickRole = (MobileJoystickRole)(((int)control.JoystickRole + 1) % Enum.GetValues<MobileJoystickRole>().Length);
				if (usesDefaultKnob)
					control.TextureName = control.JoystickRole == MobileJoystickRole.Move ? "JoystickKnob" : "AttackAimUse";
				RecordCustomEdit();
			}
			DrawCustomDeleteRow(sb, panel, rows.DeleteY, 42);
		}
		else {
			for (int i = 0; i < 4; i++) {
				Rectangle action = PropertyAt(panel, 10, firstRow + i * 42, 420, 38);
				MobileControlAction bound = control.RadialActions != null && i < control.RadialActions.Count ? control.RadialActions[i] : MobileControlAction.Unbound;
				DrawPropertyActionRow(sb, action, CustomBindingLabel(bound, control.RadialModKeybinds.ElementAtOrDefault(i), control.RadialKeyboardKeys.ElementAtOrDefault(i), control.AdditionalKeys(i)), bound, i + 1);
				if (Hit(action)) OpenBindingPicker(i);
			}
			int deleteY = rows.DeleteY;
			if (ImproveGameKeybinds.CanApplyImproveGameRadial(control)) {
				Rectangle preset = PropertyAt(panel, 206, deleteY, 224, 42);
				DrawEditorSurface(sb, preset);
				Label(sb, T("ImproveGamePreset"), preset, .68f, true);
				if (Hit(preset)) {
					ImproveGameKeybinds.ApplyImproveGameRadial(control);
					RecordCustomEdit();
				}
				DrawCustomDeleteRow(sb, panel, deleteY, 42, 190);
			}
			else DrawCustomDeleteRow(sb, panel, deleteY, 42);
		}
		var more = new Rectangle(panel.X + (int)(10 * layout.Scale), panel.Bottom - (int)(50 * layout.Scale),
		    (int)(420 * layout.Scale), (int)(42 * layout.Scale));
		var neighbor = FindMergeableButton(control, width, height);
		if (neighbor != null) {
			more.Width = (int)(204 * layout.Scale);
			var merge = PropertyAt(panel, 222, (panel.Height / layout.Scale) - 50, 208, 42);
			DrawEditorSurface(sb, merge);
			Label(sb, T("MergeDoubleSize"), merge, .68f, true);
			if (Hit(merge)) {
				control.Size = Math.Min(MobileCustomControls.MaximumSize, control.Size * 2);
				editorDraft.Controls.Remove(neighbor);
				ConstrainCustomControl(control, width, height);
				RecordCustomEdit();
			}
		}
		DrawEditorSurface(sb, more);
		Label(sb, T("MoreControlProperties"), more, .7f, true);
		if (Hit(more)) {
			Vector2 center = MobileJoystickLayout.GetCustomControlCenter(control, width, height, EditorDimensions(control, width, height));
			detailPosition = new Vector2(center.X < width * .5f ? 1f : 0f, 1f);
			propertyPage = propertyVertex = 0;
			modIconChoices = null;
			touchEditorView = TouchEditorView.Properties;
		}

	}

	private MobileCustomControl FindMergeableButton(MobileCustomControl control, int width, int height)
	{
		if (control.Kind != MobileCustomControlKind.Button) return null;
		var binding = EditorBinding(control, -1);
		if (binding.Action == MobileControlAction.Unbound) return null;
		(Vector2 Center, Vector2 HalfSize) Bounds(MobileCustomControl button) {
			var size = EditorDimensions(button, width, height);
			return (MobileJoystickLayout.GetCustomControlCenter(button, width, height, size), size * .5f);
		}
		var selected = Bounds(control);
		foreach (var other in editorDraft.Controls) {
			if (other == control || other.Kind != MobileCustomControlKind.Button || EditorBinding(other, -1) != binding
				|| !(control.AdditionalKeys(-1) ?? new()).SequenceEqual(other.AdditionalKeys(-1) ?? new())
				|| control.ShowInInventory != other.ShowInInventory
				|| control.ModUiLayer != other.ModUiLayer
				|| binding.Action == MobileControlAction.ModKeybind && !(control.AdditionalModKeybinds ?? new()).ToHashSet().SetEquals(other.AdditionalModKeybinds ?? new())
				|| (control.Launcher?.Flag("isToggle") == true) != (other.Launcher?.Flag("isToggle") == true)) continue;
			var candidate = Bounds(other);
			var range = selected.HalfSize + candidate.HalfSize;
			if (Math.Abs(selected.Center.X - candidate.Center.X) <= range.X && Math.Abs(selected.Center.Y - candidate.Center.Y) <= range.Y) return other;
		}
		return null;
	}

	private bool DrawCustomToggleRow(SpriteBatch sb, Rectangle panel, int y, string label, string glyph, bool enabled)
	{
		Rectangle row = PropertyAt(panel, 10, y, 420, 42);
		DrawEditorSurface(sb, row, true);
		NativeControlTheme.Glyph(sb, glyph, new Vector2(row.X + 24 * layout.Scale, row.Center.Y), 28 * layout.Scale, Color.White);
		Label(sb, T(label), PropertyAt(panel, 54, y, 220, 42), .68f);
		MobileMenuFrame.ToggleBounds(row, layout.Scale, out Rectangle off, out Rectangle on);
		MobileMenuFrame.Draw(sb, Texture("EditorButton"), new Rectangle(off.X, off.Y, off.Width + on.Width, off.Height), Color.White, layout.Scale, 8);
		MobileMenuFrame.Draw(sb, Texture(enabled ? "ToggleOn" : "ToggleOff"), enabled ? on : off, Color.White, layout.Scale, 8);
		Label(sb, T("Off"), off, .65f, true, enabled ? Color.Gray : Color.White);
		Label(sb, T("On"), on, .65f, true, enabled ? Color.White : Color.Gray);
		if (Hit(off)) return false;
		if (Hit(on)) return true;
		return enabled;
	}

	private void DrawPropertyRow(SpriteBatch sb, Rectangle panel, int y, int height, string text)
	{
		Rectangle row = PropertyAt(panel, 10, y, 420, height);
		DrawEditorSurface(sb, row, true);
		Label(sb, text, PropertyAt(panel, 22, y, 180, height), .68f, false);
	}

	private void DrawPropertyActionRow(SpriteBatch sb, Rectangle row, string text, MobileControlAction action, int slot = -1)
	{
		DrawEditorSurface(sb, row, true);
		Texture2D icon = action == MobileControlAction.Unbound ? Texture("EditorUnbound") : ControlTexture(MobileJoystickLayout.GetDefaultTexture(action));
		if (!MobileControlArtwork.DrawActionIcon(sb, action, new Vector2(row.X + 24 * layout.Scale, row.Center.Y), 28 * layout.Scale, Color.White) && icon != null) {
			int size = Math.Max(18, (int)(28 * layout.Scale));
			sb.Draw(icon, new Rectangle(row.X + (int)(10 * layout.Scale), row.Center.Y - size / 2, size, size), Color.White);
		}
		if (slot >= 0) Label(sb, slot.ToString(), new Rectangle(row.X + (int)(48 * layout.Scale), row.Y, (int)(40 * layout.Scale), row.Height), .66f);
		int inset = slot >= 0 ? 88 : 44;
		Label(sb, text, new Rectangle(row.X + (int)(inset * layout.Scale), row.Y, row.Width - (int)((inset + 56) * layout.Scale), row.Height), .66f, right: true);
		DrawEditorDropdownArrow(sb, row);
	}

	private void DrawCustomDeleteRow(SpriteBatch sb, Rectangle panel, int y, int height, int width = 420)
	{
		Rectangle row = PropertyAt(panel, 10, y, width, height);
		DrawEditorSurface(sb, row, true);
		int size = Math.Max(20, (int)(28 * layout.Scale));
		NativeControlTheme.Glyph(sb, "Trash", new Vector2(row.X + 14 * layout.Scale + size / 2f, row.Center.Y), size, Color.White);
		Label(sb, T("DeleteControl"), new Rectangle(row.X + (int)(48 * layout.Scale), row.Y, row.Width - (int)(58 * layout.Scale), row.Height), .68f, true);
		if (Hit(row)) DeleteSelectedControl();
	}

	private (float Value, float Minimum, float Maximum) EditorSizeRange(MobileCustomControl control, int width, int height)
	{
		if (!MobileJoystickLayout.IsHotbarButton(editorDraft, control))
			return (control.Size, MobileCustomControls.MinimumSize, MobileCustomControls.MaximumSize);
		var config = MobileJoystickConfig.Instance;
		var group = MobileJoystickLayout.CreateHotbarLayout(config, width, height, false).Bounds;
		float maximum = MobileInterfaceLayoutProfile.MaximumScaleFor(group, new Rectangle(0, 0, width, height));
		return (Math.Min(maximum, config.HotbarMode.Placement(editorHotbarProfile)?.Scale ?? 1f), .5f, maximum);
	}
}
