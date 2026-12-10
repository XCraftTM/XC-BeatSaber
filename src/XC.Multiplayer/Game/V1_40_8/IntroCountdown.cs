#nullable enable
using System;
using System.Collections;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.FloatingScreen;
using SiraUtil.Logging;
using TMPro;
using UnityEngine;
using XC.Multiplayer.Game.Abstractions;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// "READY! · SET! · GO!" right before the synchronized start, like the vanilla
    /// multiplayer countdown. The lobby gong is played in the menu (LobbySounds).
    /// </summary>
    /// <remarks>
    /// The vanilla countdown (prefab "Assets/Prefabs/Effects/MultiplayerIntroCountdown.prefab")
    /// is driven by a timeline of the multiplayer scene in 1.40.8 and stays invisible on its
    /// own (tested), its voice lines are part of that scene. So XC draws the texts itself.
    /// </remarks>
    internal sealed class IntroCountdown : IStartCountdown, IDisposable
    {
        private const float FontSize = 40f;
        private static readonly Vector2 ScreenSize = new Vector2(160f, 50f);
        private static readonly string[] Words = { "READY!", "SET!", "GO!" };

        // In front of the player, above the track (metres).
        private static readonly Vector3 Position = new Vector3(0f, 2f, 7f);

        private readonly SiraLog _log;
        private GameObject? _root;

        public IntroCountdown(SiraLog log) => _log = log;

        public void Show(float seconds)
        {
            Dispose();
            try
            {
                // BSML floating screen: rendered with the game's UI materials (a plain
                // TextMeshPro with the default material is swallowed by the game's bloom pass).
                FloatingScreen screen = FloatingScreen.CreateFloatingScreen(ScreenSize, false, Position, Quaternion.identity);
                screen.name = "XcIntroCountdown";
                _root = screen.gameObject;
                TextMeshProUGUI text = BeatSaberUI.CreateText((RectTransform)screen.transform, string.Empty, Vector2.zero, ScreenSize);
                text.fontSize = FontSize;
                text.fontStyle = FontStyles.Italic | FontStyles.Bold;
                text.alignment = TextAlignmentOptions.Center;
                _root.AddComponent<CountdownAnimator>().Run(text, seconds);
                _log.Info($"Intro countdown shown ({seconds:0.0} s).");
            }
            catch (Exception ex)
            {
                _log.Warn($"Intro countdown failed, starting without it: {ex.Message}");
            }
        }

        public void Dispose()
        {
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }
        }

        /// <summary>READY at 0, SET at half time, GO at the start; each pops in and fades out (unscaled time: the held level may run with time scale 0).</summary>
        private sealed class CountdownAnimator : MonoBehaviour
        {
            private const float AppearSec = 0.2f;
            private const float HoldSec = 0.7f;
            private const float FadeSec = 0.5f;
            private static readonly Color GoColor = new Color(0f, 0.9f, 1f);

            public void Run(TextMeshProUGUI text, float seconds) => StartCoroutine(Routine(text, seconds));

            private IEnumerator Routine(TextMeshProUGUI text, float seconds)
            {
                float[] at = { 0f, seconds * 0.5f, seconds };
                float started = Time.unscaledTime;
                for (int i = 0; i < Words.Length; i++)
                {
                    while (Time.unscaledTime - started < at[i])
                    {
                        yield return null;
                    }

                    text.text = Words[i];
                    text.color = i == Words.Length - 1 ? GoColor : Color.white;
                    for (float t = 0f; t < AppearSec + HoldSec + FadeSec && (i == Words.Length - 1 || Time.unscaledTime - started < at[i + 1]); t += Time.unscaledDeltaTime)
                    {
                        float appear = Mathf.Clamp01(t / AppearSec);
                        text.transform.localScale = Vector3.one * Mathf.Lerp(1.6f, 1f, 1f - Mathf.Pow(1f - appear, 3f));
                        text.alpha = Mathf.Min(appear, 1f - Mathf.Clamp01((t - AppearSec - HoldSec) / FadeSec));
                        yield return null;
                    }
                }

                text.alpha = 0f;
            }
        }
    }
}
