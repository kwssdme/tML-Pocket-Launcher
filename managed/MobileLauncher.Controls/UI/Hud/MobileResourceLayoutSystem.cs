using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoMod.Cil;
using Terraria;
using Terraria.GameContent.UI.ResourceSets;
using Terraria.GameInput;
using Terraria.ModLoader;

namespace MobileJoystick;

// Reserve space for the toolbar while keeping vanilla resource styles and overlays.
public class MobileResourceLayoutSystem : MobileSystem
{
	private static bool drawingHudBuffs;
	private static bool HudLayoutEnabled => MobileJoystickInput.EnabledThisFrame || MobileMenuSystem.DrawingEditorHud;
	private static bool ReserveToolbar => !MobileJoystickInput.ControlsHidden
		&& (HudLayoutEnabled || MobileChatSystem.IsOpen && MobileJoystickConfig.Instance.ShowTopButtons);

	public override void Load()
	{
		// DISABLED: Do not replace the game's HUD resource layout.
		// if (Main.dedServ) {
		// 	return;
		// }
		// On_FancyClassicPlayerResourcesDisplaySet.DrawLifeBar += DrawFancyLife;
		// On_FancyClassicPlayerResourcesDisplaySet.DrawManaBar += DrawFancyMana;
		// On_ClassicPlayerResourcesDisplaySet.DrawLife += DrawClassicLife;
		// On_ClassicPlayerResourcesDisplaySet.DrawMana += DrawClassicMana;
		// On_ClassicPlayerResourcesDisplaySet.TryToHover += HoverClassic;
		// IL_HorizontalBarsPlayerResourcesDisplaySet.Draw += FindHorizontalBars;
		// On_HorizontalBarsPlayerResourcesDisplaySet.Draw += DrawBars;
		// On_Main.DrawInterface_Resources_Buffs += DrawHudBuffs;
		// On_Main.DrawInterface_28_InfoAccs += DrawInfoAccs;
		// On_Main.DrawBuffIcon += DrawBuffIcon;
	}

	public override void Unload()
	{
		if (Main.dedServ) {
			return;
		}
		On_FancyClassicPlayerResourcesDisplaySet.DrawLifeBar -= DrawFancyLife;
		On_FancyClassicPlayerResourcesDisplaySet.DrawManaBar -= DrawFancyMana;
		On_ClassicPlayerResourcesDisplaySet.DrawLife -= DrawClassicLife;
		On_ClassicPlayerResourcesDisplaySet.DrawMana -= DrawClassicMana;
		On_ClassicPlayerResourcesDisplaySet.TryToHover -= HoverClassic;
		On_HorizontalBarsPlayerResourcesDisplaySet.Draw -= DrawBars;
		IL_HorizontalBarsPlayerResourcesDisplaySet.Draw -= FindHorizontalBars;
		horizontalHookAvailable = false;
		On_Main.DrawInterface_Resources_Buffs -= DrawHudBuffs;
		On_Main.DrawInterface_28_InfoAccs -= DrawInfoAccs;
		On_Main.DrawBuffIcon -= DrawBuffIcon;
		drawingHudBuffs = false;
	}

	private static Rectangle Toolbar(int width, int height)
	{
		var config = MobileJoystickConfig.Instance;
		Rectangle bounds = MobileJoystickLayout.GetToolbarButton(config, 0, width, height);
		foreach (var button in MobileJoystickLayout.CreateControlsLayout(config, width, height).Buttons)
			if (button.Action is MobileControlAction.Chat or MobileControlAction.Map or MobileControlAction.MapStyle or MobileControlAction.PerformanceDisplay
				&& button.Bounds.Top < height / 4) bounds = Rectangle.Union(bounds, button.Bounds);
		return bounds;
	}

	private static float LifeOffset(int width, Rectangle toolbar)
		=> Math.Min(0f, 20f - (width - toolbar.Left + 12f) / Main.UIScale);

	private static (Point origin, int columns) BuffGrid(int width, int height)
	{
		var hotbar = MobileJoystickLayout.CreateHotbarLayout(MobileJoystickConfig.Instance, width, height);
		int left = (int)((hotbar.GetSlot(9).Right + 10f * hotbar.Scale) / Main.UIScale);
		int columns = Math.Clamp(((int)(width * .6f / Main.UIScale) - left) / 38, 1, 10);
		return (new Point(left, (int)(6f * hotbar.Scale / Main.UIScale)), columns);
	}

	internal static Rectangle DefaultBounds(MobileInterfaceRegion region, int width, int height)
	{
		float ui = Main.UIScale;
		Rectangle Pixels(float x, float y, float w, float h) => new((int)MathF.Round(x * ui), (int)MathF.Round(y * ui),
			Math.Max(1, (int)MathF.Round(w * ui)), Math.Max(1, (int)MathF.Round(h * ui)));
		if (region == MobileInterfaceRegion.Buffs) {
			var (origin, columns) = BuffGrid(width, height);
			int slots = Math.Max(1, Array.FindLastIndex(Main.LocalPlayer.buffType, type => type > 0) + 1);
			return Pixels(origin.X, origin.Y, Math.Min(slots, columns) * 38, ((slots + columns - 1) / columns) * 50);
		}
		if (region == MobileInterfaceRegion.InfoDisplays) {
			var map = MobileJoystickLayout.GetMinimapBounds(MobileJoystickConfig.Instance, width, height);
			return Pixels(width / ui - 280, map.Bottom / ui + 6f, 200, 130);
		}
		Rectangle toolbar = Toolbar(width, height);
		if (Main.ResourceSetsManager?.ActiveSet is HorizontalBarsPlayerResourcesDisplaySet) {
			bool mana = region == MobileInterfaceRegion.Mana && horizontalHookAvailable;
			return Pixels(width / ui - 316 + LifeOffset(width, toolbar), mana ? 39 : 0, 278, horizontalHookAvailable ? 48 : 88);
		}
		if (region == MobileInterfaceRegion.Life)
			return Pixels(width / ui - 310 + LifeOffset(width, toolbar), 4, 274, 82);
		return Pixels(width / ui - 55, (toolbar.Bottom + 14f) / ui - 18, 54, 300);
	}

	private readonly record struct Placement(float Scale, Vector2 Offset)
	{
		internal Point SourcePoint(int x, int y) => ((new Vector2(x, y) - Offset) / Scale).ToPoint();
	}

	private static Placement Place(MobileInterfaceRegion region, Vector2 offset, float scale = 1f)
	{
		var profile = MobileMenuSystem.InterfaceLayoutDraft ?? MobileJoystickConfig.Instance?.InterfaceLayout;
		if (profile?.Has(region) != true) return new(scale, offset);
		int width = PlayerInput.RealScreenWidth, height = PlayerInput.RealScreenHeight;
		Rectangle source = DefaultBounds(region, width, height);
		var safe = new MobileInventoryLayout(width, height).SafeViewport;
		Rectangle placed = MobileInterfaceLayoutProfile.Transform(profile.Get(region), source, source, new(0, 0, width, height), safe);
		float factor = placed.Width / (float)source.Width;
		return new(scale * factor, offset * factor + (placed.TopLeft() - source.TopLeft() * factor) / Main.UIScale);
	}

	private static void BeginPlacement(Placement placement, int mouseX, int mouseY)
	{
		Main.spriteBatch.End();
		Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp,
			DepthStencilState.None, RasterizerState.CullCounterClockwise, null,
			Matrix.CreateScale(placement.Scale) * Matrix.CreateTranslation(placement.Offset.X, placement.Offset.Y, 0f) * Main.UIScaleMatrix);
		Point mouse = placement.SourcePoint(mouseX, mouseY);
		Main.mouseX = mouse.X;
		Main.mouseY = mouse.Y;
	}

	private static void DrawPlaced(Action draw, Placement placement, bool force = false)
	{
		if (!force && placement.Scale == 1f && placement.Offset == Vector2.Zero) {
			draw();
			return;
		}
		SpriteBatch batch = Main.spriteBatch;
		int mouseX = Main.mouseX, mouseY = Main.mouseY;
		BeginPlacement(placement, mouseX, mouseY);
		try { draw(); }
		finally {
			Main.mouseX = mouseX;
			Main.mouseY = mouseY;
			batch.End();
			batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
				DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
		}
	}

	private static Placement ResourcePlacement(MobileInterfaceRegion region, float top = 0f)
	{
		if (!ReserveToolbar) return new(1f, Vector2.Zero);
		MobileMenuSystem.RecordHudRegion(region);
		int width = PlayerInput.RealScreenWidth;
		Rectangle toolbar = Toolbar(width, PlayerInput.RealScreenHeight);
		Vector2 offset = region == MobileInterfaceRegion.Life ? new(LifeOffset(width, toolbar), 0f)
			: new(0f, Math.Max(0f, (toolbar.Bottom + 14f) / Main.UIScale - top));
		return Place(region, offset);
	}

	private static void DrawFancyLife(On_FancyClassicPlayerResourcesDisplaySet.orig_DrawLifeBar orig,
		FancyClassicPlayerResourcesDisplaySet self, SpriteBatch spriteBatch)
		=> DrawPlaced(() => orig(self, spriteBatch), ResourcePlacement(MobileInterfaceRegion.Life));

	private static void DrawFancyMana(On_FancyClassicPlayerResourcesDisplaySet.orig_DrawManaBar orig,
		FancyClassicPlayerResourcesDisplaySet self, SpriteBatch spriteBatch)
		=> DrawPlaced(() => orig(self, spriteBatch), ResourcePlacement(MobileInterfaceRegion.Mana, 22f));

	private static void DrawClassicLife(On_ClassicPlayerResourcesDisplaySet.orig_DrawLife orig, ClassicPlayerResourcesDisplaySet self)
		=> DrawPlaced(() => orig(self), ResourcePlacement(MobileInterfaceRegion.Life));

	private static void DrawClassicMana(On_ClassicPlayerResourcesDisplaySet.orig_DrawMana orig, ClassicPlayerResourcesDisplaySet self)
		=> DrawPlaced(() => orig(self), ResourcePlacement(MobileInterfaceRegion.Mana, 30f));

	private static bool horizontalHookAvailable, placingHorizontalBars;
	private static Placement horizontalLife, horizontalMana;
	private static Point horizontalMouse;

	private static void FindHorizontalBars(ILContext il)
	{
		// Vanilla emits both meters in one method and draws the optional mana
		// label before either bar. Switch placement at each of these boundaries.
		var text = new ILCursor(il);
		var bars = new ILCursor(il);
		if (!text.TryGotoNext(i => i.MatchCall(typeof(HorizontalBarsPlayerResourcesDisplaySet), "DrawManaText"))
			|| !bars.TryGotoNext(MoveType.After, i => i.MatchCall(typeof(ResourceOverlayLoader), nameof(ResourceOverlayLoader.PostDrawResourceDisplay)))) {
			MobileControlsSession.Logger.Warn("Horizontal resource bars will move as a group with Life.");
			return;
		}
		text.EmitDelegate<Action>(() => SetHorizontalPlacement(horizontalMana));
		text.Index++;
		text.EmitDelegate<Action>(() => SetHorizontalPlacement(horizontalLife));
		bars.EmitDelegate<Action>(() => SetHorizontalPlacement(horizontalMana));
		horizontalHookAvailable = true;
	}

	private static void SetHorizontalPlacement(Placement placement)
	{
		if (placingHorizontalBars) BeginPlacement(placement, horizontalMouse.X, horizontalMouse.Y);
	}

	private static void DrawBars(On_HorizontalBarsPlayerResourcesDisplaySet.orig_Draw orig, HorizontalBarsPlayerResourcesDisplaySet self)
	{
		var life = ResourcePlacement(MobileInterfaceRegion.Life);
		if (horizontalHookAvailable && ReserveToolbar) MobileMenuSystem.RecordHudRegion(MobileInterfaceRegion.Mana);
		var profile = MobileMenuSystem.InterfaceLayoutDraft ?? MobileJoystickConfig.Instance?.InterfaceLayout;
		if (!horizontalHookAvailable || !ReserveToolbar || profile == null
			|| !profile.Has(MobileInterfaceRegion.Life) && !profile.Has(MobileInterfaceRegion.Mana)) {
			DrawPlaced(() => orig(self), life);
			return;
		}
		int width = PlayerInput.RealScreenWidth;
		float x = LifeOffset(width, Toolbar(width, PlayerInput.RealScreenHeight));
		horizontalLife = life;
		horizontalMana = Place(MobileInterfaceRegion.Mana, new(x, 0));
		horizontalMouse = new(Main.mouseX, Main.mouseY);
		placingHorizontalBars = true;
		try { DrawPlaced(() => orig(self), life, force: true); }
		finally { placingHorizontalBars = false; }
	}

	private static void DrawInfoAccs(On_Main.orig_DrawInterface_28_InfoAccs orig, Main self)
	{
		if (!Main.mapEnabled || !HudLayoutEnabled || !ReserveToolbar) {
			orig(self);
			return;
		}
		if (MobileMenuSystem.DrawingEditorHud && Main.CanShowInfoAccs && MobileInventorySystem.HasVisibleWorldInfo)
			MobileMenuSystem.RecordHudRegion(MobileInterfaceRegion.InfoDisplays);
		const float scale = .7f;
		Rectangle minimap = MobileJoystickLayout.GetMinimapBounds(MobileJoystickConfig.Instance,
			PlayerInput.RealScreenWidth, PlayerInput.RealScreenHeight);
		float sourceY = Main.mapStyle == 1 ? 355f : 94f;
		Vector2 offset = new((Main.screenWidth - 280f) * (1f - scale), minimap.Bottom / Main.UIScale + 6f - sourceY * scale);
		DrawPlaced(() => orig(self), Place(MobileInterfaceRegion.InfoDisplays, offset, scale));
	}

	private static void HoverClassic(On_ClassicPlayerResourcesDisplaySet.orig_TryToHover orig, ClassicPlayerResourcesDisplaySet self)
	{
		if (!ReserveToolbar) {
			orig(self);
			return;
		}
		PlayerStatsSnapshot snapshot = new(Main.LocalPlayer);
		int heartCount = snapshot.AmountOfLifeHearts;
		Rectangle life = new(Main.screenWidth - 300, 32, 26 * Math.Min(10, heartCount),
			Terraria.GameContent.TextureAssets.Heart.Height() + (heartCount > 10 ? 26 : 0));
		Rectangle mana = new(Main.screenWidth - 38, 30, 24, 28 * snapshot.AmountOfManaStars);
		if (life.Contains(ResourcePlacement(MobileInterfaceRegion.Life).SourcePoint(Main.mouseX, Main.mouseY))
			&& ResourceOverlayLoader.DisplayHoverText(snapshot, self, true)) CommonResourceBarMethods.DrawLifeMouseOver();
		if (mana.Contains(ResourcePlacement(MobileInterfaceRegion.Mana, 30f).SourcePoint(Main.mouseX, Main.mouseY))
			&& ResourceOverlayLoader.DisplayHoverText(snapshot, self, false)) CommonResourceBarMethods.DrawManaMouseOver();
	}

	private static (Point origin, int columns) currentBuffGrid;
	private static void DrawHudBuffs(On_Main.orig_DrawInterface_Resources_Buffs orig, Main self)
	{
		if (!HudLayoutEnabled) { orig(self); return; }
		drawingHudBuffs = true;
		try {
			currentBuffGrid = BuffGrid(PlayerInput.RealScreenWidth, PlayerInput.RealScreenHeight);
			DrawPlaced(() => orig(self), Place(MobileInterfaceRegion.Buffs, Vector2.Zero));
		}
		finally { drawingHudBuffs = false; }
	}

	private static int DrawBuffIcon(On_Main.orig_DrawBuffIcon orig, int drawBuffText, int buffSlotOnPlayer, int x, int y)
	{
		if (drawingHudBuffs) {
			MobileMenuSystem.RecordHudRegion(MobileInterfaceRegion.Buffs);
			var (origin, columns) = currentBuffGrid;
			x = origin.X + buffSlotOnPlayer % columns * 38;
			y = origin.Y + buffSlotOnPlayer / columns * 50;
		}
		return orig(drawBuffText, buffSlotOnPlayer, x, y);
	}
}
