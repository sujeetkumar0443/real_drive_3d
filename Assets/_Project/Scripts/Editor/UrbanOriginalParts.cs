namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_79's entry point; the work is now in OriginalCarParts (PROMPT_80, all cars).</summary>
    public static class UrbanOriginalParts
    {
        public const string CarId = "urban";
        public static void Run() { OriginalCarParts.Run(CarId); UnityEditor.AssetDatabase.SaveAssets(); }
    }
}
