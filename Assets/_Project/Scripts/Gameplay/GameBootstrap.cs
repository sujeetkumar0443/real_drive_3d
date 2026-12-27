using RealDrive.Core;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>Lives only in the Bootstrap scene: creates the services once, then loads the main menu.</summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class GameBootstrap : MonoBehaviour
    {
        [SerializeField] string firstScene = SceneNames.MainMenu;
        bool _owner;

        void Awake()
        {
            if (GameServices.Instance != null) { Destroy(gameObject); return; } // already bootstrapped
            GameServicesFactory.Create();
            _owner = true;
        }

        void Start()
        {
            if (!_owner) return;
            GameServices.Instance.Get<ISceneLoader>().Load(firstScene);
        }
    }
}
