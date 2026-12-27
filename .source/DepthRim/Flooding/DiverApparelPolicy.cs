using RimWorld;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 預設的「潛水員」服裝方案：<c>defaultOutfitTags</c> 含 <see cref="OutfitTag"/> 的衣物，加上所有功能配件（同原版的工人、士兵方案）。
    /// 不用 Harmony 補進 <see cref="OutfitDatabase"/> 的起始清單，因為讀檔時清單會被存檔內容蓋掉；
    /// 在這裡每局只加一次，新遊戲和加入模組前的舊存檔都有，玩家刪掉或改名後也不會再冒出來。
    /// </summary>
    public class GameComponent_DiverApparelPolicy : GameComponent
    {
        public const string OutfitTag = "DepthRim_Diver";

        private bool added;

        public GameComponent_DiverApparelPolicy(Game game)
        {
        }

        public override void FinalizeInit()
        {
            if (added)
            {
                return;
            }
            added = true;
            ApparelPolicy policy = Current.Game.outfitDatabase.MakeNewOutfit();
            policy.label = "DepthRim.Outfit.Diver".Translate();
            policy.filter.SetDisallowAll();
            policy.filter.SetAllow(SpecialThingFilterDefOf.AllowDeadmansApparel, allow: false);
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs)
            {
                if (def.apparel != null
                    && (def.apparel.defaultOutfitTags.NotNullAndContains(OutfitTag) || def.thingCategories.NotNullAndContains(ThingCategoryDefOf.ApparelUtility)))
                {
                    policy.filter.SetAllow(def, allow: true);
                }
            }
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref added, "diverPolicyAdded", false);
        }
    }
}
