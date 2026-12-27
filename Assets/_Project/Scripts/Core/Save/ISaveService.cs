namespace RealDrive.Core
{
    public interface ISaveService
    {
        /// <summary>Writes data as JSON. Returns false (and logs) on failure; never throws.</summary>
        bool Save<T>(string key, T data) where T : class;
        /// <summary>Reads data. Returns false if missing or unreadable; never throws.</summary>
        bool TryLoad<T>(string key, out T data) where T : class;
        bool Exists(string key);
        bool Delete(string key);
    }
}
