#nullable enable
using System;
using System.Collections;
using System.Threading.Tasks;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.FloatingScreen;
using SiraUtil.Logging;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using XC.Multiplayer.Game.Abstractions;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Plays Beat Saber's native 4-layer 3D glowing "READY · SET · GO" countdown prefab
    /// ("Assets/Prefabs/Effects/MultiplayerIntroCountdown.prefab") with vanilla-style split/fly-in
    /// animation and clean synthesized electronic chimes right before the synchronized level start.
    /// </summary>
    internal sealed class IntroCountdown : IStartCountdown, IInitializable, IDisposable
    {
        private const string PrefabKey = "Assets/Prefabs/Effects/MultiplayerIntroCountdown.prefab";
        private const int SynthSampleRate = 44100;

        private const float FallbackFontSize = 40f;
        private static readonly Vector2 FallbackScreenSize = new Vector2(160f, 50f);
        private static readonly string[] FallbackWords = { "READY!", "SET!", "GO!" };
        private static readonly Vector3 FallbackPosition = new Vector3(0f, 2f, 7f);

        private readonly SiraLog _log;
        private AsyncOperationHandle<GameObject>? _prefabHandle;
        private GameObject? _prefab;
        private AudioClip? _readyClip;
        private AudioClip? _setClip;
        private AudioClip? _goClip;
        private GameObject? _instance;
        private bool _disposed;

        public IntroCountdown(SiraLog log) => _log = log;

        public void Initialize()
        {
            try
            {
                _prefabHandle = Addressables.LoadAssetAsync<GameObject>(PrefabKey);
                _prefabHandle.Value.Completed += h =>
                {
                    if (!_disposed && h.Status == AsyncOperationStatus.Succeeded)
                    {
                        _prefab = h.Result;
                    }
                };
            }
            catch (Exception ex)
            {
                _log.Warn($"Could not preload vanilla intro countdown prefab: {ex.Message}");
            }

            try
            {
                _readyClip = SynthesizeChime("XcCountdownReady", 0.38f, 0.11f, 0.65f, (440.00f, 1.00f), (880.00f, 0.22f), (659.25f, 0.10f));
                _setClip = SynthesizeChime("XcCountdownSet", 0.38f, 0.11f, 0.68f, (587.33f, 1.00f), (1174.66f, 0.25f), (880.00f, 0.10f));
                _goClip = SynthesizeChime("XcCountdownGo", 0.68f, 0.24f, 0.78f, (440.00f, 0.55f), (659.25f, 0.60f), (880.00f, 0.80f), (1108.73f, 0.40f));
            }
            catch (Exception ex)
            {
                _log.Warn($"Could not synthesize intro countdown chimes: {ex.Message}");
            }
        }

        public void Show(float seconds)
        {
            DestroyInstance();
            _ = ShowAsync(seconds);
        }

        public void Dispose()
        {
            _disposed = true;
            DestroyInstance();
            ReleaseHandle(ref _prefabHandle);
            DestroyClip(ref _readyClip);
            DestroyClip(ref _setClip);
            DestroyClip(ref _goClip);
            _prefab = null;
        }

        private static void ReleaseHandle<T>(ref AsyncOperationHandle<T>? handle)
        {
            if (handle.HasValue)
            {
                Addressables.Release(handle.Value);
                handle = null;
            }
        }

        private static void DestroyClip(ref AudioClip? clip)
        {
            if (clip != null)
            {
                UnityEngine.Object.Destroy(clip);
                clip = null;
            }
        }

        /// <summary>
        /// Synthesizes a smooth, click-free electronic Beat Saber-style chime from additive sine harmonics
        /// with a short attack and warm exponential decay.
        /// </summary>
        private static AudioClip SynthesizeChime(string name, float durationSec, float decayTauSec, float peakGain, params (float FreqHz, float Weight)[] partials)
        {
            int sampleCount = Math.Max(1, (int)(SynthSampleRate * durationSec));
            float[] data = new float[sampleCount];
            float attackSec = 0.008f;
            float tailFadeSec = 0.04f;
            float maxAbs = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)SynthSampleRate;
                float attack = t < attackSec ? t / attackSec : 1f;
                float decay = Mathf.Exp(-t / decayTauSec);
                float tailRemaining = durationSec - t;
                float tail = tailRemaining < tailFadeSec ? 0.5f - 0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(tailRemaining / tailFadeSec)) : 1f;
                float env = attack * decay * tail;

                float sum = 0f;
                for (int p = 0; p < partials.Length; p++)
                {
                    sum += Mathf.Sin(2f * Mathf.PI * partials[p].FreqHz * t) * partials[p].Weight;
                }

                float sample = sum * env;
                data[i] = sample;
                float abs = Mathf.Abs(sample);
                if (abs > maxAbs)
                {
                    maxAbs = abs;
                }
            }

            if (maxAbs > 0f)
            {
                float scale = peakGain / maxAbs;
                for (int i = 0; i < sampleCount; i++)
                {
                    data[i] *= scale;
                }
            }

            AudioClip clip = AudioClip.Create(name, sampleCount, 1, SynthSampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private async Task ShowAsync(float seconds)
        {
            float requestedAt = Time.unscaledTime;
            try
            {
                if (_prefab == null)
                {
                    _prefabHandle ??= Addressables.LoadAssetAsync<GameObject>(PrefabKey);
                    _prefab = await _prefabHandle.Value.Task;
                }

                if (_disposed)
                {
                    return;
                }

                float remaining = seconds - (Time.unscaledTime - requestedAt);
                if (remaining < 0.5f)
                {
                    return;
                }

                if (_prefab != null && TryStartVanillaPrefab(_prefab, remaining))
                {
                    return;
                }

                ShowFallback(remaining);
            }
            catch (Exception ex)
            {
                _log.Warn($"Intro countdown failed, using fallback: {ex.Message}");
                if (!_disposed)
                {
                    float remaining = seconds - (Time.unscaledTime - requestedAt);
                    if (remaining >= 0.5f)
                    {
                        ShowFallback(remaining);
                    }
                }
            }
        }

        private bool TryStartVanillaPrefab(GameObject prefab, float remainingSeconds)
        {
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            instance.name = "XcVanillaIntroCountdown";
            _instance = instance;

            // Remove multiplayer offset component before activating (depends on MultiplayerPlayersManager which is absent in solo scenes).
            foreach (MultiplayerOffsetPositionByLocalPlayerPosition offset in instance.GetComponentsInChildren<MultiplayerOffsetPositionByLocalPlayerPosition>(true))
            {
                offset.enabled = false;
                UnityEngine.Object.Destroy(offset);
            }

            // The vanilla prefab is saved inactive and normally enabled by the multiplayer timeline.
            instance.SetActive(true);

            Transform? ready = instance.transform.Find("Ready");
            Transform? set = instance.transform.Find("Set");
            Transform? go = instance.transform.Find("Go");
            if (ready == null || set == null || go == null)
            {
                _log.Warn("Vanilla intro countdown prefab is missing Ready/Set/Go children.");
                DestroyInstance();
                return false;
            }

            // Place cleanly above the highway and in front of the distant arena rings.
            instance.transform.SetPositionAndRotation(new Vector3(0f, 4.2f, 19f), Quaternion.identity);
            instance.transform.localScale = Vector3.one * 0.75f;
            foreach (Transform t in instance.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = 0;
            }

            AudioSource? audioSource = instance.GetComponentInChildren<AudioSource>(true);
            if (audioSource == null)
            {
                audioSource = instance.AddComponent<AudioSource>();
            }

            audioSource.spatialBlend = 0f;
            audioSource.volume = 0.80f;

            VanillaCountdownRunner runner = instance.AddComponent<VanillaCountdownRunner>();
            runner.Run(new[] { ready, set, go }, audioSource, new[] { _readyClip, _setClip, _goClip }, remainingSeconds);
            _log.Info($"Vanilla 3D intro countdown started ({remainingSeconds:0.00}s) with synthesized chimes.");
            return true;
        }

        private void ShowFallback(float seconds)
        {
            FloatingScreen screen = FloatingScreen.CreateFloatingScreen(FallbackScreenSize, false, FallbackPosition, Quaternion.identity);
            screen.name = "XcIntroCountdown";
            _instance = screen.gameObject;
            TextMeshProUGUI text = BeatSaberUI.CreateText((RectTransform)screen.transform, string.Empty, Vector2.zero, FallbackScreenSize);
            text.fontSize = FallbackFontSize;
            text.fontStyle = FontStyles.Italic | FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            _instance.AddComponent<FallbackAnimator>().Run(text, seconds);
            _log.Info($"Intro countdown fallback shown ({seconds:0.0} s).");
        }

        private void DestroyInstance()
        {
            if (_instance != null)
            {
                UnityEngine.Object.Destroy(_instance);
                _instance = null;
            }
        }

        private sealed class VanillaCountdownRunner : MonoBehaviour
        {
            private const float AppearSec = 0.25f;
            private const float HoldSec = 0.55f;
            private const float FadeSec = 0.45f;
            private const float LayerSplitMetres = 1.6f;

            public void Run(Transform[] groups, AudioSource? audio, AudioClip?[] clips, float totalSeconds)
            {
                for (int i = 0; i < groups.Length; i++)
                {
                    groups[i].gameObject.SetActive(false);
                }

                StartCoroutine(Routine(groups, audio, clips, totalSeconds));
            }

            private IEnumerator Routine(Transform[] groups, AudioSource? audio, AudioClip?[] clips, float totalSeconds)
            {
                float span = Mathf.Clamp(totalSeconds - AppearSec, 1.4f, 3.0f);
                float initialDelay = Mathf.Max(0f, totalSeconds - AppearSec - span);
                if (initialDelay > 0f)
                {
                    yield return new WaitForSecondsRealtime(initialDelay);
                }

                float[] at = { 0f, span * 0.5f, span };
                float started = Time.unscaledTime;
                for (int i = 0; i < groups.Length; i++)
                {
                    while (Time.unscaledTime - started < at[i])
                    {
                        yield return null;
                    }

                    bool isGo = i == groups.Length - 1;
                    AudioClip? clip = i < clips.Length ? clips[i] : null;
                    PlayCue(audio, clip);
                    StartCoroutine(AnimateGroup(groups[i], isGo));
                }

                yield return new WaitForSecondsRealtime(AppearSec + HoldSec + FadeSec + 0.5f);
                gameObject.SetActive(false);
            }

            private static void PlayCue(AudioSource? audio, AudioClip? clip)
            {
                if (audio == null || clip == null)
                {
                    return;
                }

                audio.pitch = 1.0f;
                audio.PlayOneShot(clip);
            }

            private static IEnumerator AnimateGroup(Transform group, bool isGo)
            {
                group.gameObject.SetActive(true);
                group.localRotation = Quaternion.identity;
                group.localScale = Vector3.one;
                TextMeshPro[] texts = group.GetComponentsInChildren<TextMeshPro>(true);
                for (int k = 0; k < texts.Length; k++)
                {
                    texts[k].gameObject.SetActive(true);
                    texts[k].enabled = true;
                    texts[k].transform.localRotation = Quaternion.identity;
                    texts[k].transform.localScale = Vector3.one;
                    MeshRenderer? mr = texts[k].GetComponent<MeshRenderer>();
                    if (mr != null)
                    {
                        mr.enabled = true;
                    }
                }

                Vector3 baseLocalPos = Vector3.zero;
                var startPos = new Vector3(baseLocalPos.x, baseLocalPos.y, baseLocalPos.z + 10f);
                var endPos = new Vector3(baseLocalPos.x, baseLocalPos.y, baseLocalPos.z - 5f);
                float baseFontSize = texts.Length > 0 && texts[0].fontSize > 1f ? texts[0].fontSize : 70f;
                float total = AppearSec + HoldSec + (isGo ? FadeSec * 1.4f : FadeSec);
                Color tint = isGo ? new Color(0.2f, 0.92f, 1f, 1f) : Color.white;

                for (float t = 0f; t < total; t += Time.unscaledDeltaTime)
                {
                    float u = Mathf.Clamp01(t / total);
                    float appear = Mathf.Clamp01(t / AppearSec);
                    float fade = t <= AppearSec + HoldSec ? 1f : 1f - Mathf.Clamp01((t - AppearSec - HoldSec) / (total - AppearSec - HoldSec));
                    float alpha = Mathf.Min(appear, fade);

                    // Fly forward from deep in the arena toward the player, like vanilla multiplayer.
                    float easedZ = 1f - Mathf.Pow(1f - u, 2.5f);
                    group.localPosition = Vector3.Lerp(startPos, endPos, easedZ);

                    // Vanilla 4-layer depth split & scale pop with Teko-Medium SDF Fancy Countdown glow.
                    float pop = Mathf.Lerp(1.45f, 1.0f, 1f - Mathf.Pow(1f - appear, 3f));
                    float split = Mathf.Lerp(0f, LayerSplitMetres, u);
                    for (int k = 0; k < texts.Length; k++)
                    {
                        TextMeshPro tmp = texts[k];
                        tmp.fontSize = baseFontSize * pop;
                        float layerFactor = texts.Length > 1 ? (k / (float)(texts.Length - 1)) : 0f;
                        float layerAlpha = alpha * (k == 0 ? 1f : Mathf.Lerp(0.65f, 0.2f, layerFactor));
                        tmp.color = new Color(tint.r, tint.g, tint.b, layerAlpha);
                        tmp.alpha = layerAlpha;
                        tmp.transform.localPosition = new Vector3(0f, 0f, k * split);
                    }

                    yield return null;
                }

                group.gameObject.SetActive(false);
            }
        }

        private sealed class FallbackAnimator : MonoBehaviour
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
                for (int i = 0; i < FallbackWords.Length; i++)
                {
                    while (Time.unscaledTime - started < at[i])
                    {
                        yield return null;
                    }

                    text.text = FallbackWords[i];
                    text.color = i == FallbackWords.Length - 1 ? GoColor : Color.white;
                    for (float t = 0f; t < AppearSec + HoldSec + FadeSec && (i == FallbackWords.Length - 1 || Time.unscaledTime - started < at[i + 1]); t += Time.unscaledDeltaTime)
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
