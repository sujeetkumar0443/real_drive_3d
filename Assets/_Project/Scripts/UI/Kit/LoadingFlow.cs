using RealDrive.Core;

namespace RealDrive.UI
{
    /// <summary>Which scene the Loading screen loads. Everything that starts a big scene (menu to world, splash to menu) goes through <see cref="Go"/>.</summary>
    public static class LoadingFlow
    {
        public static string Target = SceneNames.MainMenu;

        /// <summary>Remember the real target and show the Loading scene. Returns false if the scene loader refused.</summary>
        public static bool Go(ISceneLoader loader, string scene)
        {
            Target = scene;
            return loader != null && loader.Load(SceneNames.Loading);
        }
    }
}
