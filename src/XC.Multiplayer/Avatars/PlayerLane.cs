#nullable enable
using UnityEngine;

namespace XC.Multiplayer.Avatars
{
    /// <summary>
    /// A remote player's lane (Lanes layout): a dark floor strip with two light edges in
    /// front of their position, which flash red when they miss.
    /// </summary>
    internal sealed class PlayerLane
    {
        private const float LengthMetres = 9f;
        private const float WidthMetres = 1.6f;
        private const float EdgeWidthMetres = 0.05f;
        private const float FloorHeightMetres = 0.01f;
        private const float FlashSec = 0.35f;

        private static readonly Color FloorColor = new Color(0.05f, 0.06f, 0.08f, 1f);
        private static readonly Color EdgeColor = new Color(0f, 0.75f, 1f, 1f);
        private static readonly Color MissColor = new Color(1f, 0.1f, 0.1f, 1f);

        private readonly GameObject _root;
        private readonly Renderer[] _edges;
        private float _flashUntil;
        private int _lastMisses = -1;

        public PlayerLane(Transform parent, Material material)
        {
            _root = new GameObject("XC.Lane");
            _root.transform.SetParent(parent, false);
            Part("Floor", new Vector3(WidthMetres, FloorHeightMetres, LengthMetres), new Vector3(0f, 0f, LengthMetres / 2f), material, FloorColor);
            _edges = new[]
            {
                Part("EdgeLeft", new Vector3(EdgeWidthMetres, 0.02f, LengthMetres), new Vector3(-WidthMetres / 2f, 0.01f, LengthMetres / 2f), material, EdgeColor),
                Part("EdgeRight", new Vector3(EdgeWidthMetres, 0.02f, LengthMetres), new Vector3(WidthMetres / 2f, 0.01f, LengthMetres / 2f), material, EdgeColor),
            };
        }

        /// <summary>True while the miss flash is shown (tests/logs).</summary>
        public bool IsFlashing => Time.unscaledTime < _flashUntil;

        /// <summary>Flashes when the player's miss counter went up; fades back to the normal colour.</summary>
        public bool Update(int misses)
        {
            bool newMiss = _lastMisses >= 0 && misses > _lastMisses;
            _lastMisses = misses;
            if (newMiss)
            {
                _flashUntil = Time.unscaledTime + FlashSec;
            }

            float flash = Mathf.Clamp01((_flashUntil - Time.unscaledTime) / FlashSec);
            Color color = Color.Lerp(EdgeColor, MissColor, flash);
            foreach (Renderer edge in _edges)
            {
                edge.material.color = color;
            }

            return newMiss;
        }

        public void SetVisible(bool visible) => _root.SetActive(visible);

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
