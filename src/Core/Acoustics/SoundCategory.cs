namespace DynamicTrackAcoustics.Core
{
    public enum SoundCategory
    {
        JointLow,
        JointMid,
        JointHigh,
        SwitchLow,
        SwitchHigh,
        RattleEmpty,
        RattleLoaded,
        BrakeBand15To10,
        BrakeBand10To6,
        BrakeBand6To3,
        BrakeBand3ToStop,
        SettleClunk,
        Squeal
    }

    public static class SoundCategories
    {
        public static readonly SoundCategory[] All =
        {
            SoundCategory.JointLow, SoundCategory.JointMid, SoundCategory.JointHigh, SoundCategory.SwitchLow, SoundCategory.SwitchHigh,
            SoundCategory.RattleEmpty, SoundCategory.RattleLoaded, SoundCategory.BrakeBand15To10,
            SoundCategory.BrakeBand10To6, SoundCategory.BrakeBand6To3, SoundCategory.BrakeBand3ToStop,
            SoundCategory.SettleClunk, SoundCategory.Squeal
        };

        /// <summary>Folder under Sounds/ holding the variants of a category (forward slashes).</summary>
        public static string Folder(SoundCategory c)
        {
            switch (c)
            {
                case SoundCategory.JointLow: return "Joint_Low";
                case SoundCategory.JointMid: return "Joint_Mid";
                case SoundCategory.JointHigh: return "Joint_High";
                case SoundCategory.SwitchLow: return "Switch_Low";
                case SoundCategory.SwitchHigh: return "Switch_High";
                case SoundCategory.RattleEmpty: return "Rattle/Empty";
                case SoundCategory.RattleLoaded: return "Rattle/Loaded";
                case SoundCategory.BrakeBand15To10: return "Brakes/Loop_15-10";
                case SoundCategory.BrakeBand10To6: return "Brakes/Loop_10-6";
                case SoundCategory.BrakeBand6To3: return "Brakes/Loop_6-3";
                case SoundCategory.BrakeBand3ToStop: return "Brakes/Loop_3-Stop";
                case SoundCategory.SettleClunk: return "Brakes/Settle_Clunk";
                case SoundCategory.Squeal: return "Squeal";
                default: return c.ToString();
            }
        }

        public static bool IsLoop(SoundCategory c) => c >= SoundCategory.BrakeBand15To10 && c <= SoundCategory.BrakeBand3ToStop;

        /// <summary>Loop category that plays a brake layer.</summary>
        public static SoundCategory ForLayer(BrakeLayer l) => SoundCategory.BrakeBand15To10 + (int)l;
    }
}
