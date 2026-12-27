namespace RealDrive.Core
{
    public interface IInputService
    {
        /// <summary>Latest driving input (keyboard, gamepad, or touch override).</summary>
        DriveInput Drive { get; }
        /// <summary>True on the frame the pause/back button (Esc, gamepad Start) was pressed.</summary>
        bool PausePressed { get; }
        /// <summary>One-shot commands pressed this frame (gear shifts, lights, reset...).</summary>
        DriveCommands Commands { get; }
        /// <summary>Touch UI supplies drive input here; it is merged with keyboard/gamepad (strongest value per axis wins).</summary>
        void SetTouchOverride(DriveInput input);
        void ClearTouchOverride();
        /// <summary>UI buttons push one-shot commands here; they appear in <see cref="Commands"/> on the next Poll.</summary>
        void InjectCommands(DriveCommands commands);
        /// <summary>UI pause button; appears as <see cref="PausePressed"/> on the next Poll.</summary>
        void InjectPause();
    }
}
