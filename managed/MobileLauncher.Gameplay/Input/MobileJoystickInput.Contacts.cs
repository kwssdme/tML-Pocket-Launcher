using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;

namespace MobileJoystick;

internal static partial class MobileJoystickInput
{
	// Compare passes first. Within a pass the last button wins, then the last
	// stick. Only a new press is tested; a drag keeps its original owner.
	private static (MobileControlButton? Button, MobileControlStick? Stick) TopControlAt(Vector2 point, MobileControlLayout layout)
	{
		if (Main.hideUI || MobileInventorySystem.LoadoutPickerOpen || MobileInventorySystem.HotbarDetailsContains(point)
			|| MobileChatSystem.IsOpen && MobileChatSystem.BlocksControl(point)) return default;
		int highest = -1;
		(MobileControlButton? Button, MobileControlStick? Stick) best = default;
		for (int i = layout.Buttons.Length - 1; i >= 0; i--) {
			var button = layout.Buttons[i];
			if (button.Launcher?.Type == "text") continue; // Display-only label.
			if (!button.Contains(point) || !IsButtonAvailable(button)
				|| MobileExternalUiSystem.YieldsToPanel(button.Id, button.Center)) continue;
			int order = MobileExternalUiSystem.ControlOrder(button.Id);
			if (order == int.MaxValue) return (button, null);
			if (order <= highest) continue;
			best = (button, null);
			highest = order;
		}
		for (int i = layout.Sticks.Count - 1; i >= 0; i--) {
			var stick = layout.Sticks[i];
			if (stick.Role is not (MobileJoystickRole.Move or MobileJoystickRole.Aim) || !IsStickAvailable(stick)
				|| Vector2.DistanceSquared(point, stick.Center) > stick.Radius * stick.Radius
				|| MobileExternalUiSystem.YieldsToPanel(stick.Id, stick.Center)) continue;
			int order = MobileExternalUiSystem.ControlOrder(stick.Id);
			if (order <= highest) continue;
			best = (null, stick);
			highest = order;
		}
		return highest < 0 || MobileExternalUiSystem.CoversControl(point, highest) ? default : best;
	}

	private static bool ForegroundControlAt(Vector2 point, MobileControlLayout layout)
		=> TopControlAt(point, layout) is { Button: not null } or { Stick: not null };

	// Scrollbars poll before CaptureButtons. Hit-test the same DOWN point here,
	// then rely on the captured finger ID for the rest of the gesture.
	internal static bool StartsOnHudControl(MobileTouchContact touch)
	{
		var config = MobileJoystickConfig.Instance;
		if (touch.State != TouchPhase.Pressed || !ShouldUseControls(config)) return false;
		var point = touch.Position;
		var layout = CreateLayout(config);
		return ForegroundControlAt(point, layout)
			|| MobileExternalUiSystem.HotbarAbovePanels(point);
	}

	internal static bool Captured(MobileControlButton button)
	{
		foreach (var held in buttonOwners.Values)
			if (held.Id == button.Id && held.Action == button.Action && held.Center == button.Center) return true;
		return false;
	}

	internal static bool ButtonOwnsContact(int id) => buttonOwners.ContainsKey(id);
	private static bool IsCapturedButton(int id, MobileControlButton button) => buttonOwners.TryGetValue(id, out var owner)
		&& owner.Id == button.Id && owner.Action == button.Action && (owner.Id != null || owner.Center == button.Center);

	private static void CaptureButtons()
	{
		foreach (int id in buttonOwners.Keys)
			if ((id != PadHudContact || !padHudHeld) && !HasContactId(id)) buttonOwners.Remove(id);
		foreach (var contact in Contacts) {
			if (contact.State != TouchPhase.Pressed || MobileInventorySystem.OwnsContact(contact.Id)
				|| MobileNpcDialogSystem.OwnsContact(contact.Id) || MobileChatSystem.OwnsContact(contact.Id)) continue;
			buttonOwners.Remove(contact.Id);
			if (TopControlAt(contact.Position, Layout).Button is { } button) buttonOwners[contact.Id] = button;
		}
	}

	public static bool ContactBelongsToControl(MobileTouchContact contact)
	{
		if (contact.Id == PadHudContact) return true;
		if (MobileInventorySystem.OwnsContact(contact.Id) || MobileNpcDialogSystem.OwnsContact(contact.Id)) return false;
		if (ButtonOwnsContact(contact.Id) || npcHudContacts.Contains(contact.Id)) return true;
		if (MobileChatSystem.OwnsContact(contact.Id)) return true;
		if (EnabledThisFrame && (IsGrappleContact(contact.Id) || IsInteractContact(contact.Id))) return true;
		if (EnabledThisFrame && IsRadialContact(contact.Id)) return true;
		if (!EnabledThisFrame) return false;
		if (joystickFingerId == contact.Id || attackFingerId == contact.Id) return true;
		if (contact.IsReleased || MobileNpcDialogSystem.ContainsPoint(contact.Position) || MobileInventorySystem.BlocksControl(contact.Position)
			|| MobileExternalUiSystem.BlocksInventory(contact.Position)) return false;
		return HitsDirectControl(contact, Layout);
	}

	internal static TouchPointerRoute PointerRoute(MobileTouchContact contact)
	{
		var config = MobileJoystickConfig.Instance;
		if (!ShouldUseControls(config)) {
			if (!Main.gameMenu && !Main.inFancyUI && !Main.ingameOptionsWindow && Main.playerInventory
				&& config?.EnableMobileControls == true && MobileExternalUiSystem.HitsModPopup(contact.Position))
				return TouchPointerRoute.Interface;
			if (MobileInventorySystem.HitsGestureSlot(contact.Position) && !MobileExternalUiSystem.BlocksInventory(contact.Position))
				return TouchPointerRoute.Control;
			return TouchPointerRoute.Direct;
		}
		var layout = CreateLayout(config);
		var point = contact.Position;
		if ((!Main.drawingPlayerChat || MobileChatSystem.IsOpen) && ForegroundControlAt(point, layout))
			return TouchPointerRoute.Control;
		if (MobileInventorySystem.OwnsContact(contact.Id) || MobileNpcDialogSystem.OwnsContact(contact.Id)
			|| MobileChatSystem.OwnsContact(contact.Id)) return TouchPointerRoute.Direct;
		if (MobileNativeInventorySlots.Contains(point) || MobileExternalUiSystem.BlocksInventory(point))
			return TouchPointerRoute.Interface;
		// A PE drag commits native slot clicks on release. Publishing a second
		// mouse press lets a late UpdateUI claim steal the finger mid-drag.
		if (MobileInventorySystem.HitsGestureSlot(point)) return TouchPointerRoute.Control;
		if (MobileInventorySystem.HotbarDetailsContains(point)) return TouchPointerRoute.Reserved;
		if (ShowNpcControls && HitsHudControl(point, layout)) return TouchPointerRoute.Control;
		return !MobileInventorySystem.BlocksControl(point) && !MobileChatSystem.BlocksControl(point)
			&& !MobileNpcDialogSystem.ContainsPoint(point) && HitsDirectControl(contact, layout)
			? TouchPointerRoute.Control : TouchPointerRoute.Direct;
	}

	internal static bool NpcHudCovers(Vector2 point) => ShowNpcControls && HitsHudControl(point, CreateLayout(MobileJoystickConfig.Instance));

	internal static bool PanelBlocksHudContact(MobileTouchContact contact) => MobileInventorySystem.OwnsContact(contact.Id)
		|| MobileNpcDialogSystem.OwnsContact(contact.Id) || !ButtonOwnsContact(contact.Id)
			&& (ShowNpcControls ? !npcHudContacts.Contains(contact.Id) : MobileInventorySystem.BlocksControl(contact.Position));

	private static bool HitsHudControl(Vector2 point, MobileControlLayout layout)
	{
		if (MobileCalamityUiSystem.HitsEnchantPanel(point)) return false;
		return ForegroundControlAt(point, layout);
	}

	private static bool HitsDirectControl(MobileTouchContact contact, MobileControlLayout layout)
	{
		if (MobileMinimapSystem.HitsButton(contact.Position) || HitsHudControl(contact.Position, layout)) return true;
		return VisibleHotbarSlotAt(contact.Position);
	}

	internal static bool VisibleHotbarSlotAt(Vector2 point) => HotbarVisible && HitsHotbarSlot(
		MobileJoystickLayout.CreateHotbarLayout(MobileJoystickConfig.Instance), point.ToPoint());

	private static bool HitsHotbarSlot(MobileHotbarLayout hotbar, Point point)
	{
		for (int i = 0; i < MobileHotbarLayout.SlotCount; i++)
			if (hotbar.GetSlot(i).Contains(point)) return true;
		return false;
	}

	private static void ReadTouchContacts()
	{
		currentTouchFingerIds.Clear();
		List<MobileTouchContact> touches = MobileTouchInput.GetState();
		for (int i = 0; i < touches.Count; i++) {
			MobileTouchContact touch = touches[i];
			// A panel owns the whole drag, including the release outside its bounds.
			if (MobileDirectPointer.OwnsInterface(touch.Id)) continue;
			TouchPhase state = touch.State;
			Vector2 position = touch.Position;
			if (state is TouchPhase.Pressed or TouchPhase.Moved) {
				currentTouchFingerIds.Add(touch.Id);
				// A render-only poll may advance Pressed to Moved; catch-up
				// updates may also read the same Pressed sample more than once.
				state = touchFingerIds.Contains(touch.Id) ? TouchPhase.Moved : TouchPhase.Pressed;
			}
			Contacts.Add(new MobileTouchContact(touch.Id, position, state));
		}
		touchFingerIds.Clear();
		touchFingerIds.UnionWith(currentTouchFingerIds);
	}

	private static void UpdateFingerAssignments()
	{
		if (ControlsHidden) {
			joystickFingerId = attackFingerId = int.MinValue;
			activeMoveStick = activeAimStick = default;
			MoveKnobOffset = JoystickVector = AttackKnobOffset = Vector2.Zero;
			AttackHeld = AttackJustPressed = false;
			ResetTouchAim();
			return;
		}
		bool joystickStillDown = false;
		bool attackStillDown = false;

		foreach (MobileTouchContact contact in Contacts) {
			if (contact.IsReleased || IsRadialContact(contact.Id) || IsGrappleContact(contact.Id) || IsInteractContact(contact.Id)
				|| MobileInventorySystem.OwnsContact(contact.Id) || MobileNpcDialogSystem.OwnsContact(contact.Id)) {
				continue;
			}

			if (contact.Id == joystickFingerId) {
				joystickStillDown = TryRefreshActiveStick(ref activeMoveStick) && IsStickAvailable(activeMoveStick);
			}

			if (contact.Id == attackFingerId) {
				attackStillDown = TryRefreshActiveStick(ref activeAimStick) && IsStickAvailable(activeAimStick);
			}
		}

		if (!joystickStillDown) {
			joystickFingerId = int.MinValue;
			activeMoveStick = default;
		}

		if (!attackStillDown) {
			gridAim = default;
			attackFingerId = int.MinValue;
			activeAimStick = default;
			ResetTouchAim(keepMotion: true);
		}

		foreach (MobileTouchContact contact in Contacts) {
			if (contact.IsReleased) {
				continue;
			}

			if (contact.State != TouchPhase.Pressed || ButtonOwnsContact(contact.Id) || IsRadialContact(contact.Id) || IsGrappleContact(contact.Id) || IsInteractContact(contact.Id) || contact.Id == joystickFingerId || contact.Id == attackFingerId
				|| PanelBlocksHudContact(contact)) continue;

			if (TopControlAt(contact.Position, Layout).Stick is { } stick) {
                if (stick.Role == MobileJoystickRole.Move && joystickFingerId == int.MinValue) {
                    joystickFingerId = contact.Id;
                    activeMoveStick = stick;
                    HasAnyControlTouch = true;
                }
                if (stick.Role == MobileJoystickRole.Aim && attackFingerId == int.MinValue) {
                    attackFingerId = contact.Id;
                    activeAimStick = stick;
                    aimPressOffset = MobileStickMotion.PressOffset(contact.Position - stick.Center, stick.Radius);
                    HasAnyControlTouch = true;
                }
            }
		}
	}

	private static bool TouchesStick(MobileTouchContact contact)
        => TouchesStick(contact.Position, Layout);

    private static bool TouchesStick(Vector2 point, MobileControlLayout layout)
    {
        if (layout.Sticks == null) return false;
        foreach (var stick in layout.Sticks)
            if ((stick.Role is MobileJoystickRole.Move or MobileJoystickRole.Aim) && IsStickAvailable(stick)
                && Vector2.DistanceSquared(point, stick.Center) <= stick.Radius * stick.Radius) return true;
        return false;
    }

	private static bool TouchesAnyControl(MobileTouchContact contact)
    {
		if (launcherGestures.ContainsKey(contact.Id) || IsGrappleContact(contact.Id) || IsInteractContact(contact.Id)) return true;
		if (TouchesStick(contact)) return true;
		foreach (MobileControlButton button in Layout.Buttons)
			if (IsButtonAvailable(button) && button.Contains(contact.Position)) return true;
        return false;
    }
}
