using RealDrive.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealDrive.UI
{
    /// <summary>Scene component of the Splash scene: builds the splash view, plays it for about 2.5 s (tap to skip after 1 s) and goes to <see cref="SplashFlow.Resolve"/>.</summary>
    public sealed class SplashScreen : MonoBehaviour
    {
        [SerializeField] UITheme theme;
        SplashView _view;
        float _t;
        bool _leaving;

        void Awake()
        {
            if (GameServices.Instance == null) { SceneManager.LoadScene(SceneNames.Bootstrap); return; }   // opened directly: boot first
            if (theme == null) theme = UITheme.Load();
            var canvas = UiFactory.CreateCanvas("SplashCanvas", 0, transform);
            _view = SplashView.Build(theme, canvas.transform);
        }

        void Update()
        {
            if (_view == null || _leaving) return;
            _t += Time.unscaledDeltaTime;
            _view.Evaluate(_t);
            var p = UnityEngine.InputSystem.Pointer.current;
            bool tapped = p != null && p.press.wasPressedThisFrame;
            if (SplashFlow.IsDone(_t) || (tapped && SplashFlow.CanSkip(_t))) Leave();
        }

        void Leave()
        {
            _leaving = true;
            GameServices.Instance.Get<ISceneLoader>().Load(SplashFlow.Resolve());
        }
    }
}
