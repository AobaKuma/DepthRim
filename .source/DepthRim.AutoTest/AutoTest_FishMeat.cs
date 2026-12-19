using DepthRim;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>通用魚肉（Fish_Meat.xml）：屠宰產出、生吃的心情、海洋寄生蟲。</summary>
    public static partial class AutoTest
    {
        private static void FishMeat()
        {
            Section("Fish meat");
            int errorsBefore = errors.Count;
            ThingDef meat = DefDatabase<ThingDef>.GetNamedSilentFail("DepthRim_MeatFish");
            HediffDef parasites = DefDatabase<HediffDef>.GetNamedSilentFail("DepthRim_MarineParasites");
            ThoughtDef thought = DefDatabase<ThoughtDef>.GetNamedSilentFail("DepthRim_AteRawFishMeat");
            Check(meat != null && parasites != null && thought != null, "fish meat defs loaded");
            if (meat == null || parasites == null || thought == null)
            {
                return;
            }
            Check(ContentFinder<Texture2D>.GetAllInFolder("Things/Item/Resource/DR_MeatFish").Count() == 3 && meat.graphic is Graphic_StackCount, "fish meat uses the meatFish textures");
            Check(meat.IsMeat, "fish meat counts as meat");
            List<ThingDef> races = DefDatabase<ThingDef>.AllDefs.Where(d => d.race != null && (d.GetCompProperties<CompProperties_FishCatch>() != null
                || d.defName == "DepthRim_GiantOctopus" || d.defName == "DepthRim_HumboldtSquid")).ToList();
            Check(races.Count >= 6 && races.All(r => r.race.meatDef == meat), "every fish race, octopus and squid yields fish meat", races.Select(r => r.defName + "=" + r.race.meatDef?.defName).ToCommaList());
            foreach (string old in new[] { "Meat_DepthRim_Fish_Medium", "Meat_DepthRim_GiantOctopus", "Meat_DepthRim_HumboldtSquid" })
            {
                string renamed = BackCompatibility.BackCompatibleDefName(typeof(ThingDef), old);
                Check(DefDatabase<ThingDef>.GetNamedSilentFail(old) == null && renamed == meat.defName, old + " is gone and old saves map it to fish meat", renamed);
            }

            // 漁獲不變：仍是原本的物品，沒有屠宰成魚肉的配方
            Check(DefDatabase<FishVariantDef>.AllDefs.All(v => v.catchDef != null && v.catchDef != meat), "fish catches are unchanged");
            Check(!DefDatabase<RecipeDef>.AllDefs.Any(r => r.ProducedThingDef == meat), "no recipe turns a catch into fish meat");

            // 屠宰魚屍：留下屍體的魚給魚肉
            Pawn butcher = StartMap_.mapPawns.FreeColonistsSpawned.First();
            foreach (ThingDef race in races)
            {
                Pawn fish = PawnGenerator.GeneratePawn(PawnKindDef.Named(race.defName));
                fish.Kill(null);
                List<Thing> products = fish.Corpse != null ? fish.Corpse.ButcherProducts(butcher, 1f).ToList() : new List<Thing>();
                Check(products.Any(t => t.def == meat) && products.All(t => !t.def.defName.StartsWith("Meat_")), "butchering a " + race.defName + " corpse yields fish meat",
                    products.Select(t => t.def.defName + "x" + t.stackCount).ToCommaList());
            }

            // 生吃：心情
            Pawn eater = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true,
                allowAddictions: false, forceBaselinerChance: 1f, prohibitedTraits: new[] { TraitDefOf.Ascetic }));
            Eat(eater, meat);
            Thought_Memory memory = eater.needs.mood.thoughts.memories.GetFirstMemoryOfDef(thought);
            Check(memory != null && memory.MoodOffset() > 0f, "eating it raw improves mood", memory?.MoodOffset().ToString("F1"));
            Check(eater.needs.mood.thoughts.memories.GetFirstMemoryOfDef(ThoughtDefOf.AteRawFood) == null, "no raw food penalty");

            // 感染率：用真正的進食流程
            const int Meals = 4000;
            int infected = 0;
            for (int i = 0; i < Meals; i++)
            {
                RemoveAll(eater);
                Eat(eater, meat);
                if (eater.health.hediffSet.HasHediff(parasites))
                {
                    infected++;
                }
            }
            float rate = infected / (float)Meals;
            Check(rate > 0.018f && rate < 0.042f, "about 3% of raw meals cause marine parasites", rate.ToStringPercent("F1"));

            IngestionOutcomeDoer_Parasites doer = meat.ingestible.outcomeDoers.OfType<IngestionOutcomeDoer_Parasites>().Single();
            float chance = doer.chance;
            doer.chance = 1.1f;
            Pawn dog = PawnGenerator.GeneratePawn(PawnKindDef.Named("Husky"));
            Pawn immune = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true));
            try
            {
                RemoveAll(eater);
                Eat(eater, meat);
                Eat(eater, meat);
                Check(eater.health.hediffSet.hediffs.Count(h => h.def == parasites) == 1, "parasites do not stack");
                Eat(dog, meat);
                Check(!dog.health.hediffSet.HasHediff(parasites), "animals are not affected");
                immune.genes.AddGene(DefDatabase<GeneDef>.GetNamed("PerfectImmunity"), xenogene: true);
                Eat(immune, meat);
                Check(!immune.health.hediffSet.HasHediff(parasites), "perfect immunity prevents parasites");

                Hediff hediff = eater.health.hediffSet.GetFirstHediffOfDef(parasites);
                for (int i = 0; i < 4 && hediff != null; i++)
                {
                    hediff.Tended(1f, 1f);
                }
                Check(hediff != null && hediff.ShouldRemove, "enough tending clears the parasites");

                RemoveAll(eater);
                eater.needs.mood.thoughts.memories.RemoveMemoriesOfDef(thought);
                Thing meal = ThingMaker.MakeThing(ThingDefOf.MealSimple);
                meal.TryGetComp<CompIngredients>().RegisterIngredient(meat);
                eater.needs.food.CurLevel = 0f;
                meal.Ingested(eater, 1f);
                Check(!eater.health.hediffSet.HasHediff(parasites) && eater.needs.mood.thoughts.memories.GetFirstMemoryOfDef(thought) == null, "a cooked meal has neither effect");
            }
            finally
            {
                doer.chance = chance;
            }
            Check("DepthRim.ParasitesFromFood".CanTranslate(), "infection message is translated",
                "DepthRim.ParasitesFromFood".Translate(eater.Named("PAWN"), parasites.label, meat.label));
            foreach (Pawn p in new[] { eater, dog, immune })
            {
                p.Destroy();
            }
            Check(errors.Count == errorsBefore, "no errors while testing fish meat", errors.Skip(errorsBefore).ToCommaList());
        }

        private static void RemoveAll(Pawn pawn)
        {
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs.ToList())
            {
                pawn.health.RemoveHediff(hediff);
            }
        }

        private static void Eat(Pawn pawn, ThingDef food)
        {
            pawn.needs.food.CurLevel = 0f;
            Thing thing = ThingMaker.MakeThing(food);
            thing.stackCount = 20;
            thing.Ingested(pawn, 0.5f);
        }
    }
}
