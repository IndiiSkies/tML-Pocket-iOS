
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input.Touch;

namespace MobileJoystick;

// Track drag distance from the original press so off-center taps remain taps.
internal sealed class MobileGrappleControl
{
	internal int ContactId { get; private set; } = int.MinValue;
	internal bool Active => ContactId != int.MinValue;
	internal MobileControlButton Button { get; private set; }
	internal Vector2 Direction { get; private set; }
	internal Vector2 KnobOffset { get; private set; }

	private Vector2 pressPosition;
	private bool dragging;

	internal void SetTapAim(Vector2 direction)
	{
		if (Active && !dragging)
			Direction = direction;
	}

	internal void Begin(MobileControlButton button, MobileTouchContact contact, Vector2 fallbackDirection)
	{
		Button = button;
		ContactId = contact.Id;
		pressPosition = contact.Position;
		dragging = false;

		Direction = fallbackDirection.LengthSquared() > .0001f
			? Vector2.Normalize(fallbackDirection)
			: Vector2.UnitX;

		KnobOffset = Vector2.Zero;
	}

	internal Vector2? Update(MobileTouchContact contact, out bool tap)
	{
		tap = false;

		if (!Active || contact.Id != ContactId)
			return null;

		if (contact.State == TouchLocationState.Invalid)
		{
			Reset();
			return null;
		}

		Vector2 delta = contact.Position - pressPosition;
		float radius = System.Math.Max(1f, Button.Radius);
		float dragThreshold = System.Math.Max(4f, radius * .2f);

		dragging |= delta.LengthSquared() >= dragThreshold * dragThreshold;

		if (dragging)
		{
			// Use the pad center for aiming, but the press position for tap detection.
			Vector2 axis = contact.Position - Button.Center;

			KnobOffset = axis.LengthSquared() < dragThreshold * dragThreshold
				? Vector2.Zero
				: MobileJoystickInput.StickOffset(axis, radius);

			Direction = KnobOffset == Vector2.Zero
				? Vector2.Zero
				: Vector2.Normalize(KnobOffset);
		}

		if (contact.State != TouchLocationState.Released)
			return null;

		tap = !dragging;

		Vector2? result = tap || Direction != Vector2.Zero
			? Direction
			: null;

		Reset();
		return result;
	}

	internal void Reset()
	{
		ContactId = int.MinValue;
		dragging = false;
		Direction = KnobOffset = Vector2.Zero;
	}
}
