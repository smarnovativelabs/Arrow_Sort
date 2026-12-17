using Firebase.Analytics;
using UnityEngine;

namespace WoolGame
{
    public sealed partial class WoolGameController
    {
        static readonly string[] AbilityAnalyticsIds = {"unlock","remove","sort","amplify"};
        static readonly int[] PlaytimeMinutes = {4,8,12,16,30,60};
        const string PlaytimeKey = "WoolRescue.Analytics.Playtime";
        double playtimeTotal, playtimeSession, playtimeGameplay, playtimeSavedAt;
        int playtimeMilestones;
        bool playtimeLoaded, analyticsSuspended;

        internal static void TrackAction(string name, params Parameter[] parameters)
        {
            if (!WoolProgress.IsPreview) FirebaseManager.instance?.TrackJourney(name, parameters);
        }

        void TrackAbility(string name, int ability, string method = "", int amount = 0)
        {
            if (automatedInput) return;
            TrackAction(name, new Parameter("ability_id", AbilityAnalyticsIds[ability]), new Parameter("level_number", level?.Number ?? 0),
                new Parameter("method", method), new Parameter("amount", amount));
        }

        internal static void TrackTutorial(string tutorial, string step, bool complete = false)
        {
            TrackAction("tutorial_step_complete", new Parameter("tutorial_id", tutorial), new Parameter("step_id", step));
            if (complete) TrackAction("tutorial_flow_complete", new Parameter("tutorial_id", tutorial));
        }

        void TickAnalyticsPlaytime()
        {
            if (analyticsSuspended || automatedInput || WoolProgress.IsPreview || !WoolProgress.IsLoaded) return;
            if (!playtimeLoaded)
            {
                playtimeLoaded = true;
                playtimeTotal = playtimeSavedAt = PlayerPrefs.GetFloat(PlaytimeKey);
                playtimeMilestones = PlayerPrefs.GetInt(PlaytimeKey + ".Milestones");
            }
            float seconds = Mathf.Min(Time.unscaledDeltaTime, 1);
            playtimeTotal += seconds;
            playtimeSession += seconds;
            if (level != null && phase != Phase.Menu && !ended && !paused && !transition && hud && !hud.ModalVisible && !hud.AdVisible)
                playtimeGameplay += seconds;
            for (int i = 0; i < PlaytimeMinutes.Length; i++)
            {
                int minutes = PlaytimeMinutes[i];
                int flag = 1 << i;
                if ((playtimeMilestones & flag) != 0 || playtimeTotal < minutes * 60) continue;
                playtimeMilestones |= flag;
                TrackAction("playtime_" + minutes + "_min", new Parameter("minutes", minutes));
                SaveAnalyticsPlaytime(false);
            }
            if (playtimeTotal - playtimeSavedAt >= 10) SaveAnalyticsPlaytime(false);
        }

        void SaveAnalyticsPlaytime(bool endSession)
        {
            if (!playtimeLoaded || WoolProgress.IsPreview) return;
            PlayerPrefs.SetFloat(PlaytimeKey, (float)playtimeTotal);
            PlayerPrefs.SetInt(PlaytimeKey + ".Milestones", playtimeMilestones);
            PlayerPrefs.Save();
            playtimeSavedAt = playtimeTotal;
            if (!endSession || playtimeSession < 1) return;
            TrackAction("playtime_session_summary", new Parameter("session_seconds", (long)playtimeSession),
                new Parameter("gameplay_seconds", (long)playtimeGameplay), new Parameter("total_active_seconds", (long)playtimeTotal));
            playtimeSession = playtimeGameplay = 0;
        }

        int analyticsLevelPercent;
        const string LevelProgressKey="WoolRescue.Analytics.LevelProgress";
        string AnalyticsAttemptId => level.Number+":"+WoolProgress.Attempts(level.Number);
        void TrackLevelProgress(bool won = false)
        {
            if (automatedInput || !attemptStarted || level == null || total <= 0) return;
            int percent = won ? 100 : Mathf.Min(99, (total - RemainingYarn) * 100 / total);
            for (int milestone = analyticsLevelPercent + 50; milestone <= percent; milestone += 50)
            {
                analyticsLevelPercent = milestone;
                PlayerPrefs.SetString(LevelProgressKey,AnalyticsAttemptId);PlayerPrefs.SetInt(LevelProgressKey+".Percent",milestone);PlayerPrefs.Save();
                TrackAction("level_progress", new Parameter("level_number", level.Number),
                    new Parameter("attempt_number", WoolProgress.Attempts(level.Number)), new Parameter("progress_percent", milestone));
            }
        }

        void ShowTrackedReward(AdsMediation.AdsMediationManager.RewardedVieoResponse success,
            AdsMediation.AdsMediationManager.RewardedVieoResponse failure,
            AdsMediation.AdsMediationManager.RewardedVieoResponse unavailable, string placement)
        {
            TrackAction("rewarded_ad_start", new Parameter("placement", placement));
            WoolServices.EnsureAds().ShowRewardedVideo(success,
                message => { TrackAction("rewarded_ad_fail", new Parameter("placement", placement), new Parameter("reason", "incomplete")); failure(message); },
                message => { TrackAction("rewarded_ad_fail", new Parameter("placement", placement), new Parameter("reason", "unavailable")); unavailable(message); });
        }

        void TrackLevel(string eventName, string method = "")
        {
            if (automatedInput || level == null || !FirebaseManager.instance) return;
            FirebaseManager.instance.TrackJourney(eventName,
                new Parameter("level_number", level.Number),
                new Parameter("attempt_number", WoolProgress.Attempts(level.Number)),
                new Parameter("elapsed_seconds", Mathf.FloorToInt(elapsed)),
                new Parameter(eventName == "level_continue_select" ? "method" : "resume_method", method),
                new Parameter("is_tutorial", level.Number==1 && WoolProgress.OnboardingStep==WoolOnboardingStep.Gameplay ? 1 : 0));
        }
    }
}
