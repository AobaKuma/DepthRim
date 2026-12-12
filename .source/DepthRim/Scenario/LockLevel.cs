using System;
using UnityEngine;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 一個殖民者的鎖定等級（設計稿 §3.1）。單位是 tick：暴露在軌道視線下時從 0 往上升，到上限就被鎖定。
    /// 上限每次從 0 開始暴露時擲骰，只有降回 0 之後再次暴露才重擲。
    /// </summary>
    public class LockLevel : IExposable
    {
        /// <summary>這次擲出的上限。</summary>
        public float maxTicks;

        /// <summary>目前的鎖定等級（0～<see cref="maxTicks"/>）。</summary>
        public float levelTicks;

        /// <summary>這趟出水已經暴露了多久（回到深處開始下降時歸零）。顯示用：§3.7 只顯示「已暴露 x 天」。</summary>
        public int exposedTicks;

        /// <summary>已經降回 0：下次暴露時重擲上限。</summary>
        public bool cleared;

        /// <summary>這趟出水已經發過「鎖定等級將滿」的信件。</summary>
        public bool warned;

        /// <summary>最近一次結算時的地點種類（顯示用）。</summary>
        public ExposureKind lastKind = ExposureKind.Paused;

        public bool Maxed => levelTicks >= maxTicks;

        /// <summary>離上限還差多少 tick。</summary>
        public float TicksToMax => Mathf.Max(0f, maxTicks - levelTicks);

        public static LockLevel Cleared(float maxTicks)
        {
            return new LockLevel { maxTicks = maxTicks, levelTicks = 0f, cleared = true };
        }

        /// <summary>
        /// 結算 <paramref name="ticks"/> 個 tick。需要重擲時呼叫 <paramref name="rollMax"/>（同一地點同一次結算共用一次擲骰）。
        /// </summary>
        public void Apply(ExposureKind kind, int ticks, Func<float> rollMax)
        {
            lastKind = kind;
            float rate = ExposureUtility.Rate(kind);
            if (rate > 0f)
            {
                if (cleared)
                {
                    maxTicks = rollMax();
                    levelTicks = 0f;
                    cleared = false;
                }
                levelTicks = Mathf.Min(maxTicks, levelTicks + ticks * rate);
                exposedTicks += ticks;
            }
            else if (rate < 0f)
            {
                levelTicks = Mathf.Max(0f, levelTicks + ticks * rate);
                exposedTicks = 0;
                if (TicksToMax > ScenPart_OrbitalHunters.WarnTicks)
                {
                    warned = false;
                }
                if (levelTicks <= 0f)
                {
                    cleared = true;
                }
            }
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref maxTicks, "maxTicks");
            Scribe_Values.Look(ref levelTicks, "levelTicks", -1f);
            Scribe_Values.Look(ref exposedTicks, "exposedTicks");
            Scribe_Values.Look(ref cleared, "cleared");
            Scribe_Values.Look(ref warned, "warned");
            Scribe_Values.Look(ref lastKind, "lastKind", ExposureKind.Paused);
            if (Scribe.mode == LoadSaveMode.LoadingVars && levelTicks < 0f)
            {
                // M7 以前的存檔存的是往下扣的「寬限」：剩下的寬限 = 上限 − 鎖定等級，「完全恢復」= 降回 0
                float remaining = 0f;
                bool full = false;
                Scribe_Values.Look(ref remaining, "remainingTicks");
                Scribe_Values.Look(ref full, "full");
                levelTicks = Mathf.Clamp(maxTicks - remaining, 0f, maxTicks);
                cleared = full;
            }
        }
    }
}
