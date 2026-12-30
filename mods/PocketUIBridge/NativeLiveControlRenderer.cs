using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using ReLogic.Graphics;
namespace MobileJoystick { public sealed partial class MobileJoystickSystem {
	internal void DrawControls(bool inventoryOverlay = false)
	{
		MobileJoystickConfig config = MobileJoystickConfig.Instance;
		bool editingHud = MobileMenuSystem.DrawingEditorHud;
		if (config == null || !editingHud && (!config.EnableMobileControls || !MobileJoystickInput.EnabledThisFrame && !inventoryOverlay)
			|| MobileMenuSystem.UsesDirectEditorTouch && !MobileMenuSystem.EditingInterfaceLayout
			|| editingHud && (Main.LocalPlayer.dead || Main.LocalPlayer.ghost || Main.LocalPlayer.talkNPC >= 0)) {
			return;
		}

		SpriteBatch spriteBatch = Main.spriteBatch;
		BeginSmoothControls(spriteBatch);
		MobileControlLayout layout = editingHud ? MobileJoystickLayout.CreateControlsLayout(config, Main.screenWidth, Main.screenHeight) : MobileJoystickInput.Layout;
		if (inventoryOverlay && (!MobileJoystickInput.EnabledThisFrame || layout.Buttons == null))
			layout = MobileJoystickInput.CreateLayout(config);
		Color color = Color.White * config.Opacity;

        foreach (MobileControlStick stick in layout.Sticks) {
            if(PocketUIBridge.SourceNativeInventoryFallback)continue;
			if (stick.Role == MobileJoystickRole.Grapple) continue;
			if (!MobileJoystickInput.IsStickAvailable(stick)) continue;
            bool moving = stick.Role == MobileJoystickRole.Move;
            bool active = moving ? MobileJoystickInput.MoveStick == stick : MobileJoystickInput.AimStick == stick;
            Vector2 offset = !active ? Vector2.Zero : moving ? MobileJoystickInput.JoystickVector : MobileJoystickInput.AttackKnobOffset;
			if (CustomControlTextures.Draw(spriteBatch, stick.CustomTexture, stick.Center + offset * stick.Radius * .46f,
				new Vector2(stick.Radius * 2), active ? Color.White : color)) continue;
			if (stick.Appearance != null) {
				LauncherControlArtwork.DrawStyledStick(spriteBatch, stick.Appearance, stick.Center, stick.Radius, offset, color, active);
				continue;
			}
			NativeControlTheme.Stick(spriteBatch, stick.Role, stick.Center, stick.Radius, offset, color, active, textureName: stick.TextureName);
            if (moving && config.JoystickUpJumps)
                NativeControlTheme.Legacy(spriteBatch, "MoveJumpHint", stick.Center - new Vector2(0, stick.Radius * .76f), 25f * layout.Scale, color);
        }

		foreach (MobileControlButton button in layout.Buttons) {
            if(PocketUIBridge.SourceNativeInventoryFallback&&button.Action!=MobileControlAction.Inventory&&button.Action!=MobileControlAction.Settings&&!MobileJoystickInput.IsTopHudButton(button))continue;
			if (inventoryOverlay ? !MobileJoystickInput.ShowOnInventoryOverlay(button) : !MobileJoystickInput.IsButtonAvailable(button)) continue;
			if (button.Launcher != null) { LauncherControlArtwork.Draw(spriteBatch, button, color); continue; }
			if (!inventoryOverlay && button.Id == null && button.Action is MobileControlAction.Inventory or MobileControlAction.Settings) {
				continue;
			}

			bool active = button.Action switch {
				MobileControlAction.ModKeybind => MobileModKeybinds.IsHeld(button.ModKeybind),
				MobileControlAction.KeyboardKey => MobileKeyboardBindings.IsHeld(button.KeyboardKey),
				MobileControlAction.PerformanceDisplay => MobilePerformanceHud.Visible,
				_ => MobileJoystickInput.IsActionDown(button.Action)
			};
			if (!MobileControlArtwork.ShowLockedTarget(button.Action) && CustomControlTextures.Draw(spriteBatch, button.CustomTexture, button.Center, new Vector2(button.Radius * 2), active ? Color.White : color)) continue;
			if (button.Appearance != null) {
				LauncherControlArtwork.DrawStyledButton(spriteBatch, button, color, active, live: true);
				continue;
			}
			if (MobileHudArtwork.DrawToolbar(button, MobileJoystickInput.IsActionDown(button.Action))) continue;
			if (button.Action == MobileControlAction.KeyboardKey) {
				DrawTexture(spriteBatch, button.TextureName, button.Center, button.Radius * 2f, active ? Color.White : color);
				MobileKeyboardBindings.DrawLabel(spriteBatch, button.KeyboardKey, button.Center, button.Radius * 1.65f,
					.65f * layout.Scale, active ? Color.White : color);
				continue;
			}
			if (button.Action == MobileControlAction.ModKeybind) {
				DrawTexture(spriteBatch, "ItemButtonFrame", button.Center, button.Radius * 2f, active ? Color.White : color);
				string label = MobileModKeybinds.Label(button.ModKeybind);
				float textScale = Math.Min(.55f * layout.Scale, button.Radius * 1.65f / Math.Max(1f, FontAssets.MouseText.Value.MeasureString(label).X));
				Utils.DrawBorderString(spriteBatch, label, button.Center, active ? Color.White : color, textScale, .5f, .5f);
				continue;
			}
			if (button.Action == MobileControlAction.Grapple) {
				var grapple = MobileJoystickInput.ActiveGrapple;
				bool held = grapple.Active && (button.Id != null ? grapple.Button.Id == button.Id : grapple.Button.Center == button.Center);
				Vector2 center = button.Center;
				if (held) {
					DrawTexture(spriteBatch, "PhoneGrapplePad", center, button.Radius * 2.6f, new Color(26, 40, 48) * (color.A / 255f));
					center += grapple.KnobOffset * button.Radius;
				}
				MobileControlArtwork.DrawButton(spriteBatch, button.Action, center, button.Radius, held ? Color.White : color,
					held, textureName: button.TextureName);
				continue;
			}
			if (button.Action == MobileControlAction.Interact && MobileJoystickInput.InteractHeld
				&& MobileJoystickInput.InteractButton.Equals(button)) {
				if (MobileInteractionArtwork.HasTarget) {
					MobileControlArtwork.DrawButton(spriteBatch, button.Action, button.Center, button.Radius, Color.White, true, textureName: button.TextureName);
					continue;
				}
				NativeControlTheme.Stick(spriteBatch, MobileJoystickRole.Aim, button.Center, button.Radius * 1.4f,
					MobileJoystickInput.InteractKnobOffset, Color.White, true,
					itemOverride: MobileJoystickInput.GetPriorityRightClickOrHeldItem());
				continue;
			}
			if (button.Action != MobileControlAction.Heal && MobileControlArtwork.DrawButton(spriteBatch, button.Action, button.Center, button.Radius, color,
				active, textureName: GetButtonTexture(button))) continue;
			if (button.Action == MobileControlAction.Interact) {
				DrawItemButton(spriteBatch, button.Center, button.Radius, MobileJoystickInput.GetPriorityRightClickOrHeldItem(), active ? Color.White : color);
				continue;
			}

			if (button.Action == MobileControlAction.UseItem) {
				DrawItemButton(spriteBatch, button.Center, button.Radius, MobileJoystickInput.GetHeldItem(), active ? Color.White : color);
				continue;
			}

			if (button.Action == MobileControlAction.Heal) {
				Item heal = MobileControlArtwork.GetActionItem(MobileControlAction.Heal);
				if (heal != null) {
					MobileControlArtwork.DrawButton(spriteBatch, button.Action, button.Center, button.Radius, color, active, heal, GetButtonTexture(button));
				}
				else {
					MobileControlArtwork.DrawButton(spriteBatch, button.Action, button.Center, button.Radius, color * .45f);
				}
				continue;
			}

			DrawTexture(spriteBatch, GetButtonTexture(button), button.Center, button.Radius * 2f, active ? Color.White : color);
		}

		if (MobileJoystickInput.AimOnlyMode && !inventoryOverlay && !editingHud && !Main.mapFullscreen) {
			MobilePrecisionMagnifier.DrawWorldCross(spriteBatch, MobileJoystickInput.AimOnlyCursor, layout.Scale * 1.08f);
		} else if (MobileJoystickInput.ShowTouchCrosshair) {
			Vector2 crosshairPosition = MobileJoystickInput.TouchCrosshairPosition;
			MobilePrecisionMagnifier.DrawAimMarker(spriteBatch, crosshairPosition, layout.Scale * 1.08f);
		}
		if (MobileJoystickInput.GrappleHeld) {
			Vector2 origin = MobileWorldInteraction.ToScreen(Main.LocalPlayer.MountedCenter);
			Vector2 target = origin + MobileJoystickInput.ActiveGrapple.Direction * MobileJoystickInput.CharacterAimRadius;
			target.X = MathHelper.Clamp(target.X, 0f, Main.screenWidth - 1f);
			target.Y = MathHelper.Clamp(target.Y, 0f, Main.screenHeight - 1f);
			DrawTouchCrosshair(spriteBatch, target, layout.Scale, Color.White);
		}

		if (!inventoryOverlay || MobileJoystickInput.ShowOnInventoryOverlay(MobileJoystickInput.ActiveRadial.Button))
			DrawRadialControl(spriteBatch, color);
		DrawStatusText(spriteBatch, layout);
	}


	private static void BeginSmoothControls(SpriteBatch spriteBatch)
	{
		// These layers use physical screen coordinates. Linear sampling hides the
		// uneven stair steps that fractional scaling would create with point sampling.
		spriteBatch.End();
		spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, MobileControlArtwork.ControlSampler,
			DepthStencilState.None, RasterizerState.CullCounterClockwise);
	}


	private void DrawItemButton(SpriteBatch spriteBatch, Vector2 center, float radius, Item item, Color color)
	{
		DrawTexture(spriteBatch, "ItemButtonFrame", center, radius * 2.12f, color);
		DrawItemIcon(spriteBatch, item, center, radius * 1.35f, color);
	}

	private bool DrawTexture(SpriteBatch spriteBatch, string name, Vector2 center, float maxSize, Color color)
        => NativeControlTheme.Legacy(spriteBatch, name, center, maxSize, color);

	private void DrawTouchCrosshair(SpriteBatch spriteBatch, Vector2 center, float scale, Color color)
	{
		DrawTexture(spriteBatch, "AimReticle", center, 28f * scale, color);
	}


	private static string GetButtonTexture(MobileControlButton button) => button.TextureName;

	private static void DrawStatusText(SpriteBatch spriteBatch, MobileControlLayout layout)
	{
		string text = MobileJoystickInput.StatusText;
		if (string.IsNullOrWhiteSpace(text) || MobileJoystickInput.StatusTextOpacity <= 0f) {
			return;
		}

		float textScale = (text == MobileJoystickInput.AimModeLabel ? 3f : 1.5f) * MathHelper.Clamp(layout.Scale * 0.5f, .78f, 1.02f) * MobileUiMetrics.FontScale;
		float measuredWidth = FontAssets.MouseText.Value.MeasureString(text).X;
		if (measuredWidth > 0f) textScale = Math.Min(textScale, Main.screenWidth * .92f / measuredWidth);
		Vector2 position = new(Main.screenWidth * 0.5f, Main.screenHeight * 0.705f);
		Utils.DrawBorderString(spriteBatch, text, position, Color.White * MobileJoystickInput.StatusTextOpacity, textScale, 0.5f, 0.5f);
	}


}}
