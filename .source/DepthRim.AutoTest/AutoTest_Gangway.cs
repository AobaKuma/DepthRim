using DepthRim;
using Fortified;
using RimWorld;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// 舷梯（FFF 的 <see cref="Building_RetractableBridge"/>）：在海面地圖的開放海面上架兩段橋當甲板，
    /// 走完放置檢查、伸出、收回、對岸消失，最後把存檔改回舊類別名稱 DepthRim.Building_Gangway 再讀檔。
    /// </summary>
    public static partial class AutoTest
    {
        private const int GangwayGap = 4;

        private static IntVec3 gangwayPos;

        private static Building_RetractableBridge GangwayOn(Map map) => gangwayPos.GetThingList(map).OfType<Building_RetractableBridge>().FirstOrDefault();

        private static void TickGangwayUntil(Building_RetractableBridge g, RetractableBridgeState state)
        {
            for (int i = 0; i < 1000 && g.State != state; i++)
            {
                Find.TickManager.DoSingleTick();
            }
        }

        private static void GangwaySetup()
        {
            Section("Gangway (FFF retractable bridge) on open sea");
            Map map = EnsureWreckMap();
            ThingDef def = DepthRimDefOf.DepthRim_Gangway;
            // 兩段各 2×3 的橋，中間隔 4 格開放海面，往東伸
            IntVec3 corner = map.AllCells.FirstOrDefault(c => new CellRect(c.x, c.z, GangwayGap + 5, 3).ExpandedBy(1).Cells.All(x => x.InBounds(map) && x.DistanceToEdge(map) > 15 && SeaSurface.IsOpenSea(x, map) && x.GetEdifice(map) == null));
            TerrainDef deck = DefDatabase<TerrainDef>.GetNamed("HeavyBridge");
            foreach (IntVec3 c in new CellRect(corner.x, corner.z, 2, 3).Cells.Concat(new CellRect(corner.x + 2 + GangwayGap, corner.z, 2, 3).Cells))
            {
                map.terrainGrid.SetFoundation(c, deck);
            }
            gangwayPos = new IntVec3(corner.x + 1, 0, corner.z + 1);
            Check(GenConstruct.CanPlaceBlueprintAt(def, gangwayPos, Rot4.East, map).Accepted, "Can be placed on a deck facing open sea", GenConstruct.CanPlaceBlueprintAt(def, gangwayPos, Rot4.East, map).Reason);
            Check(!GenConstruct.CanPlaceBlueprintAt(def, gangwayPos, Rot4.West, map).Accepted, "Cannot be placed facing the deck");
            Check(!GenConstruct.CanPlaceBlueprintAt(def, gangwayPos + IntVec3.East, Rot4.East, map).Accepted, "Cannot be placed on open sea");

            Thing made = ThingMaker.MakeThing(def);
            made.SetFaction(Faction.OfPlayer);
            Building_RetractableBridge g = GenSpawn.Spawn(made, gangwayPos, map, Rot4.East) as Building_RetractableBridge;
            Check(g != null, "The gangway is FFF's retractable bridge", made.GetType().FullName);
            Check(g.CanExtend(out string reason) && g.Extend(), "Can extend over open sea", reason);
            TickGangwayUntil(g, RetractableBridgeState.Extended);
            Check(g.State == RetractableBridgeState.Extended && g.LaidCells == GangwayGap, "Extended across the gap", g.State + " " + g.LaidCells);
            Check(g.Span.All(c => map.terrainGrid.FoundationAt(c) == DepthRimDefOf.DepthRim_GangwayDeck && c.Walkable(map)), "The walkway is laid and walkable");

            g.Retract();
            TickGangwayUntil(g, RetractableBridgeState.Retracted);
            Check(g.State == RetractableBridgeState.Retracted && SeaSurface.IsOpenSea(gangwayPos + IntVec3.East, map), "Retracted back to open sea", g.State.ToString());

            // 對岸消失：橋上的人拉回舷梯旁，不落海
            g.Extend();
            TickGangwayUntil(g, RetractableBridgeState.Extended);
            Pawn pawn = Colonists.First();
            Map from = pawn.Map;
            IntVec3 fromCell = pawn.Position;
            pawn.DeSpawn();
            GenSpawn.Spawn(pawn, g.Span[2], map);
            int fell = SeaDrop.climbedBack + SeaDrop.lost;
            map.terrainGrid.RemoveFoundation(g.Landing, doLeavings: false);
            pawn.stances.stunner.StunFor(300, null, false);
            TickGangwayUntil(g, RetractableBridgeState.Retracted);
            Check(g.State == RetractableBridgeState.Retracted, "Folds back when the far side is gone", g.State.ToString());
            Check(!pawn.Dead && pawn.Spawned && !SeaSurface.IsOpenSea(pawn.Position, map) && SeaDrop.climbedBack + SeaDrop.lost == fell, "The pawn on it was pulled back, not dropped in the sea", pawn.Position.ToString());
            pawn.DeSpawn();
            GenSpawn.Spawn(pawn, fromCell, from);

            map.terrainGrid.SetFoundation(gangwayPos + IntVec3.East * (GangwayGap + 1), deck);
            g.Extend();
            TickGangwayUntil(g, RetractableBridgeState.Extended);
        }

        private static void GangwaySave()
        {
            phase = "gangway old save";
            string name = SaveName + "_Gangway";
            GameDataSaveLoader.SaveGame(name);
            string path = GenFilePaths.FilePathForSavedGame(name);
            string text = File.ReadAllText(path);
            string old = text.Replace("Class=\"Fortified.Building_RetractableBridge\"", "Class=\"DepthRim.Building_Gangway\"");
            // 版本與模組清單都相同時，原版跳過轉換器、改用 def 的 thingClass（一樣讀得到，但會記一次錯誤）；把版號改掉，測轉換器
            old = System.Text.RegularExpressions.Regex.Replace(old, @"<gameVersion>(\d+\.\d+)\.(\d+)", m => "<gameVersion>" + m.Groups[1].Value + "." + (int.Parse(m.Groups[2].Value) - 1));
            Check(old.Contains("DepthRim.Building_Gangway") && !old.Contains("Class=\"Fortified.Building_RetractableBridge\"") && old != text, "The save was rewritten to the old class name");
            File.WriteAllText(path, old);
            phase = "loading";
            GameDataSaveLoader.LoadGame(name);
            wreckMap = null;
            exposedPawn = null;
            waitFrames = 60;
        }

        private static void GangwayLoaded()
        {
            phase = "gangway after load";
            Map map = EnsureWreckMap();
            Building_RetractableBridge g = GangwayOn(map);
            Check(g != null && g.State == RetractableBridgeState.Extended && g.LaidCells == GangwayGap, "An old save's gangway loads as FFF's bridge, still extended", g == null ? "missing" : g.State + " " + g.LaidCells);
            if (g != null)
            {
                g.Retract();
                TickGangwayUntil(g, RetractableBridgeState.Retracted);
                Check(g.State == RetractableBridgeState.Retracted, "It still retracts after loading", g.State.ToString());
            }
        }
    }
}
