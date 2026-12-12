using RimWorld;
using RimWorld.Planet;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 冰層升降井（設計稿 §4.2）：蓋在冰蓋地表，連到正下方冰洋層格子的地圖。
    /// 沿用原版 <see cref="MapPortal"/> 的進出流程（進入視窗、搬運、穿越），只把「口袋地圖」換成冰洋層上的真實地圖，
    /// 所以冰洋基地有自己的世界格子，之後潛艇可以從這裡出航（DMSE 轉移飛行以圖層判定起飛）。
    /// 同一個冰洋格子已經有地圖時（例如另一座升降井）會共用，只另外放一個井底出口。
    /// </summary>
    public class Building_IceShaft : MapPortal
    {
        private const float ExitClearRadius = 2.9f;

        protected override Map GeneratePocketMapInt()
        {
            PlanetLayer ocean = Find.WorldGrid.FirstLayerOfDef(DepthRimDefOf.DepthRim_Ocean);
            if (ocean == null)
            {
                Log.Error("[DepthRim] Ice shaft could not find the ice ocean planet layer.");
                return null;
            }
            PlanetTile tile = OceanWorldView.TileBelow(Map.Tile, ocean);
            MapParent site = Find.WorldObjects.MapParentAt(tile);
            if (site == null)
            {
                site = (MapParent)WorldObjectMaker.MakeWorldObject(DepthRimDefOf.DepthRim_OceanSite);
                site.Tile = tile;
                site.SetFaction(Faction.OfPlayer);
                Find.WorldObjects.Add(site);
            }
            // 深海與海床：井到不了海底，停在中層水域。格子上還沒有地圖時生成整片深淵的地圖（已有地圖就共用，例如潛艇下錨的海床）
            bool midwater = PlaceWorker_IceShaft.StopsMidwater(tile.Tile?.PrimaryBiome);
            Map oceanMap = Current.Game.FindMap(tile);
            bool generated = false;
            if (oceanMap == null)
            {
                MapGeneratorDef gen = midwater ? DepthRimDefOf.DepthRim_OceanMidwater : site.MapGeneratorDef;
                oceanMap = MapGenerator.GenerateMap(Map.Size, site, gen, site.ExtraGenStepDefs, null, isPocketMap: false);
                generated = true;
            }
            if (oceanMap != null)
            {
                SpawnExit(oceanMap, midwater);
                if (midwater && generated)
                {
                    Find.LetterStack.ReceiveLetter("DepthRim.IceShaft.MidwaterLetterLabel".Translate(), "DepthRim.IceShaft.MidwaterLetterText".Translate(), LetterDefOf.NeutralEvent);
                }
            }
            return oceanMap;
        }

        /// <summary>中層水域的井底平台：以井底出口為中心的正方形邊長（格）。</summary>
        private const int MidwaterPlatformSize = 11;

        private static TerrainDef MidwaterPlatform => DefDatabase<TerrainDef>.GetNamed("DepthRim_HullPlatform");

        /// <summary>出口周圍填回的海床。</summary>
        private static TerrainDef ExitFloor => DefDatabase<TerrainDef>.GetNamed("DepthRim_Seabed_Gravel");

        /// <summary>
        /// 在冰洋地圖上對應的位置放井底出口並清出周圍岩體。
        /// 由 <see cref="MapPortal"/> 的 GeneratePocketMap 呼叫，期間 currentlyGeneratingPortal 指向本井，
        /// 所以出口的 <see cref="PocketMapExit.SpawnSetup"/> 會自動接上入口。
        /// <paramref name="midwater"/>：井停在中層水域，出口周圍的深淵鋪成船體平台（玩家可以從這裡往外擴建），而不是填回海床。
        /// </summary>
        private void SpawnExit(Map oceanMap, bool midwater)
        {
            ThingDef exitDef = def.portal?.exitDef;
            if (exitDef == null)
            {
                Log.Error($"[DepthRim] {def.defName} has no portal.exitDef.");
                return;
            }
            CellRect bounds = CellRect.WholeMap(oceanMap).ContractedBy(8);
            IntVec3 cell = Position.ClampInsideRect(bounds);
            foreach (IntVec3 c in GenRadial.RadialCellsAround(cell, ExitClearRadius, useCenter: true))
            {
                if (!c.InBounds(oceanMap))
                {
                    continue;
                }
                Building edifice = c.GetEdifice(oceanMap);
                if (edifice != null && edifice.def.mineable)
                {
                    edifice.Destroy(DestroyMode.Vanish);
                }
                // 極地冰蓋有深淵坑（潛艇船塢）：井底出口周圍不能是深淵，鋪回海床
                if (!midwater && oceanMap.terrainGrid.TerrainAt(c) == DepthRimDefOf.DepthRim_Abyss)
                {
                    oceanMap.terrainGrid.SetTerrain(c, ExitFloor);
                }
            }
            if (midwater)
            {
                TerrainDef deck = MidwaterPlatform;
                foreach (IntVec3 c in CellRect.CenteredOn(cell, MidwaterPlatformSize / 2).ClipInsideMap(oceanMap))
                {
                    if (oceanMap.terrainGrid.TerrainAt(c) == DepthRimDefOf.DepthRim_Abyss)
                    {
                        oceanMap.terrainGrid.SetTerrain(c, deck);
                    }
                }
            }
            GenSpawn.Spawn(exitDef, cell, oceanMap, WipeMode.Vanish);
            FloodFillerFog.FloodUnfog(cell, oceanMap);
        }
    }
}
