using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealDrive.Core
{
    /// <summary>Async single-mode scene loader with a loading screen. Ignores requests while busy.</summary>
    public sealed class SceneLoader : ISceneLoader
    {
        const float MinimumShowSeconds = 0.4f;

        readonly MonoBehaviour _host;
        readonly ILoadingScreen _screen;

        public bool IsLoading { get; private set; }
        public string CurrentSceneName => SceneManager.GetActiveScene().name;
        public event Action<string> SceneLoaded;

        public SceneLoader(MonoBehaviour coroutineHost, ILoadingScreen loadingScreen)
        {
            _host = coroutineHost ?? throw new ArgumentNullException(nameof(coroutineHost));
            _screen = loadingScreen;
        }

        public bool Load(string sceneName)
        {
            if (IsLoading) { Debug.LogWarning($"[SceneLoader] Busy, ignoring request for '{sceneName}'."); return false; }
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError($"[SceneLoader] Scene '{sceneName}' is not in Build Settings.");
                return false;
            }
            _host.StartCoroutine(LoadRoutine(sceneName));
            return true;
        }

        IEnumerator LoadRoutine(string sceneName)
        {
            IsLoading = true;
            _screen?.Show(sceneName);
            yield return null; // let the loading screen render before the heavy work starts
            float start = Time.unscaledTime;

            var op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            if (op == null)
            {
                Debug.LogError($"[SceneLoader] LoadSceneAsync failed for '{sceneName}'.");
                _screen?.Hide();
                IsLoading = false;
                yield break;
            }

            op.allowSceneActivation = false;
            while (op.progress < 0.9f || Time.unscaledTime - start < MinimumShowSeconds)
            {
                _screen?.SetProgress(Mathf.Clamp01(op.progress / 0.9f));
                yield return null;
            }

            _screen?.SetProgress(1f);
            op.allowSceneActivation = true;
            while (!op.isDone) yield return null;
            yield return null;

            _screen?.Hide();
            IsLoading = false;
            SceneLoaded?.Invoke(sceneName);
        }
    }
}
