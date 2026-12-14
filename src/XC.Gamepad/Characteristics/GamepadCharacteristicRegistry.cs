#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SongCore;
using UnityEngine;
using XC.Gamepad.Math;
using IPALogger = IPA.Logging.Logger;

namespace XC.Gamepad.Characteristics
{
    /// <summary>
    /// Creates and manages dedicated <c>-XC_Gamepad</c> custom <see cref="BeatmapCharacteristicSO"/> variants
    /// for custom songs so Gamepad plays stay cleanly separated from standard VR leaderboards.
    /// </summary>
    internal sealed class GamepadCharacteristicRegistry : IDisposable
    {
        private static readonly FieldInfo? BeatmapBasicDatasField =
            AccessTools.Field(typeof(BeatmapLevel), "_beatmapBasicDatas");

        private static readonly FieldInfo? CharacteristicsCacheField =
            AccessTools.Field(typeof(BeatmapLevel), "_characteristicsCache");

        private static readonly FieldInfo? BeatmapKeysCacheField =
            AccessTools.Field(typeof(BeatmapLevel), "_beatmapKeysCache");

        private static readonly (string BaseName, string CompoundPart, bool Requires360, bool ContainsRotation, int SortingOrder)[] StandardCharacteristics =
        {
            ("Standard", "", false, false, 1),
            ("OneSaber", "OneSaber", false, false, 2),
            ("NoArrows", "NoArrows", false, false, 3),
            ("90Degree", "90Degree", true, true, 4),
            ("360Degree", "360Degree", true, true, 5),
            ("Lightshow", "Lightshow", false, false, 100),
            ("Lawless", "Lawless", false, false, 101),
        };

        private static Sprite? _sharedGamepadIcon;
        private static Texture2D? _sharedGamepadTexture;

        private readonly IPALogger _logger;
        private readonly Dictionary<string, BeatmapCharacteristicSO> _gamepadByBaseName =
            new Dictionary<string, BeatmapCharacteristicSO>(StringComparer.Ordinal);
        private readonly Dictionary<BeatmapCharacteristicSO, BeatmapCharacteristicSO> _originalByGamepad =
            new Dictionary<BeatmapCharacteristicSO, BeatmapCharacteristicSO>();

        /// <summary>Static accessor for Harmony patches (cleared on Dispose).</summary>
        public static GamepadCharacteristicRegistry? Current { get; private set; }

        public GamepadCharacteristicRegistry(IPALogger logger)
        {
            _logger = logger;
            Current = this;
        }

        /// <summary>
        /// Pre-registers the standard <c>-XC_Gamepad</c> custom characteristics with SongCore during
        /// BSIPA <c>[OnStart]</c>, BEFORE Beat Saber's <c>PlayerDataFileModel.LoadFromJSONString</c> runs.
        /// Without early registration, SongCore resolves saved <c>-XC_Gamepad</c> entries in <c>PlayerData.dat</c>
        /// to <c>MissingCharacteristic</c>, losing local scores and risking duplicate-key crashes on 1.40.8.
        /// </summary>
        public static void PreRegisterStandardCharacteristics(IPALogger logger)
        {
            try
            {
                Sprite icon = GetOrCreateSharedGamepadIcon();
                int registered = 0;

                foreach (var spec in StandardCharacteristics)
                {
                    string gpSerialized = GamepadMath.BuildGamepadSerializedName(spec.BaseName);
                    if (FindRegisteredInSongCore(gpSerialized) != null)
                    {
                        continue;
                    }

                    string displayName = $"{spec.BaseName} (XC Gamepad)";
                    string hintText = $"XC Gamepad mode ({spec.BaseName})";
                    string compoundPart = string.IsNullOrEmpty(spec.CompoundPart)
                        ? gpSerialized
                        : spec.CompoundPart + "XCGamepad";

                    BeatmapCharacteristicSO? created = Collections.RegisterCustomCharacteristic(
                        icon,
                        displayName,
                        hintText,
                        gpSerialized,
                        compoundPart,
                        spec.Requires360,
                        spec.ContainsRotation,
                        sortingOrder: 120 + spec.SortingOrder);

                    if (created != null)
                    {
                        registered++;
                    }
                }

                if (registered > 0)
                {
                    logger.Info($"XC.Gamepad: Pre-registered {registered} SongCore -XC_Gamepad characteristic(s).");
                }
            }
            catch (Exception ex)
            {
                logger.Warn($"XC.Gamepad: Pre-registering SongCore characteristics failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Ensures every eligible characteristic on a custom <see cref="BeatmapLevel"/> has a matching
        /// <c>-XC_Gamepad</c> entry (or removes previously injected entries when disabled).
        /// </summary>
        public void SyncLevelCharacteristics(BeatmapLevel? level, bool enabled)
        {
            if (level == null || string.IsNullOrEmpty(level.levelID)
                || !level.levelID.StartsWith("custom_level_", StringComparison.Ordinal))
            {
                return;
            }

            if (BeatmapBasicDatasField?.GetValue(level)
                is not Dictionary<(BeatmapCharacteristicSO characteristic, BeatmapDifficulty difficulty), BeatmapBasicData> dict)
            {
                return;
            }

            bool modified = false;

            if (!enabled)
            {
                List<(BeatmapCharacteristicSO, BeatmapDifficulty)> toRemove = dict.Keys
                    .Where(k => k.characteristic != null && GamepadMath.IsGamepadCharacteristicName(k.characteristic.serializedName))
                    .ToList();
                foreach ((BeatmapCharacteristicSO, BeatmapDifficulty) key in toRemove)
                {
                    dict.Remove(key);
                    modified = true;
                }
            }
            else
            {
                List<KeyValuePair<(BeatmapCharacteristicSO characteristic, BeatmapDifficulty difficulty), BeatmapBasicData>> baseEntries =
                    dict.Where(kv => kv.Key.characteristic != null
                        && !GamepadMath.IsGamepadCharacteristicName(kv.Key.characteristic.serializedName))
                        .ToList();

                foreach (KeyValuePair<(BeatmapCharacteristicSO characteristic, BeatmapDifficulty difficulty), BeatmapBasicData> entry in baseEntries)
                {
                    BeatmapCharacteristicSO? gpChar = GetOrCreateGamepadCharacteristic(entry.Key.characteristic);
                    if (gpChar == null)
                    {
                        continue;
                    }

                    (BeatmapCharacteristicSO, BeatmapDifficulty) gpKey = (gpChar, entry.Key.difficulty);
                    if (!dict.ContainsKey(gpKey))
                    {
                        dict[gpKey] = entry.Value;
                        modified = true;
                    }
                }
            }

            if (modified)
            {
                CharacteristicsCacheField?.SetValue(level, null);
                BeatmapKeysCacheField?.SetValue(level, null);
            }
        }

        /// <summary>Gets or registers the <c>-XC_Gamepad</c> variant for <paramref name="original"/>.</summary>
        public BeatmapCharacteristicSO? GetOrCreateGamepadCharacteristic(BeatmapCharacteristicSO? original)
        {
            if (original == null || string.IsNullOrEmpty(original.serializedName))
            {
                return null;
            }

            if (GamepadMath.IsGamepadCharacteristicName(original.serializedName))
            {
                return original;
            }

            if (_gamepadByBaseName.TryGetValue(original.serializedName, out BeatmapCharacteristicSO? cached) && cached != null)
            {
                _originalByGamepad[cached] = original;
                return cached;
            }

            string gpSerialized = GamepadMath.BuildGamepadSerializedName(original.serializedName);

            // Reuse any characteristic already pre-registered in SongCore (e.g. during [OnStart]).
            BeatmapCharacteristicSO? created = FindRegisteredInSongCore(gpSerialized);
            if (created == null)
            {
                string displayName = $"{original.serializedName} (XC Gamepad)";
                string hintText = $"XC Gamepad mode ({original.serializedName})";
                string compoundPart = string.IsNullOrEmpty(original.compoundIdPartName)
                    ? gpSerialized
                    : original.compoundIdPartName + "XCGamepad";

                Sprite icon = GetOrCreateSharedGamepadIcon();

                try
                {
                    created = Collections.RegisterCustomCharacteristic(
                        icon,
                        displayName,
                        hintText,
                        gpSerialized,
                        compoundPart,
                        original.requires360Movement,
                        original.containsRotationEvents,
                        sortingOrder: 120 + original.sortingOrder);
                }
                catch (Exception ex)
                {
                    _logger.Warn($"SongCore RegisterCustomCharacteristic failed for '{gpSerialized}': {ex.Message}");
                }

                if (created == null)
                {
                    created = FindRegisteredInSongCore(gpSerialized);
                }
            }

            if (created == null)
            {
                return null;
            }

            _gamepadByBaseName[original.serializedName] = created;
            _originalByGamepad[created] = original;
            return created;
        }

        /// <summary>Resolves the underlying base <see cref="BeatmapCharacteristicSO"/> for a <c>-XC_Gamepad</c> characteristic.</summary>
        public bool TryGetOriginalCharacteristic(BeatmapCharacteristicSO? candidate, out BeatmapCharacteristicSO? original)
        {
            original = null;
            if (candidate == null || !GamepadMath.IsGamepadCharacteristicName(candidate.serializedName))
            {
                return false;
            }

            if (_originalByGamepad.TryGetValue(candidate, out BeatmapCharacteristicSO? found) && found != null)
            {
                original = found;
                return true;
            }

            return false;
        }

        public void Dispose()
        {
            if (ReferenceEquals(Current, this))
            {
                Current = null;
            }
            // Note: do NOT destroy _sharedGamepadIcon / _sharedGamepadTexture here — SongCore holds
            // persistent references to them inside its process-lifetime customCharacteristics list.
        }

        private static BeatmapCharacteristicSO? FindRegisteredInSongCore(string serializedName)
        {
            return Collections.customCharacteristics.FirstOrDefault(c =>
                c != null && string.Equals(c.serializedName, serializedName, StringComparison.Ordinal));
        }

        /// <summary>
        /// Procedurally renders a clean white-on-transparent gamepad icon (128x128) with zero external assets.
        /// Cached process-wide so SongCore's persistent characteristic entries never lose their sprite across
        /// menu reloads.
        /// </summary>
        private static Sprite GetOrCreateSharedGamepadIcon()
        {
            if (_sharedGamepadIcon != null)
            {
                return _sharedGamepadIcon;
            }

            const int Size = 128;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "XC_Gamepad_CharacteristicIcon",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontUnloadUnusedAsset,
            };

            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                // Normalized coordinates in [-1, 1]
                float ny = (y + 0.5f) / Size * 2f - 1f;
                for (int x = 0; x < Size; x++)
                {
                    float nx = (x + 0.5f) / Size * 2f - 1f;
                    float alpha = SampleControllerIconAlpha(nx, ny);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f);
                    pixels[y * Size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            _sharedGamepadTexture = tex;
            _sharedGamepadIcon = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
            _sharedGamepadIcon.name = "XC_Gamepad_CharacteristicSprite";
            _sharedGamepadIcon.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _sharedGamepadIcon;
        }

        private static float SampleControllerIconAlpha(float x, float y)
        {
            // Main controller silhouette: upper bridge + left/right rounded grips.
            float bridge = SdRoundedBox(x, y - 0.08f, 0.50f, 0.28f, 0.16f);
            float leftGrip = SdCapsule(x, y, -0.44f, 0.06f, -0.60f, -0.44f, 0.21f);
            float rightGrip = SdCapsule(x, y, 0.44f, 0.06f, 0.60f, -0.44f, 0.21f);
            float body = Mathf.Min(bridge, Mathf.Min(leftGrip, rightGrip));

            // Cut out clean inner details (D-pad on left, 4 face buttons on right).
            float dpadH = SdRoundedBox(x + 0.34f, y - 0.08f, 0.14f, 0.045f, 0.02f);
            float dpadV = SdRoundedBox(x + 0.34f, y - 0.08f, 0.045f, 0.14f, 0.02f);
            float dpad = Mathf.Min(dpadH, dpadV);

            float btnN = SdCircle(x - 0.34f, y - 0.18f, 0.055f);
            float btnS = SdCircle(x - 0.34f, y + 0.02f, 0.055f);
            float btnW = SdCircle(x - 0.24f, y - 0.08f, 0.055f);
            float btnE = SdCircle(x - 0.44f, y - 0.08f, 0.055f);
            float buttons = Mathf.Min(Mathf.Min(btnN, btnS), Mathf.Min(btnW, btnE));

            float cutout = Mathf.Min(dpad, buttons);
            float sdf = Mathf.Max(body, -cutout);

            // Smooth anti-aliased edge
            const float Edge = 0.025f;
            return 1f - Mathf.Clamp01((sdf + Edge) / (2f * Edge));
        }

        private static float SdCircle(float x, float y, float r) => Mathf.Sqrt(x * x + y * y) - r;

        private static float SdRoundedBox(float x, float y, float bx, float by, float r)
        {
            float qx = Mathf.Abs(x) - (bx - r);
            float qy = Mathf.Abs(y) - (by - r);
            float ox = Mathf.Max(qx, 0f);
            float oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float SdCapsule(float px, float py, float ax, float ay, float bx, float by, float r)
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
