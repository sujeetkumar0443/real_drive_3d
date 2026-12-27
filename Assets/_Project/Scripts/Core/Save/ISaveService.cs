namespace RealDrive.Core
{
    public interface ISaveService
    {
        /// <summary>Saves data as JSON. Returns false (and logs) on failure; never throws. In the game the file is written a moment later by a worker: true then means "accepted", and a disk error is only logged.</summary>
        bool Save<T>(string key, T data) where T : class;
        /// <summary>Reads data. Returns false if missing or unreadable; never throws.</summary>
        bool TryLoad<T>(string key, out T data) where T : class;
        bool Exists(string key);
        bool Delete(string key);
    }
}
