using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace DepthRim
{
    public class WorldObjectCompProperties_OceanMapTag : WorldObjectCompProperties
    {
        public IncidentTargetTagDef tag;

        public WorldObjectCompProperties_OceanMapTag()
        {
            compClass = typeof(WorldObjectComp_OceanMapTag);
        }
    }

    /// <summary>
    /// 海洋層上的原版據點（劇本的潛艇開局地圖）也帶 DepthRim 的海洋地圖標籤，跳幫襲擊等海洋事件才挑得到它。
    /// 其他圖層的據點不受影響。
    /// </summary>
    public class WorldObjectComp_OceanMapTag : WorldObjectComp
    {
        private WorldObjectCompProperties_OceanMapTag Props => (WorldObjectCompProperties_OceanMapTag)props;

        public override IEnumerable<IncidentTargetTagDef> IncidentTargetTags()
        {
            if (Props.tag != null && parent.Tile.Valid && OceanRouting.IsOcean(parent.Tile))
            {
                yield return Props.tag;
            }
        }
    }
}
