using System.IO;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>Real Drive > Reset All Saved Data: wipes everything the game saves so the next Play is a brand new install.
    /// SaveService keeps every key (country, profiles, gender, progress, daily reward, level progress, settings) as a JSON file
    /// (+ .bak/.tmp) in persistentDataPath/Saves, so deleting that folder removes them all; PlayerPrefs are cleared too.</summary>
    public static class ResetSavedData
    {
        [MenuItem("Real Drive/Reset All Saved Data")]
        public static void Run()
        {
            if (!EditorUtility.DisplayDialog("Reset All Saved Data",
                    "This permanently deletes ALL saved game data (country, profiles, gender, progress, daily reward, level progress, settings) and PlayerPrefs.\n\nThe next Play starts as a brand new install.",
                    "Delete Everything", "Cancel")) return;
            Wipe();
            EditorUtility.DisplayDialog("Reset All Saved Data", "All saved data was deleted.", "OK");
        }

        /// <summary>Deletes the Saves folder and PlayerPrefs. Returns the number of save files removed.</summary>
        public static int Wipe()
        {
            int count = 0;
            string root = Path.Combine(Application.persistentDataPath, "Saves");
            try
            {
                if (Directory.Exists(root))
                {
                    count = Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length;
                    Directory.Delete(root, true);
                }
            }
            catch (IOException e) { Debug.LogError("[Reset] Could not delete " + root + ": " + e.Message); }
            PlayerPrefs.DeleteAll(); PlayerPrefs.Save();
            Debug.Log("[Reset] Deleted " + count + " save file(s) and cleared PlayerPrefs.");
            return count;
        }
    }
}
