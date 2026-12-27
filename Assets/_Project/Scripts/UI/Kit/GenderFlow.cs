namespace RealDrive.UI
{
    /// <summary>State shared by the profile and gender screens.</summary>
    public static class GenderFlow
    {
        /// <summary>True when Gender was opened right after creating a driver (BACK then returns to the profile screen); false when opened by PLAY / start (no BACK).</summary>
        public static bool OpenedFromCreate;
    }
}
