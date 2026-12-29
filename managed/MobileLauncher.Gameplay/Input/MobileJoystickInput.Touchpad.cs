using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria.GameInput;
using Buttons = MobileJoystick.MobileMouseButtons.Buttons;

namespace MobileJoystick;

internal static partial class MobileJoystickInput
{
	private static readonly LayoutTouchpadGesture touchpad = new();
	private static readonly List<MobileTouchContact> padContacts = new(2);
	private static string touchpadId;
	internal static bool TouchpadActive => padContacts.Count != 0;
	internal static bool TouchpadHidden { get; private set; }
	internal static void ToggleTouchpad()
	{
		TouchpadHidden = !TouchpadHidden;
		ResetTouchpad();
	}
	internal static Buttons TouchpadButtons { get; private set; }
	internal static bool TouchpadLeft => (TouchpadButtons & Buttons.Left) != 0;
	internal static bool TouchpadRight => (TouchpadButtons & Buttons.Right) != 0;
	internal static Vector2? TouchpadPointer { get; private set; }

	private const int PadHudContact = int.MaxValue - 2;
	private static bool padLeftHeld, padHudHeld, padTapRelease;
	private static long lastMotionTime;

	private static bool IsPadContact(MobileTouchContact contact) =>
		buttonOwners.TryGetValue(contact.Id, out var owner) && owner.Launcher?.Type == "touchpad";

	// Remove physical pad fingers before the standard controls see them.
	// A click on the HUD re-enters that same pass at the parked cursor.
	private static void ReadLayoutTouchpad()
	{
		for (int i = 0; i < Contacts.Count; i++) {
			var contact = Contacts[i];
			if (!IsPadContact(contact)) continue;
			Contacts.RemoveAt(i--);
			HasAnyControlTouch = true;
			var id = buttonOwners[contact.Id].Id;
			if (!launcherButtonScratch.ContainsKey(id)) continue;
			if (!contact.IsReleased) launcherHeld.Add(id);
			if (padContacts.Count == 0 && id != touchpadId) {
				ResetTouchpad();
				touchpadId = id;
			}
			if (id == touchpadId) padContacts.Add(contact);
		}
		if (touchpadId != null) UpdateTouchpad();
	}

	internal static void ResetTouchpad()
	{
		touchpad.Reset();
		padLeftHeld = padHudHeld = padTapRelease = false;
		buttonOwners.Remove(PadHudContact);
		lastMotionTime = 0;
		touchpadId = null;
		padContacts.Clear();
		TouchpadPointer = null;
		TouchpadButtons = Buttons.None;
	}

	private static void UpdateTouchpad()
	{
		// PE item fingers are excluded from the default mouse. Give them the
		// same priority over the pad, including the first poll before ReadPointer.
		if (!launcherButtonScratch.ContainsKey(touchpadId) || MobileTouchInput.UsingKeyboardMouse || MobileDirectPointer.HasContact
			|| Contacts.Exists(static c => MobileInventorySystem.OwnsContact(c.Id)
				|| c.State == TouchPhase.Pressed && !ButtonOwnsContact(c.Id) && MobileInventorySystem.HitsGestureSlot(c.Position))) {
			ResetTouchpad();
			return;
		}
		long now = Environment.TickCount64;
		int shortSide = Math.Min(PlayerInput.RealScreenWidth, PlayerInput.RealScreenHeight);
		var (delta, sampled, wheel) = touchpad.Sample(padContacts, now, shortSide);
		// RAL's right-button toggle swaps the pad's primary button.
		Buttons buttons = TouchpadRightButtonMode
			? (sampled & ~(Buttons.Left | Buttons.Right))
				| ((sampled & Buttons.Left) != 0 ? Buttons.Right : Buttons.None)
				| ((sampled & Buttons.Right) != 0 ? Buttons.Left : Buttons.None)
			: sampled;
		if (!TouchpadActive) {
			RoutePadButtons(Buttons.None, TouchpadPointer.GetValueOrDefault(), cancel: !padTapRelease);
			lastMotionTime = 0;
			if (AimStickHeld || MobileTouchInput.HasRawContacts)
				TouchpadPointer = null;
			return;
		}
		var cursor = TouchpadPointer ?? (AimOnlyWorld || KeepPrecisionAim ? AimOnlyCursor : MobileMouseButtons.LastPointer);
		var motion = ScalePadMotion(delta, now - lastMotionTime, shortSide, MobileJoystickConfig.Instance.CursorSensitivity);
		if (delta != Vector2.Zero || lastMotionTime == 0) lastMotionTime = now;
		cursor = ClampCursor(cursor + motion);
		TouchpadPointer = cursor;
		TouchpadButtons = RoutePadButtons(buttons, cursor, padContacts.Exists(static c => c.State == TouchPhase.Invalid));
		padTapRelease = padHudHeld && padContacts.TrueForAll(static c => c.IsReleased);
		if (AimOnlyWorld || KeepPrecisionAim) ParkAimOnlyCursor(cursor);
		MobileDirectPointer.SetScreenPosition(cursor);
		MobileMouseButtons.PositionPointer(cursor);
		MobileMouseButtons.Scroll(wheel);
	}

	// Normalize speed by viewport and elapsed time so frame rate and render
	// resolution do not set the gain. Slow adjustments stay close to 1:1.
	internal static Vector2 ScalePadMotion(Vector2 delta, long milliseconds, int shortSide, float sensitivity)
	{
		float speed = delta.Length() * 1000f / (Math.Max(1, shortSide) * Math.Clamp(milliseconds, 4, 100));
		float fraction = Math.Clamp((speed - .12f) / .68f, 0f, 1f);
		return delta * (sensitivity * MathHelper.SmoothStep(1.25f, 2.8f, fraction));
	}

	// Decide the left-button owner once. A mouse drag crossing a button must
	// not click it, and dragging off a control must not click the world.
	internal static Buttons RoutePadButtons(Buttons buttons, Vector2 cursor, bool cancel = false)
	{
		bool down = (buttons & Buttons.Left) != 0;
		bool pressed = down && !padLeftHeld;
		padLeftHeld = down;
		if (pressed) {
			var hit = TopControlAt(cursor, Layout);
			if (hit.Button is { } button && button.Launcher?.Type != "touchpad") {
				buttonOwners[PadHudContact] = button;
				padHudHeld = true;
			}
			else if (hit.Button == null) {
				padHudHeld = hit.Stick.HasValue || MobileInventorySystem.HotbarDetailsContains(cursor)
					|| (VisibleHotbarSlotAt(cursor) || MobileMinimapSystem.HitsButton(cursor))
						&& !MobileExternalUiSystem.HitsModPopup(cursor);
			}
		}
		if (!padHudHeld) return buttons;
		TouchPhase phase = cancel ? TouchPhase.Invalid : !down ? TouchPhase.Released
			: pressed ? TouchPhase.Pressed : TouchPhase.Moved;
		Contacts.Add(new MobileTouchContact(PadHudContact, cursor, phase));
		HasAnyControlTouch = true;
		if (cancel || !down) padHudHeld = false;
		return buttons & ~Buttons.Left;
	}
}
