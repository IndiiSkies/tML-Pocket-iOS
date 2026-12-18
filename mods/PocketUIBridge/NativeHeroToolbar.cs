using System;
using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using MobileJoystick;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input.Touch;
using Terraria;

public sealed partial class PocketUIBridge
{
    int heroFinger = -1;
    Type heroViewType;
    PropertyInfo heroToolbar;
    PropertyInfo heroVisible;
    PropertyInfo heroPosition;
    PropertyInfo heroOrigin;
    PropertyInfo heroWidth;
    PropertyInfo heroHeight;
    Type heroToolbarType;
    FieldInfo heroCollapse;
    FieldInfo heroCollapseArrow;
    FieldInfo heroButtons;
    MethodInfo heroCollapseClick;
    object heroPressedCollapse;
    object heroPressedIcon;
    FieldInfo heroChildren;
    FieldInfo heroLeftClick;
    long nextHeroLookup;

    void FindHeroToolbar()
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (heroToolbar != null || now < nextHeroLookup) return;
        nextHeroLookup = now + System.Diagnostics.Stopwatch.Frequency;
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            // tModLoader can rename mod assemblies during loading.
            var mod = assembly.GetType("HEROsMod.HEROsMod");
            if (mod == null) continue;
            heroViewType = assembly.GetType("HEROsMod.UIKit.UIView");
            heroToolbarType = assembly.GetType("HEROsMod.HEROsModServices.ServiceHotbar");
            if (heroViewType == null || heroToolbarType == null) continue;
            heroChildren = heroViewType.GetField("children", instance);
            heroLeftClick = heroViewType.GetField("onLeftClick", instance) ??
                heroViewType.GetField("m_onLeftClick", instance);
            heroVisible = heroViewType.GetProperty("Visible", instance);
            heroPosition = heroViewType.GetProperty("DrawPosition", instance);
            heroOrigin = heroViewType.GetProperty("Origin", instance);
            heroWidth = heroViewType.GetProperty("Width", instance);
            heroHeight = heroViewType.GetProperty("Height", instance);
            heroCollapse = heroToolbarType.GetField("collapseButton", instance);
            heroCollapseArrow = heroToolbarType.GetField("collapseArrow", instance);
            heroCollapseClick = heroToolbarType.GetMethod("collapseArrow_onLeftClick", instance,
                null, new[] { typeof(object), typeof(EventArgs) }, null);
            heroButtons = heroToolbarType.GetField("HotBarChild", instance);
            heroToolbar = mod.GetProperty("ServiceHotbar", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return;
        }
    }

    const float HeroTouchPadding = 16f;

    float HeroHitDistance(object view, Vector2 point)
    {
        if (view == null || heroVisible?.GetValue(view) as bool? != true ||
            !(heroPosition?.GetValue(view) is Vector2 position) ||
            !(heroWidth?.GetValue(view) is float width) ||
            !(heroHeight?.GetValue(view) is float height) || width <= 0 || height <= 0)
            return float.PositiveInfinity;
        if (heroOrigin?.GetValue(view) is Vector2 origin) position -= origin;
        var nearest = Vector2.Clamp(point, position, position + new Vector2(width, height));
        return Vector2.DistanceSquared(point, nearest);
    }

    float HeroCollapseDistance(object toolbar, Vector2 point) =>
        System.Math.Min(HeroHitDistance(heroCollapse?.GetValue(toolbar), point),
            HeroHitDistance(heroCollapseArrow?.GetValue(toolbar), point));

    object FindHeroIcon(object view, Vector2 point, ref float best)
    {
        if (view == null || heroVisible?.GetValue(view) as bool? != true) return null;
        object target = null;
        if (heroChildren?.GetValue(view) is IList children)
        {
            for (int i = children.Count - 1; i >= 0; i--)
            {
                var icon = FindHeroIcon(children[i], point, ref best);
                if (icon != null) target = icon;
            }
        }

        if (heroLeftClick?.GetValue(view) is EventHandler)
        {
            float distance = HeroHitDistance(view, point);
            if (distance < best)
            {
                best = distance;
                return view;
            }
        }
        return target;
    }

    object FindHeroTouchTarget(object toolbar, Vector2 point, out bool collapse)
    {
        float arrowDistance = HeroCollapseDistance(toolbar, point);
        float best = HeroTouchPadding * HeroTouchPadding;
        var icon = FindHeroIcon(heroButtons?.GetValue(toolbar), point, ref best);
        collapse = heroCollapseClick != null && arrowDistance < HeroTouchPadding * HeroTouchPadding &&
            (icon == null || arrowDistance <= best);
        return collapse ? toolbar : icon;
    }

    void UpdateHeroToolbar()
    {
        FindHeroToolbar();
        if (Main.gameMenu) return;
        if (heroFinger >= 0)
        {
            Main.mouseLeft = false;
            Terraria.GameInput.PlayerInput.Triggers.Current.MouseLeft = false;
            Terraria.GameInput.PlayerInput.Triggers.JustPressed.MouseLeft = false;
            Main.LocalPlayer.mouseInterface = true;
        }

        foreach (var touch in MobileTouchInput.GetState())
        {
            int width = TouchPanel.DisplayWidth > 0 ? TouchPanel.DisplayWidth : Main.screenWidth;
            int height = TouchPanel.DisplayHeight > 0 ? TouchPanel.DisplayHeight : Main.screenHeight;
            var normalized = new Vector2(touch.Position.X / System.Math.Max(1, width),
                touch.Position.Y / System.Math.Max(1, height));
            var screen = normalized * new Vector2(Main.screenWidth, Main.screenHeight);
            var ui = Vector2.Transform(screen, Matrix.Invert(Main.UIScaleMatrix));
            if (heroFinger < 0 && touch.State == TouchLocationState.Pressed)
            {
                var toolbar = heroToolbar?.GetValue(null);
                if (toolbar == null || heroVisible?.GetValue(toolbar) as bool? != true) continue;
                var target = FindHeroTouchTarget(toolbar, ui, out bool collapse);
                if (target == null && HeroHitDistance(heroButtons?.GetValue(toolbar), ui) != 0f) continue;
                if (collapse) heroPressedCollapse = toolbar;
                else heroPressedIcon = target;
                heroFinger = touch.Id;
            }
            if (touch.Id != heroFinger) continue;

            MobileTouchInput.Consume(touch.Id);
            Main.LocalPlayer.mouseInterface = true;
            if (touch.State == TouchLocationState.Invalid)
            {
                ReleaseHeroToolbar();
                return;
            }

            if (heroPressedCollapse != null)
            {
                if (touch.State == TouchLocationState.Released)
                {
                    var toolbar = heroPressedCollapse;
                    ReleaseHeroToolbar();
                    if (ReferenceEquals(heroToolbar?.GetValue(null), toolbar) &&
                        ReferenceEquals(FindHeroTouchTarget(toolbar, ui, out var collapse), toolbar) && collapse)
                    {
                        var arrow = heroCollapseArrow?.GetValue(toolbar);
                        heroCollapseClick.Invoke(toolbar, new[] { arrow, EventArgs.Empty });
                    }
                }
                return;
            }

            if (heroPressedIcon != null)
            {
                if (touch.State == TouchLocationState.Released)
                {
                    var icon = heroPressedIcon;
                    ReleaseHeroToolbar();
                    var toolbar = heroToolbar?.GetValue(null);
                    if (toolbar != null && ReferenceEquals(FindHeroTouchTarget(toolbar, ui, out _), icon))
                    {
                        (heroLeftClick?.GetValue(icon) as EventHandler)?.Invoke(icon, EventArgs.Empty);
                    }
                }
                return;
            }

            Main.mouseX = (int)screen.X;
            Main.mouseY = (int)screen.Y;
            HeroMovePointer(normalized.X, normalized.Y, false);
            if (touch.State == TouchLocationState.Pressed) HeroMouseButton(-1, true);
            if (touch.State == TouchLocationState.Released) ReleaseHeroToolbar();
            return;
        }
        ReleaseHeroToolbar();
    }

    void ReleaseHeroToolbar()
    {
        if (heroFinger < 0) return;
        heroFinger = -1;
        if (heroPressedCollapse == null && heroPressedIcon == null) HeroMouseButton(-1, false);
        heroPressedCollapse = null;
        heroPressedIcon = null;
    }

    [DllImport("__Internal", EntryPoint = "RAL_MovePointer")]
    static extern void HeroMovePointer(float x, float y, [MarshalAs(UnmanagedType.I1)] bool relative);

    [DllImport("__Internal", EntryPoint = "RAL_SendBinding")]
    static extern void HeroMouseButton(int binding, [MarshalAs(UnmanagedType.I1)] bool down);
}
