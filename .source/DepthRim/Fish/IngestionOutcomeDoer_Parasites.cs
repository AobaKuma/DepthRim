using RimWorld;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 生食造成的寄生蟲感染。和原版 <see cref="IngestionOutcomeDoer_GiveHediff"/> 的差別：只影響人類（同食物中毒），
    /// 尊重疾病免疫（基因、hediff），已感染時不重複疊加，感染時通知玩家。
    /// </summary>
    public class IngestionOutcomeDoer_Parasites : IngestionOutcomeDoer
    {
        public HediffDef hediffDef;

        protected override void DoIngestionOutcomeSpecial(Pawn pawn, Thing ingested, int ingestedCount)
        {
            // DiseaseContractChanceFactor 對免疫與已感染的人回傳 0
            if (pawn.Dead || !pawn.RaceProps.Humanlike || !Rand.Chance(pawn.health.immunity.DiseaseContractChanceFactor(hediffDef)))
            {
                return;
            }
            pawn.health.AddHediff(hediffDef);
            if (PawnUtility.ShouldSendNotificationAbout(pawn))
            {
                Messages.Message("DepthRim.ParasitesFromFood".Translate(pawn.Named("PAWN"), hediffDef.label, ingested.def.label).CapitalizeFirst(),
                    pawn, MessageTypeDefOf.NegativeEvent);
            }
        }
    }
}
