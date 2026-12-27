using DepthRim;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>輕型潛水裝備：供氧要配齊背架與面鏡、水壓抗性 +1、面鏡依是否在水中切換。附兩張截圖（Screenshots\DepthRim_DiveGear_*.png）。</summary>
    public static partial class AutoTest
    {
        private static readonly List<Pawn> divers = new List<Pawn>();

        private static Apparel Dress(Pawn pawn, string defName)
        {
            Apparel apparel = (Apparel)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(defName));
            pawn.apparel.Wear(apparel, dropReplacedApparel: false);
            return apparel;
        }

        private static CompDiveMask MaskOf(Pawn pawn)
        {
            return pawn.apparel.WornApparel.Select(a => a.GetComp<CompDiveMask>()).FirstOrDefault(c => c != null);
        }

        /// <summary>目前會畫的面鏡節點（除錯名稱）。</summary>
        private static List<string> DrawnMaskNodes(Pawn pawn)
        {
            PawnDrawParms parms = new PawnDrawParms
            {
                pawn = pawn,
                facing = Rot4.South,
                posture = PawnPosture.Standing,
                flags = PawnRenderFlags.Clothes | PawnRenderFlags.Headgear,
            };
            ThingDef def = DefDatabase<ThingDef>.GetNamed("DepthRim_DiveFullMask");
            Apparel mask = pawn.apparel.WornApparel.First(a => a.def == def);
            List<string> drawn = new List<string>();
            foreach (PawnRenderNodeProperties props in def.apparel.RenderNodeProperties)
            {
                PawnRenderNode node = (PawnRenderNode)Activator.CreateInstance(props.nodeClass, pawn, props, pawn.Drawer.renderer.renderTree);
                node.apparel = mask;
                if (props.Worker.CanDrawNow(node, parms))
                {
                    drawn.Add(props.texPath.Split('/').Last());
                }
            }
            return drawn;
        }

        private static void DiveGearRules()
        {
            Section("Light diving gear");
            Map map = StartMap_;
            MapComponent_Flooding flooding = map.Flooding();
            TickFor(MapComponent_Flooding.UpdateInterval + 1);

            List<ApparelPolicy> diverPolicies = Current.Game.outfitDatabase.AllOutfits.Where(o => o.label == "DepthRim.Outfit.Diver".Translate()).ToList();
            Check(diverPolicies.Count == 1, "There is one Diver apparel policy", diverPolicies.Count.ToString());
            foreach (string name in new[] { "DepthRim_DiveSuit", "DepthRim_DiveRig", "DepthRim_DiveFullMask", "DepthRim_FullHelmet", "DepthRim_HeavyDiveSuit" })
            {
                Check(diverPolicies.Any(o => o.filter.Allows(DefDatabase<ThingDef>.GetNamed(name))), "The Diver policy allows " + name);
            }
            Check(!diverPolicies.Any(o => o.filter.Allows(ThingDefOf.Apparel_Parka)), "The Diver policy does not allow ordinary clothes");
            Current.Game.GetComponent<GameComponent_DiverApparelPolicy>().FinalizeInit();
            Check(Current.Game.outfitDatabase.AllOutfits.Count(o => o.label == "DepthRim.Outfit.Diver".Translate()) == 1, "The Diver policy is only added once per game");

            string[] set = { "DepthRim_DiveSuit", "DepthRim_DiveRig", "DepthRim_DiveFullMask" };
            List<Thing> aboard = map.listerThings.AllThings.Concat(map.mapPawns.FreeColonistsSpawned.SelectMany(c => c.apparel.WornApparel)).ToList();
            foreach (string name in set)
            {
                Check(aboard.Count(t => t.def.defName == name) == 3, "Three " + name + " at the start", aboard.Count(t => t.def.defName == name).ToString());
            }
            Check(!aboard.Any(t => t.def.defName == "DepthRim_HeavyDiveSuit"), "No heavy diving suit at the start");
            Faction pirates = Find.FactionManager.AllFactions.First(f => f.HostileTo(Faction.OfPlayer) && f.def.humanlikeFaction);
            Pawn raider = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Pirate, pirates, forceGenerateNewPawn: true));
            BoardingUtility.GiveDivingGear(raider);
            Check(set.All(n => raider.apparel.WornApparel.Any(a => a.def.defName == n)) && CompDivingAir.WornBy(raider) != null, "A boarding raider wears the light set",
                raider.apparel.WornApparel.Select(a => a.def.defName).ToCommaList());
            Pawn guard = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Pirate, pirates, forceGenerateNewPawn: true));
            BoardingUtility.GiveDivingGear(guard, heavy: true);
            Check(guard.apparel.WornApparel.Any(a => a.def.defName == "DepthRim_HeavyDiveSuit"), "A pirate submarine guard wears the heavy suit");

            Pawn anchor = map.mapPawns.FreeColonistsSpawned.First();
            List<IntVec3> cells = map.AllCells.Where(c => c.Roofed(map) && c.Standable(map) && flooding.LevelAt(c) <= 0f && c.GetFirstPawn(map) == null)
                .OrderBy(c => c.DistanceToSquared(anchor.Position)).Take(16).ToList();
            BodyTypeDef[] bodies = { BodyTypeDefOf.Male, BodyTypeDefOf.Female, BodyTypeDefOf.Thin, BodyTypeDefOf.Fat, BodyTypeDefOf.Hulk };
            for (int i = 0; i < 15; i++)
            {
                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true,
                    fixedBiologicalAge: 30f, forceNoBackstory: false));
                pawn.story.bodyType = bodies[i / 3];
                pawn.apparel.DestroyAll();
                pawn.equipment?.DestroyAllEquipment();
                GenSpawn.Spawn(pawn, cells[i], map);
                divers.Add(pawn);
            }

            Pawn p = divers[0];
            Dress(p, "DepthRim_DiveSuit");
            Check(p.GetStatValue(DepthRimDefOf.DepthRim_PressureResistance) == 1f, "The diving suit gives 1 pressure resistance", p.GetStatValue(DepthRimDefOf.DepthRim_PressureResistance).ToString());
            Check(CompDivingAir.WornBy(p) == null, "The suit alone has no air");
            Dress(p, "DepthRim_DiveRig");
            Check(CompDivingAir.WornBy(p) == null, "The rig without the mask has no air");
            Dress(p, "DepthRim_DiveFullMask");
            Check(p.apparel.WornApparel.Count == 3, "All three pieces can be worn together", string.Join(", ", p.apparel.WornApparel.Select(a => a.def.defName)));
            Check(CompDivingAir.WornBy(p)?.parent.def.defName == "DepthRim_DiveRig", "Rig and mask together supply air");
            Check(FloodingPawnEffects.CanBreatheUnderwater(p), "The diver can breathe underwater");
            Check(CompDivingAir.WornBy(p).Props.capacityTicks / CompDivingAir.WornBy(p).Props.refillPerTick <= JobDriver_SeekAir.MaxRefillTicks, "A full refill fits in the seek air job");
            float res = p.GetStatValue(DepthRimDefOf.DepthRim_PressureResistance);
            Check(FloodingMath.PressureShortfall(DepthTier.Thermocline, res, 0f) == 0f, "Unadapted diver is safe in the thermocline");
            Check(FloodingMath.PressureShortfall(DepthTier.Deep, res, 0f) > 0f, "Unadapted diver is hurt in the deep sea");
            Check(FloodingMath.PressureShortfall(DepthTier.Deep, res, 1f) == 0f, "Diver adapted to level 1 is safe in the deep sea");
            foreach (string name in new[] { "DepthRim_DiveSuit", "DepthRim_DiveRig", "DepthRim_DiveFullMask" })
            {
                RecipeDef recipe = DefDatabase<RecipeDef>.GetNamedSilentFail("Make_" + name);
                Check(recipe != null && !recipe.AllRecipeUsers.EnumerableNullOrEmpty(), name + " can be crafted", recipe?.AllRecipeUsers.Select(u => u.defName).ToCommaList());
            }

            TickFor(20);
            Check(!MaskOf(p).Lowered, "Goggles are raised in a dry room");
            Check(string.Join(",", DrawnMaskNodes(p)) == "DiveMask,DiveGogglesRaised", "Dry: breathing mask and raised goggles are drawn", string.Join(",", DrawnMaskNodes(p)));

            IntVec3 dry = p.Position;
            IntVec3 sea = map.AllCells.First(c => flooding.IsOpenAt(c) && c.Standable(map) && flooding.LevelAt(c) >= 0.75f);
            p.Position = sea;
            p.Notify_Teleported();
            TickFor(20);
            Check(MaskOf(p).Lowered, "Goggles are lowered in open water", "level " + p.Position.WaterLevelAt(map));
            Check(string.Join(",", DrawnMaskNodes(p)) == "DiveFullMask", "In water: only the full mask is drawn", string.Join(",", DrawnMaskNodes(p)));
            float before = CompDivingAir.WornBy(p).Air;
            TickFor(MapComponent_Flooding.UpdateInterval * 2);
            Check(CompDivingAir.WornBy(p).Air < before, "Air is used up in the water", before + " -> " + CompDivingAir.WornBy(p).Air);
            Check(!p.health.hediffSet.HasHediff(DepthRimDefOf.DepthRim_Drowning), "The diver does not drown");
            p.Position = dry;
            p.Notify_Teleported();
            TickFor(20);
            Check(!MaskOf(p).Lowered, "Goggles are raised again after leaving the water");

            foreach (Pawn other in divers.Skip(1))
            {
                Dress(other, "DepthRim_DiveSuit");
                Dress(other, "DepthRim_DiveRig");
                Dress(other, "DepthRim_DiveFullMask");
            }
            // 排成 5 體型 × 3 方向；暫停中，所以不會走開
            IntVec3 origin = anchor.Position;
            foreach (Pawn d in divers)
            {
                d.jobs.StopAll();
                int i = divers.IndexOf(d);
                d.Position = origin + new IntVec3(i / 3 * 2 - 4, 0, 2 - i % 3 * 2);
                d.Notify_Teleported();
                d.Rotation = i % 3 == 0 ? Rot4.South : (i % 3 == 1 ? Rot4.East : Rot4.North);
            }
            int x = -4;
            foreach (string name in new[] { "DepthRim_DiveSuit", "DepthRim_DiveRig", "DepthRim_DiveFullMask", "DepthRim_HeavyDiveSuit" })
            {
                GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(name)), origin + new IntVec3(x, 0, -4), map);
                x += 2;
            }
            foreach (Thing heavy in map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("DepthRim_HeavyDiveSuit")))
            {
                // 染成橘色，看遮罩外的部分（面窗等）是否維持原圖
                heavy.SetColor(new Color(0.9f, 0.5f, 0.15f));
            }
            // 劇本開場對話框會擋住畫面
            Find.WindowStack.TryRemove(typeof(Dialog_NodeTree), doCloseSound: false);
            Current.Game.CurrentMap = map;
            Find.CameraDriver.SetRootPosAndSize(origin.ToVector3Shifted(), 6f);
            waitFrames = 60;
        }

        private static void DiveGearShotDry()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_DiveGear_dry");
            waitFrames = 20;
        }

        private static void DiveGearLower()
        {
            foreach (Pawn d in divers)
            {
                MaskOf(d).Lowered = true;
            }
            waitFrames = 60;
        }

        private static void DiveGearShotWater()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_DiveGear_water");
            waitFrames = 20;
        }

        private static void DiveGearCleanup()
        {
            foreach (Pawn d in divers)
            {
                d.Destroy();
            }
            divers.Clear();
        }
    }
}
