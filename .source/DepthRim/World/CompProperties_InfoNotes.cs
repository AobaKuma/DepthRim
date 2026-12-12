using System.Collections.Generic;
using RimWorld;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 把規則細節放到資訊卡的統計列：描述保持簡短，細節滑過去才看到（像原版的統計說明）。
    /// 每個 key 讀 Keyed 的 key.Label、key.Value、key.Desc。
    /// </summary>
    public class CompProperties_InfoNotes : CompProperties
    {
        public List<string> notes = new List<string>();

        public CompProperties_InfoNotes()
        {
            compClass = typeof(CompInfoNotes);
        }

        public override IEnumerable<StatDrawEntry> SpecialDisplayStats(StatRequest req)
        {
            foreach (StatDrawEntry e in base.SpecialDisplayStats(req))
            {
                yield return e;
            }
            for (int i = 0; i < notes.Count; i++)
            {
                string key = notes[i];
                yield return new StatDrawEntry(StatCategoryDefOf.Building, (key + ".Label").Translate(), (key + ".Value").Translate(), (key + ".Desc").Translate(), 4900 - i);
            }
        }
    }

    /// <summary>空的元件：<see cref="CompProperties_InfoNotes"/> 只顯示統計列，但 compClass 不能是抽象的 ThingComp。</summary>
    public class CompInfoNotes : ThingComp
    {
    }
}
