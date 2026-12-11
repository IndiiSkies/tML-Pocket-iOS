// Verbatim Transform and MaximumScaleFor from MobileInterfaceLayoutProfile.cs.
using System;
using Microsoft.Xna.Framework;
namespace ReferenceProfile;
public sealed class MobileInterfaceRegionLayout { public float CenterX,CenterY,Scale; }
public static class MobileInterfaceLayoutProfile {
 const float MinimumScale=.5f, MaximumScale=2f;
 static bool IsFinite(float value)=>float.IsFinite(value);
	public static Rectangle Transform(MobileInterfaceRegionLayout entry, Rectangle rectangle, Rectangle defaultGroupBounds, Rectangle viewport)
		=> Transform(entry, rectangle, defaultGroupBounds, viewport, viewport);

	public static Rectangle Transform(MobileInterfaceRegionLayout entry, Rectangle rectangle, Rectangle defaultGroupBounds, Rectangle viewport, Rectangle usableBounds)
	{
		if (entry == null || !IsFinite(entry.CenterX) || !IsFinite(entry.CenterY) || !IsFinite(entry.Scale)) return rectangle;
		float scale = Math.Clamp(entry.Scale, MinimumScale, MaximumScaleFor(defaultGroupBounds, usableBounds));
		float centerX = Math.Clamp(entry.CenterX, 0f, 1f) * viewport.Width + viewport.X;
		float centerY = Math.Clamp(entry.CenterY, 0f, 1f) * viewport.Height + viewport.Y;
		float defaultCenterX = defaultGroupBounds.Center.X;
		float defaultCenterY = defaultGroupBounds.Center.Y;
		centerX = Math.Clamp(centerX, usableBounds.Left + Math.Min(defaultGroupBounds.Width * scale * .5f, usableBounds.Width * .5f),
			usableBounds.Right - Math.Min(defaultGroupBounds.Width * scale * .5f, usableBounds.Width * .5f));
		centerY = Math.Clamp(centerY, usableBounds.Top + Math.Min(defaultGroupBounds.Height * scale * .5f, usableBounds.Height * .5f),
			usableBounds.Bottom - Math.Min(defaultGroupBounds.Height * scale * .5f, usableBounds.Height * .5f));
		float x = centerX + (rectangle.X - defaultCenterX) * scale;
		float y = centerY + (rectangle.Y - defaultCenterY) * scale;
		int width = Math.Max(1, (int)MathF.Round(rectangle.Width * scale));
		int height = Math.Max(1, (int)MathF.Round(rectangle.Height * scale));
		return new Rectangle((int)MathF.Round(x), (int)MathF.Round(y), width, height);
	}

	public static float MaximumScaleFor(Rectangle groupBounds, Rectangle usableBounds)
	{
		if (groupBounds.Width <= 0 || groupBounds.Height <= 0) return MaximumScale;
		float fitWidth = usableBounds.Width / (float)groupBounds.Width;
		float fitHeight = usableBounds.Height / (float)groupBounds.Height;
		return Math.Clamp(Math.Min(fitWidth, fitHeight), MinimumScale, MaximumScale);
	}

}
