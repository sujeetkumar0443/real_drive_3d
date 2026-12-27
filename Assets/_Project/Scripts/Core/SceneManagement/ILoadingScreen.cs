namespace RealDrive.Core
{
    public interface ILoadingScreen
    {
        void Show(string sceneName);
        void SetProgress(float normalized);
        void Hide();
    }
}
