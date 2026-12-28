using System.Globalization;

namespace LastTide.Core
{
    /// <summary>What sits beside the save in iCloud: when it was saved, how far along it is and which device wrote it.</summary>
    public sealed class CloudMeta
    {
        public double SavedAt;
        public int Level;
        public string Device;
        /// <summary>Counts every upload from any device (one more than the last one the writer had seen). Unlike
        /// <see cref="SavedAt"/> it doesn't depend on a phone's clock, so a device whose clock runs slow can't make its
        /// newer save look older. 0 = written by a version before it existed.</summary>
        public long Seq;

        public override string ToString()
        {
            return SavedAt.ToString("R", CultureInfo.InvariantCulture) + "|" + Level + "|" + Device + "|" + Seq;
        }

        public static CloudMeta Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            var p = s.Split('|');
            if (p.Length < 3) return null;
            double at; int lv;
            if (!double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out at)) return null;
            int.TryParse(p[1], out lv);
            long seq = 0;
            if (p.Length > 3) long.TryParse(p[3], out seq);
            return new CloudMeta { SavedAt = at, Level = lv, Device = p[2], Seq = seq };
        }
    }

    public enum CloudStep
    {
        Upload,   // ours is the one to keep: write it to iCloud
        Adopt,    // nothing here yet: continue from the iCloud save at once (a new phone)
        Offer,    // another device saved since we last looked: ask before replacing either
        Wait,     // nothing seen in the cloud yet, but it hasn't finished syncing: write nothing until it has
    }

    /// <summary>
    /// When the iCloud copy of the save wins. A device never overwrites a save another device wrote after the last
    /// one this device took, kept or wrote itself ("seen"), so a new game started before iCloud has caught up can't
    /// wipe a long-running island: the player is asked instead.
    /// <para>On Android the cloud copy (Google Play Games) is read over the network after launch, so a reinstalled or
    /// new phone has already started a new island when it turns up: that island is <paramref name="fresh"/> (begun
    /// before the cloud copy was ever seen) and never overwrites one, whichever device wrote it.</para>
    /// </summary>
    public static class CloudRules
    {
        /// <param name="known">exactly the cloud copies this device has taken, kept over or written (their meta as text), once
        /// it keeps track of them: two devices playing offline both count on from the same number, so a bigger counter
        /// alone doesn't mean having seen the other's save.</param>
        public static CloudStep Decide(bool haveLocal, CloudMeta cloud, string me, double seen, bool fresh = false, long seenSeq = 0, params string[] known)
        {
            if (cloud == null) return CloudStep.Upload;
            if (!haveLocal) return CloudStep.Adopt;
            if (fresh) return CloudStep.Offer;
            if (known != null && System.Array.Exists(known, k => !string.IsNullOrEmpty(k)))
            {
                if (System.Array.IndexOf(known, cloud.ToString()) >= 0) return CloudStep.Upload;
                // This phone's own, but further along than anything it remembers writing: from before a reinstall.
                return cloud.Device == me && cloud.Seq <= seenSeq + 1 ? CloudStep.Upload : CloudStep.Offer;
            }
            if (cloud.Device == me) return CloudStep.Upload;
            // Upload counters, when both sides have them, don't care whose clock is right.
            if (cloud.Seq > 0 && seenSeq > 0) return cloud.Seq > seenSeq ? CloudStep.Offer : CloudStep.Upload;
            return cloud.SavedAt > seen + 1 ? CloudStep.Offer : CloudStep.Upload;
        }

        /// <summary>The counter an upload carries: one past the newest this device has seen or the cloud holds.</summary>
        public static long NextSeq(CloudMeta cloud, long seenSeq)
        {
            long top = cloud != null && cloud.Seq > seenSeq ? cloud.Seq : seenSeq;
            return top + 1;
        }
    }
}
