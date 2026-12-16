using RimWorld;
using Verse;

namespace DepthRim
{
    [DefOf]
    public static class DepthRimDefOf
    {
        public static PlanetLayerDef DepthRim_Ocean;

        public static PlanetLayerSettingsDef DepthRim_Ocean_Settings;

        public static WorldObjectDef DepthRim_OceanSite;

        /// <summary>海洋層的陸塊：大陸下方，沒有海洋。</summary>
        public static BiomeDef DepthRim_Landmass;

        // ── 水位系統 ──
        public static HediffDef DepthRim_Wading;

        public static HediffDef DepthRim_Drowning;

        public static HediffDef DepthRim_Barotrauma;

        /// <summary>魚離水：倒地並很快窒息（<see cref="FishHabitat"/>）。</summary>
        public static HediffDef DepthRim_FishOutOfWater;

        public static StatDef DepthRim_PressureResistance;

        /// <summary>水下種植區的預設作物（<see cref="Patch_Zone_Growing_PlantDefToGrow"/>）。</summary>
        public static ThingDef DepthRim_Plant_SeaGrapes;

        // ── 基因（基因設計稿；hediff 與統計放主資料夾，沒有 Biotech 也會載入） ──
        /// <summary>鰓乾燥：有鰓的人離水太久（<see cref="Gene_DepthRim"/>）。</summary>
        public static HediffDef DepthRim_GillDrying;

        /// <summary>強烈畏光的人在燈下眩光。</summary>
        public static HediffDef DepthRim_Dazzled;

        /// <summary>暈船（<see cref="Hediff_Seasick"/>）。</summary>
        public static HediffDef DepthRim_Seasick;

        public static StatDef DepthRim_SeasicknessSensitivity;

        /// <summary>水下 AI：缺氧或睡覺處淹水時游到安全處（<see cref="JobDriver_SeekAir"/>）。</summary>
        public static JobDef DepthRim_SeekAir;

        // ── 壓力適應與加壓艙 ──
        public static HediffDef DepthRim_PressureAdaptation;

        /// <summary>船體平台與耐壓甲板都提供的承載力：加壓艙的地板要有它。</summary>
        public static TerrainAffordanceDef DepthRim_HullPlatform;

        public static ThingDef DepthRim_Pressurizer;

        // ── 水體渲染 ──
        public static ShaderTypeDef DepthRim_WaterVolume;

        public static ShaderTypeDef DepthRim_WaterOuter;

        public static MapMeshFlagDef DepthRim_Water;

        /// <summary>深淵地板（二期 P2-10）：不畫地形，改由深淵背景層補上。</summary>
        public static TerrainDef DepthRim_Abyss;

        // ── 水中音效（二期 P2-11）──
        public static SoundDef DepthRim_HullCreak;

        public static SoundDef DepthRim_Breach;

        public static SoundDef DepthRim_FloodLoop;

        public static SoundDef DepthRim_PumpLoop;

        public static SoundDef DepthRim_DiverBubbles;

        public static SoundDef DepthRim_DiverLowAir;

        // ── 水中內爆 ──
        /// <summary>火焰類爆炸在水中改成的燙傷（<see cref="UnderwaterImplosion.ConvertsToScald"/>）。</summary>
        public static DamageDef DepthRim_Scald;

        public static FleckDef DepthRim_ImplosionFlash;

        public static FleckDef DepthRim_ImplosionInward;

        public static FleckDef DepthRim_ImplosionBubble;

        public static FleckDef DepthRim_ImplosionMurk;

        /// <summary>原版靈能扭曲（MoteLargeDistortionWave）：爆炸瞬間向外、崩塌時向內。</summary>
        public static FleckDef DepthRim_ImplosionWarpOut;

        public static FleckDef DepthRim_ImplosionWarpIn;

        /// <summary>加壓艙的門打開、兩側壓差夠大時的洩壓嘶聲。</summary>
        public static SoundDef DepthRim_PressureHiss;

        // ── 水密門與進水效果 ──
        public static ThingDef DepthRim_WatertightDoor;

        /// <summary>耐壓到海床的門（深淵潛航）。</summary>
        public static ThingDef DepthRim_PressureHatch;

        public static FleckDef DepthRim_LeakSpray;

        // ── 中層水域（地形下方經過的生物）──
        public static ShaderTypeDef DepthRim_Midwater;

        public static IncidentDef DepthRim_GiantPasses;

        // ── 海面地圖 ──
        /// <summary>海面：類虛空地形，不畫，海面由 SectionLayer_SeaSurface 畫成背景。</summary>
        public static TerrainDef DepthRim_OpenSea;

        public static TerrainDef DepthRim_OceanPlatform;

        public static ThingDef DepthRim_PlatformPillar;

        // 水下運輸艙（取代空投艙）
        public static ThingDef DR_ActiveTransportor;
        public static ThingDef DR_Skyfaller_Transportor_down;
        public static ThingDef DR_Skyfaller_Transportor_up;

        public static WorldObjectDef DepthRim_SeaSurfaceSite;

        /// <summary>劇本「深淵逃亡」開局時潛艇正上方的平台殘骸（海面地點）。</summary>
        public static WorldObjectDef DepthRim_WreckedPlatformSite;

        /// <summary>劇本「深淵逃亡」：水下淺海的機械襲擊用下沉的機械艙進場。</summary>
        public static PawnsArrivalModeDef DepthRim_SinkingMechPods;

        /// <summary>劇本「深淵逃亡」：把追兵帶進友善據點、據點被機械摧毀（§3.6.1）。</summary>
        public static HistoryEventDef DepthRim_BroughtHuntersToSettlement;

        // ── 研究（海岸造船 M1）──
        /// <summary>海岸造船（一般研究）：船體平台、龍骨、艦橋、水面推進器、舷梯。</summary>
        public static ResearchProjectDef DepthRim_CoastalShipbuilding;

        /// <summary>潛航器建造：解鎖壓載水艙與水下推進器。</summary>
        public static ResearchProjectDef DepthRim_SubmarineConstruction;

        /// <summary>壓載水艙（M6）：下潛與往下換深度的唯一門檻。</summary>
        public static ThingDef DepthRim_BallastTank;

        public static ThingDef DepthRim_SurfaceThruster;

        /// <summary>浮在水面上的船（水面航行 M2）。</summary>
        public static WorldObjectDef DepthRim_SurfaceShip;

        // ── 海面的兩層（水面層／平台層）──
        /// <summary>平台層的高空：看下去是海。</summary>
        public static TerrainDef DepthRim_OpenAir;

        public static MapGeneratorDef DepthRim_PlatformLevel;

        /// <summary>升降井停在深海／海床的中層水域：整片深淵（井底平台由升降井鋪）。</summary>
        public static MapGeneratorDef DepthRim_OceanMidwater;

        public static ThingDef DepthRim_PlatformPillarTop;

        // ── 破冰上浮 ──
        public static WorldObjectDef DepthRim_IceBreachSite;

        public static TerrainDef DepthRim_SeaIceSheet;

        public static TerrainDef DepthRim_IceCracked;

        public static TerrainDef DepthRim_IceRubble;

        public static TerrainDef DepthRim_NewIce;

        public static TerrainDef DepthRim_BreachWater;

        public static ThingDef DepthRim_Filth_IceChunks;

        public static MapMeshFlagDef DepthRim_LowerLevel;

        // ── 安全繩錨點 ──
        public static ThingDef DR_RopeAnchor;

        /// <summary>可收放的舷梯（FFF 的 <see cref="Fortified.Building_RetractableBridge"/>）與它伸出時鋪的臨時甲板（地基）。</summary>
        public static ThingDef DepthRim_Gangway;

        public static TerrainDef DepthRim_GangwayDeck;

        /// <summary>航行中掛在安全繩上被水流拖著：移動、操作變差。</summary>
        public static HediffDef DepthRim_TetheredInCurrent;

        static DepthRimDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(DepthRimDefOf));
        }
    
        // ── 箱網養殖（Docs/箱網養殖_內容設計.md）──
        public static ResearchProjectDef DepthRim_Aquaculture;

        public static ResearchProjectDef DepthRim_WaterQuality;

        public static ResearchProjectDef DepthRim_DeepNetCages;

        public static ThingDef DepthRim_NetCage_Shallow;

        public static ThingDef DepthRim_NetCage_Midwater;

        public static ThingDef DepthRim_NetCage_Deep;

        public static ThingDef DepthRim_Aerator;

        public static RecipeDef DepthRim_MakeFishKibble;

        public static JobDef DepthRim_StockCage;

        public static JobDef DepthRim_HarvestCage;

        public static JobDef DepthRim_DeliverToCage;

        public static JobDef DepthRim_RefillCageFeed;

        public static JobDef DepthRim_RepairCageNet;

        public static JobDef DepthRim_TreatCage;

        public static GameConditionDef DepthRim_AlgalBloom;

        public static GameConditionDef DepthRim_WarmCurrent;

        public static GameConditionDef DepthRim_ColdCurrent;

        public static IncidentDef DepthRim_AlgalBloomIncident;

        public static IncidentDef DepthRim_WarmCurrentIncident;

        public static IncidentDef DepthRim_ColdCurrentIncident;

        public static IncidentDef DepthRim_CagePredator;

        public static PawnKindDef DepthRim_SleeperShark;

    }
}
