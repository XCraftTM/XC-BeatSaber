#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HMUI;
using TMPro;
using UnityEngine;
using XC.UI.Theme;

namespace XC.UI.Assets
{
    /// <summary>Built-in crisp vector-rendered SDF icons for XC.UI (zero external image files).</summary>
    public enum XcIconId
    {
        /// <summary>No icon.</summary>
        None = 0,

        /// <summary>Checkmark.</summary>
        Check,

        /// <summary>Close / clear cross.</summary>
        Close,

        /// <summary>Left chevron arrow.</summary>
        ChevronLeft,

        /// <summary>Right chevron arrow.</summary>
        ChevronRight,

        /// <summary>Up chevron arrow.</summary>
        ChevronUp,

        /// <summary>Down chevron arrow.</summary>
        ChevronDown,

        /// <summary>Plus sign.</summary>
        Plus,

        /// <summary>Minus sign.</summary>
        Minus,

        /// <summary>Settings gear.</summary>
        Gear,

        /// <summary>Play triangle.</summary>
        Play,

        /// <summary>Search magnifying glass.</summary>
        Search,

        /// <summary>Padlock (locked / host-only).</summary>
        Lock,

        /// <summary>Host crown.</summary>
        Crown,

        /// <summary>Single user silhouette.</summary>
        User,

        /// <summary>Microphone active.</summary>
        Mic,

        /// <summary>Microphone muted.</summary>
        MicOff,

        /// <summary>Info circle.</summary>
        Info,

        /// <summary>Warning triangle.</summary>
        Warning,

        /// <summary>Gamepad controller.</summary>
        Gamepad,

        /// <summary>Theme palette / sparkles.</summary>
        Palette,

        /// <summary>Keyboard icon.</summary>
        Keyboard,

        /// <summary>Trash / delete.</summary>
        Trash,

        /// <summary>Copy / duplicate.</summary>
        Copy,

        /// <summary>Sliders / tuning.</summary>
        Sliders,

        /// <summary>Shield / moderation.</summary>
        Shield,

        /// <summary>Meta infinity loop symbol (Standalone Quest).</summary>
        Meta,

        /// <summary>Steam piston-and-wheel symbol (PCVR / Steam).</summary>
        Steam,

        /// <summary>Eye icon (show/hide room code).</summary>
        Eye,

        /// <summary>Open padlock (public room).</summary>
        Unlock,

        /// <summary>Download arrow into tray (map downloading status).</summary>
        Download,

        /// <summary>Modifier icon: No Fail (shield).</summary>
        ModNoFail,

        /// <summary>Modifier icon: Faster Song (double fast-forward arrows).</summary>
        ModFasterSong,

        /// <summary>Modifier icon: Slower Song (double rewind arrows).</summary>
        ModSlowerSong,

        /// <summary>Modifier icon: Disappearing Arrows (faded/outlined arrow).</summary>
        ModDisappearingArrows,

        /// <summary>Modifier icon: Ghost Notes (ghost silhouette).</summary>
        ModGhostNotes,

        /// <summary>Modifier icon: No Bombs (crossed bomb).</summary>
        ModNoBombs,

        /// <summary>Modifier icon: No Walls (native game icon).</summary>
        ModNoWalls,

        /// <summary>Modifier icon: Super Fast Song (native game icon).</summary>
        ModSuperFastSong,

        /// <summary>Modifier icon: Strict Angles (native game icon).</summary>
        ModStrictAngles,

        /// <summary>Modifier icon: Small Notes (native game icon).</summary>
        ModSmallNotes,

        /// <summary>Modifier icon: Pro Mode (native game icon).</summary>
        ModProMode,

        /// <summary>Modifier icon: 1 Life / Insta Fail (native game icon).</summary>
        ModOneLife,

        /// <summary>Modifier icon: 4 Lives / Battery Energy (native game icon).</summary>
        ModFourLives,

        /// <summary>Modifier icon: No Arrows (native game icon).</summary>
        ModNoArrows,

        /// <summary>Modifier icon: Zen Mode (native game icon).</summary>
        ModZenMode,

        /// <summary>Song stat icon: Duration / Length (native game Clock icon).</summary>
        StatDuration,

        /// <summary>Song stat icon: Beats Per Minute (native game Metronome icon).</summary>
        StatBpm,

        /// <summary>Song stat icon: Notes Per Second (native game NPS icon).</summary>
        StatNps,

        /// <summary>Song stat icon: Total Notes (native game Notes icon).</summary>
        StatNotes,

        /// <summary>Song stat icon: Bombs (native game Bombs icon).</summary>
        StatBombs,

        /// <summary>Song stat icon: Obstacles / Walls (native game Obstacles icon).</summary>
        StatObstacles,

        /// <summary>Song stat icon: Note Jump Speed (NJS).</summary>
        StatNjs,

        /// <summary>Star icon for BeatLeader / ScoreSaber ranked ratings.</summary>
        Star,
    }

    /// <summary>
    /// Cached Beat Saber native font/material handles plus procedurally generated crisp 9-slice SDF
    /// panel, border, pill, circle, and icon sprites. Completely independent of BSML.
    /// </summary>
    public static class XcUiAssets
    {
        private static TMP_FontAsset? _mainFont;
        private static Material? _mainFontMaterial;
        private static Material? _noGlowMat;
        private static HoverHintController? _hoverHintController;

        private static readonly Dictionary<XcRadius, Sprite> _filledRects = new Dictionary<XcRadius, Sprite>();
        private static readonly Dictionary<XcRadius, Sprite> _outlineRects = new Dictionary<XcRadius, Sprite>();
        private static readonly Dictionary<XcIconId, Sprite> _icons = new Dictionary<XcIconId, Sprite>();
        private static readonly Dictionary<XcIconId, Sprite> _nativeModifierIcons = new Dictionary<XcIconId, Sprite>();
        private static readonly Dictionary<XcIconId, Sprite> _nativeStatIcons = new Dictionary<XcIconId, Sprite>();
        private static bool _nativeModifiersScanned;
        private static bool _nativeStatsScanned;
        private static Sprite? _circleSprite;
        private static Sprite? _ringSprite;
        private static Sprite? _whiteSquareSprite;

        /// <summary>Beat Saber's native curved Teko-Medium TMP font.</summary>
        public static TMP_FontAsset? MainFont
        {
            get
            {
                EnsureFontResources();
                return _mainFont;
            }
        }

        /// <summary>Beat Saber's native curved TMP font material (reads UV3 curve radius so text bends with the VR canvas).</summary>
        public static Material? MainFontMaterial
        {
            get
            {
                EnsureFontResources();
                return _mainFontMaterial;
            }
        }

        private static void EnsureFontResources()
        {
            if (_mainFont != null && _mainFontMaterial != null)
            {
                return;
            }

            CurvedTextMeshPro? template = Resources.FindObjectsOfTypeAll<CurvedTextMeshPro>()
                .FirstOrDefault(t => t != null && t.font != null && t.fontSharedMaterial != null
                    && t.font.name.StartsWith("Teko-Medium", StringComparison.Ordinal)
                    && t.fontSharedMaterial.name.IndexOf("Curved", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? Resources.FindObjectsOfTypeAll<CurvedTextMeshPro>()
                    .FirstOrDefault(t => t != null && t.font != null && t.fontSharedMaterial != null
                        && t.font.name.StartsWith("Teko-Medium", StringComparison.Ordinal));

            if (template != null)
            {
                _mainFont = template.font;
                _mainFontMaterial = template.fontSharedMaterial;
                return;
            }

            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            _mainFont = fonts.FirstOrDefault(f => f != null && f.name.StartsWith("Teko-Medium SDF", StringComparison.Ordinal))
                ?? fonts.FirstOrDefault(f => f != null && f.name.IndexOf("Teko", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? fonts.FirstOrDefault(f => f != null);
            _mainFontMaterial = Resources.FindObjectsOfTypeAll<Material>()
                .FirstOrDefault(m => m != null && m.name.IndexOf("Teko-Medium SDF Curved", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? _mainFont?.material;
        }

        /// <summary>Beat Saber's curved <c>UINoGlow</c> material so custom images curve smoothly in VR.</summary>
        public static Material? NoGlowMaterial
        {
            get
            {
                if (_noGlowMat == null)
                {
                    Material[] mats = Resources.FindObjectsOfTypeAll<Material>();
                    _noGlowMat = mats.FirstOrDefault(m => m != null && m.name == "UINoGlow")
                        ?? mats.FirstOrDefault(m => m != null && m.name == "UINoGlowClear");
                }

                return _noGlowMat;
            }
        }

        /// <summary>Beat Saber's global <see cref="HoverHintController"/> for tooltips.</summary>
        public static HoverHintController? HoverHintController
        {
            get
            {
                if (_hoverHintController == null)
                {
                    _hoverHintController = Resources.FindObjectsOfTypeAll<HoverHintController>().FirstOrDefault();
                }

                return _hoverHintController;
            }
        }

        /// <summary>Solid white 4×4 sprite for crisp dividers and bars.</summary>
        public static Sprite WhiteSquare
        {
            get
            {
                if (_whiteSquareSprite == null)
                {
                    var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false)
                    {
                        name = "XC_UI_WhiteSquare",
                        wrapMode = TextureWrapMode.Clamp,
                    };
                    var pixels = new Color32[16];
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        pixels[i] = new Color32(255, 255, 255, 255);
                    }

                    tex.SetPixels32(pixels);
                    tex.Apply(false, true);
                    _whiteSquareSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
                }

                return _whiteSquareSprite;
            }
        }

        /// <summary>Crisp anti-aliased solid circle sprite (64×64).</summary>
        public static Sprite Circle
        {
            get
            {
                if (_circleSprite == null)
                {
                    _circleSprite = CreateSdfSprite("XC_UI_Circle", 64, (x, y) =>
                    {
                        float d = Mathf.Sqrt(x * x + y * y) - 0.88f;
                        return SmoothAlpha(d, 0.04f);
                    });
                }

                return _circleSprite;
            }
        }

        /// <summary>Crisp anti-aliased hollow ring sprite (64×64).</summary>
        public static Sprite Ring
        {
            get
            {
                if (_ringSprite == null)
                {
                    _ringSprite = CreateSdfSprite("XC_UI_Ring", 64, (x, y) =>
                    {
                        float d = Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 0.78f) - 0.10f;
                        return SmoothAlpha(d, 0.04f);
                    });
                }

                return _ringSprite;
            }
        }

        /// <summary>9-sliced filled rounded rectangle sprite for <paramref name="radius"/>.</summary>
        public static Sprite GetRoundedRect(XcRadius radius)
        {
            if (_filledRects.TryGetValue(radius, out Sprite? existing) && existing != null)
            {
                return existing;
            }

            (float rPx, float borderPx) = RadiusSpec(radius);
            Sprite sprite = CreateNineSliceRoundedBox($"XC_UI_Fill_{radius}", 64, rPx, borderPx, outlineThicknessPx: 0f);
            _filledRects[radius] = sprite;
            return sprite;
        }

        /// <summary>9-sliced crisp border outline sprite for <paramref name="radius"/>.</summary>
        public static Sprite GetRoundedOutline(XcRadius radius)
        {
            if (_outlineRects.TryGetValue(radius, out Sprite? existing) && existing != null)
            {
                return existing;
            }

            (float rPx, float borderPx) = RadiusSpec(radius);
            Sprite sprite = CreateNineSliceRoundedBox($"XC_UI_Outline_{radius}", 64, rPx, borderPx, outlineThicknessPx: 2.8f);
            _outlineRects[radius] = sprite;
            return sprite;
        }

        /// <summary>
        /// Crisp white icon sprite for <paramref name="id"/> (automatically reuses Beat Saber's native
        /// modifier sprites for <c>Mod*</c> icons so they match the base game 1:1 when recolored).
        /// </summary>
        public static Sprite? GetIcon(XcIconId id)
        {
            if (id == XcIconId.None)
            {
                return null;
            }

            if (IsModifierIcon(id))
            {
                Sprite? native = TryGetNativeModifierIcon(id);
                if (native != null)
                {
                    return native;
                }
            }
            else if (IsStatIcon(id))
            {
                Sprite? nativeStat = TryGetNativeStatIcon(id);
                if (nativeStat != null)
                {
                    return nativeStat;
                }
            }

            if (_icons.TryGetValue(id, out Sprite? cached) && cached != null)
            {
                return cached;
            }

            Sprite sprite = CreateSdfSprite($"XC_UI_Icon_{id}", 64, (x, y) => SampleIconAlpha(id, x, y));
            _icons[id] = sprite;
            return sprite;
        }

        /// <summary>Finds a loaded Beat Saber album cover sprite for offline UI previews (null if unavailable).</summary>
        public static Sprite? TryGetSampleCoverSprite()
        {
            foreach (Sprite sp in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (sp == null || sp.texture == null || string.IsNullOrEmpty(sp.name))
                {
                    continue;
                }

                string n = sp.name;
                if ((n.IndexOf("Cover", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("BeatSaber", StringComparison.OrdinalIgnoreCase) >= 0)
                    && sp.rect.width >= 128f
                    && Mathf.Abs(sp.rect.width - sp.rect.height) <= 4f)
                {
                    return sp;
                }
            }

            return null;
        }

        private static bool IsStatIcon(XcIconId id) => id switch
        {
            XcIconId.StatDuration => true,
            XcIconId.StatBpm => true,
            XcIconId.StatNps => true,
            XcIconId.StatNotes => true,
            XcIconId.StatBombs => true,
            XcIconId.StatObstacles => true,
            _ => false,
        };

        private static Sprite? TryGetNativeStatIcon(XcIconId id)
        {
            if (_nativeStatIcons.TryGetValue(id, out Sprite? found) && found != null)
            {
                return found;
            }

            if (_nativeStatsScanned && _nativeStatIcons.Count >= 6)
            {
                return null;
            }

            ScanNativeStatIcons();
            return _nativeStatIcons.TryGetValue(id, out found) && found != null ? found : null;
        }

        private static void ScanNativeStatIcons()
        {
            // 1. Inspect Beat Saber's own LevelParamsPanel / BasicLevelParamsPanel siblings for exact 1:1 sprites.
            foreach (MonoBehaviour mb in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
            {
                if (mb == null)
                {
                    continue;
                }

                string typeName = mb.GetType().Name;
                if (string.Equals(typeName, "BasicLevelParamsPanel", StringComparison.Ordinal))
                {
                    ExtractSiblingIcon(mb, "_durationText", XcIconId.StatDuration);
                    ExtractSiblingIcon(mb, "_bpmText", XcIconId.StatBpm);
                }
                else if (string.Equals(typeName, "LevelParamsPanel", StringComparison.Ordinal))
                {
                    ExtractSiblingIcon(mb, "_notesPerSecondText", XcIconId.StatNps);
                    ExtractSiblingIcon(mb, "_notesCountText", XcIconId.StatNotes);
                    ExtractSiblingIcon(mb, "_bombsCountText", XcIconId.StatBombs);
                    ExtractSiblingIcon(mb, "_obstaclesCountText", XcIconId.StatObstacles);
                }
            }

            // 2. Fallback: match loaded sprite assets by Beat Saber's standard icon names.
            if (_nativeStatIcons.Count < 6)
            {
                foreach (Sprite sp in Resources.FindObjectsOfTypeAll<Sprite>())
                {
                    if (sp == null || string.IsNullOrEmpty(sp.name))
                    {
                        continue;
                    }

                    string n = sp.name.ToUpperInvariant();
                    if (!_nativeStatIcons.ContainsKey(XcIconId.StatDuration) && (n == "CLOCKICON" || n.Contains("DURATIONICON")))
                    {
                        _nativeStatIcons[XcIconId.StatDuration] = sp;
                    }
                    else if (!_nativeStatIcons.ContainsKey(XcIconId.StatBpm) && (n == "METRONOMEICON" || n == "BPMICON"))
                    {
                        _nativeStatIcons[XcIconId.StatBpm] = sp;
                    }
                    else if (!_nativeStatIcons.ContainsKey(XcIconId.StatNps) && (n.Contains("NOTESPERSECOND") || n == "NPSICON"))
                    {
                        _nativeStatIcons[XcIconId.StatNps] = sp;
                    }
                    else if (!_nativeStatIcons.ContainsKey(XcIconId.StatNotes) && (n == "NOTESICON" || n == "NOTEICON" || n == "NOTESCOUNTICON"))
                    {
                        _nativeStatIcons[XcIconId.StatNotes] = sp;
                    }
                    else if (!_nativeStatIcons.ContainsKey(XcIconId.StatBombs) && (n == "BOMBSICON" || n == "BOMBICON" || n == "BOMBSCOUNTICON"))
                    {
                        _nativeStatIcons[XcIconId.StatBombs] = sp;
                    }
                    else if (!_nativeStatIcons.ContainsKey(XcIconId.StatObstacles) && (n == "OBSTACLESICON" || n == "OBSTACLEICON" || n == "WALLSICON"))
                    {
                        _nativeStatIcons[XcIconId.StatObstacles] = sp;
                    }
                }
            }

            if (_nativeStatIcons.Count > 0)
            {
                _nativeStatsScanned = true;
            }
        }

        private static void ExtractSiblingIcon(MonoBehaviour panel, string textFieldName, XcIconId targetId)
        {
            if (_nativeStatIcons.ContainsKey(targetId))
            {
                return;
            }

            FieldInfo? field = panel.GetType().GetField(textFieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (!(field?.GetValue(panel) is Component textComp) || textComp == null)
            {
                return;
            }

            Transform? container = textComp.transform.parent;
            if (container == null)
            {
                return;
            }

            UnityEngine.UI.Image? img = container.GetComponentsInChildren<UnityEngine.UI.Image>(true)
                .FirstOrDefault(i => i != null && i.sprite != null && i.gameObject != textComp.gameObject);
            if (img?.sprite != null)
            {
                _nativeStatIcons[targetId] = img.sprite;
            }
        }

        private static bool IsModifierIcon(XcIconId id) => id switch
        {
            XcIconId.ModNoFail => true,
            XcIconId.ModFasterSong => true,
            XcIconId.ModSlowerSong => true,
            XcIconId.ModDisappearingArrows => true,
            XcIconId.ModGhostNotes => true,
            XcIconId.ModNoBombs => true,
            XcIconId.ModNoWalls => true,
            XcIconId.ModSuperFastSong => true,
            XcIconId.ModStrictAngles => true,
            XcIconId.ModSmallNotes => true,
            XcIconId.ModProMode => true,
            XcIconId.ModOneLife => true,
            XcIconId.ModFourLives => true,
            XcIconId.ModNoArrows => true,
            XcIconId.ModZenMode => true,
            _ => false,
        };

        private static Sprite? TryGetNativeModifierIcon(XcIconId id)
        {
            if (_nativeModifierIcons.TryGetValue(id, out Sprite? found) && found != null)
            {
                return found;
            }

            if (_nativeModifiersScanned && _nativeModifierIcons.Count > 0)
            {
                return null;
            }

            ScanNativeModifierIcons();
            return _nativeModifierIcons.TryGetValue(id, out found) && found != null ? found : null;
        }

        private static void ScanNativeModifierIcons()
        {
            ScriptableObject[] allObjects = Resources.FindObjectsOfTypeAll<ScriptableObject>();
            foreach (ScriptableObject so in allObjects)
            {
                if (so == null || !string.Equals(so.GetType().Name, "GameplayModifierParamsSO", StringComparison.Ordinal))
                {
                    continue;
                }

                Type t = so.GetType();
                PropertyInfo? iconProp = t.GetProperty("icon", BindingFlags.Instance | BindingFlags.Public);
                if (!(iconProp?.GetValue(so) is Sprite sprite) || sprite == null)
                {
                    continue;
                }

                PropertyInfo? keyProp = t.GetProperty("modifierNameLocalizationKey", BindingFlags.Instance | BindingFlags.Public);
                string key = ((keyProp?.GetValue(so) as string) ?? string.Empty) + " " + (so.name ?? string.Empty);
                string upper = key.ToUpperInvariant();

                XcIconId mapped = MapModifierKey(upper);
                if (mapped != XcIconId.None && !_nativeModifierIcons.ContainsKey(mapped))
                {
                    _nativeModifierIcons[mapped] = sprite;
                }
            }

            if (_nativeModifierIcons.Count > 0)
            {
                _nativeModifiersScanned = true;
            }
        }

        private static XcIconId MapModifierKey(string key)
        {
            if (key.Contains("NO_FAIL") || key.Contains("NOFAIL"))
            {
                return XcIconId.ModNoFail;
            }

            if (key.Contains("SUPER_FAST") || key.Contains("SUPERFAST"))
            {
                return XcIconId.ModSuperFastSong;
            }

            if (key.Contains("FASTER_SONG") || key.Contains("FASTERSONG"))
            {
                return XcIconId.ModFasterSong;
            }

            if (key.Contains("SLOWER_SONG") || key.Contains("SLOWERSONG"))
            {
                return XcIconId.ModSlowerSong;
            }

            if (key.Contains("DISAPPEARING") || key.Contains("DA_MODIFIER"))
            {
                return XcIconId.ModDisappearingArrows;
            }

            if (key.Contains("GHOST_NOTES") || key.Contains("GHOSTNOTES"))
            {
                return XcIconId.ModGhostNotes;
            }

            if (key.Contains("NO_BOMBS") || key.Contains("NOBOMBS"))
            {
                return XcIconId.ModNoBombs;
            }

            if (key.Contains("NO_OBSTACLES") || key.Contains("NO_WALLS") || key.Contains("NOWALLS"))
            {
                return XcIconId.ModNoWalls;
            }

            if (key.Contains("STRICT_ANGLES") || key.Contains("STRICTANGLES"))
            {
                return XcIconId.ModStrictAngles;
            }

            if (key.Contains("SMALL_NOTES") || key.Contains("SMALLNOTES") || key.Contains("SMALL_CUBES"))
            {
                return XcIconId.ModSmallNotes;
            }

            if (key.Contains("PRO_MODE") || key.Contains("PROMODE"))
            {
                return XcIconId.ModProMode;
            }

            if (key.Contains("INSTA_FAIL") || key.Contains("ONE_LIFE") || key.Contains("1_LIFE"))
            {
                return XcIconId.ModOneLife;
            }

            if (key.Contains("BATTERY_ENERGY") || key.Contains("FOUR_LIVES") || key.Contains("4_LIVES"))
            {
                return XcIconId.ModFourLives;
            }

            if (key.Contains("NO_ARROWS") || key.Contains("NOARROWS"))
            {
                return XcIconId.ModNoArrows;
            }

            if (key.Contains("ZEN_MODE") || key.Contains("ZENMODE"))
            {
                return XcIconId.ModZenMode;
            }

            return XcIconId.None;
        }

        private static (float RadiusPx, float BorderPx) RadiusSpec(XcRadius radius) => radius switch
        {
            XcRadius.Sm => (9f, 14f),
            XcRadius.Md => (15f, 20f),
            XcRadius.Lg => (22f, 26f),
            XcRadius.Pill => (30f, 30f),
            _ => (15f, 20f),
        };

        private static Sprite CreateNineSliceRoundedBox(string name, int size, float radiusPx, float borderPx, float outlineThicknessPx)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            float half = size * 0.5f;
            float boxHalf = half - 1.2f;
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float py = y + 0.5f - half;
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - half;
                    float sd = SdRoundedBox(px, py, boxHalf, boxHalf, radiusPx);
                    float alpha;
                    if (outlineThicknessPx > 0f)
                    {
                        float inner = sd + outlineThicknessPx;
                        float band = Mathf.Max(sd, -inner);
                        alpha = 1f - Mathf.Clamp01((band + 0.9f) / 1.8f);
                    }
                    else
                    {
                        alpha = 1f - Mathf.Clamp01((sd + 0.9f) / 1.8f);
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var border = new Vector4(borderPx, borderPx, borderPx, borderPx);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        }

        private static Sprite CreateSdfSprite(string name, int size, Func<float, float, float> sampler)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float a = Mathf.Clamp01(sampler(nx, ny));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float SampleIconAlpha(XcIconId id, float x, float y)
        {
            float d = 1f;
            switch (id)
            {
                case XcIconId.Check:
                    d = Mathf.Min(
                        SdSegment(x, y, -0.58f, -0.02f, -0.16f, -0.44f, 0.13f),
                        SdSegment(x, y, -0.16f, -0.44f, 0.62f, 0.44f, 0.13f));
                    break;
                case XcIconId.Close:
                    d = Mathf.Min(
                        SdSegment(x, y, -0.50f, -0.50f, 0.50f, 0.50f, 0.12f),
                        SdSegment(x, y, -0.50f, 0.50f, 0.50f, -0.50f, 0.12f));
                    break;
                case XcIconId.ChevronLeft:
                    d = Mathf.Min(
                        SdSegment(x, y, 0.25f, 0.55f, -0.32f, 0f, 0.12f),
                        SdSegment(x, y, -0.32f, 0f, 0.25f, -0.55f, 0.12f));
                    break;
                case XcIconId.ChevronRight:
                    d = Mathf.Min(
                        SdSegment(x, y, -0.25f, 0.55f, 0.32f, 0f, 0.12f),
                        SdSegment(x, y, 0.32f, 0f, -0.25f, -0.55f, 0.12f));
                    break;
                case XcIconId.ChevronUp:
                    d = Mathf.Min(
                        SdSegment(x, y, -0.52f, -0.20f, 0f, 0.34f, 0.12f),
                        SdSegment(x, y, 0f, 0.34f, 0.52f, -0.20f, 0.12f));
                    break;
                case XcIconId.ChevronDown:
                    d = Mathf.Min(
                        SdSegment(x, y, -0.52f, 0.20f, 0f, -0.34f, 0.12f),
                        SdSegment(x, y, 0f, -0.34f, 0.52f, 0.20f, 0.12f));
                    break;
                case XcIconId.Plus:
                    d = Mathf.Min(
                        SdSegment(x, y, -0.52f, 0f, 0.52f, 0f, 0.12f),
                        SdSegment(x, y, 0f, -0.52f, 0f, 0.52f, 0.12f));
                    break;
                case XcIconId.Minus:
                    d = SdSegment(x, y, -0.52f, 0f, 0.52f, 0f, 0.12f);
                    break;
                case XcIconId.Gear:
                {
                    float r = Mathf.Sqrt(x * x + y * y);
                    float a = Mathf.Atan2(y, x);
                    float teeth = 0.62f + 0.15f * Mathf.Cos(a * 8f);
                    float outer = r - teeth;
                    float hole = 0.26f - r;
                    d = Mathf.Max(outer, hole);
                    break;
                }
                case XcIconId.Play:
                {
                    // Right-pointing rounded triangle
                    float e1 = -x - 0.38f;
                    float e2 = (y - 0.52f * (0.55f - x)) / 1.13f;
                    float e3 = (-y - 0.52f * (0.55f - x)) / 1.13f;
                    d = Mathf.Max(e1, Mathf.Max(e2, e3)) - 0.06f;
                    break;
                }
                case XcIconId.Search:
                {
                    float ring = Mathf.Abs(Mathf.Sqrt((x + 0.14f) * (x + 0.14f) + (y - 0.14f) * (y - 0.14f)) - 0.38f) - 0.10f;
                    float handle = SdSegment(x, y, 0.16f, -0.16f, 0.62f, -0.62f, 0.11f);
                    d = Mathf.Min(ring, handle);
                    break;
                }
                case XcIconId.Lock:
                {
                    float body = SdRoundedBox(x, y + 0.24f, 0.46f, 0.36f, 0.10f);
                    float shackle = Mathf.Abs(Mathf.Sqrt(x * x + (y - 0.22f) * (y - 0.22f)) - 0.28f) - 0.09f;
                    shackle = Mathf.Max(shackle, -(y - 0.12f));
                    d = Mathf.Min(body, shackle);
                    break;
                }
                case XcIconId.Crown:
                {
                    float baseBar = SdRoundedBox(x, y + 0.38f, 0.60f, 0.16f, 0.06f);
                    float left = SdSegment(x, y, -0.56f, -0.28f, -0.62f, 0.36f, 0.10f);
                    float right = SdSegment(x, y, 0.56f, -0.28f, 0.62f, 0.36f, 0.10f);
                    float midL = SdSegment(x, y, -0.62f, 0.36f, -0.22f, -0.02f, 0.10f);
                    float midR = SdSegment(x, y, 0.62f, 0.36f, 0.22f, -0.02f, 0.10f);
                    float peakL = SdSegment(x, y, -0.22f, -0.02f, 0f, 0.48f, 0.10f);
                    float peakR = SdSegment(x, y, 0.22f, -0.02f, 0f, 0.48f, 0.10f);
                    d = Mathf.Min(baseBar, Mathf.Min(Mathf.Min(left, right), Mathf.Min(Mathf.Min(midL, midR), Mathf.Min(peakL, peakR))));
                    break;
                }
                case XcIconId.User:
                {
                    float head = Mathf.Sqrt(x * x + (y - 0.36f) * (y - 0.36f)) - 0.26f;
                    float shoulders = SdRoundedBox(x, y + 0.38f, 0.54f, 0.30f, 0.26f);
                    d = Mathf.Min(head, shoulders);
                    break;
                }
                case XcIconId.Mic:
                case XcIconId.MicOff:
                {
                    float capsule = SdRoundedBox(x, y - 0.18f, 0.22f, 0.40f, 0.20f);
                    float cup = Mathf.Abs(Mathf.Sqrt(x * x + (y - 0.02f) * (y - 0.02f)) - 0.38f) - 0.07f;
                    cup = Mathf.Max(cup, y - 0.06f);
                    float stem = SdSegment(x, y, 0f, -0.38f, 0f, -0.66f, 0.07f);
                    float foot = SdSegment(x, y, -0.26f, -0.66f, 0.26f, -0.66f, 0.07f);
                    d = Mathf.Min(Mathf.Min(capsule, cup), Mathf.Min(stem, foot));
                    if (id == XcIconId.MicOff)
                    {
                        d = Mathf.Min(d, SdSegment(x, y, -0.62f, -0.58f, 0.62f, 0.58f, 0.09f));
                    }

                    break;
                }
                case XcIconId.Info:
                {
                    float ring = Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 0.68f) - 0.09f;
                    float dot = Mathf.Sqrt(x * x + (y - 0.30f) * (y - 0.30f)) - 0.10f;
                    float bar = SdSegment(x, y, 0f, 0.06f, 0f, -0.36f, 0.09f);
                    d = Mathf.Min(ring, Mathf.Min(dot, bar));
                    break;
                }
                case XcIconId.Warning:
                {
                    float e1 = -y - 0.56f;
                    float e2 = (x * 0.87f + y * 0.5f) - 0.35f;
                    float e3 = (-x * 0.87f + y * 0.5f) - 0.35f;
                    float tri = Mathf.Max(e1, Mathf.Max(e2, e3)) - 0.08f;
                    float excl = Mathf.Min(
                        SdSegment(x, y, 0f, 0.24f, 0f, -0.10f, 0.08f),
                        Mathf.Sqrt(x * x + (y + 0.32f) * (y + 0.32f)) - 0.08f);
                    d = Mathf.Max(tri, -excl);
                    break;
                }
                case XcIconId.Gamepad:
                {
                    float bridge = SdRoundedBox(x, y - 0.08f, 0.50f, 0.28f, 0.16f);
                    float leftG = SdSegment(x, y, -0.44f, 0.06f, -0.60f, -0.44f, 0.21f);
                    float rightG = SdSegment(x, y, 0.44f, 0.06f, 0.60f, -0.44f, 0.21f);
                    float body = Mathf.Min(bridge, Mathf.Min(leftG, rightG));
                    float dpad = Mathf.Min(
                        SdRoundedBox(x + 0.34f, y - 0.08f, 0.14f, 0.045f, 0.02f),
                        SdRoundedBox(x + 0.34f, y - 0.08f, 0.045f, 0.14f, 0.02f));
                    float btns = Mathf.Min(
                        Mathf.Sqrt((x - 0.34f) * (x - 0.34f) + (y - 0.18f) * (y - 0.18f)) - 0.06f,
                        Mathf.Sqrt((x - 0.34f) * (x - 0.34f) + (y + 0.02f) * (y + 0.02f)) - 0.06f);
                    d = Mathf.Max(body, -Mathf.Min(dpad, btns));
                    break;
                }
                case XcIconId.Palette:
                {
                    float disc = Mathf.Sqrt(x * x + y * y) - 0.68f;
                    float bite = Mathf.Sqrt((x - 0.38f) * (x - 0.38f) + (y + 0.34f) * (y + 0.34f)) - 0.30f;
                    float body = Mathf.Max(disc, -bite);
                    float dots = Mathf.Min(
                        Mathf.Min(
                            Mathf.Sqrt((x + 0.26f) * (x + 0.26f) + (y - 0.22f) * (y - 0.22f)) - 0.10f,
                            Mathf.Sqrt((x - 0.08f) * (x - 0.08f) + (y - 0.34f) * (y - 0.34f)) - 0.10f),
                        Mathf.Min(
                            Mathf.Sqrt((x + 0.30f) * (x + 0.30f) + (y + 0.14f) * (y + 0.14f)) - 0.10f,
                            Mathf.Sqrt((x - 0.30f) * (x - 0.30f) + (y - 0.14f) * (y - 0.14f)) - 0.10f));
                    d = Mathf.Max(body, -dots);
                    break;
                }
                case XcIconId.Keyboard:
                {
                    float frame = Mathf.Abs(SdRoundedBox(x, y, 0.72f, 0.44f, 0.10f)) - 0.07f;
                    float space = SdRoundedBox(x, y + 0.22f, 0.36f, 0.06f, 0.02f);
                    float row = Mathf.Min(
                        SdRoundedBox(x + 0.36f, y - 0.14f, 0.10f, 0.08f, 0.02f),
                        Mathf.Min(
                            SdRoundedBox(x, y - 0.14f, 0.10f, 0.08f, 0.02f),
                            SdRoundedBox(x - 0.36f, y - 0.14f, 0.10f, 0.08f, 0.02f)));
                    d = Mathf.Min(frame, Mathf.Min(space, row));
                    break;
                }
                case XcIconId.Trash:
                {
                    float lid = SdSegment(x, y, -0.52f, 0.44f, 0.52f, 0.44f, 0.08f);
                    float knob = SdSegment(x, y, -0.18f, 0.60f, 0.18f, 0.60f, 0.07f);
                    float bin = Mathf.Abs(SdRoundedBox(x, y + 0.12f, 0.38f, 0.44f, 0.06f)) - 0.07f;
                    d = Mathf.Min(bin, Mathf.Min(lid, knob));
                    break;
                }
                case XcIconId.Copy:
                {
                    float front = Mathf.Abs(SdRoundedBox(x - 0.12f, y + 0.12f, 0.38f, 0.44f, 0.08f)) - 0.07f;
                    float back = Mathf.Abs(SdRoundedBox(x + 0.16f, y - 0.16f, 0.38f, 0.44f, 0.08f)) - 0.07f;
                    d = Mathf.Min(front, back);
                    break;
                }
                case XcIconId.Sliders:
                {
                    float l1 = SdSegment(x, y, -0.58f, 0.42f, 0.58f, 0.42f, 0.06f);
                    float l2 = SdSegment(x, y, -0.58f, 0f, 0.58f, 0f, 0.06f);
                    float l3 = SdSegment(x, y, -0.58f, -0.42f, 0.58f, -0.42f, 0.06f);
                    float k1 = Mathf.Sqrt((x + 0.22f) * (x + 0.22f) + (y - 0.42f) * (y - 0.42f)) - 0.15f;
                    float k2 = Mathf.Sqrt((x - 0.26f) * (x - 0.26f) + y * y) - 0.15f;
                    float k3 = Mathf.Sqrt((x + 0.04f) * (x + 0.04f) + (y + 0.42f) * (y + 0.42f)) - 0.15f;
                    d = Mathf.Min(Mathf.Min(l1, Mathf.Min(l2, l3)), Mathf.Min(k1, Mathf.Min(k2, k3)));
                    break;
                }
                case XcIconId.Shield:
                {
                    float top = SdRoundedBox(x, y - 0.16f, 0.52f, 0.42f, 0.12f);
                    float tip = Mathf.Sqrt(x * x + (y + 0.14f) * (y + 0.14f)) - 0.52f;
                    d = Mathf.Min(top, tip);
                    break;
                }
                case XcIconId.Meta:
                {
                    // Iconic Meta infinity loop (slightly fuller lower curve, crisp stroke)
                    const int segments = 28;
                    float minD = 1f;
                    float prevX = 0f;
                    float prevY = 0f;
                    for (int i = 0; i <= segments; i++)
                    {
                        float t = (i / (float)segments) * Mathf.PI * 2f;
                        float st = Mathf.Sin(t);
                        float ct = Mathf.Cos(t);
                        float cx = 0.74f * st;
                        float cy = 0.52f * st * ct - 0.10f * st * st + 0.04f;
                        if (i > 0)
                        {
                            minD = Mathf.Min(minD, SdSegment(x, y, prevX, prevY, cx, cy, 0.115f));
                        }

                        prevX = cx;
                        prevY = cy;
                    }

                    d = minD;
                    break;
                }
                case XcIconId.Steam:
                {
                    // Iconic Steam emblem: circular ring + upper-right wheel + lower joint + piston arms
                    float outerR = Mathf.Sqrt(x * x + y * y);
                    float outerRing = Mathf.Abs(outerR - 0.68f) - 0.095f;
                    // Open notch on lower-left where the piston shaft enters the circle
                    float entryNotch = SdSegment(x, y, -0.78f, -0.02f, -0.46f, -0.16f, 0.13f);
                    outerRing = Mathf.Max(outerRing, -entryNotch);

                    // Upper-right large wheel joint
                    float dUpper = Mathf.Sqrt((x - 0.22f) * (x - 0.22f) + (y - 0.18f) * (y - 0.18f));
                    float upperWheel = Mathf.Max(dUpper - 0.25f, -(dUpper - 0.11f));

                    // Lower center-left small joint
                    float dLower = Mathf.Sqrt((x + 0.14f) * (x + 0.14f) + (y + 0.28f) * (y + 0.28f));
                    float lowerJoint = Mathf.Max(dLower - 0.19f, -(dLower - 0.085f));

                    // Connecting diagonal crank arm between upper wheel and lower joint
                    float crank = SdSegment(x, y, 0.06f, 0.06f, -0.08f, -0.18f, 0.115f);
                    // Piston rod entering from the left into the lower joint
                    float rod = SdSegment(x, y, -0.72f, -0.02f, -0.22f, -0.25f, 0.09f);

                    float mech = Mathf.Min(Mathf.Min(upperWheel, lowerJoint), Mathf.Min(crank, rod));
                    // Keep holes inside both joints clean
                    mech = Mathf.Max(mech, -(dUpper - 0.105f));
                    mech = Mathf.Max(mech, -(dLower - 0.08f));

                    d = Mathf.Min(outerRing, mech);
                    break;
                }
                case XcIconId.Eye:
                {
                    // Almond eye outline + center pupil
                    float upperArc = Mathf.Sqrt(x * x + (y + 0.52f) * (y + 0.52f)) - 0.90f;
                    float lowerArc = Mathf.Sqrt(x * x + (y - 0.52f) * (y - 0.52f)) - 0.90f;
                    float almond = Mathf.Max(upperArc, lowerArc);
                    float outline = Mathf.Abs(almond) - 0.085f;
                    float pupil = Mathf.Sqrt(x * x + y * y) - 0.21f;
                    d = Mathf.Min(outline, pupil);
                    break;
                }
                case XcIconId.Unlock:
                {
                    float body = SdRoundedBox(x, y + 0.20f, 0.48f, 0.36f, 0.10f);
                    float shackleOuter = Mathf.Sqrt((x - 0.18f) * (x - 0.18f) + (y - 0.22f) * (y - 0.22f)) - 0.34f;
                    float shackleInner = Mathf.Sqrt((x - 0.18f) * (x - 0.18f) + (y - 0.22f) * (y - 0.22f)) - 0.18f;
                    float shackle = Mathf.Max(Mathf.Max(shackleOuter, -shackleInner), -(y - 0.12f));
                    d = Mathf.Min(body, shackle);
                    break;
                }
                case XcIconId.Download:
                {
                    float shaft = SdSegment(x, y, 0f, 0.56f, 0f, -0.14f, 0.10f);
                    float leftWing = SdSegment(x, y, -0.34f, 0.14f, 0f, -0.20f, 0.10f);
                    float rightWing = SdSegment(x, y, 0.34f, 0.14f, 0f, -0.20f, 0.10f);
                    float tray = Mathf.Min(
                        SdSegment(x, y, -0.56f, -0.52f, 0.56f, -0.52f, 0.09f),
                        Mathf.Min(
                            SdSegment(x, y, -0.56f, -0.26f, -0.56f, -0.52f, 0.09f),
                            SdSegment(x, y, 0.56f, -0.26f, 0.56f, -0.52f, 0.09f)));
                    d = Mathf.Min(Mathf.Min(shaft, tray), Mathf.Min(leftWing, rightWing));
                    break;
                }
                case XcIconId.ModNoFail:
                {
                    // Hollow shield (Beat Saber No Fail emblem)
                    float top = SdRoundedBox(x, y - 0.14f, 0.54f, 0.44f, 0.12f);
                    float tip = Mathf.Sqrt(x * x + (y + 0.14f) * (y + 0.14f)) - 0.54f;
                    float shield = Mathf.Min(top, tip);
                    float outline = Mathf.Abs(shield) - 0.095f;
                    float core = SdSegment(x, y, -0.20f, -0.02f, 0.22f, 0.18f, 0.075f);
                    float core2 = SdSegment(x, y, -0.20f, -0.02f, -0.04f, -0.22f, 0.075f);
                    d = Mathf.Min(outline, Mathf.Min(core, core2));
                    break;
                }
                case XcIconId.ModFasterSong:
                {
                    // Crisp double chevron >> (Faster Song)
                    float c1 = Mathf.Min(
                        SdSegment(x, y, -0.52f, 0.44f, -0.08f, 0f, 0.105f),
                        SdSegment(x, y, -0.08f, 0f, -0.52f, -0.44f, 0.105f));
                    float c2 = Mathf.Min(
                        SdSegment(x, y, 0.04f, 0.44f, 0.48f, 0f, 0.105f),
                        SdSegment(x, y, 0.48f, 0f, 0.04f, -0.44f, 0.105f));
                    d = Mathf.Min(c1, c2);
                    break;
                }
                case XcIconId.ModSlowerSong:
                {
                    // Crisp double chevron << (Slower Song)
                    float c1 = Mathf.Min(
                        SdSegment(x, y, 0.52f, 0.44f, 0.08f, 0f, 0.105f),
                        SdSegment(x, y, 0.08f, 0f, 0.52f, -0.44f, 0.105f));
                    float c2 = Mathf.Min(
                        SdSegment(x, y, -0.04f, 0.44f, -0.48f, 0f, 0.105f),
                        SdSegment(x, y, -0.48f, 0f, -0.04f, -0.44f, 0.105f));
                    d = Mathf.Min(c1, c2);
                    break;
                }
                case XcIconId.ModDisappearingArrows:
                {
                    // Outlined Beat Saber note block with up-arrow cutout (Disappearing Arrows)
                    float box = Mathf.Abs(SdRoundedBox(x, y, 0.58f, 0.58f, 0.14f)) - 0.085f;
                    float arr = Mathf.Min(
                        SdSegment(x, y, -0.26f, -0.08f, 0f, 0.24f, 0.085f),
                        SdSegment(x, y, 0f, 0.24f, 0.26f, -0.08f, 0.085f));
                    d = Mathf.Min(box, arr);
                    break;
                }
                case XcIconId.ModGhostNotes:
                {
                    // Friendly ghost silhouette with two eye cutouts (Beat Saber Ghost Notes)
                    float head = Mathf.Sqrt(x * x + (y - 0.16f) * (y - 0.16f)) - 0.46f;
                    float body = SdRoundedBox(x, y + 0.16f, 0.46f, 0.34f, 0.08f);
                    float ghost = Mathf.Min(head, body);
                    float eyeL = Mathf.Sqrt((x + 0.17f) * (x + 0.17f) + (y - 0.16f) * (y - 0.16f)) - 0.10f;
                    float eyeR = Mathf.Sqrt((x - 0.17f) * (x - 0.17f) + (y - 0.16f) * (y - 0.16f)) - 0.10f;
                    d = Mathf.Max(ghost, -Mathf.Min(eyeL, eyeR));
                    break;
                }
                case XcIconId.ModNoBombs:
                {
                    // Bomb sphere + diagonal slash (No Bombs)
                    float bomb = Mathf.Sqrt(x * x + (y + 0.08f) * (y + 0.08f)) - 0.42f;
                    float fuse = SdSegment(x, y, 0.12f, 0.34f, 0.34f, 0.54f, 0.07f);
                    float slash = SdSegment(x, y, -0.60f, -0.58f, 0.60f, 0.58f, 0.095f);
                    d = Mathf.Min(Mathf.Min(bomb, fuse), slash);
                    break;
                }
                case XcIconId.ModNoWalls:
                {
                    // Wall rectangle + diagonal slash (No Walls)
                    float wall = Mathf.Abs(SdRoundedBox(x, y, 0.44f, 0.56f, 0.08f)) - 0.085f;
                    float slash = SdSegment(x, y, -0.60f, -0.58f, 0.60f, 0.58f, 0.095f);
                    d = Mathf.Min(wall, slash);
                    break;
                }
                case XcIconId.StatDuration:
                {
                    float ring = Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 0.62f) - 0.09f;
                    float hand1 = SdSegment(x, y, 0f, 0f, 0f, 0.38f, 0.08f);
                    float hand2 = SdSegment(x, y, 0f, 0f, 0.28f, -0.14f, 0.08f);
                    d = Mathf.Min(ring, Mathf.Min(hand1, hand2));
                    break;
                }
                case XcIconId.StatBpm:
                {
                    // Metronome triangle + pendulum
                    float e1 = -y - 0.56f;
                    float e2 = (x * 0.90f + y * 0.44f) - 0.34f;
                    float e3 = (-x * 0.90f + y * 0.44f) - 0.34f;
                    float body = Mathf.Abs(Mathf.Max(e1, Mathf.Max(e2, e3))) - 0.08f;
                    float arm = SdSegment(x, y, 0f, -0.44f, 0.36f, 0.46f, 0.08f);
                    d = Mathf.Min(body, arm);
                    break;
                }
                case XcIconId.StatNps:
                {
                    // Speed bolt / arrows
                    float b1 = SdSegment(x, y, 0.16f, 0.60f, -0.26f, 0.02f, 0.10f);
                    float b2 = SdSegment(x, y, -0.26f, 0.02f, 0.26f, -0.02f, 0.10f);
                    float b3 = SdSegment(x, y, 0.26f, -0.02f, -0.16f, -0.60f, 0.10f);
                    d = Mathf.Min(b1, Mathf.Min(b2, b3));
                    break;
                }
                case XcIconId.StatNotes:
                {
                    // Beat Saber note cube + center arrow
                    float cube = SdRoundedBox(x, y, 0.56f, 0.56f, 0.14f);
                    float cut = Mathf.Min(
                        SdSegment(x, y, -0.24f, 0.06f, 0f, -0.20f, 0.085f),
                        SdSegment(x, y, 0f, -0.20f, 0.24f, 0.06f, 0.085f));
                    d = Mathf.Max(cube, -cut);
                    break;
                }
                case XcIconId.StatBombs:
                {
                    float sphere = Mathf.Sqrt(x * x + (y + 0.10f) * (y + 0.10f)) - 0.44f;
                    float fuse = SdSegment(x, y, 0.14f, 0.32f, 0.38f, 0.56f, 0.08f);
                    d = Mathf.Min(sphere, fuse);
                    break;
                }
                case XcIconId.StatObstacles:
                {
                    d = Mathf.Abs(SdRoundedBox(x, y, 0.46f, 0.58f, 0.08f)) - 0.095f;
                    break;
                }
                case XcIconId.StatNjs:
                {
                    // Jump-speed arrow hitting a vertical arrival line (NJS)
                    float line = SdSegment(x, y, 0.48f, -0.52f, 0.48f, 0.52f, 0.09f);
                    float shaft = SdSegment(x, y, -0.58f, 0f, 0.20f, 0f, 0.095f);
                    float topW = SdSegment(x, y, -0.06f, 0.34f, 0.24f, 0f, 0.095f);
                    float botW = SdSegment(x, y, -0.06f, -0.34f, 0.24f, 0f, 0.095f);
                    d = Mathf.Min(Mathf.Min(line, shaft), Mathf.Min(topW, botW));
                    break;
                }
                case XcIconId.Star:
                {
                    // Crisp 5-point star (ranked rating icon)
                    float angle = Mathf.Atan2(y, x);
                    float rad = Mathf.Sqrt(x * x + y * y);
                    // Rotate so point #1 faces straight up (+Y)
                    float a = angle - Mathf.PI * 0.5f;
                    float sector = (Mathf.PI * 2f) / 5f;
                    float local = Mathf.Abs(((a % sector) + sector) % sector - sector * 0.5f);
                    // Linear interpolation between outer radius (0.72) and inner radius (0.31)
                    float t = local / (sector * 0.5f);
                    float targetR = Mathf.Lerp(0.31f, 0.72f, t);
                    d = rad - targetR;
                    break;
                }
            }

            return SmoothAlpha(d, 0.045f);
        }

        private static float SmoothAlpha(float sd, float edge) => 1f - Mathf.Clamp01((sd + edge) / (2f * edge));

        private static float SdRoundedBox(float x, float y, float bx, float by, float r)
        {
            float qx = Mathf.Abs(x) - (bx - r);
            float qy = Mathf.Abs(y) - (by - r);
            float ox = Mathf.Max(qx, 0f);
            float oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float SdSegment(float px, float py, float ax, float ay, float bx, float by, float r)
        {
            float pax = px - ax;
            float pay = py - ay;
            float bax = bx - ax;
            float bay = by - ay;
            float denom = bax * bax + bay * bay;
            float h = denom > 1e-6f ? Mathf.Clamp01((pax * bax + pay * bay) / denom) : 0f;
            float dx = pax - bax * h;
            float dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }
    }
}
