using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace DepthRim
{
    /// <summary>
    /// 劇本「深淵逃亡」的平台殘骸（設計稿 §6）：排在 <see cref="GenStep_SeaSurface"/> 之後，在開放海面上留下幾塊破碎的浮動船體平台，
    /// 主甲板上有半毀的鋼牆、殘渣、餘火、灰燼、屍體與可打撈的物資。
    ///
    /// <para>殘骸偏離地圖中央，潛艇上浮時（<see cref="SubmarineSurfacing.TryFindSpot"/> 從中央往外找）會停在殘骸旁邊的開放海面。
    /// 地形用船體平台（基底地形，鋪在開放海面上），不用平台層的海上平台：那要支柱與口袋地圖。</para>
    /// </summary>
    public class GenStep_WreckedPlatform : GenStep
    {
        public IntVec2 mainDeckSize = new IntVec2(16, 12);

        public IntRange fragmentCount = new IntRange(2, 3);

        public IntVec2 roomSize = new IntVec2(8, 6);

        /// <summary>牆少掉的比例（少掉的地方有一半留下殘渣）。</summary>
        public float wallMissingChance = 0.4f;

        public IntRange corpseCount = new IntRange(2, 3);

        public IntRange fireCount = new IntRange(3, 5);

        public List<ThingDefCountRangeClass> salvage = new List<ThingDefCountRangeClass>();

        public override int SeedPart => 0x5EA5DEAD;

        public override void Generate(Map map, GenStepParams parms)
        {
            TerrainDef deck = DefDatabase<TerrainDef>.GetNamed("DepthRim_HullPlatform");
            int offsetX = Mathf.Max(mainDeckSize.x, map.Size.x / 6);
            IntVec3 mainCenter = map.Center + new IntVec3(-offsetX, 0, 0);
            CellRect main = CellRect.CenteredOn(mainCenter, mainDeckSize.x, mainDeckSize.z).ClipInsideMap(map);

            List<IntVec3> mainCells = LayRaggedDeck(map, main, deck);
            int fragments = fragmentCount.RandomInRange;
            for (int i = 0; i < fragments; i++)
            {
                IntVec2 size = new IntVec2(Rand.RangeInclusive(4, 7), Rand.RangeInclusive(3, 6));
                Vector2 dir = Rand.InsideUnitCircle.normalized;
                float dist = Mathf.Max(main.Width, main.Height) * 0.5f + Rand.Range(3f, 8f);
                IntVec3 c = mainCenter + new IntVec3(Mathf.RoundToInt(dir.x * dist), 0, Mathf.RoundToInt(dir.y * dist));
                LayRaggedDeck(map, CellRect.CenteredOn(c, size.x, size.z).ClipInsideMap(map), deck);
            }

            HashSet<IntVec3> onDeck = new HashSet<IntVec3>(mainCells);
            CellRect room = CellRect.CenteredOn(main.CenterCell, roomSize.x, roomSize.z);
            BuildRuinedRoom(map, room, onDeck);
            ScatterFires(map, onDeck, room);
            ScatterFilth(map, onDeck);
            PlaceSalvage(map, onDeck, room);
            PlaceCorpses(map, onDeck);
        }

        /// <summary>在開放海面上鋪一塊邊緣破碎的甲板，回傳實際鋪到的格子。</summary>
        private static List<IntVec3> LayRaggedDeck(Map map, CellRect rect, TerrainDef deck)
        {
            List<IntVec3> laid = new List<IntVec3>();
            foreach (IntVec3 c in rect)
            {
                if (!SeaSurface.IsOpenSea(c, map) || c.InNoBuildEdgeArea(map))
                {
                    continue;
                }
                int edge = Mathf.Min(Mathf.Min(c.x - rect.minX, rect.maxX - c.x), Mathf.Min(c.z - rect.minZ, rect.maxZ - c.z));
                float missing = edge == 0 ? 0.45f : edge == 1 ? 0.15f : 0.02f;
                if (Rand.Chance(missing))
                {
                    continue;
                }
                map.terrainGrid.SetTerrain(c, deck);
                laid.Add(c);
            }
            return laid;
        }

        /// <summary>甲板中央一間半毀的鋼牆艙室：缺牆處留下殘渣，剩下的牆都受了傷。沒有屋頂（被打穿了）。</summary>
        private void BuildRuinedRoom(Map map, CellRect room, HashSet<IntVec3> onDeck)
        {
            ThingDef wall = ThingDefOf.Wall;
            ThingDef steel = ThingDefOf.Steel;
            foreach (IntVec3 c in room.EdgeCells)
            {
                if (!onDeck.Contains(c))
                {
                    continue;
                }
                if (Rand.Chance(wallMissingChance))
                {
                    if (Rand.Chance(0.5f))
                    {
                        GenSpawn.Spawn(ThingDefOf.ChunkSlagSteel, c, map);
                    }
                    continue;
                }
                Thing t = ThingMaker.MakeThing(wall, steel);
                t.HitPoints = Mathf.Max(1, Mathf.RoundToInt(t.MaxHitPoints * Rand.Range(0.25f, 0.7f)));
                GenSpawn.Spawn(t, c, map);
            }
        }

        /// <summary>
        /// 餘火：船體甲板不可燃（沒有燃料的火會立刻熄滅），所以每處火都燒在一小堆木料殘骸上。
        /// 放在艙室外、彼此不相鄰，免得燒到打撈物。
        /// </summary>
        private void ScatterFires(Map map, HashSet<IntVec3> onDeck, CellRect room)
        {
            int n = fireCount.RandomInRange;
            CellRect keepOut = room.ExpandedBy(1);
            List<IntVec3> lit = new List<IntVec3>();
            foreach (IntVec3 c in onDeck.Where(c => c.Standable(map) && !keepOut.Contains(c)).InRandomOrder())
            {
                if (lit.Count >= n)
                {
                    break;
                }
                if (lit.Any(o => o.InHorDistOf(c, 3f)))
                {
                    continue;
                }
                Thing debris = ThingMaker.MakeThing(ThingDefOf.WoodLog);
                debris.stackCount = Rand.RangeInclusive(4, 10);
                debris.HitPoints = Mathf.Max(1, Mathf.RoundToInt(debris.MaxHitPoints * Rand.Range(0.3f, 0.7f)));
                GenSpawn.Spawn(debris, c, map);
                if (FireUtility.TryStartFireIn(c, map, Rand.Range(0.3f, 0.6f), null))
                {
                    lit.Add(c);
                }
            }
        }

        private static void ScatterFilth(Map map, HashSet<IntVec3> onDeck)
        {
            foreach (IntVec3 c in onDeck)
            {
                if (c.Standable(map) && Rand.Chance(0.2f))
                {
                    FilthMaker.TryMakeFilth(c, map, ThingDefOf.Filth_Ash);
                }
            }
        }

        /// <summary>可打撈的物資：優先放在艙室裡，放不下再放甲板上，不會掉進海裡。</summary>
        private void PlaceSalvage(Map map, HashSet<IntVec3> onDeck, CellRect room)
        {
            List<IntVec3> spots = onDeck.Where(c => c.Standable(map) && c.GetFirstItem(map) == null)
                .OrderBy(c => room.Contains(c) ? 0 : 1).ThenBy(_ => Rand.Value).ToList();
            int i = 0;
            foreach (ThingDefCountRangeClass entry in salvage)
            {
                int count = entry.countRange.RandomInRange;
                while (count > 0 && i < spots.Count)
                {
                    Thing t = ThingMaker.MakeThing(entry.thingDef, GenStuff.DefaultStuffFor(entry.thingDef));
                    t.stackCount = Mathf.Min(count, t.def.stackLimit);
                    count -= t.stackCount;
                    if (t.TryGetComp<CompQuality>() is CompQuality q)
                    {
                        q.SetQuality(QualityUtility.GenerateQualityTraderItem(), ArtGenerationContext.Outsider);
                    }
                    if (t.def.useHitPoints)
                    {
                        t.HitPoints = Mathf.Max(1, Mathf.RoundToInt(t.MaxHitPoints * Rand.Range(0.4f, 0.9f)));
                    }
                    GenSpawn.Spawn(t, spots[i++], map);
                }
            }
        }

        /// <summary>沒能逃下來的平台人員（古代派系：不會觸發殖民者死亡的信件與心情）。</summary>
        private void PlaceCorpses(Map map, HashSet<IntVec3> onDeck)
        {
            int n = corpseCount.RandomInRange;
            foreach (IntVec3 c in onDeck.Where(c => c.Standable(map) && c.GetFirstPawn(map) == null).InRandomOrder().Take(n))
            {
                PawnGenerationRequest request = new PawnGenerationRequest(PawnKindDefOf.Colonist, Find.FactionManager.OfAncients,
                    forceGenerateNewPawn: true, canGeneratePawnRelations: false);
                Pawn pawn = PawnGenerator.GeneratePawn(request);
                GenSpawn.Spawn(pawn, c, map);
                pawn.Kill(null);
                if (pawn.Corpse is Corpse corpse)
                {
                    corpse.Age = Mathf.RoundToInt(GenDate.TicksPerDay * Rand.Range(0.2f, 1f));
                    CompRottable rot = corpse.GetComp<CompRottable>();
                    if (rot != null)
                    {
                        rot.RotProgress += corpse.Age;
                    }
                }
            }
        }
    }
}
