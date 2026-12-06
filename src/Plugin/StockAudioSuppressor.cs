using System.Reflection;
using HarmonyLib;
using RollingStock;
using Track;

namespace DynamicTrackAcoustics
{
    /// <summary>
    /// Harmony patches that silence the game's own rail joint sounds (MuteStockJoints).
    ///
    /// The stock clacks are driven per truck by <c>RollingStock.WheelClackAudio.Roll</c> (called from Wheelset.Roll
    /// after the wheel animation, and from the steam wheel animator). Skipping it stops every clack without touching
    /// the wheel animation or the rolling/flange-squeal synth.
    ///
    /// The game has no low-speed brake squeal (only air exhaust/hose sounds), so MuteStockLowSpeedBrakes has nothing
    /// to patch.
    /// </summary>
    [HarmonyPatch(typeof(WheelClackAudio), nameof(WheelClackAudio.Roll),
        new[] { typeof(float), typeof(float), typeof(float), typeof(Location) },
        new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Ref })]
    internal static class StockJointClackPatch
    {
        /// <summary>Diagnostics (DebugJoints): stock Roll calls seen.</summary>
        internal static int RollCalls;

        private static bool Prefix()
        {
            RollCalls++;
            var s = TrackAcousticsMod.Settings;
            return s == null || !s.MuteStockJoints;
        }
    }

    /// <summary>
    /// Diagnostics only: counts the stock clacks that actually reach the game's clack voice pool. With
    /// MuteStockJoints on this must stay 0; if it grows, the stock clacks have another path and are still audible.
    /// </summary>
    [HarmonyPatch]
    internal static class StockClackPlayCounter
    {
        internal static int Plays;

        private static MethodBase TargetMethod() => AccessTools.Method(typeof(global::Audio.WheelClack.ClackVoicePool), "Play");

        private static void Prefix() => Plays++;
    }
}
