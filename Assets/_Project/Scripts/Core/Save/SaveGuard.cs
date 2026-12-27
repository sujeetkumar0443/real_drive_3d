using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>
    /// Sits on the GameServices root. When the app goes to the background or closes, it waits until every save is on the disk; saves made after that (other scripts save in the same moment) are written directly.
    /// Runs before the other scripts, so none of their last saves stays with the worker.
    /// </summary>
    [DefaultExecutionOrder(-600)]
    public sealed class SaveGuard : MonoBehaviour
    {
        SaveService _save;
        public void Bind(SaveService save) => _save = save;
        void OnApplicationPause(bool paused) => _save?.SetDirect(paused);
        void OnApplicationQuit() => _save?.SetDirect(true);
    }
}
