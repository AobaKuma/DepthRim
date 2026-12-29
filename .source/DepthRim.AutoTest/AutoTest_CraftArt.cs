using RimWorld;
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
            IntVec3 near = map.mapPawns.FreeColonistsSpawned.First().Position;
            CellRect Area(IntVec3 c) => CellRect.CenteredOn(c, 5);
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
            Thing Put(string name, IntVec3 at, Faction faction, Rot4 rot)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamed(name);
                Thing thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? ThingDefOf.Steel : null);
                thing.SetFactionDirect(faction);
                return GenSpawn.Spawn(thing, at, map, rot, WipeMode.Vanish);
            }
            Thing bell = Put("DepthRim_DivingBell", center + new IntVec3(-3, 0, 1), Faction.OfPlayer, Rot4.North);
            Put("DepthRim_HullCrane", center + new IntVec3(-3, 0, -2), Faction.OfPlayer, Rot4.North);
            Thing craft = Put("DepthRim_PlayerBoardingCraft", center + new IntVec3(3, 0, 1), Faction.OfPlayer, Rot4.North);
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true));
            GenSpawn.Spawn(pawn, center + new IntVec3(0, 0, -2), map);
            Check(bell.Graphic.MatSingle.mainTexture.name == "DR_DivingBell", "The bell has its own picture", bell.Graphic.MatSingle.mainTexture.name);
            Check(craft.Graphic.MatSingle.mainTexture.width == 896, "The boarding craft picture loads");
            Find.WindowStack.TryRemove(typeof(Dialog_NodeTree), doCloseSound: false);
            Current.Game.CurrentMap = map;
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 6f);
            waitFrames = 60;
        }

        private static void CraftArtShot()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_CraftArt");
            waitFrames = 20;
        }
    }
}
