#nullable enable
using UnityEngine;

namespace XC.Multiplayer.Avatars
{
    /// <summary>
    /// A remote player's lane (Lanes layout): two thin light lines in front of their
    /// position, which flash red when they miss.
    /// </summary>
    /// <remarks>
    /// The game's bloom uses the alpha channel as glow strength: opaque surfaces glare white.
    /// So there is no floor, and the alpha values below are the glow (not transparency) knobs.
    /// </remarks>
    internal sealed class PlayerLane
    {
        private const float StartMetres = 0.5f;
        private const float LengthMetres = 16f;
        private const float WidthMetres = 2.4f;
        private const float EdgeWidthMetres = 0.07f;
        private const float FloorHeightMetres = 0.01f;
        private const float FlashSec = 0.35f;

        // Low alpha = little glow (see remarks); a miss glows strongly for a moment.
        private static readonly Color EdgeColor = new Color(0f, 0.55f, 0.8f, 0.25f);
        private static readonly Color MissColor = new Color(1f, 0.1f, 0.1f, 0.8f);
        private static readonly Color LeftHitColor = new Color(0.9f, 0.25f, 0.3f, 0.6f);
        private static readonly Color RightHitColor = new Color(0.2f, 0.5f, 1f, 0.6f);

        private readonly GameObject _root;
        private readonly Renderer[] _edges;
        private float _flashUntil;
        private Color _flashColor = MissColor;
        private int _lastMisses = -1;

        public PlayerLane(Transform parent, Material material)
        {
            _root = new GameObject("XC.Lane");
            _root.transform.SetParent(parent, false);
            _edges = new[]
            {
                Part("EdgeLeft", new Vector3(EdgeWidthMetres, 0.02f, LengthMetres), new Vector3(-WidthMetres / 2f, FloorHeightMetres, StartMetres + LengthMetres / 2f), material, EdgeColor),
                Part("EdgeRight", new Vector3(EdgeWidthMetres, 0.02f, LengthMetres), new Vector3(WidthMetres / 2f, FloorHeightMetres, StartMetres + LengthMetres / 2f), material, EdgeColor),
            };
        }

        /// <summary>The lane's root (parallel to the local track, starting at the player).</summary>
        public Transform Root => _root.transform;

        /// <summary>True while the miss flash is shown (tests/logs).</summary>
        public bool IsFlashing => Time.unscaledTime < _flashUntil;

        /// <summary>Flashes when the player's miss counter went up; fades back to the normal colour.</summary>
        public bool Update(int misses)
        {
            bool newMiss = _lastMisses >= 0 && misses > _lastMisses;
            _lastMisses = misses;
            if (newMiss)
            {
                Pulse(MissColor);
            }

            float flash = Mathf.Clamp01((_flashUntil - Time.unscaledTime) / FlashSec);
            Color color = Color.Lerp(EdgeColor, _flashColor, flash);
            foreach (Renderer edge in _edges)
            {
                edge.material.color = color;
            }

            return newMiss;
        }

        public void SetVisible(bool visible) => _root.SetActive(visible);

        /// <summary>Lights the lane up in <paramref name="color"/> for a moment (a note of this player).</summary>
        public void Pulse(Color color)
        {
            _flashColor = color;
            _flashUntil = Time.unscaledTime + FlashSec;
        }

        /// <summary>Pulse colour for a note event: note colour on good cuts, red otherwise.</summary>
        public static Color ColorFor(XC.Protocol.Models.NoteEvent noteEvent) => noteEvent.Result switch
        {
            XC.Protocol.Models.NoteResult.GoodCut when noteEvent.Color == 0 => LeftHitColor,
            XC.Protocol.Models.NoteResult.GoodCut when noteEvent.Color == 1 => RightHitColor,
            _ => MissColor,
        };

        /// <summary>
        /// Runs the lane straight along the local platform (parallel to the own track) from the
        /// player's position. Only the look of the lane; the player keeps the shared ring pose.
        /// </summary>
        public void AlignWithLocalTrack() => _root.transform.rotation = Quaternion.identity;

        public void Destroy() => Object.Destroy(_root);

        private Renderer Part(string name, Vector3 size, Vector3 localPosition, Material material, Color color)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            Object.Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(_root.transform, false);
            part.transform.localScale = size;
            part.transform.localPosition = localPosition;
            Renderer renderer = part.GetComponent<Renderer>();
            renderer.material = new Material(material) { color = color };
            return renderer;
        }
    }
}
