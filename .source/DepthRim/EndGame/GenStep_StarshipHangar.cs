using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.BaseGen;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 海底星艦的地圖（終局設計稿 §4）：海床上一座古代機庫，結構比照劇本遺跡（<see cref="GenStep_AncientRuin"/>）。
    /// <list type="bullet">
    /// <item>西側氣閘：外側、內側各一道耐壓艙門，一開始是乾的。</item>
    /// <item>機庫：耐壓船殼牆圍成，全部蓋屋頂、乾燥，殖民者不穿潛水服也能工作。</item>
    /// <item>星艦：原版的船體零件（<c>ship_pregen</c>），完好、屬於玩家、反應爐休眠。</item>
    /// <item>機庫西半部：沉睡的古代機械；牆邊：少量戰利品。</item>
    /// </list>
    /// </summary>
    public class GenStep_StarshipHangar : GenStep
    {
        /// <summary>機庫外框（含牆）。</summary>
        public IntVec2 size = new IntVec2(34, 46);

        public FloatRange mechPoints = new FloatRange(600f, 900f);

        public List<ThingDefCountRangeClass> loot = new List<ThingDefCountRangeClass>();

        public override int SeedPart => 733195016;

        /// <summary>最後一次生成的區域（測試用）。</summary>
        public static CellRect lastHangar, lastAirlock;

        public static IntVec3 lastOuterHatch, lastInnerHatch;

        public override void Generate(Map map, GenStepParams parms)
        {
            ThingDef wallDef = DefDatabase<ThingDef>.GetNamed("DepthRim_PressureHullWall");
            ThingDef hatchDef = DefDatabase<ThingDef>.GetNamed("DepthRim_PressureHatch");
            ThingDef wallStuff = wallDef.MadeFromStuff ? GenStuff.DefaultStuffFor(wallDef) : null;
            ThingDef hatchStuff = hatchDef.MadeFromStuff ? GenStuff.DefaultStuffFor(hatchDef) : null;

            // 機庫 + 西側 4 格的氣閘
            CellRect site = GenStep_AncientRuin.FindSpot(map, size.x + 4, size.z);
            CellRect hangar = CellRect.FromLimits(site.minX + 4, site.minZ, site.maxX, site.maxZ);
            int zc = hangar.CenterCell.z;
            CellRect airlock = CellRect.FromLimits(site.minX, zc - 2, site.minX + 4, zc + 2);
            lastHangar = hangar;
            lastAirlock = airlock;

            TerrainDef seabed = GenStep_AncientRuin.SeabedTerrain(map, site);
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

            List<IntVec3> all = hangar.Cells.Concat(airlock.Cells).Distinct().ToList();
            foreach (IntVec3 c in all)
            {
                map.terrainGrid.SetTerrain(c, TerrainDefOf.MetalTile);
                map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            }
            IntVec3 outer = new IntVec3(airlock.minX, 0, zc);
            IntVec3 inner = new IntVec3(hangar.minX, 0, zc);
            lastOuterHatch = outer;
            lastInnerHatch = inner;
            foreach (IntVec3 c in hangar.EdgeCells.Concat(airlock.EdgeCells).Distinct())
            {
                bool hatch = c == outer || c == inner;
                GenSpawn.Spawn(ThingMaker.MakeThing(hatch ? hatchDef : wallDef, hatch ? hatchStuff : wallStuff), c, map, WipeMode.Vanish);
            }
            map.GetComponent<MapComponent_Flooding>()?.MarkDry(all);

            // 星艦：放在機庫東半部（西半部留給守衛與防禦工事）
            CellRect interior = hangar.ContractedBy(1);
            IntVec3 shipCenter = new IntVec3(interior.maxX - 10, 0, interior.CenterCell.z + 1);
            BaseGen.globalSettings.map = map;
            BaseGen.symbolStack.Push("ship_pregen", new ResolveParams
            {
                rect = CellRect.CenteredOn(shipCenter, 2),
                faction = Faction.OfPlayer,
            });
            BaseGen.Generate();

            List<IntVec3> open = interior.Cells.Where(c => c.Standable(map) && c.GetFirstItem(map) == null && c.GetEdifice(map) == null).ToList();
            List<IntVec3> wallSide = open.Where(c => c.x <= interior.minX + 1 || c.z <= interior.minZ + 1 || c.z >= interior.maxZ - 1).ToList();
            GenStep_AncientRuin.PlaceLoot(map, loot, wallSide, 1f);

            List<IntVec3> west = open.Where(c => c.x > interior.minX + 2 && c.x < shipCenter.x - 11).ToList();
            GenStep_AncientRuin.SpawnSleepingMechs(map, mechPoints.RandomInRange, west, interior.CenterCell);
        }
    }
}
