using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using ReLogic.Graphics;
using Terraria.GameContent;
namespace MobileJoystick {
// Derived only from the adjacent verbatim MobileMenuPreview.fragment. UIKit
// owns input; this bridge retains the original live-item drawing operations.
internal sealed class SourceEditorPreview {
internal int width,height;internal bool down,waitForRelease,editorInputBlocked,presetPickerOpen;
internal Vector2 pressPosition,pointer;internal Rectangle touchEditorPanel;
internal string selectedControlId;internal TouchEditorView touchEditorView;
internal enum TouchEditorView {Overview,Edit}
internal struct Layout {internal float Scale;}internal Layout layout;
internal void Draw(SpriteBatch batch,MobileCustomPreset preset){if(MobileJoystickConfig.Instance.ControlLayout==MobileControlLayoutMode.Custom)DrawCustomPreview(batch,MobileJoystickLayout.CreateControlsLayout(MobileJoystickConfig.Instance,width,height,preset),preset);else DrawTouchEditorControls(batch,MobileJoystickLayout.CreateControlsLayout(MobileJoystickConfig.Instance,width,height),false);}
void DrawControlLabel(SpriteBatch batch,string text,Vector2 center,float radius)=>Label(batch,text,new Rectangle((int)(center.X-radius),(int)(center.Y-radius),(int)(radius*2),(int)(radius*2)),.55f,true);
void DrawControlTexture(SpriteBatch batch,string name,Vector2 center,float size,Color color)=>NativeControlTheme.Legacy(batch,name,center,size,color);
void DrawKeyboardLabel(SpriteBatch batch,string text,Vector2 center,float maximum,float scale,Color color)=>MobileKeyboardBindings.DrawLabel(batch,text,center,maximum,scale,color);
	private void Label(SpriteBatch sb, string text, Rectangle r, float font, bool center = false, Color? color = null, bool right = false, bool display = false)
	{
		font *= MobileUiMetrics.FontScale;
		if (display) font *= MobileUiMetrics.DisplayFontScale;
		font *= 1.45f;
		DynamicSpriteFont face = display ? Main.fontDeathText : Main.fontMouseText;
		Vector2 size = face.MeasureString(text);
		float scale = Math.Min(font*layout.Scale, (r.Width-10*layout.Scale)/Math.Max(1,size.X));
		int top = int.MaxValue, bottom = int.MinValue, lineTop = 0;
		foreach (char c in text) {
			if (c == '\n') { lineTop += face.LineSpacing; continue; }
			if (char.IsWhiteSpace(c) || !PocketUIBridge.GlyphMetrics(face,c,out var padding,out var glyph)) continue;
			top = Math.Min(top, lineTop + padding.Y);
			bottom = Math.Max(bottom, lineTop + padding.Y + glyph.Height);
		}
		float middle = top == int.MaxValue ? size.Y / 2 : (top + bottom) / 2f;
		Vector2 position = new(right ? r.Right - size.X * scale : center ? r.Center.X - size.X * scale / 2 : r.X, r.Center.Y - middle * scale);
		position = new Vector2(MathF.Round(position.X), MathF.Round(position.Y));
		int border = Math.Max(1, (int)MathF.Round(layout.Scale));
		for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
			if (x != 0 || y != 0) sb.DrawString(face, text, position + new Vector2(x * border, y * border), Color.Black, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
		sb.DrawString(face, text, position, color ?? Color.White, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
	}

	private void DrawCustomPreview(SpriteBatch sb, MobileControlLayout controls, MobileCustomPreset preset)
	{
		if (preset == null) return;
		foreach (MobileCustomControl control in preset.Controls) {
			float opacity = MobileJoystickConfig.Instance?.Opacity ?? .78f;
			float radius = MobileJoystickLayout.GetCustomControlRadius(control, controls.Scale, height);
			Vector2 center = MobileJoystickLayout.GetCustomControlCenter(control, width, height, radius);
			if (preset.UseMobileLayoutPositions) {
				if (control.Kind == MobileCustomControlKind.Joystick) {
					var stick = controls.Sticks.FirstOrDefault(s => s.Role == control.JoystickRole);
					if (stick.Radius == 0) continue;
					center = stick.Center;
					radius = stick.Radius;
				} else {
					var button = controls.Buttons.FirstOrDefault(b => b.Action == control.Action);
					if (button.Radius == 0) continue;
					center = button.Center;
					radius = button.Radius;
				}
			}
			bool selected = touchEditorView == TouchEditorView.Edit && control.Id == selectedControlId;
			bool held = touchEditorView == TouchEditorView.Overview && PreviewControlHeld(center, radius);
			Color color = Color.White;
			if (held) opacity = 1f;
			if (control.Launcher != null) {
				LauncherControlArtwork.Draw(sb, new MobileControlButton(MobileControlAction.LauncherControl, "", center, radius, control.Id,
					launcher: control.Launcher, dimensions: control.Launcher.Dimensions(height, control.Size),
					customTexture: control.CustomTexture), Color.White * opacity, selected);
				continue;
			}
			if (CustomControlTextures.Draw(sb, control.CustomTexture, center, new Vector2(radius * 2), color * opacity)) continue;
			if (control.Appearance is { } appearance) {
				if (control.Kind == MobileCustomControlKind.Joystick)
					LauncherControlArtwork.DrawStyledStick(sb, appearance, center, radius, PreviewStickOffset(center, radius), color * opacity, held);
				else LauncherControlArtwork.DrawStyledButton(sb, new(control.Action, "", center, radius, control.Id, appearance: appearance, name: control.Name), color * opacity, held);
				continue;
			}
			if (control.Kind == MobileCustomControlKind.Joystick) {
                NativeControlTheme.Stick(sb, control.JoystickRole, center, radius,
                    PreviewStickOffset(center, radius), color * opacity, held, selected, control.TextureName);
                continue;
            }
			if (control.Kind == MobileCustomControlKind.RadialMenu && (selected || held)) {
				DrawEditorRadialPreview(sb, control, center, radius, selected);
				continue;
			}
			if (control.Kind == MobileCustomControlKind.RadialMenu && MobileControlArtwork.DrawButton(sb, MobileControlAction.RadialMenu, center, radius, color * opacity, textureName: control.TextureName)) continue;
			if (control.Kind == MobileCustomControlKind.Button && control.Action == MobileControlAction.KeyboardKey) {
				string keyTexture = string.IsNullOrWhiteSpace(control.TextureName) ? MobileJoystickLayout.GetDefaultTexture(control.Action) : control.TextureName;
				DrawControlTexture(sb, keyTexture, center, radius * 2f, color * opacity);
				DrawKeyboardLabel(sb, control.KeyboardKey, center, radius * 1.65f, .65f * layout.Scale, color * opacity);
				continue;
			}
			if (control.Kind == MobileCustomControlKind.Button && MobileControlArtwork.DrawButton(sb, control.Action, center, radius,
				color * opacity, selected || held, textureName: control.TextureName)) continue;
			string texture = string.IsNullOrWhiteSpace(control.TextureName)
				? MobileJoystickLayout.GetDefaultTexture(control.Kind == MobileCustomControlKind.RadialMenu ? MobileControlAction.RadialMenu : control.Action)
				: control.TextureName;
			if (control.Action == MobileControlAction.AimModeToggle) texture = MobileJoystickInput.AimAndUseMode ? "AimUseMode" : "PhoneInteractGlyph";
			if (control.Action == MobileControlAction.TargetLockToggle) texture = MobileJoystickInput.TargetLockEnabled ? "TargetLockOff" : "TargetLockOn";
			if (control.Action == MobileControlAction.SmartCursor) texture = MobileJoystickInput.SmartCursorEnabled ? "SmartCursorOff" : "SmartCursor";
			if (control.Action is MobileControlAction.Interact or MobileControlAction.UseItem) texture = "ItemButtonFrame";
			DrawControlTexture(sb, texture, center, radius * 2f, color * opacity);
			if (selected || held) DrawSelectedEditorButton(sb, control.Action, center, radius);
			if (control.Action is MobileControlAction.Interact or MobileControlAction.UseItem)
				MobileJoystickSystem.DrawItemIcon(sb, control.Action == MobileControlAction.Interact
					? MobileJoystickInput.GetPriorityRightClickOrHeldItem() : MobileJoystickInput.GetHeldItem(), center, radius * 1.35f, color * opacity);
		}
	}

	private void DrawEditorSprite(SpriteBatch sb, string name, Vector2 center, float size, Color color)
	{
		NativeControlTheme.Legacy(sb, name, center, size, color);
	}

	private bool PreviewControlHeld(Vector2 center, float radius)
		=> down && !waitForRelease && !editorInputBlocked && !presetPickerOpen
			&& !touchEditorPanel.Contains(pressPosition.ToPoint())
			&& Vector2.DistanceSquared(pressPosition, center) <= radius * radius;

	private Vector2 PreviewStickOffset(Vector2 center, float radius)
	{
		if (touchEditorView != TouchEditorView.Overview || !PreviewControlHeld(center, radius) || radius <= 0f) return Vector2.Zero;
		Vector2 offset = (pointer - center) / radius;
		return offset.LengthSquared() > 1f ? Vector2.Normalize(offset) : offset;
	}

	private void DrawSelectedEditorButton(SpriteBatch sb, MobileControlAction action, Vector2 center, float radius)
	{
        MobileControlArtwork.DrawButton(sb, action, center, radius, Color.White, true);
	}

	private static Vector2 EditorRadialDirection(int slot) => slot switch {
		0 => -Vector2.UnitY, 1 => Vector2.UnitX, 2 => Vector2.UnitY, _ => -Vector2.UnitX
	};

	private void DrawEditorRadialPreview(SpriteBatch sb, MobileCustomControl control, Vector2 center, float radius, bool selected)
	{
		MobileControlArtwork.DrawRadialFrame(sb, center, radius, Color.White * .8f);
		for (int slot = 0; slot < 4; slot++) {
			Vector2 position = center + EditorRadialDirection(slot) * radius * 2.05f;
			MobileControlAction action = control.RadialActions[slot];
			if (action == MobileControlAction.KeyboardKey)
				DrawKeyboardLabel(sb, control.RadialKeyboardKeys.ElementAtOrDefault(slot), position, radius * 1.5f, .65f * layout.Scale, Color.White);
			else if (!MobileControlArtwork.DrawActionIcon(sb, action, position, radius, Color.White))
				DrawControlTexture(sb, MobileJoystickLayout.GetDefaultTexture(action), position, radius, Color.White);
			Vector2 numberCenter = center + EditorRadialDirection(slot) * radius * 1.25f;
			Label(sb, (slot + 1).ToString(), new Rectangle((int)(numberCenter.X - radius / 2), (int)(numberCenter.Y - radius / 2),
				(int)radius, (int)radius), .6f, true);
			Rectangle hit = new((int)(position.X - radius * .6f), (int)(position.Y - radius * .6f), (int)(radius * 1.2f), (int)(radius * 1.2f));
			// Native UIKit owns the matching radial hit regions.
		}
	}

	private void DrawTouchEditorControls(SpriteBatch sb, MobileControlLayout controls, bool editable)
	{
		Color color = Color.White * (MobileJoystickConfig.Instance?.Opacity ?? .78f);
        NativeControlTheme.Stick(sb, MobileJoystickRole.Move, controls.JoystickCenter,
            controls.JoystickRadius, PreviewStickOffset(controls.JoystickCenter, controls.JoystickRadius), color);
        if (controls.AttackRadius > 0f)
            NativeControlTheme.Stick(sb, MobileJoystickRole.Aim, controls.AttackCenter,
                controls.AttackRadius, PreviewStickOffset(controls.AttackCenter, controls.AttackRadius), color);
        foreach (MobileControlButton button in controls.Buttons) {
            if (button.Action is MobileControlAction.Inventory or MobileControlAction.Settings) continue;
            MobileControlArtwork.DrawButton(sb, button.Action, button.Center, button.Radius, color,
                PreviewControlHeld(button.Center, button.Radius), textureName: button.TextureName);
        }
		if (editable) {
			DrawControlLabel(sb, PocketUIBridge.SourceLocalize("Move"), controls.JoystickCenter, controls.JoystickRadius);
			if (controls.AttackRadius > 0f) DrawControlLabel(sb, PocketUIBridge.SourceLocalize("Aim"), controls.AttackCenter, controls.AttackRadius);
		}
	}

}}
