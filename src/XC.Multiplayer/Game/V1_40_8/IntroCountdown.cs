#nullable enable
using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.FloatingScreen;
using HarmonyLib;
using IPA.Utilities;
using SiraUtil.Logging;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
using XC.Multiplayer.Game.Abstractions;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Plays Beat Saber's native 4-layer 3D glowing "READY · SET · GO" countdown prefab
    /// ("Assets/Prefabs/Effects/MultiplayerIntroCountdown.prefab") together with the original
    /// Beat Saber countdown audio clips ("MultiplayerCountdownBuildUp", "MultiplayerCountdownReady",
    /// "MultiplayerCountdownSet", "MultiplayerCountdownGo") extracted once from the game's own
    /// MultiplayerGameplay scene.
    /// </summary>
    internal sealed class IntroCountdown : IStartCountdown, IInitializable, IDisposable
    {
        private const string PrefabKey = "Assets/Prefabs/Effects/MultiplayerIntroCountdown.prefab";
        private const string MultiplayerGameplaySceneKey = "MultiplayerGameplay";
        private const string MultiplayerGameplaySceneName = "MultiplayerGameplay";
        private const string SceneGuardHarmonyId = "XC.Multiplayer.CountdownAudioSceneGuard";

        private const float FallbackFontSize = 40f;
        private static readonly Vector2 FallbackScreenSize = new Vector2(160f, 50f);
        private static readonly string[] FallbackWords = { "READY!", "SET!", "GO!" };
        private static readonly Vector3 FallbackPosition = new Vector3(0f, 2f, 7f);

        // Session-wide cache of the 4 original Beat Saber AudioClips (extracted once from MultiplayerGameplay.unity).
        private static AudioClip? _cachedBuildUp;
        private static AudioClip? _cachedReady;
        private static AudioClip? _cachedSet;
        private static AudioClip? _cachedGo;
        private static Task? _audioLoadTask;
        private static bool _suppressMultiplayerSceneContext;

        private readonly SiraLog _log;
        private AsyncOperationHandle<GameObject>? _prefabHandle;
        private GameObject? _prefab;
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

            EnsureOriginalAudioLoading();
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

        private static bool HasOriginalAudio => _cachedReady != null && _cachedSet != null && _cachedGo != null;

        private void EnsureOriginalAudioLoading()
        {
            if (HasOriginalAudio)
            {
                return;
            }

            if (_audioLoadTask == null || _audioLoadTask.IsFaulted)
            {
                _audioLoadTask = LoadOriginalCountdownAudioAsync(_log);
            }
        }

        private static async Task LoadOriginalCountdownAudioAsync(SiraLog log)
        {
            if (TryFindInLoadedResources())
            {
                log.Info($"Found original countdown audio in loaded resources: ready={_cachedReady?.name}, set={_cachedSet?.name}, go={_cachedGo?.name}, buildUp={_cachedBuildUp?.name}.");
                return;
            }

            // Unity only materializes the scene's shared assets on activation. Its Zenject SceneContext must not
            // run (solo gameplay DI stays untouched), so without the guard the scene is not loaded at all.
            Harmony? guardHarmony = PatchMultiplayerSceneContext();
            if (guardHarmony == null)
            {
                log.Warn("Skipping the original countdown audio: the scene context guard could not be installed.");
                return;
            }

            AsyncOperationHandle<SceneInstance>? sceneHandle = null;
            try
            {
                // Load the scene *with* activation, the guard already armed. It must never be held un-activated
                // (activateOnLoad: false): such a scene blocks Unity's async operation queue until it is activated,
                // and releasing it in that state blocks the queue for the rest of the session. Every later asset
                // load, the remote players' avatars for one, then never finishes.
                _suppressMultiplayerSceneContext = true;
                sceneHandle = Addressables.LoadSceneAsync(MultiplayerGameplaySceneKey, LoadSceneMode.Additive, activateOnLoad: true);
                SceneInstance sceneInstance = await sceneHandle.Value.Task;
                if (sceneHandle.Value.Status != AsyncOperationStatus.Succeeded)
                {
                    log.Warn("MultiplayerGameplay did not load; keeping the countdown without the original audio.");
                    return;
                }

                Scene mpScene = sceneInstance.Scene;
                if (mpScene.IsValid())
                {
                    foreach (GameObject root in mpScene.GetRootGameObjects())
                    {
                        root.SetActive(false);
                        ExtractFromCountdownComponent(root);
                    }
                }

                TryFindInLoadedResources();
                PreserveClip(_cachedBuildUp);
                PreserveClip(_cachedReady);
                PreserveClip(_cachedSet);
                PreserveClip(_cachedGo);

                log.Info($"Loaded original Beat Saber countdown audio: buildUp={_cachedBuildUp?.name ?? "null"}, ready={_cachedReady?.name ?? "null"}, set={_cachedSet?.name ?? "null"}, go={_cachedGo?.name ?? "null"}.");
            }
            catch (Exception ex)
            {
                log.Warn($"Could not extract original Beat Saber countdown audio from MultiplayerGameplay: {ex.Message}");
            }
            finally
            {
                _suppressMultiplayerSceneContext = false;
                guardHarmony.UnpatchSelf();

                if (sceneHandle.HasValue)
                {
                    try
                    {
                        if (sceneHandle.Value.Status == AsyncOperationStatus.Succeeded)
                        {
                            await Addressables.UnloadSceneAsync(sceneHandle.Value, UnloadSceneOptions.None, autoReleaseHandle: true).Task;
                        }
                        else
                        {
                            // A failed load holds no scene: only the handle is left to release.
                            Addressables.Release(sceneHandle.Value);
                        }
                    }
                    catch (Exception ex)
                    {
                        log.Warn($"Could not unload temporary MultiplayerGameplay scene: {ex.Message}");
                    }
                }
            }
        }

        private static void ExtractFromCountdownComponent(GameObject root)
        {
            MultiplayerIntroCountdown? countdown = root.GetComponentInChildren<MultiplayerIntroCountdown>(true);
            if (countdown == null)
            {
                return;
            }

            _cachedBuildUp ??= FieldAccessor<MultiplayerIntroCountdown, AudioClip>.Get(countdown, "_buildUpClip");
            _cachedReady ??= FieldAccessor<MultiplayerIntroCountdown, AudioClip>.Get(countdown, "_readyClip");
            _cachedSet ??= FieldAccessor<MultiplayerIntroCountdown, AudioClip>.Get(countdown, "_setClip");
            _cachedGo ??= FieldAccessor<MultiplayerIntroCountdown, AudioClip>.Get(countdown, "_goClip");
        }

        private static bool TryFindInLoadedResources()
        {
            foreach (AudioClip clip in Resources.FindObjectsOfTypeAll<AudioClip>())
            {
                if (clip == null)
                {
                    continue;
                }

                switch (clip.name)
                {
                    case "MultiplayerCountdownBuildUp":
                        _cachedBuildUp ??= clip;
                        break;
                    case "MultiplayerCountdownReady":
                        _cachedReady ??= clip;
                        break;
                    case "MultiplayerCountdownSet":
                        _cachedSet ??= clip;
                        break;
                    case "MultiplayerCountdownGo":
                        _cachedGo ??= clip;
                        break;
                }
            }

            return HasOriginalAudio;
        }

        private static void PreserveClip(AudioClip? clip)
        {
            if (clip == null)
            {
                return;
            }

            clip.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            if (clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }
        }

        private static Harmony? PatchMultiplayerSceneContext()
        {
            MethodInfo? awake = typeof(SceneContext).GetMethod("Awake", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (awake == null)
            {
                return null;
            }

            var harmony = new Harmony(SceneGuardHarmonyId);
            MethodInfo prefix = typeof(IntroCountdown).GetMethod(nameof(SkipMultiplayerSceneContextAwake), BindingFlags.Static | BindingFlags.NonPublic)!;
            harmony.Patch(awake, prefix: new HarmonyMethod(prefix));
            return harmony;
        }

        private static bool SkipMultiplayerSceneContextAwake(SceneContext __instance)
        {
            if (_suppressMultiplayerSceneContext && __instance != null && __instance.gameObject.scene.name == MultiplayerGameplaySceneName)
            {
                return false;
            }

            return true;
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

                if (!HasOriginalAudio && _audioLoadTask != null && !_audioLoadTask.IsCompleted)
                {
                    await Task.WhenAny(_audioLoadTask, Task.Delay(1200));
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

            // Closer to the player at eye-friendly height, scaled down so it stays crisp and never oversized.
            instance.transform.SetPositionAndRotation(new Vector3(0f, 2.45f, 9.5f), Quaternion.identity);
            instance.transform.localScale = Vector3.one * 0.30f;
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
            audioSource.volume = 1.0f;

            VanillaCountdownRunner runner = instance.AddComponent<VanillaCountdownRunner>();
            runner.Run(new[] { ready, set, go }, audioSource, _cachedBuildUp, new[] { _cachedReady, _cachedSet, _cachedGo }, remainingSeconds);
            _log.Info($"Vanilla 3D intro countdown started ({remainingSeconds:0.00}s) audio=[buildUp={_cachedBuildUp?.name ?? "none"}, ready={_cachedReady?.name ?? "none"}, set={_cachedSet?.name ?? "none"}, go={_cachedGo?.name ?? "none"}].");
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
            private const float LayerSplitMetres = 0.75f;

            public void Run(Transform[] groups, AudioSource? audio, AudioClip? buildUpClip, AudioClip?[] phaseClips, float totalSeconds)
            {
                for (int i = 0; i < groups.Length; i++)
                {
                    groups[i].gameObject.SetActive(false);
                }

                StartCoroutine(Routine(groups, audio, buildUpClip, phaseClips, totalSeconds));
            }

            private IEnumerator Routine(Transform[] groups, AudioSource? audio, AudioClip? buildUpClip, AudioClip?[] phaseClips, float totalSeconds)
            {
                float span = Mathf.Clamp(totalSeconds - AppearSec, 1.4f, 3.0f);
                float initialDelay = Mathf.Max(0f, totalSeconds - AppearSec - span);
                if (initialDelay > 0f)
                {
                    yield return new WaitForSecondsRealtime(initialDelay);
                }

                // Match Beat Saber's MultiplayerIntroCountdown timing: soundDelayAfterText = max(appear - 0.1, 0),
                // and buildUpClip plays at (span - 2.0 + soundDelayAfterText).
                float soundDelayAfterText = Mathf.Max(AppearSec - 0.1f, 0f);
                if (buildUpClip != null)
                {
                    StartCoroutine(PlayDelayed(audio, buildUpClip, Mathf.Max(0f, span - 2.0f + soundDelayAfterText)));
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
                    AudioClip? clip = i < phaseClips.Length ? phaseClips[i] : null;
                    if (clip != null)
                    {
                        StartCoroutine(PlayDelayed(audio, clip, soundDelayAfterText));
                    }

                    StartCoroutine(AnimateGroup(groups[i], isGo));
                }

                yield return new WaitForSecondsRealtime(AppearSec + HoldSec + FadeSec + 0.5f);
                gameObject.SetActive(false);
            }

            private static IEnumerator PlayDelayed(AudioSource? audio, AudioClip clip, float delay)
            {
                if (delay > 0f)
                {
                    yield return new WaitForSecondsRealtime(delay);
                }

                if (audio != null && clip != null)
                {
                    audio.pitch = 1.0f;
                    audio.PlayOneShot(clip);
                }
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
