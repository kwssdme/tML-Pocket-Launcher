using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Newtonsoft.Json.Linq;
using Terraria;
using Terraria.GameContent;

namespace MobileJoystick;

internal static class LauncherControlArtwork
{
	private readonly record struct SurfaceKey(long RenderId, Point Size, Vector2 Dimensions, int Sector, int Count, bool Pressed, ControlPlate Plate);
	private sealed record Surface(Texture2D Texture, int PixelCount) {
		internal long LastUsed, Revision;
		internal Vector2 IconOffset;
		internal float IconRadius;
	}
	private readonly record struct ModLabelKey(string Text, int Width, int Height);
	private readonly record struct FittedModLabel(string Line1, string Line2, float Scale, Vector2 Origin1, Vector2 Origin2);
	private static readonly Dictionary<SurfaceKey, Surface> surfaces = new();
	private static readonly Dictionary<ModLabelKey, FittedModLabel> modLabelCache = new();
	private static ReLogic.Graphics.DynamicSpriteFont modLabelFont;
	private static long useCounter;
	private static int cachedPixels;
	internal static void Unload() { foreach (var surface in surfaces.Values) surface.Texture.Dispose(); surfaces.Clear(); ControlPlate.Clear(); modLabelCache.Clear(); modLabelFont = null; cachedPixels = 0; }
	internal static Color ColorValue(JObject data, string key, uint fallback)
	{
		uint value = unchecked((uint)(data.Value<long?>(key) ?? fallback));
		return new Color((byte)(value >> 16), (byte)(value >> 8), (byte)value, (byte)(value >> 24));
	}
	private static Point RasterSize(Vector2 dimensions)
	{
		float ratio = Math.Min(1f, 512 / Math.Max(dimensions.X, dimensions.Y));
		return new Point(Math.Max(1, (int)(dimensions.X * ratio)), Math.Max(1, (int)(dimensions.Y * ratio)));
	}
	private static void Sprite(SpriteBatch batch, Texture2D texture, Vector2 center, Vector2 dimensions, float rotation, Color color)
		=> batch.Draw(texture, center, null, color, MathHelper.ToRadians(rotation), new Vector2(texture.Width, texture.Height) / 2,
			dimensions / new Vector2(texture.Width, texture.Height), SpriteEffects.None, 0);
	private static Surface SurfaceFor(MobileLauncherControl control, Vector2 dimensions, int sector = -1, int count = 8, bool pressed = false, ControlPlate plate = null)
	{
		Point size = RasterSize(dimensions);
		var key = new SurfaceKey(control.RenderId, size, dimensions, sector, count, pressed, plate);
		if (surfaces.TryGetValue(key, out Surface surface) && surface.Revision == control.SurfaceRevision) { surface.LastUsed = ++useCounter; return surface; }
		int width = size.X, height = size.Y;
		// Editor drags change dimensions repeatedly. Bound GPU memory for generated masks.
		while (surface == null && surfaces.Count > 0 && (surfaces.Count >= 256 || cachedPixels + width * height > 16_000_000)) {
			var oldest = surfaces.MinBy(pair => pair.Value.LastUsed);
			cachedPixels -= oldest.Value.PixelCount; oldest.Value.Texture.Dispose(); surfaces.Remove(oldest.Key);
		}
		float footprint = Math.Max(dimensions.X / width, dimensions.Y / height);
		var paint = new RalControlStyle.SurfacePaint(control.Data, dimensions, pressed);
		var pixels = new Color[width * height];
		float radius = Math.Min(dimensions.X, dimensions.Y) * .5f;
		float iconRadius = radius;
		Vector2 iconOffset = Vector2.Zero;
		if (plate != null) {
			(iconOffset, iconRadius) = plate.Rasterize(paint, dimensions, size, pixels);
		} else {
			for (int y = 0; y < height; y++) {
				float v = (y + .5f) / height;
				int row = y * width;
				for (int x = 0; x < width; x++) {
					Vector2 uv = new((x + .5f) / width, v);
					if (sector < 0) pixels[row + x] = paint.Sample(uv, footprint);
					else if (LauncherControlBindings.Sector(uv - new Vector2(.5f), count) != sector) pixels[row + x] = Color.Transparent;
					else pixels[row + x] = Color.White * RalControlStyle.Coverage(paint.Distance(uv), footprint);
				}
			}
		}
		if (surface == null) {
			surfaces[key] = surface = new Surface(new Texture2D(Main.instance.GraphicsDevice, width, height), pixels.Length);
			cachedPixels += pixels.Length;
		}
		surface.Texture.SetData(pixels);
		surface.IconOffset = iconOffset;
		surface.IconRadius = iconRadius;
		surface.LastUsed = ++useCounter;
		surface.Revision = control.SurfaceRevision;
		return surface;
	}
	internal static void DrawSurface(SpriteBatch batch, MobileLauncherControl style, Vector2 center, float radius, Color color, bool pressed, float scale = 1f)
	{
		Vector2 size = new(radius * 2);
		Sprite(batch, SurfaceFor(style, size, pressed: pressed).Texture, center, size * scale, 0, color);
	}

	internal static Color TextureTint(MobileLauncherControl style, Color color) => style == null ? color
		: color.MultiplyRGB(ColorValue(style.Data, "textureTint", 0xffffffff)) * style.Number("textureOpacity", 1);

	internal static Color ArtworkTint(MobileLauncherControl style, Color color)
		=> color.MultiplyRGB(ColorValue(style.Data, "bgColor", 0xffffffff)) * style.Number("opacity", 1);

	internal static bool HasPropertyLabel(MobileCustomControl control, MobileControlAction action, bool image)
	{
		if (control.Kind != MobileCustomControlKind.Button) return false;
		if (action == MobileControlAction.ModKeybind) return !control.HideModKeybindLabel;
		if (image || action is MobileControlAction.Dash or MobileControlAction.PreviousHotbarSlot or MobileControlAction.NextHotbarSlot
			|| LauncherControlBindings.WheelAction(control.Launcher?.String("keycode")) != null) return false;
		var style = control.Launcher ?? control.Appearance;
		if (style == null || style.GameArtwork) return action == MobileControlAction.KeyboardKey;
		if (control.Launcher != null)
			return !string.IsNullOrWhiteSpace(style.String("name")) && action is not (MobileControlAction.MouseMiddle or MobileControlAction.MouseLeftAndRight)
				&& !MobileControlArtwork.ShowLockedTarget(action);
		return action is not (MobileControlAction.Interact or MobileControlAction.Grapple or MobileControlAction.MouseMiddle
			or MobileControlAction.MouseLeftAndRight or MobileControlAction.QuickPotions) && !MobileControlArtwork.ShowLockedTarget(action)
			&& !string.IsNullOrWhiteSpace(control.Name ?? MobileMenuSystem.ActionLabel(action));
	}

	internal static bool DrawGameButton(SpriteBatch batch, MobileControlButton button, Color color, bool pressed)
	{
		var style = button.Launcher ?? button.Appearance;
		if (style?.GameArtwork != true || style.Type is not ("button" or "radialmenu")) return false;
		if (style.Type == "radialmenu" && button.Launcher != null) return false;
		var control = button.CustomControl;
		var action = style.Type == "radialmenu" ? MobileControlAction.RadialMenu : control?.Action ?? button.Action;
		if (button.Launcher != null && style.Type == "button") action = LauncherControlBindings.WheelAction(style.String("keycode")) ?? action;
		if (action == MobileControlAction.LauncherControl && style.String("keycode").StartsWith("ACTION_", StringComparison.Ordinal)
			&& Enum.TryParse(style.String("keycode")[7..], out MobileControlAction bound)) action = bound;
		bool mod = MobileModKeybinds.ButtonKey(action, button.ModKeybind, button.Launcher) != null;
		bool keyboard = action == MobileControlAction.KeyboardKey || style.String("keycode").StartsWith(MobileKeyboardBindings.LauncherPrefix, StringComparison.Ordinal);
		Vector2 size = button.Launcher == null ? new Vector2(button.Radius * 2) : button.Dimensions;
		float radius = Math.Min(size.X, size.Y) * .5f;
		if (radius <= 0) return true;
		float rotation = style.Number("rotation");
		Vector2 center = button.Center;
		bool transform = rotation != 0;
		if (transform) {
			// Both the editor and the HUD use the same screen-space SpriteBatch.
			batch.End();
			var matrix = Matrix.CreateRotationZ(MathHelper.ToRadians(rotation)) * Matrix.CreateTranslation(center.X, center.Y, 0);
			batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None,
				RasterizerState.CullCounterClockwise, null, matrix);
			center = Vector2.Zero;
		}
		try {
			string texture = control?.TextureName ?? button.TextureName;
			if (string.IsNullOrEmpty(texture) && action is (MobileControlAction.PreviousHotbarSlot or MobileControlAction.NextHotbarSlot))
				texture = style.String("nativeTexture");
			if (!style.Flag("paintOverTexture") && !MobileControlArtwork.ShowLockedTarget(action) && CustomControlTextures.Draw(batch, button.CustomTexture,
				center, size, TextureTint(style, color))) return true;
			if (style.GameSurface && size.X == size.Y) {
				var tint = ArtworkTint(style, color);
				if (mod || keyboard) NativeControlTheme.Legacy(batch, string.IsNullOrEmpty(texture) ? "ItemButtonFrame" : texture, center, radius * 2, tint);
				else {
					var bounds = transform ? new Rectangle((int)-radius, (int)-radius, (int)(radius * 2), (int)(radius * 2)) : button.Bounds;
					if (!MobileHudArtwork.DrawToolbar(batch, action, texture, bounds, tint, pressed, transform ? default : button))
						MobileControlArtwork.DrawButton(batch, action, center, radius, tint, textureName: texture, highlighted: pressed && tint == Color.White);
				}
			} else {
				var entry = DefaultControlTextures.FindTexture(texture);
				string background = entry?.Category == "surface" ? texture : MobileControlArtwork.GetButtonBackground(action) ?? "PhoneTealCircle";
				var plate = ControlPlate.Get(pressed ? "PhonePressedCircle" : background);
				var surface = SurfaceFor(style, size, pressed: pressed, plate: plate);
				Sprite(batch, surface.Texture, center, size, 0, color);
				center += surface.IconOffset;
				radius = surface.IconRadius;
				bool chosenIcon = entry != null && entry.Category != "surface" && !MobileControlArtwork.ShowLockedTarget(action)
					&& !MobileControlArtwork.UsesDefaultTexture(texture, MobileJoystickLayout.GetDefaultTexture(action));
				bool drewIcon = chosenIcon && MobileControlArtwork.DrawSelectedIcon(batch, entry, center, radius * (4f / 3f), color);
				if (!drewIcon && action == MobileControlAction.QuickPotions) MobileControlArtwork.DrawPotionIcons(batch, center, radius, color);
				else if (!drewIcon && !mod && !keyboard) {
					var face = new Rectangle((int)(center.X - radius), (int)(center.Y - radius), (int)(2 * radius), (int)(2 * radius));
					if (!MobileHudArtwork.DrawToolbar(batch, action, texture, face, color, pressed, glyphOnly: true)
						&& !(action == MobileControlAction.Interact && MobileInteractionArtwork.DrawTarget(batch, center, radius * 1.35f, color))
						&& !MobileControlArtwork.DrawActionIcon(batch, action, center, radius * (4f / 3f), color))
						NativeControlTheme.Legacy(batch, texture, center, radius * (4f / 3f), color);
				}
			}
			if (keyboard) {
				string binding = style.String("keycode");
				string key = binding.StartsWith(MobileKeyboardBindings.LauncherPrefix, StringComparison.Ordinal)
					? binding[MobileKeyboardBindings.LauncherPrefix.Length..] : control?.KeyboardKey ?? button.KeyboardKey;
				DrawFittedButtonLabel(batch, MobileKeyboardBindings.Label(key), center, new Vector2(radius * 2),
					RalControlStyle.Paint(ColorValue(style.Data, "textColor", 0xffffffff), style.Number("textOpacity", 1)) * (color.A / 255f));
			}
			return true;
		} finally {
			if (transform) {
				batch.End();
				batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise);
			}
		}
	}

	internal static void DrawStyledStick(SpriteBatch batch, MobileLauncherControl style, Vector2 center, float radius, Vector2 offset, Color color, bool pressed,
		MobileJoystickRole role, string textureName)
	{
		if (style.GameSurface) {
			NativeControlTheme.Stick(batch, role, center, radius, offset, ArtworkTint(style, color), pressed, textureName: textureName,
				knobRatio: style.Number("stickKnobSize", .5f), knobOpacity: style.Number("stickOpacity", 1));
			return;
		}
		NativeControlTheme.RalJoystick(batch, center, radius, offset, color, pressed, style.Number("stickKnobSize", .36f),
			ColorValue(style.Data, "bgColor", 0xff2a2a2a), ColorValue(style.Data, "strokeColor", 0xffaaaaaa),
			style.Number("opacity", .35f), style.Number("borderOpacity", .5f), style.Number("stickOpacity", .75f),
			strokeWidth: style.Number("strokeWidth", 1.5f), baseRatio: 1f);
	}

	internal static void DrawStyledButton(SpriteBatch batch, MobileControlButton button, Color color, bool pressed)
	{
		var style = button.Appearance;
		Vector2 center = button.Center;
		float radius = button.Radius;
		DrawSurface(batch, style, center, radius, color, pressed);
		switch (button.Action) {
			case MobileControlAction.Interact:
				if (MobileInteractionArtwork.DrawTarget(batch, center, radius * 1.35f, color)) break;
				goto case MobileControlAction.Grapple;
			case MobileControlAction.Grapple:
			case MobileControlAction.TargetLockToggle when MobileJoystickInput.TargetLockEnabled:
			case MobileControlAction.PreviousHotbarSlot:
			case MobileControlAction.NextHotbarSlot:
			case MobileControlAction.MouseMiddle:
			case MobileControlAction.MouseLeftAndRight:
			case MobileControlAction.Dash:
				MobileControlArtwork.DrawActionIcon(batch, button.Action, center, radius * 1.35f, color);
				break;
			case MobileControlAction.QuickPotions:
				MobileControlArtwork.DrawPotionIcons(batch, center, radius, color);
				break;
			default:
				string label = button.Name ?? MobileMenuSystem.ActionLabel(button.Action);
				var ink = RalControlStyle.Paint(ColorValue(style.Data, "textColor", 0xffffffff), style.Number("textOpacity", .9f)) * (color.A / 255f);
				if (button.Action == MobileControlAction.KeyboardKey)
					DrawFittedButtonLabel(batch, button.Name ?? MobileKeyboardBindings.Label(button.KeyboardKey), center, new Vector2(radius * 2), ink);
				else Label(batch, label, center, new Vector2(radius * 1.75f), ink);
				break;
		}
	}

	internal static bool DrawModButton(SpriteBatch batch, MobileControlButton button, Color color, bool pressed)
	{
		string key = MobileModKeybinds.ButtonKey(button.Action, button.ModKeybind, button.Launcher);
		if (key == null) return false;
		Vector2 size = button.Launcher != null ? button.Dimensions : new Vector2(button.Radius * 2f);
		if (button.Launcher != null) Draw(batch, button, color, selected: pressed, hideLabel: true);
		else if (!DrawGameButton(batch, button, color, pressed) && !CustomControlTextures.Draw(batch, button.CustomTexture, button.Center, size, TextureTint(button.Appearance, color))) {
			if (button.Appearance != null) DrawSurface(batch, button.Appearance, button.Center, button.Radius, color, pressed);
			else NativeControlTheme.Legacy(batch, string.IsNullOrEmpty(button.TextureName) ? "ItemButtonFrame" : button.TextureName,
				button.Center, button.Radius * 2f, pressed ? Color.White : color);
		}
		var control = button.CustomControl;
		var style = button.Launcher ?? button.Appearance;
		bool hide = control?.HideModKeybindLabel == true;
		bool customImage = !string.IsNullOrEmpty(button.CustomTexture) && style?.Flag("paintOverTexture") != true;
		var icon = customImage && string.IsNullOrEmpty(control?.ModIconItem) ? null : ModKeybindArtwork.Resolve(key, control?.ModIconItem);
		float diameter = Math.Min(size.X, size.Y);
		Vector2 offset = new(0, diameter * .12f);
		bool drawn = ModKeybindArtwork.Draw(batch, icon, hide ? button.Center : button.Center - offset,
			new Vector2(diameter * (hide ? .65f : .46f)), Color.White * (color.A / 255f));
		if (hide) return true;
		string label = string.IsNullOrWhiteSpace(button.Name) ? MobileModKeybinds.FunctionName(key) : button.Name.Trim();
		Vector2 center = drawn ? button.Center + offset * 2 : button.Center;
		if (drawn) size = new Vector2(diameter, diameter * .30f);
		Color ink = style == null ? color : RalControlStyle.Paint(ColorValue(style.Data, "textColor", 0xffffffff), style.Number("textOpacity", 1)) * (color.A / 255f);
		if (ink.A > 0) DrawFittedButtonLabel(batch, label, center, size, ink, button.Launcher?.Number("rotation") ?? 0f);
		return true;
	}

	internal static void DrawFittedButtonLabel(SpriteBatch batch, string text, Vector2 center, Vector2 size, Color color, float rotation = 0f)
	{
		if (string.IsNullOrEmpty(text)) return;
		var font = FontAssets.MouseText.Value;
		if (!ReferenceEquals(modLabelFont, font)) {
			modLabelCache.Clear();
			modLabelFont = font;
		}
		if (rotation != 0f) {
			// Text stays upright. Fit its screen-aligned box in the button's local axes.
			float radians = MathHelper.ToRadians(rotation);
			float c = MathF.Abs(MathF.Cos(radians)), s = MathF.Abs(MathF.Sin(radians));
			Vector2 upright = s > c ? new Vector2(size.Y, size.X) : size;
			Vector2 local = new(c * upright.X + s * upright.Y, s * upright.X + c * upright.Y);
			size = upright * Math.Min(size.X / local.X, size.Y / local.Y);
		}
		var key = new ModLabelKey(text, (int)MathF.Floor(size.X), (int)MathF.Floor(size.Y));
		if (!modLabelCache.TryGetValue(key, out FittedModLabel cached)) {
			// Keep even a two-line label inside the inscribed square of a round key.
			// Reserve a pixel on each side for the text outline.
			Vector2 area = Vector2.Max(Vector2.One, new Vector2(key.Width, key.Height) * .70f - new Vector2(2f));
			float Fit(Vector2 measure) => Math.Min(area.X / Math.Max(1, measure.X), area.Y / Math.Max(1, measure.Y));
			Vector2 measure = font.MeasureString(text);
			float scale = Fit(measure);
			string line1 = text, line2 = null;
			if (text.Length > 3 && measure.X * scale > area.X * .99f) {
				// Split near the middle only if two lines are more legible in this icon.
				int mid = text.Length / 2;
				if (char.IsLowSurrogate(text[mid])) mid++;
				string first = text[..mid].TrimEnd();
				string second = text[mid..].TrimStart();
				var two = font.MeasureString(first + "\n" + second);
				float larger = Fit(two);
				if (larger > scale * 1.12f) {
					line1 = first;
					line2 = second;
					scale = larger;
				}
			}
			var firstBounds = GlyphBounds(font, line1);
			float middleY = (firstBounds.Min.Y + firstBounds.Max.Y) * .5f;
			Vector2 origin2 = Vector2.Zero;
			if (line2 != null) {
				var secondBounds = GlyphBounds(font, line2);
				float top = Math.Min(firstBounds.Min.Y, font.LineSpacing + secondBounds.Min.Y);
				float bottom = Math.Max(firstBounds.Max.Y, font.LineSpacing + secondBounds.Max.Y);
				middleY = (top + bottom) * .5f;
				origin2 = new Vector2((secondBounds.Min.X + secondBounds.Max.X) * .5f, middleY - font.LineSpacing);
			}
			Vector2 origin1 = new((firstBounds.Min.X + firstBounds.Max.X) * .5f, middleY);
			cached = new FittedModLabel(line1, line2, scale, origin1, origin2);
			if (modLabelCache.Count >= 256) modLabelCache.Clear();
			modLabelCache[key] = cached;
		}
		Utils.DrawBorderString(batch, cached.Line1, center - cached.Origin1 * cached.Scale, color, cached.Scale);
		if (cached.Line2 != null)
			Utils.DrawBorderString(batch, cached.Line2, center - cached.Origin2 * cached.Scale, color, cached.Scale);
	}

	private static (Vector2 Min, Vector2 Max) GlyphBounds(ReLogic.Graphics.DynamicSpriteFont font, string text)
	{
		Vector2 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
		float x = 0, y = 0;
		bool first = true;
		foreach (char c in text) {
			if (c == '\r') continue;
			if (c == '\n') { x = 0; y += font.LineSpacing; first = true; continue; }
			if (!font.SpriteCharacters.TryGetValue(c, out var glyph)) glyph = font.DefaultCharacterData;
			x += first ? Math.Max(0f, glyph.Kerning.X) : font.CharacterSpacing + glyph.Kerning.X;
			if (!char.IsWhiteSpace(c) && glyph.Glyph.Width > 0 && glyph.Glyph.Height > 0) {
				Vector2 corner = new(x + glyph.Padding.X, y + glyph.Padding.Y);
				min = Vector2.Min(min, corner);
				max = Vector2.Max(max, corner + new Vector2(glyph.Glyph.Width, glyph.Glyph.Height));
			}
			x += glyph.Kerning.Y + glyph.Kerning.Z;
			first = false;
		}
		return float.IsPositiveInfinity(min.X) ? (Vector2.Zero, font.MeasureString(text)) : (min, max);
	}

	internal static void Draw(SpriteBatch batch, MobileControlButton button, Color color, bool selected = false, bool hideLabel = false)
	{
		MobileLauncherControl data = button.Launcher;
		var wheelAction = data.Type == "button" ? LauncherControlBindings.WheelAction(data.String("keycode")) : null;
		bool mouseBinding = data.Type == "button" && data.String("keycode") is "ACTION_MouseMiddle" or "ACTION_MouseLeftAndRight" or "MOUSE_MIDDLE";
		bool dashBinding = data.Type == "button" && data.String("keycode") == "ACTION_Dash";
		bool held = MobileJoystickInput.LauncherHeld(button.Id)
			|| (mouseBinding || button.Action is MobileControlAction.MapAlphaDown or MobileControlAction.MapAlphaUp)
				&& button.Action != MobileControlAction.LauncherControl && MobileJoystickInput.IsActionDown(button.Action);
		bool toggled = MobileJoystickInput.LauncherToggled(button.Id);
		var gesture = MobileJoystickInput.LauncherState(button.Id);
		Vector2 dimensions = button.Dimensions;
		if (selected) color = Color.White;
		Vector2 center = button.Center;
		float rotation = data.Number("rotation");
		bool showLockedTarget = data.Type == "button" && MobileJoystickInput.TargetLockEnabled
			&& (button.Action == MobileControlAction.TargetLockToggle || data.String("keycode") is "ACTION_TargetLockToggle" or "TRIGGER_LockOn");
		if (DrawGameButton(batch, button, color, selected || held || toggled)) return;
		string stateTexture = toggled && button.ToggledCustomTexture != null ? button.ToggledCustomTexture
			: held && button.PressedCustomTexture != null ? button.PressedCustomTexture : button.CustomTexture;
		bool custom = !showLockedTarget && !data.Flag("paintOverTexture")
			&& CustomControlTextures.Draw(batch, stateTexture, center, dimensions, TextureTint(data, held || toggled ? Color.White : color), rotation);
		if (!custom && data.GameSurface && data.Type == "radialmenu")
			MobileControlArtwork.DrawButton(batch, MobileControlAction.RadialMenu, center, Math.Min(dimensions.X, dimensions.Y) / 2, ArtworkTint(data, color), textureName: button.CustomControl?.TextureName);
		else if (!custom && data.Type != "joystick")
			Sprite(batch, SurfaceFor(data, dimensions, pressed: held || toggled).Texture, center, dimensions, rotation, color);
		if (showLockedTarget)
			MobileControlArtwork.DrawActionIcon(batch, MobileControlAction.TargetLockToggle, center, Math.Min(dimensions.X, dimensions.Y) * .675f, color);
		else if (!custom && wheelAction.HasValue) {
			string texture = data.String("nativeTexture");
			float size = Math.Min(dimensions.X, dimensions.Y);
			var entry = DefaultControlTextures.FindTexture(texture);
			bool drawn = entry != null && DefaultControlTextures.TryDraw(batch, texture, center, size, color);
			if (!drawn || entry.Category == "surface")
				MobileControlArtwork.DrawActionIcon(batch, wheelAction.Value, center, size * .675f, color);
		}
		else if (!custom && dashBinding)
			MobileControlArtwork.DrawActionIcon(batch, MobileControlAction.Dash, center, Math.Min(dimensions.X, dimensions.Y) * .675f, color);
		else if (!custom && mouseBinding) {
			var action = data.String("keycode") == "ACTION_MouseLeftAndRight" ? MobileControlAction.MouseLeftAndRight : MobileControlAction.MouseMiddle;
			MobileControlArtwork.DrawActionIcon(batch, action, center, Math.Min(dimensions.X, dimensions.Y) * .72f, color);
		}
		else if (!custom && data.String("nativeTexture") is { Length: > 0 } nativeTexture && data.Type != "joystick")
			NativeControlTheme.Legacy(batch, nativeTexture, center, Math.Min(dimensions.X, dimensions.Y), color);
		else if (!custom && !data.GameSurface && data.Type == "radialmenu" && gesture == null && !selected)
			NativeControlTheme.Legacy(batch, "PhoneRadialGlyph", center, Math.Min(dimensions.X, dimensions.Y) * .7f, color);
		if (!custom && data.Type == "joystick") {
			float radius = Math.Min(dimensions.X, dimensions.Y) / 2;
			Vector2 displacement = gesture?.Offset ?? Vector2.Zero;
			if (displacement.LengthSquared() > .75f * .75f) displacement = Vector2.Normalize(displacement) * .75f;
			displacement = Vector2.Transform(displacement, Matrix.CreateRotationZ(MathHelper.ToRadians(rotation)));
			if (data.GameSurface) {
				DrawStyledStick(batch, data, center, radius, displacement, color, held, button.CustomControl?.JoystickRole ?? MobileJoystickRole.Move, button.CustomControl?.TextureName);
				return;
			}
			Color bg = ColorValue(data.Data, "bgColor", 0xFF2A2A2A), stroke = ColorValue(data.Data, "strokeColor", 0xFFAAAAAA);
			bool userStroke = stroke.A > 0;
			NativeControlTheme.RalJoystick(batch, center, radius, displacement, color, held, data.Number("stickKnobSize", .4f),
				bg, userStroke ? stroke : RalControlStyle.Dark(bg) ? Color.White : Color.Black,
				data.Number("opacity", .35f), userStroke ? data.Number("borderOpacity", .5f) : data.Number("opacity", .35f) * .3f,
				data.Number("stickOpacity", .7f), strokeWidth: userStroke ? data.Number("strokeWidth", 1.5f) : 1.5f);
		}
		if (selected && data.Type == "radialmenu")
			DrawExpandedMenu(batch, button, color, RadialPose.Expanded);
		if (!custom && data.Type == "dpad") DrawDPadGrid(batch, button, data, gesture, color);
		if (!custom && data.Type == "mousewheel") DrawMouseWheelGlyphs(batch, data, center, dimensions, rotation, color);
		string text = data.Type == "text" ? data.String("displayText")
			: data.Type == "button" && !mouseBinding && !dashBinding && !wheelAction.HasValue && !showLockedTarget ? data.String("name") : "";
		if (!hideLabel && !custom && !string.IsNullOrWhiteSpace(text)) {
			var ink = RalControlStyle.Paint(ColorValue(data.Data, "textColor", 0xFFFFFFFF), data.Number("textOpacity", .9f)) * (color.A / 255f);
			if (data.String("keycode").StartsWith(MobileKeyboardBindings.LauncherPrefix, StringComparison.Ordinal))
				DrawFittedButtonLabel(batch, text, center, dimensions, ink, rotation);
			else Label(batch, text, center, dimensions * .8f, ink);
		}
	}
	// RAL draws a 3x3 grid and highlights the active cell with activeColor.
	private static void DrawDPadGrid(SpriteBatch batch, MobileControlButton button, MobileLauncherControl data,
		MobileJoystickInput.LauncherGesture gesture, Color color)
	{
		Vector2 dimensions = button.Dimensions;
		float rotation = MathHelper.ToRadians(data.Number("rotation"));
		Vector2 Rotate(Vector2 local) => button.Center + Vector2.Transform(local, Matrix.CreateRotationZ(rotation));
		var pixel = TextureAssets.MagicPixel.Value;
		void Quad(Vector2 localCenter, Vector2 size, Color tint)
			=> batch.Draw(pixel, Rotate(localCenter), new Rectangle(0, 0, 1, 1), tint, rotation,
				new Vector2(.5f), size, SpriteEffects.None, 0);
		int mask = gesture?.DPadMask ?? 0;
		if (mask != 0) {
			int column = (mask & 2) != 0 ? 2 : (mask & 8) != 0 ? 0 : 1;
			int row = (mask & 4) != 0 ? 2 : (mask & 1) != 0 ? 0 : 1;
			Color active = ColorValue(data.Data, "activeColor", 0xCCFFFFFF);
			Quad(new Vector2((column - 1) * dimensions.X / 3, (row - 1) * dimensions.Y / 3),
				dimensions / 3, RalControlStyle.Paint(active, Math.Max(data.Number("opacity", .35f), 100 / 255f)) * (color.A / 255f));
		}
		float strokeWidth = Math.Max(1f, data.Number("strokeWidth", 1.5f));
		Color line = RalControlStyle.Paint(ColorValue(data.Data, "strokeColor", 0xFFAAAAAA),
			data.Number("borderOpacity", .5f)) * (color.A / 255f);
		for (int i = -1; i <= 1; i += 2) {
			Quad(new Vector2(i * dimensions.X / 6, 0), new Vector2(strokeWidth, dimensions.Y), line);
			Quad(new Vector2(0, i * dimensions.Y / 6), new Vector2(dimensions.X, strokeWidth), line);
		}
		if (data.Flag("showLabels")) {
			Color ink = RalControlStyle.Paint(ColorValue(data.Data, "textColor", 0xFFFFFFFF),
				data.Number("textOpacity", .9f)) * (color.A / 255f);
			string[] labels = { "^", ">", "v", "<" };
			Vector2[] spots = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };
			for (int i = 0; i < 4; i++)
				Label(batch, labels[i], Rotate(spots[i] * dimensions / 3), dimensions / 3, ink);
		}
	}

	private static void DrawMouseWheelGlyphs(SpriteBatch batch, MobileLauncherControl data, Vector2 center,
		Vector2 dimensions, float rotation, Color color)
	{
		bool horizontal = data.String("orientation", "VERTICAL") == "HORIZONTAL";
		Vector2 axis = Vector2.Transform(horizontal ? Vector2.UnitX : Vector2.UnitY,
			Matrix.CreateRotationZ(MathHelper.ToRadians(rotation)));
		float size = Math.Min(dimensions.X, dimensions.Y) * .55f;
		float reach = (horizontal ? dimensions.X : dimensions.Y) * .26f;
		// Up/left scrolls up in RAL, matching the wheel-up glyph placement.
		MobileControlArtwork.DrawActionIcon(batch, MobileControlAction.PreviousHotbarSlot, center - axis * reach, size, color);
		MobileControlArtwork.DrawActionIcon(batch, MobileControlAction.NextHotbarSlot, center + axis * reach, size, color);
	}

	// Draw after the other HUD controls so the expanded menu stays above
	// neighboring buttons. The editor requests a stationary expanded pose.
	internal static void DrawExpandedMenu(SpriteBatch batch, MobileControlButton button, Color color, RadialPose pose)
	{
		var data = button.Launcher;
		var center = button.Center;
		var dimensions = button.Dimensions;
		int count = (int)data.Number("sectorCount", 8);
		float rotation = data.Number("rotation");
		float radians = MathHelper.ToRadians(rotation);
		float scale = data.Number("expandedScale", 2.5f);
		float size = Math.Min(dimensions.X, dimensions.Y);
		float diameter = pose.Diameter(size, size * scale);
		Vector2 expanded = dimensions * pose.Diameter(1f, scale);
		bool pixel = data.GameSurface && RadialArtwork.Available;
		bool pe = data.GameSurface && UiTextureAssets.UseMobileTextures;
		Color tint = color * pose.Opacity;
		if (pixel)
			RadialArtwork.Draw(batch, center, diameter, ArtworkTint(data, tint), pose, count, radians, data, size);
		else if (pe)
			NativeControlTheme.PeRadial(batch, center, diameter, size / 2, ArtworkTint(data, tint), pose.Selected < 0);
		else if (data.GameSurface)
			NativeControlTheme.Radial(batch, center, diameter / (2 * RadialLayout.Expansion), ArtworkTint(data, tint));
		else
			Sprite(batch, SurfaceFor(data, dimensions).Texture, center, expanded, rotation, tint);
		if (!pixel && pose.Selected >= 0) {
			Surface highlight = SurfaceFor(data, dimensions * scale, sector: pose.Selected, count: count);
			Color fill = ColorValue(data.Data, "selectedColor", 0x99FFFFFF);
			Sprite(batch, highlight.Texture, center, expanded, rotation, RalControlStyle.Paint(fill, fill.A / 255f * pose.Opacity));
		}
		var sectors = data.Data["sectors"] as JArray;
		float distance = RadialLayout.Orbit(size, scale, pose.Travel);
		float iconSize = Math.Min(size * .65f, size * scale * Math.Min(.185f, 1.6f / count)) * pose.IconScale;
		float cellSize = Math.Min(size * .7f, size * scale * 1.68f / count) * pose.IconScale;
		bool lines = !pixel && data.Flag("showDividers", true);
		Color line = lines ? ColorValue(data.Data, "dividerColor", 0x66FFFFFF) : default;
		for (int i = 0; i < count; i++) {
			float angle = i * MathHelper.TwoPi / count + radians;
			Vector2 position = center + new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * distance;
			if (pose.Symbols > 0 && sectors != null && i < sectors.Count) {
				string code = sectors[i].Value<string>("keycode");
				bool mod = MobileModKeybinds.IsModTrigger(code);
				Color ink = (pose.Selected == i ? Color.White : color) * pose.Symbols;
				if (pixel && code == "UNKNOWN") ink *= .45f;
				bool drawn = mod && ModKeybindArtwork.DrawRadialIcon(batch, code[8..], position, iconSize, ink);
				string label = sectors[i].Value<string>("label");
				if (!drawn && data.GameSurface && string.IsNullOrEmpty(label) && code?.StartsWith("ACTION_", StringComparison.Ordinal) == true
					&& Enum.TryParse(code.AsSpan(7), out MobileControlAction action))
					drawn = MobileControlArtwork.DrawActionIcon(batch, action, position, iconSize, ink);
				if (!drawn && !(mod && button.CustomControl?.HideModKeybindLabel == true))
					Label(batch, string.IsNullOrEmpty(label) ? (i + 1).ToString() : label, position, new Vector2(cellSize), ink);
			}
			if (lines)
				batch.Draw(TextureAssets.MagicPixel.Value, center, new Rectangle(0, 0, 1, 1),
					RalControlStyle.Paint(line, line.A / 255f * pose.Opacity), angle + MathHelper.Pi / count - MathHelper.PiOver2,
					Vector2.Zero, new Vector2(diameter / 2, 1), SpriteEffects.None, 0);
		}
	}
	internal static void Label(SpriteBatch batch, string text, Vector2 center, Vector2 dimensions, Color color)
	{
		Vector2 measure = FontAssets.MouseText.Value.MeasureString(text);
		float scale = Math.Min(.8f, Math.Min(dimensions.X / Math.Max(1, measure.X), dimensions.Y / Math.Max(1, measure.Y)));
		Utils.DrawBorderString(batch, text, center, color, scale, .5f, .5f);
	}
}
