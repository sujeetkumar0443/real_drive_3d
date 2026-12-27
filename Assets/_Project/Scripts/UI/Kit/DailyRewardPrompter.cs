namespace RealDrive.UI
{
    /// <summary>
    /// PROMPT_54: decides when the Daily Reward opens by itself. It lives in the Main Menu, so it can never fire in a drive, on a result screen or while loading. Once per claimable period and per visit of the menu:
    /// closed without claiming it stays closed until the menu appears again (or the next reward comes while the player is still there).
    /// </summary>
    public sealed class DailyRewardPrompter
    {
        public const float Delay = 0.4f;   // the menu is seen first, so the screen does not flash

        float _shownFor; int _openedPeriod = -1; bool _showing;

        public void MenuAppeared() { _showing = true; _shownFor = 0f; _openedPeriod = -1; }
        public void MenuLeft() { _showing = false; }
        /// <summary>The player opened it with the card: that counts for this period too.</summary>
        public void OpenedByHand(int period) { _openedPeriod = period; }

        /// <summary>True exactly when the pop-up has to open now. `busy` = another pop-up is open or a scene is loading.</summary>
        public bool Step(float dt, bool claimable, int period, bool busy)
        {
            if (!_showing) return false;
            _shownFor += dt;
            if (_shownFor < Delay || !claimable || busy || _openedPeriod == period) return false;
            _openedPeriod = period; return true;
        }
    }
}