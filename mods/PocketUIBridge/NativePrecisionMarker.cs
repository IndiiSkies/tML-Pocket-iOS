using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
namespace MobileJoystick {internal static partial class MobilePrecisionMagnifier {
	internal static bool UsesPrecisionGrid(Item item, bool smart) => MobileWorldInteraction.IsPrecisionItem(item) && !smart;
	internal static Color AimColor => Color.White * (MobileJoystickConfig.Instance?.CursorOpacity ?? 1f);

	// Scene touches and the aim stick share one marker policy. Only the image is
	// magnified; the marker retains a readable size inside the lens.
	internal static void DrawAimMarker(SpriteBatch batch, Vector2 point, float scale,
		Rectangle? lens = null, Rectangle? sampled = null)
	{
		Vector2 ratio = lens.HasValue ? lens.Value.Size() / sampled.Value.Size() : Vector2.One;
		Vector2 offset = lens.HasValue ? lens.Value.Location.ToVector2() - sampled.Value.Location.ToVector2() * ratio : Vector2.Zero;
		Vector2 marker = point * ratio + offset;
		bool gridVisible = UsesPrecisionGrid(Main.LocalPlayer.HeldItem, MobileJoystickInput.SmartCursorEnabled);
		if (MobileJoystickInput.SmartCursorEnabled) {
			float diameter = (MobileJoystickConfig.Instance?.AimReticleSize ?? 28f) * scale;
			if (!DefaultControlTextures.TryDraw(batch, "AimReticle", marker, diameter, AimColor))
				NativeControlTheme.Reticle(batch, marker, diameter, AimColor);
			return;
		}
		Vector2 world = MobileWorldInteraction.ToWorld(point);
		Point tile = world.ToTileCoordinates();
		Vector2 first = MobileWorldInteraction.ToScreen(new Vector2((tile.X - 2) * 16, (tile.Y - 2) * 16)) * ratio + offset;
		Vector2 last = MobileWorldInteraction.ToScreen(new Vector2((tile.X + 3) * 16, (tile.Y + 3) * 16)) * ratio + offset;
		var grid = new Rectangle((int)Math.Min(first.X, last.X), (int)Math.Min(first.Y, last.Y),
			(int)Math.Abs(last.X - first.X), (int)Math.Abs(last.Y - first.Y));
		for (int i = 0; gridVisible && i <= 5; i++) {
			Stroke(new Rectangle(grid.X + grid.Width * i / 5, grid.Y, 1, grid.Height), AimColor * .55f);
			Stroke(new Rectangle(grid.X, grid.Y + grid.Height * i / 5, grid.Width, 1), AimColor * .55f);
		}
		// The precision grid is geometry; its center uses the same world cross artwork.
		DrawWorldCross(batch, marker, scale);

		void Stroke(Rectangle bounds, Color color)
		{
			if (lens.HasValue) bounds = Rectangle.Intersect(bounds, lens.Value);
			if (bounds.Width > 0 && bounds.Height > 0) batch.Draw(TextureAssets.MagicPixel.Value, bounds, color);
		}
	}

	internal static void DrawWorldCross(SpriteBatch batch, Vector2 marker, float scale)
	{
		float crosshairSize = (MobileJoystickConfig.Instance?.AimCrosshairSize ?? 36f) * scale;
		if (!DefaultControlTextures.TryDraw(batch, "WorldAimCross", marker, crosshairSize, AimColor)) {
			Texture2D cross = TextureAssets.Cursors[16].Value;
			batch.Draw(cross, marker, null, AimColor, 0, cross.Size() * .5f,
				crosshairSize / Math.Max(cross.Width, cross.Height), SpriteEffects.None, 0);
		}
	}

}}
