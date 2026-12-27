using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UIElements;

namespace BruteRoute
{
    /// <summary>
    /// Shows a normal game toast, but in the bottom center and above all other windows. In the
    /// usual corner, the website window of some servers covers it. An emote replaces the
    /// tone icon. If the game code changes, the toast stays a normal toast.
    /// </summary>
    internal static class RouteToast
    {
        const float Width = 512f;     // the width of a game toast
        const float Bottom = 40f;     // above the stamina bar
        const float EmoteSize = 64f;  // two lines of text
        const int OnTopMs = 100;

        // catJAM: a sheet of 79 frames. The animation shows them forward and then backward.
        const int Frames = 79, Columns = 9, Rows = 9, FrameMs = 40, FrameSize = 112;

        static MethodInfo showToastMethod;
        static MethodInfo loadImageMethod;   // a direct call needs ReadOnlySpan, which .NET 4.8 does not have
        static FieldInfo toastMapField;
        static VisualElement host;
        static Texture2D catJam, sadCat, politeCat;

        internal static void Enable()
        {
            showToastMethod = AccessTools.Method(typeof(UIToasts), "ShowToast",
                new[] { typeof(string), typeof(string), typeof(ToastTone), typeof(float), typeof(ToastAction?) });
            loadImageMethod = AccessTools.Method(typeof(ImageConversion), "LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
            toastMapField = AccessTools.Field(typeof(UIToasts), "nameToastMap");
        }

        internal static void Disable()
        {
            try
            {
                UIToasts toasts = UnityEngine.Object.FindAnyObjectByType<UIToasts>();
                if (host != null && toasts != null) toasts.HideToast(BruteRouteMod.ModId);
            }
            catch (Exception e) { BruteRouteMod.LogError("toast not hidden: " + e.Message); }
            host?.RemoveFromHierarchy();
            host = null;
            if (catJam != null) UnityEngine.Object.Destroy(catJam);
            if (sadCat != null) UnityEngine.Object.Destroy(sadCat);
            if (politeCat != null) UnityEngine.Object.Destroy(politeCat);
            catJam = sadCat = politeCat = null;
        }

        /// <summary>Success: a fast route. Warning: a slow route. Info: no large difference.</summary>
        internal static void Show(string text, ToastTone tone)
        {
            try
            {
                UIToasts toasts = UnityEngine.Object.FindAnyObjectByType<UIToasts>();
                if (toasts == null || showToastMethod == null) return;
                showToastMethod.Invoke(toasts, new object[] { BruteRouteMod.ModId, text, tone, RouteSettings.ToastSeconds, null });

                if (!(toastMapField?.GetValue(toasts) is Dictionary<string, Toast> map) || !map.TryGetValue(BruteRouteMod.ModId, out Toast toast)) return;
                MoveToTop(toasts.GetComponent<UIManager>().RootVisualElement, toast.VisualElement);
                AddEmote(toast.VisualElement, tone);
            }
            catch (Exception e) { BruteRouteMod.LogError("toast: " + e.Message); }
        }

        static void MoveToTop(VisualElement root, VisualElement toast)
        {
            if (host == null || host.parent != root)
            {
                host?.RemoveFromHierarchy();
                host = new VisualElement { name = "BruteRouteToast", pickingMode = PickingMode.Ignore };
                host.style.position = Position.Absolute;
                host.style.left = Length.Percent(50f);
                host.style.marginLeft = -Width / 2f;
                host.style.width = Width;
                host.style.bottom = Bottom;
                root.Add(host);
            }
            host.Add(toast);
            KeepOnTop();
            // The website window opens after the toast, so look again until the toast is gone.
            toast.schedule.Execute(KeepOnTop).Every(OnTopMs);
        }

        static void KeepOnTop()
        {
            VisualElement root = host?.parent;
            if (root != null && root[root.childCount - 1] != host) host.BringToFront();
        }

        static void AddEmote(VisualElement toast, ToastTone tone)
        {
            VisualElement icon = toast.Q("ToneIcon");
            Texture2D texture = tone == ToastTone.Success ? Load(ref catJam, "catjam.png")
                : tone == ToastTone.Info ? Load(ref politeCat, "politecat.png") : Load(ref sadCat, "sadcat.png");
            if (icon?.parent == null || texture == null) return;

            var emote = new Image { name = "BruteRouteEmote", image = texture, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            emote.style.width = EmoteSize;
            emote.style.height = EmoteSize;
            emote.style.flexShrink = 0f;
            emote.style.marginRight = 16f;
            if (tone == ToastTone.Success)
            {
                float start = Time.realtimeSinceStartup;
                emote.uv = FrameUv(0);
                emote.schedule.Execute(() =>
                {
                    emote.uv = FrameUv((int)((Time.realtimeSinceStartup - start) * 1000f / FrameMs));
                    emote.MarkDirtyRepaint();   // a new uv alone does not draw the image again
                }).Every(FrameMs);
            }
            icon.parent.Insert(icon.parent.IndexOf(icon), emote);
            icon.style.display = DisplayStyle.None;
        }

        /// <summary>The part of the sheet for a step of the animation. The sheet starts at the top left, uv at the bottom left.</summary>
        static Rect FrameUv(int step)
        {
            step %= 2 * Frames;
            int frame = step < Frames ? step : 2 * Frames - 1 - step;
            const float edge = 0.5f;   // half a pixel, so that the next frame does not show at the edge
            const float w = Columns * FrameSize, h = Rows * FrameSize;
            return new Rect((frame % Columns * FrameSize + edge) / w, 1f - ((frame / Columns + 1) * FrameSize - edge) / h,
                (FrameSize - 2 * edge) / w, (FrameSize - 2 * edge) / h);
        }

        static Texture2D Load(ref Texture2D texture, string name)
        {
            if (texture != null) return texture;
            using (Stream stream = typeof(RouteToast).Assembly.GetManifestResourceStream("BruteRoute.images." + name))
            using (var bytes = new MemoryStream())
            {
                stream.CopyTo(bytes);
                var loaded = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                if (loadImageMethod != null && (bool)loadImageMethod.Invoke(null, new object[] { loaded, bytes.ToArray(), true })) return texture = loaded;
                UnityEngine.Object.Destroy(loaded);
                return null;
            }
        }
    }
}
