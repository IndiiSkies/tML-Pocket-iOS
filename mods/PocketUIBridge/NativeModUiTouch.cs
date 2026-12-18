using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input.Touch;
using MobileJoystick;
using Terraria;

public sealed partial class PocketUIBridge
{
    sealed class ModUiTree
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        internal const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        readonly Type view;
        readonly Func<IEnumerable> roots;
        readonly PropertyInfo visible, position, origin, width, height, overridesMouse, outOfBounds;
        readonly FieldInfo children, click;
        readonly Type scrollView;
        readonly PropertyInfo scrollPosition;

        internal ModUiTree(Type view, Func<IEnumerable> roots)
        {
            this.view = view;
            this.roots = roots;
            visible = view.GetProperty("Visible", Instance);
            position = view.GetProperty("DrawPosition", Instance);
            origin = view.GetProperty("Origin", Instance);
            width = view.GetProperty("Width", Instance);
            height = view.GetProperty("Height", Instance);
            overridesMouse = view.GetProperty("OverridesMouse", Instance);
            outOfBounds = view.GetProperty("UpdateWhenOutOfBounds", Instance);
            children = view.GetField("children", Instance);
            click = view.GetField("onLeftClick", Instance) ?? view.GetField("m_onLeftClick", Instance);
            scrollView = view.Assembly.GetType(view.Namespace + ".UIScrollView");
            scrollPosition = scrollView?.GetProperty("ScrollPosition", Instance);
        }

        internal static ModUiTree ForHero(Assembly assembly)
        {
            var view = assembly.GetType("HEROsMod.UIKit.UIView");
            var root = assembly.GetType("HEROsMod.UIKit.MasterView")?.GetField("masterView", Static);
            return view == null || root == null ? null : new ModUiTree(view, () => new[] { root.GetValue(null) });
        }

        internal static ModUiTree ForCheatSheet(Assembly assembly)
        {
            var owner = assembly.GetType("CheatSheet.CheatSheet");
            var view = assembly.GetType("CheatSheet.UI.UIView");
            var instance = owner?.GetField("instance", Static);
            if (view == null || instance == null) return null;
            var panels = owner.GetFields(Instance).Where(field => view.IsAssignableFrom(field.FieldType)).ToArray();
            return new ModUiTree(view, () =>
            {
                var mod = instance.GetValue(null);
                return mod == null ? Array.Empty<object>() : panels.Select(panel => panel.GetValue(mod));
            });
        }

        internal EventHandler Handler(object element) => click?.GetValue(element) as EventHandler;

        internal void Scroll(object element, float delta)
        {
            // The mod's setter clamps the offset and updates its children.
            if (scrollPosition?.GetValue(element) is float current)
                scrollPosition.SetValue(element, current + delta);
        }

        internal object Find(Vector2 point, ref float best, bool scroll = false)
        {
            object target = null;
            var visited = new HashSet<object>();
            foreach (var root in roots())
            {
                var hit = Find(root, point, ref best, visited, 0, scroll);
                if (hit != null) target = hit;
                if (best == 0f) break;
            }
            return target;
        }

        object Find(object element, Vector2 point, ref float best, HashSet<object> visited, int depth, bool scroll)
        {
            if (element == null || depth == 32 || !view.IsInstanceOfType(element) ||
                visible?.GetValue(element) as bool? != true || !visited.Add(element)) return null;

            float distance = 0f;
            bool hasBounds = false;
            if (position?.GetValue(element) is Vector2 topLeft &&
                width?.GetValue(element) is float w && w > 0 &&
                height?.GetValue(element) is float h && h > 0)
            {
                hasBounds = true;
                if (origin?.GetValue(element) is Vector2 offset) topLeft -= offset;
                var nearest = Vector2.Clamp(point, topLeft, topLeft + new Vector2(w, h));
                distance = Vector2.DistanceSquared(nearest, point);
            }

            object target = null;
            if (children?.GetValue(element) is IList descendants)
            {
                for (int i = descendants.Count - 1; i >= 0; i--)
                {
                    var child = descendants[i];
                    if (child == null || (distance > best && outOfBounds?.GetValue(child) as bool? != true)) continue;
                    var hit = Find(child, point, ref best, visited, depth + 1, scroll);
                    if (hit != null) target = hit;
                    if (best == 0f) return target;
                }
            }

            bool handlesGesture = scroll
                ? scrollPosition?.CanWrite == true && scrollView.IsInstanceOfType(element)
                : overridesMouse?.GetValue(element) as bool? != false && Handler(element) != null;
            if (hasBounds && distance < best && handlesGesture)
            {
                best = distance;
                return element;
            }
            return target;
        }
    }

    ModUiTree heroPanelTree, cheatPanelTree, pressedModTree;
    object pressedModElement, pressedModScroll;
    ModUiTree pressedScrollTree;
    Vector2 modPressPoint, lastScrollPoint;
    bool modGestureDragged;
    int modPanelFinger = -1;
    long lastModUiLookup;

    void ResolveModUiTrees()
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (now - lastModUiLookup < System.Diagnostics.Stopwatch.Frequency) return;
        lastModUiLookup = now;
        if (heroPanelTree != null && cheatPanelTree != null) return;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            heroPanelTree ??= ModUiTree.ForHero(assembly);
            cheatPanelTree ??= ModUiTree.ForCheatSheet(assembly);
        }
    }

    bool UpdateModUiTouch()
    {
        if (Main.gameMenu || Main.ingameOptionsWindow || Main.inFancyUI)
        {
            ReleaseModUiTouch();
            return false;
        }
        var touches = MobileTouchInput.GetState();
        if (touches.Count == 0)
        {
            ReleaseModUiTouch();
            return false;
        }
        ResolveModUiTrees();
        if (heroPanelTree == null && cheatPanelTree == null) return false;

        foreach (var touch in touches)
        {
            if (modPanelFinger >= 0 && touch.Id != modPanelFinger) continue;
            if (modPanelFinger < 0 && touch.State != TouchLocationState.Pressed) continue;
            int width = TouchPanel.DisplayWidth > 0 ? TouchPanel.DisplayWidth : Main.screenWidth;
            int height = TouchPanel.DisplayHeight > 0 ? TouchPanel.DisplayHeight : Main.screenHeight;
            var screen = touch.Position / new Vector2(System.Math.Max(1, width), System.Math.Max(1, height))
                * new Vector2(Main.screenWidth, Main.screenHeight);
            var point = Vector2.Transform(screen, Matrix.Invert(Main.UIScaleMatrix));

            if (modPanelFinger < 0)
            {
                // Prefer the exact button over a nearby padded target.
                float best = 12f * 12f;
                var cheat = cheatPanelTree?.Find(point, ref best);
                var hero = best > 0 ? heroPanelTree?.Find(point, ref best) : null;
                pressedModElement = hero ?? cheat;
                pressedModTree = pressedModElement == null ? null : hero == null ? cheatPanelTree : heroPanelTree;
                // Scroll only when the finger starts inside a visible viewport.
                float withinScroll = 0.01f;
                pressedScrollTree = pressedModTree;
                pressedModScroll = pressedScrollTree?.Find(point, ref withinScroll, scroll: true);
                if (pressedModTree == null)
                {
                    pressedModScroll = cheatPanelTree?.Find(point, ref withinScroll, scroll: true);
                    pressedScrollTree = pressedModScroll == null ? heroPanelTree : cheatPanelTree;
                    if (pressedModScroll == null)
                        pressedModScroll = pressedScrollTree?.Find(point, ref withinScroll, scroll: true);
                }
                if (pressedModElement == null && pressedModScroll == null) continue;
                modPressPoint = lastScrollPoint = point;
                modGestureDragged = false;
                modPanelFinger = touch.Id;
            }

            MobileTouchInput.Consume(touch.Id);
            Main.LocalPlayer.mouseInterface = true;
            if (touch.State is TouchLocationState.Moved or TouchLocationState.Released)
            {
                modGestureDragged |= Vector2.DistanceSquared(point, modPressPoint) >= 36f;
                if (modGestureDragged && pressedModScroll != null && point.Y != lastScrollPoint.Y)
                {
                    pressedScrollTree.Scroll(pressedModScroll, lastScrollPoint.Y - point.Y);
                    lastScrollPoint = point;
                }
            }
            if (touch.State == TouchLocationState.Released)
            {
                var tree = pressedModTree;
                var element = pressedModElement;
                bool click = !modGestureDragged && element != null;
                ReleaseModUiTouch();
                float best = 12f * 12f;
                if (click && ReferenceEquals(tree.Find(point, ref best), element))
                {
                    int mouseX = Main.mouseX, mouseY = Main.mouseY;
                    Main.mouseX = (int)point.X;
                    Main.mouseY = (int)point.Y;
                    try { tree.Handler(element)?.Invoke(element, EventArgs.Empty); }
                    finally { Main.mouseX = mouseX; Main.mouseY = mouseY; }
                }
            }
            else if (touch.State == TouchLocationState.Invalid) ReleaseModUiTouch();
            return true;
        }
        ReleaseModUiTouch();
        return false;
    }

    void ReleaseModUiTouch()
    {
        modPanelFinger = -1;
        pressedModElement = null;
        pressedModTree = null;
        pressedModScroll = null;
        pressedScrollTree = null;
        modGestureDragged = false;
    }
}
