namespace Katarune.Avatar
{
    internal interface IGaitSpeeds
    {
        string ProfileName { get; }
        float Walk { get; }
        float Run { get; }
        float Sprint { get; }
        float BurstDuration { get; }
        float Distance(float seconds);
    }

    internal interface IJumpTiming
    {
        float WalkAfter { get; }
        float RunAfter { get; }
        float JumpBufferSeconds { get; }
        float LaunchSeconds(string gait);
    }

    // The motor selects a branch using the preceding animation sample. The
    // animation clock advances before physics integrates this same substep.
    internal interface IGroundTransitionClock
    {
        bool Active { get; }
        void ClearWait();
        bool TryExit(string targetClip, float dt, bool fallbackRight, out bool mirror, out float entryOffset);
    }
}
