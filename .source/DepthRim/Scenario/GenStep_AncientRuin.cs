using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using HarmonyLib;
using Verse.AI.Group;

namespace DepthRim
{
    /// <summary>
    /// 遺跡訊號的地點（劇本「深淵逃亡」設計稿 §7、M6）：深海海床上一座古代設施，兩條路線共用。
    /// 耐壓船殼牆（耐壓到海床）圍成密閉的艙室，全部蓋屋頂，水位初始化時設成乾的，所以裡面有空氣。
    /// <list type="bullet">
    /// <item>西側氣閘：外側、內側各一道耐壓艙門，一開始也是乾的；開外門就進水，所以要關上外門再開內門。</item>
    /// <item>大廳：沉睡的古代機械（機械族，<see cref="LordJob_SleepThenAssaultColony"/>），一點戰利品。</item>
    /// <item>東翼分成南北兩間：北邊是資料庫（<see cref="dataThing"/>，遺跡資料），南邊是倉庫（戰利品）。</item>
    /// </list>
    /// 位置挑地圖中央附近、深淵最少的地方，範圍內的岩體與植物清掉。
    /// </summary>
    public class GenStep_AncientRuin : GenStep
    {
        public IntVec2 size = new IntVec2(29, 19);

        public FloatRange mechPoints = new FloatRange(350f, 550f);

        public ThingDef dataThing;

        /// <summary>大廳與倉庫的戰利品（每項各擲一次）。</summary>
        public List<ThingDefCountRangeClass> loot = new List<ThingDefCountRangeClass>();

        /// <summary>資料庫裡和遺跡資料放在一起的東西。</summary>
        public List<ThingDefCountRangeClass> vaultLoot = new List<ThingDefCountRangeClass>();

        /// <summary>只在劇本「深淵逃亡」裡才放進資料庫的東西（劇本的遺跡兼作路線 A 的導航核心來源）。</summary>
        public List<ThingDefCountRangeClass> vaultLootHuntedCrew = new List<ThingDefCountRangeClass>();

        public override int SeedPart => 518203377;

        /// <summary>最後一次生成的各區域（測試用）。</summary>
        public static CellRect lastAirlock, lastHall, lastVault, lastStore;

        public static IntVec3 lastOuterHatch, lastInnerHatch;

        public override void Generate(Map map, GenStepParams parms)
        {
            ThingDef wallDef = DefDatabase<ThingDef>.GetNamed("DepthRim_PressureHullWall");
            ThingDef hatchDef = DefDatabase<ThingDef>.GetNamed("DepthRim_PressureHatch");
            ThingDef wallStuff = wallDef.MadeFromStuff ? GenStuff.DefaultStuffFor(wallDef) : null;
            ThingDef hatchStuff = hatchDef.MadeFromStuff ? GenStuff.DefaultStuffFor(hatchDef) : null;
            TerrainDef floor = TerrainDefOf.MetalTile;

            CellRect site = FindSpot(map, size.x, size.z);
            int x0 = site.minX, z0 = site.minZ, x1 = site.maxX, z1 = site.maxZ;
            int zc = site.CenterCell.z;
            CellRect airlock = CellRect.FromLimits(x0, zc - 2, x0 + 4, zc + 2);
            int wingX = x0 + 4 + (x1 - x0 - 4) * 3 / 5;
            CellRect hall = CellRect.FromLimits(x0 + 4, z0, wingX, z1);
            CellRect vault = CellRect.FromLimits(wingX, zc, x1, z1);
            CellRect store = CellRect.FromLimits(wingX, z0, x1, zc);
            lastAirlock = airlock;
            lastHall = hall;
            lastVault = vault;
            lastStore = store;

            // 清場：岩體、植物、深淵（換成周圍的海床），屋頂先拿掉
            TerrainDef seabed = SeabedTerrain(map, site);
            foreach (IntVec3 c in site.ExpandedBy(2).ClipInsideMap(map))
            {
                foreach (Thing t in c.GetThingList(map).ToList())
                {
                    // 岩石碎塊（Item）與野生動物先於設施生成：留在艙門那一格會把門卡在打開的位置，氣閘就進水；魚會被蓋進牆裡或乾艙
                    if (t.def.destroyable && (t.def.category == ThingCategory.Building || t.def.category == ThingCategory.Plant
                        || t.def.category == ThingCategory.Item || t.def.category == ThingCategory.Filth
                        || (t is Pawn animal && animal.Faction == null)))
                    {
                        t.Destroy();
                    }
                }
                if (map.terrainGrid.TerrainAt(c) == DepthRimDefOf.DepthRim_Abyss && seabed != null)
                {
                    map.terrainGrid.SetTerrain(c, seabed);
                }
                map.roofGrid.SetRoof(c, null);
            }

            HashSet<IntVec3> walls = new HashSet<IntVec3>();
            foreach (CellRect r in new[] { airlock, hall, vault, store })
            {
                walls.AddRange(r.EdgeCells);
            }
            IntVec3 outer = new IntVec3(x0, 0, zc);
            IntVec3 inner = new IntVec3(x0 + 4, 0, zc);
            IntVec3 toVault = new IntVec3(wingX, 0, (zc + z1) / 2);
            IntVec3 toStore = new IntVec3(wingX, 0, (z0 + zc) / 2);
            IntVec3[] hatches = { outer, inner, toVault, toStore };
            lastOuterHatch = outer;
            lastInnerHatch = inner;

            List<IntVec3> all = airlock.Cells.Concat(hall.Cells).Concat(vault.Cells).Concat(store.Cells).Distinct().ToList();
            foreach (IntVec3 c in all)
            {
                map.terrainGrid.SetTerrain(c, floor);
                map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            }
            foreach (IntVec3 c in walls)
            {
                if (hatches.Contains(c))
                {
                    GenSpawn.Spawn(ThingMaker.MakeThing(hatchDef, hatchStuff), c, map, WipeMode.Vanish);
                }
                else
                {
                    GenSpawn.Spawn(ThingMaker.MakeThing(wallDef, wallStuff), c, map, WipeMode.Vanish);
                }
            }
            // 整座設施（含氣閘）都有空氣：裡面的人或機械開哪道內門都不會進水，只有開外門才會讓海水灌進氣閘
            map.GetComponent<MapComponent_Flooding>()?.MarkDry(all);

            List<IntVec3> InteriorOf(CellRect r) => r.ContractedBy(1).Cells.Where(c => c.Standable(map) && c.GetFirstItem(map) == null).ToList();

            // 戰利品
            PlaceLoot(map, loot, InteriorOf(store), 0.8f);
            PlaceLoot(map, loot, InteriorOf(hall), 0.3f);
            List<IntVec3> vaultCells = InteriorOf(vault);
            if (dataThing != null && vaultCells.Count > 0)
            {
                GenPlace.TryPlaceThing(ThingMaker.MakeThing(dataThing), vault.ContractedBy(1).CenterCell, map, ThingPlaceMode.Near);
            }
            PlaceLoot(map, vaultLoot, vaultCells, 1f);
            if (ScenPart_OrbitalHunters.Current != null)
            {
                PlaceLoot(map, vaultLootHuntedCrew, vaultCells, 1f);
            }

            // 沉睡的古代機械
            List<IntVec3> hallCells = InteriorOf(hall).Where(c => c.x > hall.minX + 2).ToList();
            SpawnSleepingMechs(map, mechPoints.RandomInRange, hallCells, hall.CenterCell);
        }

        /// <summary>在 <paramref name="cells"/> 裡放一組沉睡的機械族戰鬥組（醒來就進攻殖民地）。生成 0 個時重試，再不行放固定的一對。</summary>
        internal static List<Pawn> SpawnSleepingMechs(Map map, float wantPoints, List<IntVec3> cells, IntVec3 fallback)
        {
            Faction mechs = Faction.OfMechanoids;
            List<Pawn> group = new List<Pawn>();
            if (mechs == null)
            {
                return group;
            }
            float points = Mathf.Max(wantPoints, mechs.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat) * 1.05f);
            for (int attempt = 0; attempt < 5 && group.Count == 0; attempt++)
            {
                group = PawnGroupMakerUtility.GeneratePawns(new PawnGroupMakerParms
                {
                    groupKind = PawnGroupKindDefOf.Combat,
                    faction = mechs,
                    points = points,
                    tile = map.Tile,
                    generateFightersOnly = true,
                }).ToList();
            }
            if (group.Count == 0)
            {
                foreach (string kind in new[] { "Mech_Scyther", "Mech_Lancer" })
                {
                    PawnKindDef def = DefDatabase<PawnKindDef>.GetNamedSilentFail(kind);
                    if (def != null)
                    {
                        group.Add(PawnGenerator.GeneratePawn(def, mechs));
                    }
                }
            }
            foreach (Pawn pawn in group)
            {
                IntVec3 cell = cells.Where(c => c.GetFirstPawn(map) == null).RandomElementWithFallback(fallback);
                GenSpawn.Spawn(pawn, cell, map, Rot4.Random);
                pawn.TryGetComp<CompCanBeDormant>()?.ToSleep();
            }
            if (group.Count > 0)
            {
                LordMaker.MakeNewLord(mechs, new LordJob_SleepThenAssaultColony(mechs, sendWokenUpMessage: true), map, group);
            }
            return group;
        }

        internal static void PlaceLoot(Map map, List<ThingDefCountRangeClass> entries, List<IntVec3> cells, float chance)
        {
            if (cells.Count == 0)
            {
                return;
            }
            foreach (ThingDefCountRangeClass entry in entries)
            {
                if (entry.thingDef == null || !Rand.Chance(chance))
                {
                    continue;
                }
                int n = entry.countRange.RandomInRange;
                while (n > 0)
                {
                    Thing t = ThingMaker.MakeThing(entry.thingDef, GenStuff.DefaultStuffFor(entry.thingDef));
                    t.stackCount = Mathf.Min(n, entry.thingDef.stackLimit);
                    n -= t.stackCount;
                    GenPlace.TryPlaceThing(t, cells.RandomElement(), map, ThingPlaceMode.Near);
                }
            }
        }

        internal static TerrainDef SeabedTerrain(Map map, CellRect around)
        {
            return around.ExpandedBy(8).ClipInsideMap(map).Cells
                .Select(c => map.terrainGrid.TerrainAt(c))
                .Where(t => t != null && t != DepthRimDefOf.DepthRim_Abyss && t.passability != Traversability.Impassable)
                .GroupBy(t => t).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        }

        /// <summary>地圖中央附近、深淵最少的位置（四周留 6 格）。</summary>
        internal static CellRect FindSpot(Map map, int w, int h)
        {
            CellRect best = CellRect.CenteredOn(map.Center, w / 2, h / 2);
            best = new CellRect(best.minX, best.minZ, w, h);
            int bestScore = int.MaxValue;
            for (int i = 0; i < 60; i++)
            {
                IntVec3 c = map.Center + new IntVec3(Rand.RangeInclusive(-map.Size.x / 5, map.Size.x / 5), 0, Rand.RangeInclusive(-map.Size.z / 5, map.Size.z / 5));
                CellRect r = new CellRect(c.x - w / 2, c.z - h / 2, w, h);
                if (!r.ExpandedBy(6).InBounds(map))
                {
                    continue;
                }
                int score = r.Cells.Count(cell => map.terrainGrid.TerrainAt(cell) == DepthRimDefOf.DepthRim_Abyss);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = r;
                }
            }
            return best;
        }
    }

    /// <summary>
    /// 解讀遺跡資料（M6）：記在 <see cref="ScenPart_OrbitalHunters"/> 上，寄信說明資料指向的兩條路線（奧德賽沒啟用時只有路線 A）。
    /// 路線本身在 M7（機巢）與 M8（海底星艦）接上；之後的里程碑讀 <see cref="ScenPart_OrbitalHunters.RuinDecoded"/>。
    /// </summary>
    public class CompUseEffect_DecodeRuinData : CompUseEffect
    {
        public override AcceptanceReport CanBeUsedBy(Pawn p)
        {
            ScenPart_OrbitalHunters part = ScenPart_OrbitalHunters.Current;
            if (part == null)
            {
                return "DepthRim.HuntedCrew.RuinDataNoUse".Translate();
            }
            if (part.RuinDecoded)
            {
                return "DepthRim.HuntedCrew.RuinDataAlready".Translate();
            }
            return base.CanBeUsedBy(p);
        }

        public override void DoEffect(Pawn usedBy)
        {
            base.DoEffect(usedBy);
            ScenPart_OrbitalHunters.Current?.DecodeRuin(usedBy);
        }
    }

    /// <summary>劇本專屬研究（「深淵逃亡」以外的遊戲看不到）：<c>DepthRim_RuinSignal</c>。</summary>
    [HarmonyPatch(typeof(ResearchProjectDef), nameof(ResearchProjectDef.IsHidden), MethodType.Getter)]
    public static class Patch_HuntedCrewResearchHidden
    {
        public static void Postfix(ResearchProjectDef __instance, ref bool __result)
        {
            if (!__result && __instance.HasModExtension<HuntedCrewResearchExtension>() && Current.Game != null && ScenPart_OrbitalHunters.Current == null)
            {
                __result = true;
            }
        }
    }

    /// <summary>標記劇本「深淵逃亡」專屬的研究。</summary>
    public class HuntedCrewResearchExtension : DefModExtension
    {
    }
}
