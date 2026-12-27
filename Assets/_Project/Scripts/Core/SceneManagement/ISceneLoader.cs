using System;

namespace RealDrive.Core
{
    public interface ISceneLoader
    {
        bool IsLoading { get; }
        string CurrentSceneName { get; }
        /// <summary>Raised after a requested scene finished loading and the loading screen is hidden.</summary>
        event Action<string> SceneLoaded;
        /// <summary>Starts an async load. Returns false if busy or the scene is not in Build Settings.</summary>
        bool Load(string sceneName);
    }
}
