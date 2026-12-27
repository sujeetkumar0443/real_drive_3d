using RealDrive.Levels;

namespace RealDrive.Passengers
{
    public enum PassengerState { Waiting, Boarding, Riding, Exiting, Done }

    /// <summary>
    /// The life of one passenger as a pure state machine: Waiting -> Boarding -> Riding -> Exiting -> Done. It follows the <see cref="TaxiJob"/> phase (the job decides about stops,
    /// time and mood); a failed job removes the passenger from any state. Exiting ends when the walk-away animation reports done or after <see cref="ExitTimeout"/> seconds, so the
    /// result flow can never be blocked by an animation.
    /// </summary>
    public sealed class PassengerFlow
    {
        public const float ExitTimeout = 6f;

        public PassengerState State { get; private set; } = PassengerState.Waiting;
        public float ExitTime { get; private set; }
        public bool TimedOut { get; private set; }
        public bool Finished => State == PassengerState.Done;

        public void Reset() { State = PassengerState.Waiting; ExitTime = 0f; TimedOut = false; }

        /// <param name="phase">Phase of the job for THIS passenger's trip.</param>
        /// <param name="tripCompleted">True on the frame the job completed this passenger's trip (drop-off stop reached).</param>
        /// <param name="exitAnimationDone">The walk-away animation has finished (faded out).</param>
        public void Step(float dt, JobPhase phase, bool tripCompleted, bool exitAnimationDone)
        {
            if (State == PassengerState.Done) return;
            if (phase == JobPhase.Failed) { State = PassengerState.Done; return; }
            switch (State)
            {
                case PassengerState.Waiting:
                    if (phase == JobPhase.Boarding) State = PassengerState.Boarding;
                    else if (phase == JobPhase.Riding) State = PassengerState.Riding;
                    break;
                case PassengerState.Boarding:
                    if (phase == JobPhase.Riding) State = PassengerState.Riding;
                    else if (phase == JobPhase.ToPickup) State = PassengerState.Waiting;
                    break;
                case PassengerState.Riding:
                    if (tripCompleted) { State = PassengerState.Exiting; ExitTime = 0f; }
                    break;
                case PassengerState.Exiting:
                    ExitTime += dt;
                    if (exitAnimationDone) State = PassengerState.Done;
                    else if (ExitTime >= ExitTimeout) { TimedOut = true; State = PassengerState.Done; }
                    break;
            }
        }
    }
}
