using System.Collections.Generic;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private bool HasExclusions { get { return choice != null && choice.Excluded != null && choice.Excluded.Count != 0; } }

        private bool IsExcluded(Edition version)
        {
            return recording != null && recording.IsExcluded != null && recording.IsExcluded(version);
        }

        private void UpdateExclusions()
        {
            recording.IsExcluded = choice == null ? null : choice.ExclusionFilter();
        }

        private void ExcludeVersion(Edition version)
        {
            string key = TrackChoice.VersionKey(version);
            if (recording == null || key == null || IsExcluded(version)) return;
            EnsureOwnChoice();
            if (choice.Excluded == null) choice.Excluded = new List<RejectedVersion>();
            // Keep an excluded pin dormant so Undo can restore it even offline.
            choice.Excluded.Add(new RejectedVersion { Key = key, TtmlDigest = version.TtmlDigest });
            ReloadVersions();
        }

        private void UndoExclusion()
        {
            if (recording == null || !HasExclusions) return;
            EnsureOwnChoice();
            choice.Excluded.RemoveAt(choice.Excluded.Count - 1);
            ReloadVersions();
        }

        private void ReloadVersions()
        {
            coordinator.Cancel();
            coordinator.Forget(recording);
            UpdateExclusions();
            Save();
            lastResult = null;
            retrySeconds = 0;
            fallbackAfter = clock.ElapsedMilliseconds;
            if (HasPinnedLyrics) ClearLive();
            Use(null);
            LoadTrack(true);
        }
    }
}
