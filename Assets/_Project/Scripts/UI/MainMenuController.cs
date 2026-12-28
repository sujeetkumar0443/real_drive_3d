using RealDrive.Core;
using RealDrive.Levels;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>PLACEHOLDER main menu: title, Play, quality cycle, master volume. UI is built in code.</summary>
    public sealed class MainMenuController : MonoBehaviour
    {
        IGameSettings _settings;
        ISceneLoader _loader;
        Text _qualityLabel;
        ProgressStore _progress;
        LevelSelectView _select;
        GameObject _mainCanvas;

        void Awake()
        {
            if (GameServices.Instance == null)
            {
                // Opened directly in the editor: go through Bootstrap so services exist.
                SceneManager.LoadScene(SceneNames.Bootstrap);
                return;
            }
            _settings = GameServices.Instance.Get<IGameSettings>();
            _loader = GameServices.Instance.Get<ISceneLoader>();
            GameServices.Instance.TryGet(out ISaveService save);
            GameServices.Instance.TryGet(out ProfileService profiles);
            _progress = new ProgressStore(save, profiles != null ? profiles.CurrentProgressKey : ProgressStore.SaveKey);
            LevelSession.Selected = null;
            Build();
        }

        void Build()
        {
            var canvas = UiFactory.CreateCanvas("MenuCanvas", 0, transform);
            _mainCanvas = canvas.gameObject;
            var title = UiFactory.CreateText("Title", canvas.transform, "OPEN CITY TAXI", 96, TextAnchor.MiddleCenter, new Vector2(0, 330), new Vector2(1400, 140));
            Center(title.rectTransform);
            var note = UiFactory.CreateText("Note", canvas.transform, "PLACEHOLDER MENU", 28, TextAnchor.MiddleCenter, new Vector2(0, 250), new Vector2(800, 50));
            Center(note.rectTransform);

            Center(UiFactory.CreateButton("PlayButton", canvas.transform, "FREE ROAM", new Vector2(0, 150), new Vector2(520, 100), OnPlay).GetComponent<RectTransform>());

            Center(UiFactory.CreateButton("LevelsButton", canvas.transform, "LEVELS", new Vector2(0, 30), new Vector2(520, 100), OnLevels).GetComponent<RectTransform>());

            var q = UiFactory.CreateButton("QualityButton", canvas.transform, "", new Vector2(0, -100), new Vector2(520, 90), OnCycleQuality);
            Center(q.GetComponent<RectTransform>());
            _qualityLabel = q.GetComponentInChildren<Text>();
            _qualityLabel.fontSize = 34;
            RefreshQuality();

            Center(UiFactory.CreateButton("ProfileButton", canvas.transform, "PROFILE", new Vector2(0, -360), new Vector2(520, 80), () => ProfileFlow.OpenFromMenu(_loader)).GetComponent<RectTransform>());

            var vl = UiFactory.CreateText("VolumeLabel", canvas.transform, "Master volume", 32, TextAnchor.MiddleCenter, new Vector2(0, -200), new Vector2(520, 50));
            Center(vl.rectTransform);
            var s = UiFactory.CreateSlider("VolumeSlider", canvas.transform, new Vector2(0, -260), new Vector2(520, 50), _settings.MasterVolume, v => _settings.SetMasterVolume(v));
            Center(s.GetComponent<RectTransform>());
        }

        static void Center(RectTransform rt) => rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);

        void OnPlay() { LevelSession.Selected = null; LoadingFlow.Go(_loader, SceneNames.GameWorld); }

        void OnLevels()
        {
            if (_select != null) Destroy(_select.gameObject);
            _select = new GameObject("LevelSelect").AddComponent<LevelSelectView>();
            _select.transform.SetParent(transform, false);
            _select.Initialize(LevelCatalog.Load(), _progress, def => { LevelSession.Selected = def; LoadingFlow.Go(_loader, SceneNames.GameWorld); }, () => { Destroy(_select.gameObject); _select = null; _mainCanvas.SetActive(true); });
            _mainCanvas.SetActive(false);
        }

        void OnCycleQuality()
        {
            var next = (QualityPreset)(((int)_settings.Quality + 1) % 3);
            _settings.SetQuality(next);
            RefreshQuality();
        }

        void RefreshQuality() => _qualityLabel.text = "Quality: " + _settings.Quality;
    }
}
