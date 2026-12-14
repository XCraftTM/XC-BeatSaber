#nullable enable
using System;
using System.Reflection;
using UnityEngine;

namespace XC.UI.Core
{
    /// <summary>
    /// Routes XC.UI interaction feedback (button clicks, subtle hover ticks, and slider drag ticks)
    /// through Beat Saber's native <c>BasicUIAudioManager</c> and UI <see cref="Signal"/> pipeline so
    /// every custom control sounds completely native to the game.
    /// </summary>
    public static class XcUiAudio
    {
        private const float HoverCooldownSeconds = 0.055f;
        private const float SliderTickCooldownSeconds = 0.045f;
        private const float RetryResolveIntervalSeconds = 1.5f;

        private static Signal? _clickSignal;
        private static AudioSource? _hoverSource;
        private static AudioClip? _hoverClip;
        private static float _lastResolveAttempt = -10f;
        private static float _lastHoverTime = -10f;
        private static float _lastSliderTickTime = -10f;

        /// <summary>Plays Beat Saber's native UI button click sound.</summary>
        public static void PlayClick()
        {
            EnsureResolved();
            if (_clickSignal != null)
            {
                _clickSignal.Raise();
                return;
            }

            if (_hoverSource != null && _hoverClip != null)
            {
                _hoverSource.pitch = 1.0f;
                _hoverSource.PlayOneShot(_hoverClip, 0.75f);
            }
        }

        /// <summary>Plays a subtle, rate-limited high-pitched tick when hovering over an interactive control.</summary>
        public static void PlayHover()
        {
            float now = Time.unscaledTime;
            if (now - _lastHoverTime < HoverCooldownSeconds)
            {
                return;
            }

            EnsureResolved();
            if (_hoverSource == null || _hoverClip == null)
            {
                return;
            }

            _lastHoverTime = now;
            _hoverSource.pitch = 1.48f;
            _hoverSource.PlayOneShot(_hoverClip, 0.20f);
        }

        /// <summary>Plays a gentle pitch-scaled micro-tick as a slider value steps.</summary>
        public static void PlaySliderTick(float normalizedValue)
        {
            float now = Time.unscaledTime;
            if (now - _lastSliderTickTime < SliderTickCooldownSeconds)
            {
                return;
            }

            EnsureResolved();
            if (_hoverSource == null || _hoverClip == null)
            {
                return;
            }

            _lastSliderTickTime = now;
            _hoverSource.pitch = 1.12f + Mathf.Clamp01(normalizedValue) * 0.45f;
            _hoverSource.PlayOneShot(_hoverClip, 0.16f);
        }

        private static void EnsureResolved()
        {
            if (_clickSignal != null && _hoverSource != null && _hoverClip != null)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now - _lastResolveAttempt < RetryResolveIntervalSeconds)
            {
                return;
            }

            _lastResolveAttempt = now;

            try
            {
                MonoBehaviour[] behaviours = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>(includeInactive: true);
                for (int i = 0; i < behaviours.Length; i++)
                {
                    MonoBehaviour mb = behaviours[i];
                    if (mb == null || mb.GetType().Name != "BasicUIAudioManager")
                    {
                        continue;
                    }

                    Type type = mb.GetType();
                    if (_clickSignal == null)
                    {
                        FieldInfo? eventsField = type.GetField("_buttonClickEvents", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                        if (eventsField?.GetValue(mb) is Signal[] signals && signals.Length > 0 && signals[0] != null)
                        {
                            _clickSignal = signals[0];
                        }
                    }

                    if (_hoverClip == null)
                    {
                        FieldInfo? clipsField = type.GetField("_clickSounds", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                        if (clipsField?.GetValue(mb) is AudioClip[] clips && clips.Length > 0 && clips[0] != null)
                        {
                            _hoverClip = clips[0];
                        }
                    }

                    if (_hoverSource == null)
                    {
                        FieldInfo? srcField = type.GetField("_audioSource", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                        AudioSource? nativeSrc = srcField?.GetValue(mb) as AudioSource;
                        CreateHoverSource(nativeSrc);
                    }

                    if (_clickSignal != null && _hoverClip != null && _hoverSource != null)
                    {
                        return;
                    }
                }

                // Fallback: locate a SignalOnUIButtonClick component if BasicUIAudioManager wasn't active yet.
                if (_clickSignal == null)
                {
                    SignalOnUIButtonClick[] senders = UnityEngine.Object.FindObjectsOfType<SignalOnUIButtonClick>(includeInactive: true);
                    FieldInfo? sigField = typeof(SignalOnUIButtonClick).GetField("_buttonClickedSignal", BindingFlags.Instance | BindingFlags.NonPublic);
                    for (int i = 0; i < senders.Length; i++)
                    {
                        if (senders[i] != null && sigField?.GetValue(senders[i]) is Signal sig && sig != null)
                        {
                            _clickSignal = sig;
                            break;
                        }
                    }
                }
            }
            catch
            {
                // Audio feedback is strictly cosmetic; never disrupt UI interaction if audio discovery fails.
            }
        }

        private static void CreateHoverSource(AudioSource? template)
        {
            if (_hoverSource != null)
            {
                return;
            }

            var go = new GameObject("XcUiHoverAudioSource");
            UnityEngine.Object.DontDestroyOnLoad(go);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            src.ignoreListenerPause = true;
            if (template != null)
            {
                src.outputAudioMixerGroup = template.outputAudioMixerGroup;
                src.volume = template.volume;
            }

            _hoverSource = src;
        }
    }
}
