using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>潛水鐘、吊架與突擊艇的貼圖：放在海床上截圖（Screenshots\DepthRim_CraftArt.png），旁邊站一個人比大小。</summary>
    public static partial class AutoTest
    {
        private static void CraftArtPlace()
        {
            Section("Diving bell and boarding craft pictures");
            Map map = StartMap_;
            IntVec3 center = ArtGround(map);
            Thing bell = ArtPut("DepthRim_DivingBell", center + new IntVec3(-3, 0, 1), Rot4.North);
            ArtPut("DepthRim_HullCrane", center + new IntVec3(-3, 0, -2), Rot4.North);
            Thing craft = ArtPut("DepthRim_PlayerBoardingCraft", center + new IntVec3(3, 0, 1), Rot4.North);
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true));
            GenSpawn.Spawn(pawn, center + new IntVec3(0, 0, -2), map);
            Check(bell.Graphic.MatSingle.mainTexture.name == "DR_DivingBell", "The bell has its own picture", bell.Graphic.MatSingle.mainTexture.name);
            Check(craft.Graphic.MatSingle.mainTexture.width == 896, "The boarding craft picture loads");
            ArtLook(map, center);
        }

        private static void CraftArtShot()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_CraftArt");
            waitFrames = 20;
        }

        /// <summary>洋流發電機四個方向（Screenshots\DepthRim_TurbineArt.png）：上排北、東，下排南、西。</summary>
        private static void TurbineArtPlace()
        {
            Section("Ocean current turbine pictures");
            Map map = StartMap_;
            IntVec3 center = ArtGround(map);
            (Rot4 rot, int x, int z)[] places = { (Rot4.North, -2, 2), (Rot4.East, 2, 2), (Rot4.South, -2, -2), (Rot4.West, 2, -2) };
            foreach ((Rot4 rot, int x, int z) in places)
            {
                Thing turbine = ArtPut("DR_OceanCurrentTurbine", center + new IntVec3(x, 0, z), rot);
                Texture picture = turbine.Graphic.MatAt(rot).mainTexture;
                Check(picture.width == 768 && picture.name == "CurrentTurbine_" + rot.ToStringWord().ToLower(), "The turbine has its own picture facing " + rot.ToStringWord(), picture.name + " " + picture.width);
            }
            ArtLook(map, center);
        }

        private static void TurbineArtShot()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_TurbineArt");
            waitFrames = 20;
        }

        /// <summary>損壞的洋流發電機三個變體，右下角放完好的對照（Screenshots\DepthRim_TurbineWreck.png）。</summary>
        private static void TurbineWreckPlace()
        {
            Section("Ancient ocean current turbine");
            Map map = StartMap_;
            IntVec3 center = ArtGround(map);
            ThingDef def = DefDatabase<ThingDef>.GetNamed("DR_AncientOceanCurrentTurbine");
            Check(def.graphic is Graphic_Random random && random.SubGraphicsCount == 3, "The wreck has three variants", def.graphic.ToString());
            Check(def.comps.NullOrEmpty() && def.thingClass == typeof(Building), "The wreck does nothing", def.thingClass.Name + ", comps " + (def.comps?.Count ?? 0));
            Check(def.designationCategory?.defName == "FFF_DevCategory", "The wreck is in the FFF dev category", def.designationCategory?.defName);
            (int x, int z)[] places = { (-2, 2), (2, 2), (-2, -2) };
            for (int i = 0; i < places.Length; i++)
            {
                Thing wreck = ThingMaker.MakeThing(def);
                wreck.overrideGraphicIndex = i;
                GenSpawn.Spawn(wreck, center + new IntVec3(places[i].x, 0, places[i].z), map, WipeMode.Vanish);
            }
            ArtPut("DR_OceanCurrentTurbine", center + new IntVec3(2, 0, -2), Rot4.South);
            ArtLook(map, center);
        }

        private static void TurbineWreckShot()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_TurbineWreck");
            waitFrames = 20;
        }

        private const int RuinShots = 3;

        /// <summary>所有遠古建築的每個變體，分三張截圖排開（Screenshots\DepthRim_Ruins0～2.png）。</summary>
        private static void RuinsPlace(int shot)
        {
            List<ThingDef> ruins = DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.defName.StartsWith("DR_Ancient") && d.modContentPack?.PackageId == "depthrim.core").ToList();
            if (shot == 0)
            {
                Section("Ancient buildings");
                Check(ruins.Count == 16, "All ancient buildings are loaded", ruins.Count.ToString());
                foreach (ThingDef d in ruins)
                {
                    int variants = d.graphic is Graphic_Random random ? random.SubGraphicsCount : 0;
                    Check(variants >= 2 && variants <= 3 && d.comps.NullOrEmpty() && d.thingClass == typeof(Building) && d.designationCategory?.defName == "FFF_DevCategory",
                        d.defName + " is decoration with two or three variants", d.LabelCap + ", " + variants + ", " + d.designationCategory?.defName);
                }
            }
            Map map = StartMap_;
            IntVec3 center = ArtGround(map, 11);
            List<(ThingDef def, int variant)> all = ruins.SelectMany(d => Enumerable.Range(0, ((Graphic_Random)d.graphic).SubGraphicsCount).Select(i => (d, i))).ToList();
            int each = Mathf.CeilToInt(all.Count / (float)RuinShots);
            for (int i = 0; i < each && shot * each + i < all.Count; i++)
            {
                (ThingDef def, int variant) = all[shot * each + i];
                Thing wreck = ThingMaker.MakeThing(def);
                wreck.overrideGraphicIndex = variant;
                GenSpawn.Spawn(wreck, center + new IntVec3(-8 + i % 4 * 5, 0, 7 - i / 4 * 5), map, WipeMode.Vanish);
            }
            ArtLook(map, center, 11f);
        }

        private static void RuinsShot(int shot)
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_Ruins" + shot);
            waitFrames = 20;
        }

        /// <summary>離殖民者最近的一塊露天空地，清掉東西並揭開迷霧；傳回中心格。</summary>
        private static IntVec3 ArtGround(Map map, int radius = 5)
        {
            IntVec3 near = map.mapPawns.FreeColonistsSpawned.First().Position;
            CellRect Area(IntVec3 c) => CellRect.CenteredOn(c, radius);
            IntVec3 center = map.AllCells.Where(c => Area(c).InBounds(map) && Area(c).Cells.All(x => !x.Roofed(map)))
                .OrderBy(c => c.DistanceToSquared(near)).First();
            foreach (Thing old in Area(center).Cells.SelectMany(c => c.GetThingList(map)).Where(t => t.def.destroyable && !(t is Pawn)).Distinct().ToList())
            {
                old.Destroy();
            }
            foreach (IntVec3 c in Area(center))
            {
                map.fogGrid.Unfog(c);
            }
            return center;
        }

        private static Thing ArtPut(string name, IntVec3 at, Rot4 rot)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamed(name);
            Thing thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? ThingDefOf.Steel : null);
            thing.SetFactionDirect(Faction.OfPlayer);
            return GenSpawn.Spawn(thing, at, StartMap_, rot, WipeMode.Vanish);
        }

        private static void ArtLook(Map map, IntVec3 center, float size = 6f)
        {
            Find.WindowStack.TryRemove(typeof(Dialog_NodeTree), doCloseSound: false);
            Current.Game.CurrentMap = map;
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), size);
            waitFrames = 60;
        }
    }
}
