using DepthRim;
using Fortified;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// 邊淵世界：扭矩動力（分配、航程、只能蓋在船體平台上）、可燃冰、重油鑽井與控制站、
    /// 「水下鑽井維修」與「回收黑匣子」兩個任務從生成到完成。
    /// 截圖在 Screenshots\DepthRim_Abyss_*.png。
    /// </summary>
    public static partial class AutoTest
    {
        private static CellRect abyssDeck;

        private static ThingDef AbyssDef(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static Building AbyssBuild(string name, IntVec3 at, Map map, Rot4? rot = null)
        {
            Building b = (Building)ThingMaker.MakeThing(AbyssDef(name));
            b.SetFactionDirect(Faction.OfPlayer);
            GenSpawn.Spawn(b, at, map, rot ?? Rot4.North);
            return b;
        }

        private static float AbyssShare(Building b)
        {
            b.Map.GetComponent<MapComponent_Torque>().Refresh();
            return b.GetComp<CompTorque>().Share;
        }

        private static void AbyssClear(CellRect rect, Map map, TerrainDef terrain)
        {
            foreach (IntVec3 c in rect)
            {
                foreach (Thing t in c.GetThingList(map).ToList())
                {
                    if (t.def.destroyable && !(t is Pawn))
                    {
                        t.Destroy();
                    }
                }
                map.roofGrid.SetRoof(c, null);
                map.terrainGrid.SetTerrain(c, terrain);
            }
        }

        private static CellRect AbyssSpot(Map map, int size)
        {
            HashSet<IntVec3> ships = new HashSet<IntVec3>(MapComponent_PileNetwork.For(map).Networks.SelectMany(n => n.Footprint));
            IntVec3 at = map.AllCells.Where(c => c.DistanceToEdge(map) > size && CellRect.CenteredOn(c, size).Cells.All(x => !ships.Contains(x) && x.GetTerrain(map) != DepthRimDefOf.DepthRim_Abyss
                && (x.GetEdifice(map) == null || x.GetEdifice(map).def.building.isNaturalRock))).First();
            return CellRect.CenteredOn(at, size);
        }

        private static void AbyssDefs()
        {
            Section("Abyss content: defs");
            foreach (string name in new[] { "DepthRim_MarineReactor", "DepthRim_MarineDiesel", "DepthRim_MarineGenerator", "DepthRim_MarineMotor", "DepthRim_TorquePump", "DepthRim_SurfaceShaft", "DepthRim_UnderwaterShaft",
                "DepthRim_OilRig", "DepthRim_Wellhead", "DepthRim_DrillStation", "DepthRim_DrillPipe", "DepthRim_HeavyOil", "DepthRim_MethaneIce", "DepthRim_BlackBox" })
            {
                ThingDef def = AbyssDef(name);
                Check(ContentFinder<Texture2D>.Get(def.graphicData.texPath, false) != null, name + " has its placeholder texture");
            }
            Check(ContentFinder<Texture2D>.Get(AbyssDef("DepthRim_OilRig").GetCompProperties<CompProperties_OilRig>().towerGraphic.texPath, false) != null, "The rig's tower is a separate texture");
            if (LanguageDatabase.activeLanguage != LanguageDatabase.defaultLanguage)
            {
                CompProperties_Refuelable steel = AbyssDef("DepthRim_OilRig").GetCompProperties<CompProperties_Refuelable>();
                List<string> untranslated = new[] { steel.fuelLabel, steel.fuelGizmoLabel, DrillingDefOf.DepthRim_RestartDrill.reportString, "DepthRim.Torque.NotEnough".Translate().ToString() }
                    .Concat(new[] { "DepthRim_MarineEngines", "DepthRim_HeavyOilDrilling" }.Select(n => DefDatabase<ResearchProjectDef>.GetNamed(n).description))
                    .Concat(DefDatabase<ThingDef>.AllDefs.Where(d => d.defName == "DepthRim_OilRig" || d.defName == "DepthRim_MineableMethaneIce" || d.defName == "DepthRim_BlackBox").Select(d => d.description))
                    .Where(t => t.All(c => c < 128)).ToList();
                Check(untranslated.Count == 0, "Texts are translated", untranslated.ToCommaList());
            }
            Check(AbyssDef("DepthRim_OilRig").drawerType == DrawerType.MapMeshAndRealTime, "The tower gets drawn every frame");
            Check(AbyssDef("DepthRim_Wellhead").designationCategory == null, "The wellhead cannot be built");
            Check(DefDatabase<RecipeDef>.GetNamed("DepthRim_ChemfuelFromHeavyOil").AllRecipeUsers.Any(d => d.defName == "BiofuelRefinery"), "Heavy oil is refined at the biofuel refinery");
            foreach (var pair in new Dictionary<string, IntVec2>
            {
                ["DepthRim_MarineReactor"] = new IntVec2(3, 4), ["DepthRim_MarineDiesel"] = new IntVec2(1, 5), ["DepthRim_MarineGenerator"] = new IntVec2(3, 1),
                ["DepthRim_SurfaceShaft"] = new IntVec2(1, 3), ["DepthRim_UnderwaterShaft"] = new IntVec2(3, 3), ["DepthRim_OilRig"] = new IntVec2(5, 5),
                ["DepthRim_Wellhead"] = new IntVec2(3, 3), ["DepthRim_DrillStation"] = new IntVec2(3, 4), ["DepthRim_DrillPipe"] = new IntVec2(1, 3), ["DepthRim_BlackBox"] = new IntVec2(1, 1),
            })
            {
                Check(AbyssDef(pair.Key).size == pair.Value, pair.Key + " is " + pair.Value.x + "x" + pair.Value.z, AbyssDef(pair.Key).size.ToString());
            }
        }

        private static void AbyssTorque()
        {
            Section("Torque: shared by one ship");
            Map map = StartMap_;
            abyssDeck = AbyssSpot(map, 9);
            IntVec3 o = abyssDeck.CenterCell;
            ThingDef reactorDef = AbyssDef("DepthRim_MarineReactor");
            PlaceWorker onHull = reactorDef.PlaceWorkers.OfType<PlaceWorker_OnHullPlatform>().Single();
            AbyssClear(abyssDeck, map, DefDatabase<TerrainDef>.GetNamed("DepthRim_Seabed_Sand"));
            Check(!onHull.AllowsPlacing(reactorDef, o, Rot4.North, map).Accepted, "The reactor cannot stand on the seabed");
            AbyssClear(abyssDeck.ContractedBy(1), map, DefDatabase<TerrainDef>.GetNamed("DepthRim_HullPlatform"));
            Check(onHull.AllowsPlacing(reactorDef, o, Rot4.North, map).Accepted, "It can stand on hull platform");
            Check(!onHull.AllowsPlacing(reactorDef, new IntVec3(abyssDeck.minX + 1, 0, o.z), Rot4.North, map).Accepted, "Every cell must be hull platform");

            AbyssBuild("DepthRim_Keel", o, map);
            Building diesel = AbyssBuild("DepthRim_MarineDiesel", o + new IntVec3(-3, 0, 0), map);
            Building gen = AbyssBuild("DepthRim_MarineGenerator", o + new IntVec3(0, 0, 3), map);
            Building gen2 = AbyssBuild("DepthRim_MarineGenerator", o + new IntVec3(0, 0, 4), map);
            Building gen3 = AbyssBuild("DepthRim_MarineGenerator", o + new IntVec3(0, 0, 5), map);
            Building surface = AbyssBuild("DepthRim_SurfaceShaft", o + new IntVec3(-5, 0, 0), map);
            Building sub = AbyssBuild("DepthRim_UnderwaterShaft", o + new IntVec3(0, 0, -4), map);
            Check(diesel.GetComp<CompTorque>().CompInspectStringExtra() != null && AbyssShare(gen) == 0f, "No fuel, no torque", AbyssShare(gen).ToString("0.00"));
            Check(diesel.GetComp<CompTorque>().onShip, "The keel makes it a ship");
            CompTransferEngine engine = sub.GetComp<CompTransferEngine>();
            Check(engine.SelfStatus(out _) == TransferEngineStatus.NoPower, "The underwater shaft has no power without torque", engine.SelfStatus(out _).ToString());
            Check(!SurfaceVoyage.Operational(surface), "Nor has the surface shaft");

            diesel.GetComp<CompRefuelable>().Refuel(100f);
            Check(AbyssShare(gen) == 1f && AbyssShare(gen2) == 1f && AbyssShare(gen3) == 0f, "A diesel (2 TD) runs exactly two generators",
                AbyssShare(gen) + " " + AbyssShare(gen2) + " " + AbyssShare(gen3));
            Check(engine.SelfStatus(out _) == TransferEngineStatus.Operational && SurfaceVoyage.Operational(surface), "Idle shafts count as ready", engine.SelfStatus(out _).ToString());
            PileNetwork net = MapComponent_PileNetwork.For(map).NetworkContaining(diesel);
            float hours = TorqueUtility.DriveFor(map, net.Footprint, TorquePropulsion.Underwater).Hours(0f, 0f);
            Check(Mathf.Abs(hours - 120f) < 1f, "100 chemfuel lasts 5 days", hours.ToString("0.0") + " h");
            float fuel = diesel.GetComp<CompRefuelable>().Fuel;
            TickFor(2500);
            float burnt = fuel - diesel.GetComp<CompRefuelable>().Fuel;
            Check(Mathf.Abs(burnt - 20f / 24f) < 0.05f, "It burns 20 chemfuel a day", (burnt * 24f).ToString("0.0"));
            Check(Mathf.Abs(gen.GetComp<CompPowerTrader>().PowerOutput - 2000f) < 1f && gen3.GetComp<CompPowerTrader>().PowerOutput == 0f, "1 TD makes 2000 W",
                gen.GetComp<CompPowerTrader>().PowerOutput + " / " + gen3.GetComp<CompPowerTrader>().PowerOutput);

            Building helm = AbyssBuild("DepthRim_Helm", o + new IntVec3(5, 0, -5), map);
            SurfaceVoyage.Plan plan = SurfaceVoyage.PlanFor(helm);
            Check(plan != null && plan.thrust == 8f && plan.range >= 1 && plan.range < 500, "Surface plan: thrust 8, range limited by 5 days of fuel",
                plan == null ? "no plan" : plan.thrust + ", " + plan.range + " tiles, " + plan.hoursPerTile.ToString("0.0") + " h per tile");
            net.RecalculateFootprint();
            net.InvalidateSurvey();
            TransferEstimate estimate = TransferEstimate.For(net.Survey, -1);
            Check(net.Survey.engines.Count(e => e.Operational) == 1 && estimate.maxDistance >= 1, "Submarine plan: the shaft can move the ship", estimate.maxDistance + " tiles");
            helm.Destroy();

            gen3.Destroy();
            Building reactor = AbyssBuild("DepthRim_MarineReactor", o + new IntVec3(5, 0, 0), map);
            AbyssShare(reactor);
            Check(reactor.GetComp<CompTorque>().netSupply == 6f, "Reactor and diesel add up to 6 TD", reactor.GetComp<CompTorque>().netSupply.ToString());
            Check(float.IsInfinity(TorqueUtility.DriveFor(map, net.Footprint, TorquePropulsion.Underwater).Hours(0f, 0f)), "With a reactor the range is not limited by fuel");
            Check(reactor.GetComp<CompHeatPusher>().ShouldPushHeatNow, "The running reactor gives off heat");
            reactor.GetComp<CompFlickable>().SwitchIsOn = false;
            Check(!reactor.GetComp<CompHeatPusher>().ShouldPushHeatNow && AbyssShare(gen) == 1f && reactor.GetComp<CompTorque>().netSupply == 2f, "Switched off it gives neither heat nor torque");
            reactor.GetComp<CompFlickable>().SwitchIsOn = true;
            Info(reactor.GetComp<CompTorque>().CompInspectStringExtra().Replace("\n", " | "));

            // 船上才算：平台外的引擎不供應
            DriveEstimate fuelOnly = new DriveEstimate { fuelHours = 24f };
            DriveEstimate hybrid = new DriveEstimate { fuelHours = 24f, motorWattsAfterFuel = 2500f, sustainable = true };
            Check(fuelOnly.RangeTiles(0f, 0f, 4f, 2f) == 10 && new DriveEstimate { fuelHours = 2f }.RangeTiles(0f, 0f, 4f, 2f) == -1, "Range is limited by engine fuel");
            Check(Mathf.Abs(hybrid.Hours(2500f, 0f) - 48f) < 0.01f && Mathf.Abs(hybrid.EnergyWd(48f, 0f) - 2500f) < 0.1f, "After the fuel, motors carry on with the batteries", hybrid.Hours(2500f, 0f) + " h");
            Check(new DriveEstimate { fuelHours = float.PositiveInfinity, sustainable = true }.RangeTiles(100f, 150f, 0f, 1f) == VoyageMath.RangeTiles(100f, 150f, 0f, 1f), "Plain electric thrusters keep their old range");
            TickFor(MapComponent_Flooding.UpdateInterval * 4);
            LookAt(map, o, 12f);
            waitFrames = 60;
        }

        private static void AbyssPriority()
        {
            Section("Torque priority and the shaft-driven pump");
            Map map = StartMap_;
            IntVec3 o = abyssDeck.CenterCell;
            List<CompTorque> ship = map.listerBuildings.allBuildingsColonist.Where(b => abyssDeck.Contains(b.Position)).Select(b => b.GetComp<CompTorque>()).Where(c => c != null).ToList();
            CompTorque Find1(string name) => ship.First(c => c.parent.def.defName == name);
            Building reactor = (Building)Find1("DepthRim_MarineReactor").parent;
            reactor.GetComp<CompFlickable>().SwitchIsOn = false;
            CompTorque[] gens = ship.Where(c => c.parent.def.defName == "DepthRim_MarineGenerator").OrderBy(c => c.parent.thingIDNumber).ToArray();
            CompTorque surface = Find1("DepthRim_SurfaceShaft"), sub = Find1("DepthRim_UnderwaterShaft");

            // 5×5 的密閉艙室，圍起來時裡面還是滿的海水
            CellRect room = CellRect.CenteredOn(o + new IntVec3(-5, 0, 5), 2);
            foreach (IntVec3 c in room)
            {
                map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            }
            foreach (IntVec3 c in room.EdgeCells)
            {
                AbyssBuild("DepthRim_PressureHullWall", c, map);
            }
            Building pumpThing = AbyssBuild("DepthRim_TorquePump", room.CenterCell, map);
            CompTorque pump = pumpThing.GetComp<CompTorque>();
            CompFloodPump flood = pumpThing.GetComp<CompFloodPump>();
            ship.Add(pump);
            MapComponent_Flooding flooding = map.Flooding();
            float shareWithWater = AbyssShare(pumpThing);
            Check(flood.DrainedRoom != null && !flooding.IsOpenWater(flood.DrainedRoom) && flood.HasWork, "The sealed compartment starts flooded", flooding.LevelOf(flood.DrainedRoom).ToStringPercent());
            Check(shareWithWater == 0f && !flood.Working && gens.All(g => g.share == 1f), "At equal priority the older generators keep the 2 TD");
            pump.SetPriority(TorquePriority.High);
            Check(pump.share == 1f && gens[0].share == 1f && gens[1].share == 0f && flood.CellsPerSecond == 10f, "High priority: the pump is served first");
            Check(sub.share == 0f && surface.share == 1f, "The 2 TD shaft now lacks torque, the 1 TD shaft is still ready");
            gens[0].SetPriority(TorquePriority.Low);
            Check(gens[0].share == 0f && gens[1].share == 1f, "Low priority goes last");
            gens[0].SetPriority(TorquePriority.Normal);

            MapComponent_Torque.Allocate(ship, c => c == sub);
            Check(pump.share == 1f && sub.share == 0f && pump.netDemand == 5f, "Under way: a high-priority pump takes torque from the propeller", pump.netDemand + " TD wanted");
            pump.priority = TorquePriority.Normal;
            MapComponent_Torque.Allocate(ship, c => c == sub);
            Check(sub.share == 1f && pump.share == 0f && gens.All(g => g.share == 0f), "Under way at equal priority: the propeller comes first");
            pump.priority = TorquePriority.High;
            MapComponent_Torque.Allocate(ship, c => c == surface);
            Check(pump.share == 1f && surface.share == 1f && gens.All(g => g.share == 0f), "Under way: 2 TD covers the pump and one surface shaft");
            pump.SetPriority(TorquePriority.High);

            Find.Selector.ClearSelection();
            Find.Selector.Select(pumpThing, playSound: false);
            Check(pump.CompGetGizmosExtra().OfType<Command_TorquePriority>().Single().Label.Contains(Command_TorquePriority.LabelOf(TorquePriority.High)), "The command shows the current priority",
                pump.CompGetGizmosExtra().OfType<Command_TorquePriority>().Single().Label);
            Check(!Find1("DepthRim_MarineDiesel").CompGetGizmosExtra().OfType<Command_TorquePriority>().Any(), "Engines have no priority command");
            Find.Selector.ClearSelection();
            Check(Scribe.saver.DebugOutputFor(pumpThing).Contains("<torquePriority>High</torquePriority>"), "The priority is saved");

            float before = flooding.LevelOf(flood.DrainedRoom);
            TickFor(MapComponent_Flooding.UpdateInterval * 2);
            float after = flooding.LevelOf(flood.DrainedRoom);
            Check(after < before, "The pump lowers the water without electricity", before.ToStringPercent() + " -> " + after.ToStringPercent());
            TickFor(MapComponent_Flooding.UpdateInterval * 20);
            float share = AbyssShare(pumpThing);
            Check(!flood.HasWork && share == 0f && gens.All(g => g.share == 1f), "Once dry it gives the torque back to the generators", flooding.LevelOf(flood.DrainedRoom).ToStringPercent());
            Info(pump.CompInspectStringExtra().Replace("\n", " | "));
            Check(AbyssDef("DepthRim_TorquePump").GetCompProperties<CompProperties_FloodPump>().cellsPerSecond
                == 5f * AbyssDef("DepthRim_BilgePump").GetCompProperties<CompProperties_FloodPump>().cellsPerSecond, "It pumps five times as fast as a bilge pump");
            Info("Console: " + AbyssDef("DepthRim_Helm").LabelCap);
            LookAt(map, o, 12f);
            waitFrames = 60;
        }

        /// <summary>一艘真的潛艇：電動馬達、噪音、敵艇瞄準、實際航行。</summary>
        private static void AbyssSilentRunning()
        {
            Section("Electric motors, noise and a real voyage");
            PlanetTile home = StartMap_.Tile;
            List<PlanetTile> near = new List<PlanetTile>();
            for (int i = 0; i < home.Layer.TilesCount; i++)
            {
                PlanetTile t = new PlanetTile(i, home.Layer);
                if (OceanRouting.Navigable(t) && !Find.WorldObjects.AnyWorldObjectAt(t) && OceanRouting.Distance(home, t) is int d && d >= 3 && d <= 30)
                {
                    near.Add(t);
                }
            }
            PlanetTile at = near.OrderBy(t => OceanRouting.Distance(home, t)).First();
            WorldObject_Submarine sub = (WorldObject_Submarine)WorldObjectMaker.MakeWorldObject(DefDatabase<WorldObjectDef>.GetNamed("DepthRim_Submarine"));
            sub.Tile = at;
            sub.SetFaction(Faction.OfPlayer);
            Find.WorldObjects.Add(sub);
            sub.InitDepth(DepthTier.Shallow);
            Map map = MapGenerator.GenerateMap(new IntVec3(60, 1, 60), sub, sub.MapGeneratorDef);
            IntVec3 o = map.Center;
            CellRect deck = CellRect.CenteredOn(o, 7);
            AbyssClear(deck, map, DefDatabase<TerrainDef>.GetNamed("DepthRim_HullPlatform"));
            foreach (IntVec3 c in deck)
            {
                map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            }
            foreach (IntVec3 c in deck.EdgeCells)
            {
                AbyssBuild("DepthRim_PressureHullWall", c, map);
            }
            map.Flooding().MarkDry(deck);
            AbyssBuild("DepthRim_Keel", o, map);
            Building shaft = AbyssBuild("DepthRim_UnderwaterShaft", o + new IntVec3(0, 0, -4), map);
            Building helm = AbyssBuild("DepthRim_Helm", o + new IntVec3(4, 0, 4), map);
            Building gen = AbyssBuild("DepthRim_MarineGenerator", o + new IntVec3(0, 0, 4), map);
            Building diesel = AbyssBuild("DepthRim_MarineDiesel", o + new IntVec3(-5, 0, 0), map);
            Building[] motors = { AbyssBuild("DepthRim_MarineMotor", o + new IntVec3(4, 0, -1), map), AbyssBuild("DepthRim_MarineMotor", o + new IntVec3(5, 0, -1), map) };
            Building battery = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Battery), o + new IntVec3(3, 0, 1), map);
            battery.SetFaction(Faction.OfPlayer);
            Building battery2 = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Battery), o + new IntVec3(4, 0, 1), map);
            battery2.SetFaction(Faction.OfPlayer);
            foreach (IntVec3 c in deck.ContractedBy(1))
            {
                GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.PowerConduit), c, map).SetFaction(Faction.OfPlayer);
            }
            battery.GetComp<CompPowerBattery>().SetStoredEnergyPct(1f);
            battery2.GetComp<CompPowerBattery>().SetStoredEnergyPct(1f);
            AbyssDiver(map, o + new IntVec3(2, 0, 0));
            MapComponent_PileNetwork.For(map).MarkDirty();
            // 原版每個畫面才重建電網，這裡整段在同一個畫面裡跑完
            map.powerNetManager.UpdatePowerNetsAndConnections_First();
            TickFor(1500);
            CompTorque m = motors[0].GetComp<CompTorque>();
            CompPowerTrader mp = motors[0].GetComp<CompPowerTrader>();
            Check(m.onShip && motors.All(x => x.GetComp<CompPowerTrader>().PowerOn), "The motors are aboard and powered");
            Check(AbyssShare(shaft) == 1f && m.load == 0f && Mathf.Abs(mp.PowerOutput + 50f) < 0.1f, "Alongside, motors idle at 50 W but the shaft is ready", mp.PowerOutput + " W");
            Check(AbyssShare(gen) == 0f, "Motors do not drive generators");
            Check(ShipNoise.Of(map) == 0f, "Stopped on batteries the submarine is silent", ShipNoise.Of(map).ToString());

            // 敵艇瞄準：6 格外
            PlanetTile foe = near.Where(t => OceanRouting.Distance(at, t) == 6).DefaultIfEmpty(near.Last()).First();
            WorldObject_EnemyTorpedoBoat boat = (WorldObject_EnemyTorpedoBoat)WorldObjectMaker.MakeWorldObject(DefDatabase<WorldObjectDef>.GetNamed("DepthRim_EnemyTorpedoBoat"));
            boat.Tile = foe;
            EnemyTorpedoBoatUtility.TryFindFaction(out Faction hostile);
            boat.SetFaction(hostile);
            Find.WorldObjects.Add(boat);
            WorldObjectComp_MissileBase site = boat.GetComponent<WorldObjectComp_MissileBase>();
            List<MapParent> Targets() => (List<MapParent>)HarmonyLib.AccessTools.Method(typeof(WorldObjectComp_MissileBase), "FindTargetsInRange").Invoke(site, new object[] { site.BuildFireConfig() });
            Info("Boat at " + OceanRouting.Distance(foe, at) + " tiles from the submarine, " + OceanRouting.Distance(foe, home) + " from the base");
            Check(!Targets().Contains(sub), "A boat 6 tiles away cannot find the silent submarine");
            diesel.GetComp<CompRefuelable>().Refuel(100f);
            Check(ShipNoise.Of(map) == 3f && Targets().Contains(sub), "With the diesel running it can", ShipNoise.Of(map).ToString());
            if (OceanRouting.Distance(foe, home) <= 10)
            {
                Check(Targets().Contains(StartMap_.Parent), "The fixed base is always a target");
            }
            Check(BoardingUtility.RaidableOceanMap(map), "A running diesel draws boarding raids");
            Check(AbyssShare(gen) == 1f, "The diesel drives the generator");
            Check(!ShipNoise.Audible(5f, 3f, false, DepthTier.Shallow, DepthTier.Deep) && ShipNoise.Audible(5f, 3f, false, DepthTier.Deep, DepthTier.Deep) && ShipNoise.Audible(10f, 0f, true, DepthTier.Deep, DepthTier.Deep),
                "The thermocline hides engine noise, active sonar gives it away");
            boat.Destroy();
            diesel.GetComp<CompFlickable>().SwitchIsOn = false;
            Check(ShipNoise.Of(map) == 0f && !BoardingUtility.RaidableOceanMap(map), "Switched off, it is silent again");

            // 真的出航：關掉引擎，靠電動馬達
            PileNetwork net = MapComponent_PileNetwork.For(map).NetworkContaining(helm);
            net.InvalidateSurvey();
            TransferEstimate estimate = TransferEstimate.For(net.Survey, -1);
            Check(estimate.maxDistance >= 0 && estimate.maxDistance < SubmarineEnergyWorker.MaxRangeTiles, "The batteries limit the range on motors", estimate.maxDistance + " tiles");
            PlanetTile dest = near.Where(t => OceanRouting.Distance(at, t) == 2).DefaultIfEmpty(near.Last()).First();
            sub.BeginFlight(at, dest, 2500, 2500, 20000, 0f, helm);
            float stored = battery.GetComp<CompPowerBattery>().StoredEnergy + battery2.GetComp<CompPowerBattery>().StoredEnergy;
            float p0 = sub.Progress;
            TickFor(3000);
            float used = stored - battery.GetComp<CompPowerBattery>().StoredEnergy - battery2.GetComp<CompPowerBattery>().StoredEnergy;
            Check(sub.InFlight && !sub.Stalled && sub.currentThrust == 14f && sub.ThrustFraction == 1f && sub.Progress > p0, "The submarine sails on motors alone", p0.ToStringPercent() + " -> " + sub.Progress.ToStringPercent());
            Check(m.load == 1f && Mathf.Abs(mp.PowerOutput + 1000f) < 0.1f, "Under way each motor draws 1000 W", mp.PowerOutput + " W, " + used.ToString("0") + " Wd used");
            Check(Mathf.Abs(ShipNoise.Of(map) - 2f) < 0.01f, "Two motors and a propeller make 2 noise", ShipNoise.Of(map).ToString());
            Info(sub.GetInspectString().Replace("\n", " | "));
            Info(m.CompInspectStringExtra().Replace("\n", " | "));

            diesel.GetComp<CompFlickable>().SwitchIsOn = true;
            TickFor(120);
            Check(m.load == 0f && Mathf.Abs(mp.PowerOutput + 50f) < 0.1f && !sub.Stalled, "With the diesel back on the motors rest", mp.PowerOutput + " W");
            motors[0].GetComp<CompFlickable>().SwitchIsOn = false;
            motors[1].GetComp<CompFlickable>().SwitchIsOn = false;
            gen.GetComp<CompTorque>().SetPriority(TorquePriority.High);
            TickFor(120);
            float stuck = sub.Progress;
            TickFor(600);
            Check(sub.Stalled && Mathf.Abs(sub.Progress - stuck) < 0.0001f, "Equipment put ahead of the propeller really stops the ship", stuck.ToStringPercent());
            gen.GetComp<CompTorque>().SetPriority(TorquePriority.Normal);
            TickFor(600);
            Check(!sub.Stalled && sub.Progress > stuck, "Back at normal priority it sails on", sub.Progress.ToStringPercent());
            battery.GetComp<CompPowerBattery>().SetStoredEnergyPct(0f);
            battery2.GetComp<CompPowerBattery>().SetStoredEnergyPct(0f);
            diesel.GetComp<CompFlickable>().SwitchIsOn = false;
            motors[0].GetComp<CompFlickable>().SwitchIsOn = true;
            motors[1].GetComp<CompFlickable>().SwitchIsOn = true;
            TickFor(600);
            Check(sub.Stalled && !mp.PowerOn, "Dead batteries stop a ship on motors");
            motors[0].GetComp<CompFlickable>().SwitchIsOn = false;
            motors[1].GetComp<CompFlickable>().SwitchIsOn = false;
            TickFor(60);
            net.InvalidateSurvey();
            Check(TransferEstimate.For(net.Survey, -1).maxDistance < 1, "Without thrust there is no range", TransferEstimate.For(net.Survey, -1).maxDistance.ToString());
            sub.StopHere();
            Current.Game.CurrentMap = StartMap_;
            sub.Destroy();
            Check(!Find.Maps.Contains(map), "The test submarine is gone");
        }

        private static void AbyssDrilling()
        {
            Section("Heavy oil and flammable ice");
            ScreenshotTaker.TakeNonSteamShot("DepthRim_Abyss_Engines");
            Map map = StartMap_;
            foreach (Thing t in abyssDeck.Cells.SelectMany(c => c.GetThingList(map)).Distinct().ToList())
            {
                if (t is Building)
                {
                    t.Destroy();
                }
            }
            AbyssClear(abyssDeck, map, DefDatabase<TerrainDef>.GetNamed("DepthRim_Seabed_Sand"));
            IntVec3 o = abyssDeck.CenterCell;
            ThingDef rigDef = AbyssDef("DepthRim_OilRig");
            PlaceWorker onSeabed = rigDef.PlaceWorkers.OfType<PlaceWorker_OnSeabed>().Single();
            Check(onSeabed.AllowsPlacing(rigDef, o, Rot4.North, map).Accepted, "The rig can stand on the seabed");
            Building rig = AbyssBuild("DepthRim_OilRig", o + new IntVec3(-5, 0, 0), map);
            CompOilRig comp = rig.GetComp<CompOilRig>();
            Check(!comp.Working, "It does not run without power and steel");
            comp.Advance(1f);
            Check(comp.DrillProgress == 0f, "No steel, no drilling", comp.DrillProgress.ToString());
            CompRefuelable steel = rig.GetComp<CompRefuelable>();
            steel.Refuel(150f);
            comp.Advance(10f);
            Check(Mathf.Abs(comp.DrillProgress - 0.5f) < 0.001f && steel.Fuel < 0.01f, "150 steel drills half way", comp.DrillProgress + " left " + steel.Fuel);
            steel.Refuel(150f);
            comp.Advance(10f);
            Check(comp.ReachedOil, "300 steel reaches the oil");
            Check(comp.OutputPerDay == 60f, "60 a day without a station", comp.OutputPerDay.ToString());
            comp.Advance(1f);
            int oil = map.listerThings.ThingsOfDef(AbyssDef("DepthRim_HeavyOil")).Sum(t => t.stackCount);
            Check(oil == 60, "One day yields 60 heavy oil", oil.ToString());

            Building station = AbyssBuild("DepthRim_DrillStation", o + new IntVec3(1, 0, 0), map);
            CompPowerTrader power = station.GetComp<CompPowerTrader>();
            power.PowerOn = true;
            Check(comp.OutputPerDay == 75f, "A powered station adds 25%", comp.OutputPerDay.ToString());
            for (int i = 0; i < 5; i++)
            {
                AbyssBuild("DepthRim_DrillPipe", o + new IntVec3(3 + i, 0, 0), map);
            }
            float efficiency = station.GetStatValue(DefDatabase<StatDef>.GetNamed("DepthRim_DrillControlEfficiency"));
            Check(Mathf.Abs(efficiency - 2f) < 0.001f, "Four pipes at most: 200% efficiency", efficiency.ToString());

            // 可燃冰
            Thing ice = GenSpawn.Spawn(AbyssDef("DepthRim_MethaneIce"), o + new IntVec3(0, 0, 5), map);
            ice.stackCount = 40;
            CompMethaneIce iceComp = ice.TryGetComp<CompMethaneIce>();
            DepthTier tier = FloodingUtility.DepthTierOf(map);
            Check(iceComp.UnderPressure == (tier >= DepthTier.Thermocline), "Pressure keeps it solid only below the shallows", tier + " " + iceComp.UnderPressure);
            Info("Melt rate here: " + iceComp.MeltPerDay.ToString("0.00") + " per day at " + ice.AmbientTemperature.ToString("0.0") + " C");
            iceComp.Melt();
            int fuel = (o + new IntVec3(0, 0, 5)).GetThingList(map).Where(t => t.def == ThingDefOf.Chemfuel).Sum(t => t.stackCount);
            Check(ice.Destroyed && fuel == 40, "40 ice melts into 40 chemfuel", fuel.ToString());
            TickFor(MapComponent_Flooding.UpdateInterval * 4);
            LookAt(map, o, 12f);
            waitFrames = 60;
        }

        private static WorldObject_OceanQuestSite AbyssQuest(string defName, float points, out Quest quest)
        {
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamed(defName);
            Slate slate = new Slate();
            slate.Set("points", points);
            Check(def.CanRun(slate, StartMap_), defName + " can run");
            quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            Info(quest.name + ": " + quest.description.ToString().Replace("\n", " / "));
            Check(!quest.description.ToString().Contains("[") && !quest.name.Contains("ERR"), "All quest text is resolved");
            QuestPart_Choice choice = quest.PartsListForReading.OfType<QuestPart_Choice>().FirstOrDefault();
            Check(choice != null && choice.choices.Count > 0, "It offers a reward", choice?.choices.Count.ToString());
            choice?.Choose(choice.choices[0]);
            quest.Accept(null);
            WorldObject_OceanQuestSite site = Find.WorldObjects.AllWorldObjects.OfType<WorldObject_OceanQuestSite>().LastOrDefault(s => !s.Resolved && !s.HasMap);
            Check(site != null && quest.State == QuestState.Ongoing, "Accepting puts the site on the map", quest.State.ToString());
            return site;
        }

        private static Pawn AbyssDiver(Map map, IntVec3 near)
        {
            Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, fixedBiologicalAge: 30f,
                validatorPreGear: x => !x.WorkTypeIsDisabled(WorkTypeDefOf.Construction) && !x.WorkTypeIsDisabled(WorkTypeDefOf.Research) && x.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)));
            GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(near, map, 4), map);
            foreach (string name in new[] { "DepthRim_HeavyDiveSuit" })
            {
                Dress(p, name);
            }
            // 壓力適應不是這裡要測的：當作出發前已經適應好
            float depth = (int)FloodingUtility.DepthTierOf(map);
            PressureAdaptationUtility.Ensure(p, depth)?.SetState(depth, depth);
            Info("Diver: pressure resistance " + p.GetStatValue(DefDatabase<StatDef>.GetNamed("DepthRim_PressureResistance")) + ", breathes " + FloodingPawnEffects.CanBreatheUnderwater(p));
            return p;
        }

        private static void AbyssBlackBox()
        {
            Section("Quest: black box recovery");
            ScreenshotTaker.TakeNonSteamShot("DepthRim_Abyss_Rig");
            WorldObject_BlackBoxSite site = AbyssQuest("DepthRim_Quest_BlackBox", 500f, out Quest quest) as WorldObject_BlackBoxSite;
            if (site == null)
            {
                Check(false, "The black box site exists");
                return;
            }
            Map map = GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, site.MapSize, site.def);
            Thing box = site.box;
            Check(box != null && box.Spawned, "The wreck holds the black box");
            CompBlackBox comp = box.TryGetComp<CompBlackBox>();
            Check(box.Position.Roofed(map) && !comp.CanRelease().Accepted, "It is stuck inside and cannot be released there", comp.CanRelease().Reason);
            Pawn diver = AbyssDiver(map, box.Position);
            TickFor(MapComponent_Flooding.UpdateInterval + 1);
            Check(CompBlackBox.TryFindOpenCell(diver, box, out IntVec3 cell), "There is open water to carry it to");
            diver.jobs.StartJob(FloatMenuOptionProvider_BlackBox.CarryJob(box, cell), JobCondition.InterruptForced);
            for (int i = 0; i < 40 && !(box.Spawned && box.Position == cell); i++)
            {
                TickFor(100);
            }
            if (diver.Downed || diver.Dead)
            {
                Info("Diver down: " + diver.health.hediffSet.hediffs.Select(h => h.def.defName + " " + h.Severity.ToString("0.00")).ToCommaList());
            }
            Check(box.Spawned && box.Position == cell, "A diver carries it out", box.PositionHeld + " target " + cell);
            Check(comp.CanRelease().Accepted, "Now it can be released", comp.CanRelease().Reason);
            Check(quest.State == QuestState.Ongoing, "The quest is still ongoing");
            if (comp.CanRelease().Accepted)
            {
                comp.Release();
            }
            Check(quest.State == QuestState.EndedSuccess, "Releasing it completes the quest", quest.State.ToString());
            diver.Destroy();

            // 失敗：黑匣子被毀
            WorldObject_BlackBoxSite second = AbyssQuest("DepthRim_Quest_BlackBox", 500f, out Quest lost) as WorldObject_BlackBoxSite;
            GetOrGenerateMapUtility.GetOrGenerateMap(second.Tile, second.MapSize, second.def);
            second.box.Destroy();
            Check(lost.State == QuestState.EndedFailed, "Losing the box fails the quest", lost.State.ToString());
            WorldObject_BlackBoxSite third = AbyssQuest("DepthRim_Quest_BlackBox", 500f, out Quest late) as WorldObject_BlackBoxSite;
            QuestPart_WorldObjectTimeout timeout = late.PartsListForReading.OfType<QuestPart_WorldObjectTimeout>().Single();
            Check(timeout.State == QuestPartState.Enabled && timeout.TicksLeft >= 15 * GenDate.TicksPerDay - 5, "The time limit is running", timeout.State + " " + timeout.TicksLeft);
            third.Destroy();
            late.End(QuestEndOutcome.Unknown, false);
        }

        private static void AbyssDrillRepair()
        {
            Section("Quest: underwater well repair");
            WorldObject_DrillSite site = AbyssQuest("DepthRim_Quest_DrillRepair", 2000f, out Quest quest) as WorldObject_DrillSite;
            if (site == null)
            {
                Check(false, "The drill site exists");
                return;
            }
            Map map = GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, site.MapSize, site.def);
            DepthTier tier = FloodingUtility.DepthTierOf(map);
            Info("Depth: " + tier + ", flammable ice veins: " + map.listerThings.ThingsOfDef(AbyssDef("DepthRim_MineableMethaneIce")).Count + " cells");
            Check(site.structures.Count == 5 && site.structures.All(b => b.Spawned && b.HitPoints < b.MaxHitPoints), "Wellhead, three pipes and station, all damaged", site.structures.Count.ToString());
            Check(!site.CanRestart().Accepted, "It cannot be restarted before the repair", site.CanRestart().Reason);
            Check(site.ShouldRemoveMapNow(out _), "The quest buildings alone do not keep the map");
            Building station = site.Station;
            Pawn diver = AbyssDiver(map, station.InteractionCell);
            TickFor(MapComponent_Flooding.UpdateInterval + 1);
            WorkGiver_Repair repair = (WorkGiver_Repair)DefDatabase<WorkGiverDef>.GetNamed("Repair").Worker;
            Check(repair.HasJobOnThing(diver, site.Wellhead, true), "Ordinary repair works on the site", JobFailReason.HaveReason ? JobFailReason.Reason : null);
            Thing component = ThingMaker.MakeThing(ThingDefOf.ComponentIndustrial);
            component.stackCount = 2;
            GenSpawn.Spawn(component, diver.Position, map);
            Job job = JobMaker.MakeJob(DrillingDefOf.DepthRim_RepairWithComponent, station, component);
            job.count = 1;
            diver.jobs.StartJob(job, JobCondition.InterruptForced);
            for (int i = 0; i < 40 && station.HitPoints < station.MaxHitPoints; i++)
            {
                TickFor(100);
            }
            Check(station.HitPoints == station.MaxHitPoints, "One component fully repairs the station");
            int left = map.listerThings.ThingsOfDef(ThingDefOf.ComponentIndustrial).Sum(t => t.stackCount) + (diver.carryTracker.CarriedThing?.def == ThingDefOf.ComponentIndustrial ? diver.carryTracker.CarriedThing.stackCount : 0);
            Check(left == 1, "It uses exactly one component", left.ToString());
            foreach (Building b in site.structures)
            {
                b.HitPoints = b.MaxHitPoints;
            }
            Check(site.CanRestart().Accepted, "Fully repaired, it can be restarted", site.CanRestart().Reason);
            WorkGiverDef giver = DefDatabase<WorkGiverDef>.GetNamed("DepthRim_RestartDrill");
            Check(giver.workType == WorkTypeDefOf.Research && ((WorkGiver_Scanner)giver.Worker).HasJobOnThing(diver, station), "Restarting is research work");
            Job restart = ((WorkGiver_Scanner)giver.Worker).JobOnThing(diver, station);
            diver.jobs.StartJob(restart, JobCondition.InterruptForced);
            // 重裝潛水服走得慢，修理時又可能站在控制站的另一側：先等走到操作位置，再算工作
            IntVec3 from = diver.Position;
            int walk = 0;
            for (; walk < 3000 && diver.Position != station.InteractionCell && diver.CurJobDef == restart.def; walk++)
            {
                TickFor(1);
            }
            Info("Restart: walked " + walk + " ticks from " + from + " to " + diver.Position + ", station " + station.InteractionCell + ", " + diver.GetStatValue(StatDefOf.MoveSpeed).ToString("0.00") + " cells/s, job "
                + diver.CurJobDef?.defName + (diver.MentalStateDef != null ? ", " + diver.MentalStateDef.defName : "") + (diver.Downed ? ", downed" : ""));
            TickFor(300);
            Check(site.restartWorkDone > 0f, "A diver works on the restart", site.restartWorkDone.ToString("0"));
            site.DoRestartWork(WorldObject_DrillSite.RestartWork * 0.35f - site.restartWorkDone);
            Check(site.raidDone, "Pirates come part way through at high points");
            // 只等到襲擊者下艇：再放他們打下去，潛水員可能被打死，地點沒人就會移除、任務失敗
            List<Pawn> raiders = new List<Pawn>();
            for (int i = 0; i < 90 && raiders.Count == 0; i++)
            {
                TickFor(10);
                raiders = map.mapPawns.AllPawnsSpawned.Where(p => p.HostileTo(Faction.OfPlayer)).ToList();
            }
            Info("Raiders on the map: " + raiders.Count);
            Check(raiders.Count > 0 || map.listerThings.AllThings.Any(t => t is Building_BoardingCraft), "The raid arrives");
            Check(!site.CanRestart().Accepted, "The restart waits until they are driven off", site.CanRestart().Reason);
            foreach (Thing t in map.listerThings.AllThings.Where(t => t is Building_BoardingCraft || (t is Pawn p && p.HostileTo(Faction.OfPlayer))).ToList())
            {
                t.Destroy();
            }
            foreach (Pawn p in map.mapPawns.AllPawnsSpawned.Where(p => p.HostileTo(Faction.OfPlayer)).ToList())
            {
                p.Destroy();
            }
            foreach (Building b in site.structures)
            {
                b.HitPoints = b.MaxHitPoints;
            }
            Check(site.CanRestart().Accepted, "Driven off, the work can go on", site.CanRestart().Reason);
            site.DoRestartWork(WorldObject_DrillSite.RestartWork);
            Check(quest.State == QuestState.EndedSuccess, "Finishing the restart completes the quest", quest.State.ToString());
            Check(site.structures.Where(b => b.Spawned).All(b => b.Faction == site.client) && site.Station.Faction == site.client, "The well goes back to the client faction");
            AbyssDiver(map, station.InteractionCell);
            LookAt(map, station.Position, 14f);
            waitFrames = 60;
        }

        /// <summary>截圖在這一格畫面結束時才擷取，所以和移除地圖分成兩步。</summary>
        private static void AbyssShotSite()
        {
            ScreenshotTaker.TakeNonSteamShot("DepthRim_Abyss_DrillSite");
            waitFrames = 5;
        }

        private static void AbyssCleanup()
        {
            Section("Abyss content: clean up");
            Map map = StartMap_;
            foreach (Map m in Find.Maps.Where(m => m.Parent is WorldObject_OceanQuestSite).ToList())
            {
                foreach (Pawn p in m.mapPawns.AllPawnsSpawned.ToList())
                {
                    p.Destroy();
                }
                MapParent parent = m.Parent;
                Current.Game.DeinitAndRemoveMap(m, false);
                parent.Destroy();
            }
            foreach (Thing t in abyssDeck.Cells.SelectMany(c => c.GetThingList(map)).Distinct().Where(t => t is Building || t.def.category == ThingCategory.Item).ToList())
            {
                t.Destroy();
            }
            Check(!Find.WorldObjects.AllWorldObjects.Any(o => o is WorldObject_OceanQuestSite), "No quest site is left");
        }
    }
}
