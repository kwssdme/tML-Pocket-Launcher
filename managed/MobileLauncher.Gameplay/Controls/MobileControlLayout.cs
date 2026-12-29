using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;

namespace MobileJoystick;

internal readonly struct MobileControlButton
{
	public MobileControlButton(MobileControlAction action, string textureName, Vector2 center, float radius,
		string id = null, IReadOnlyList<MobileControlAction> radialActions = null, string modKeybind = null, IReadOnlyList<string> radialModKeybinds = null,
		MobileLauncherControl launcher = null, Vector2 dimensions = default, string keyboardKey = null, IReadOnlyList<string> radialKeyboardKeys = null,
		string customTexture = null, MobileLauncherControl appearance = null, string name = null, bool? showInInventory = null,
		MobileCustomControl customControl = null, string pressedCustomTexture = null, string toggledCustomTexture = null)
	{
		CustomControl = customControl;
		Action = action;
		TextureName = textureName;
		CustomTexture = customTexture;
		PressedCustomTexture = pressedCustomTexture;
		ToggledCustomTexture = toggledCustomTexture;
		Appearance = appearance;
		Name = name;
		Center = center;
		Radius = radius;
		Id = id;
		ShowInInventory = showInInventory;
		RadialActions = radialActions;
		ModKeybind = modKeybind;
		RadialModKeybinds = radialModKeybinds;
		KeyboardKey = keyboardKey;
		RadialKeyboardKeys = radialKeyboardKeys;
		Launcher = launcher;
		Dimensions = dimensions;
	}

	public MobileControlAction Action { get; }

	public MobileCustomControl CustomControl { get; }
	public string TextureName { get; }
	public string CustomTexture { get; }
	public string PressedCustomTexture { get; }
	public string ToggledCustomTexture { get; }
	public MobileLauncherControl Appearance { get; init; }
	public string Name { get; }

	public Vector2 Center { get; init; }

	public float Radius { get; init; }

	public string Id { get; }

	public bool? ShowInInventory { get; }
	public bool PartOfHotbar { get; init; }

	public IReadOnlyList<MobileControlAction> RadialActions { get; }

	public string ModKeybind { get; }
	public IReadOnlyList<string> RadialModKeybinds { get; }
	public string KeyboardKey { get; }
	public IReadOnlyList<string> RadialKeyboardKeys { get; }
	public MobileLauncherControl Launcher { get; }
	public Vector2 Dimensions { get; init; }

	// A skin on an automatic slot changes its face only. Free controls keep their authored shape.
	internal bool UsesSlotGeometry { get; init; }
	internal Rectangle ToolbarFace { get; init; }
	internal bool JoinLeft { get; init; }
	internal bool JoinRight { get; init; }
	public Rectangle Bounds => new((int)(Center.X - Radius), (int)(Center.Y - Radius), (int)(Radius * 2f), (int)(Radius * 2f));

	public bool Contains(Vector2 point) => ToolbarFace.Width > 0 ? ToolbarFace.Contains(point.ToPoint())
		: Launcher != null ? Launcher.Contains(point, Center, Dimensions) && AlphaHit(point)
		: !UsesSlotGeometry && Appearance != null ? Appearance.Contains(point, Center, new Vector2(Radius * 2))
		: PartOfHotbar || Action is MobileControlAction.Inventory or MobileControlAction.Chat or MobileControlAction.Map or MobileControlAction.MapStyle or MobileControlAction.PerformanceDisplay or MobileControlAction.EditCurrentPage
			or MobileControlAction.MapAlphaDown or MobileControlAction.MapAlphaUp
		? Bounds.Contains(point.ToPoint())
		: Vector2.DistanceSquared(point, Center) <= Radius * Radius;

	private bool AlphaHit(Vector2 point)
	{
		if (CustomTexture == null || Launcher?.Flag("useTextureAlphaHitTest") != true) return true;
		Vector2 uv = Launcher.Local(point, Center) / Dimensions + new Vector2(.5f);
		return CustomControlTextures.AlphaHit(CustomTexture, uv);
	}
}

internal readonly record struct MobileControlStick(string Id, MobileJoystickRole Role, Vector2 Center, float Radius, string TextureName = null, string CustomTexture = null, MobileLauncherControl Appearance = null, bool? ShowInInventory = null);

internal readonly struct MobileControlLayout
{
	public MobileControlLayout(Vector2 joystickCenter, float joystickRadius, Vector2 attackCenter, float attackRadius, MobileControlButton[] buttons, float scale, IReadOnlyList<MobileControlStick> sticks = null)
	{
		JoystickCenter = joystickCenter;
		JoystickRadius = joystickRadius;
		AttackCenter = attackCenter;
		AttackRadius = attackRadius;
		MobileToolbarLayout.JoinFaces(buttons);
		Buttons = buttons;
		Scale = scale;
		Sticks = sticks ?? new[] { new MobileControlStick(null, MobileJoystickRole.Move, joystickCenter, joystickRadius, ControlLayoutRules.Shared.Textures["Move"]),
			new MobileControlStick(null, MobileJoystickRole.Aim, attackCenter, attackRadius, ControlLayoutRules.Shared.Textures["Aim"]) };
	}

	public Vector2 JoystickCenter { get; }

	public float JoystickRadius { get; }

	public Vector2 AttackCenter { get; }

	public float AttackRadius { get; }

	public MobileControlButton[] Buttons { get; }

	public float Scale { get; }
	public IReadOnlyList<MobileControlStick> Sticks { get; }
}
