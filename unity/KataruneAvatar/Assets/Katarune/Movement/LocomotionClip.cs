namespace Katarune.Avatar
{
    internal static class LocomotionClip
    {
        internal static string Canonical(string key) => key switch
        {
            null => "idle", "walk-stop-right" => "walk-stop-left", "run-stop-right" => "run-stop-left",
            "sprint-stop-right" => "sprint-stop-left", _ => key
        };
    }
}
