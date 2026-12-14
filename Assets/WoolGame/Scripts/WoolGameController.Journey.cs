using Firebase.Analytics;
using UnityEngine;

namespace WoolGame
{
    public sealed partial class WoolGameController
    {
        void TrackLevel(string eventName)
        {
            if (automatedInput || level == null || !FirebaseManager.instance) return;
            FirebaseManager.instance.TrackJourney(eventName,
                new Parameter("level_number", level.Number),
                new Parameter("attempt_number", WoolProgress.Attempts(level.Number)),
                new Parameter("elapsed_seconds", Mathf.FloorToInt(elapsed)));
        }
    }
}
