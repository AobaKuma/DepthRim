using DepthRim;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Verse;

namespace DepthRim_AutoTest
{
    /// <summary>
    /// 只在以 -depthrimautotest 啟動時作用（run_autotest.ps1 會加上 -quicktest 與隔離的 -savedatafolder）。
    /// 把 quick test 的墜毀劇本換成「深淵逃亡」（DepthRim_HuntedCrew），逐步檢查後寫報告並關閉遊戲。做法比照 DMSE.AutoTest。
    /// Only acts with -depthrimautotest. Replaces the quick test game with Hunted from Orbit, runs the checks step by step,
    /// writes a report and quits.
    /// </summary>
    public class AutoTestMod : Mod
    {
        public AutoTestMod(ModContentPack content) : base(content)
        {
            if (!AutoTest.Active)
            {
                return;
            }
            AutoTest.Init();
            Harmony harmony = new Harmony("DepthRim.AutoTest");
            harmony.Patch(AccessTools.Method(typeof(Log), nameof(Log.Error), new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(AutoTest), nameof(AutoTest.LogErrorPrefix)));
            harmony.Patch(AccessTools.Method(typeof(Log), nameof(Log.Warning), new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(AutoTest), nameof(AutoTest.LogWarningPrefix)));
            harmony.Patch(AccessTools.Method(typeof(Pawn), nameof(Pawn.SetFaction)),
                prefix: new HarmonyMethod(typeof(AutoTest), nameof(AutoTest.SetFactionPrefix)));
            AutoTest.PatchDiagnostics(harmony);
            // 惡劣海況會隨機把海面地圖上艙外的人沖走（DepthRim 既有機制，VoyageOverboard），讓測試結果看天氣：這裡關掉，那個機制不是這裡測的
            harmony.Patch(AccessTools.Method(typeof(DepthRim.MapComponent_RoughSeaOverboard), nameof(DepthRim.MapComponent_RoughSeaOverboard.MapComponentTick)),
                prefix: new HarmonyMethod(typeof(AutoTest), nameof(AutoTest.SkipPrefix)));
            harmony.Patch(AccessTools.Method(typeof(Root_Play), nameof(Root_Play.SetupForQuickTestPlay)),
                prefix: new HarmonyMethod(typeof(AutoTest), nameof(AutoTest.SetupPrefix)));
        }
    }

    public class AutoTestGameComponent : GameComponent
    {
        public AutoTestGameComponent(Game game)
        {
        }

        public override void GameComponentUpdate()
        {
            if (AutoTest.Active)
            {
                AutoTest.Update();
            }
        }

        /// <summary>遊戲速度不存檔，讀檔後會以正常速度跑：第一格畫面之前就暫停，存檔前後的比對才不會差幾個 tick。</summary>
        public override void LoadedGame()
        {
            if (AutoTest.Active)
            {
                Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            }
        }

        public override void GameComponentTick()
        {
            if (!AutoTest.Active)
            {
                return;
            }
            if (Find.TickManager.TicksGame % 250 == 0)
            {
                AutoTest.CalmSeaSurface();
            }
            if (Find.TickManager.TicksGame % 60 == 0)
            {
                AutoTest.RecordCrewTrail();
            }
        }
    }

    /// <summary>
    /// 測試步驟依序在 <see cref="Steps"/> 裡；每一步在不同的 frame 跑，中間讓遊戲處理長事件（地圖生成等）。
    /// 新的里程碑在 partial class 的其他檔案裡加步驟，再加進 <see cref="Steps"/>。
    /// </summary>
    public static partial class AutoTest
    {
        private const string ScenarioDefName = "DepthRim_HuntedCrew";
        private const int DefaultTimeoutMinutes = 15;

        public static bool Active => GenCommandLine.CommandLineArgPassed("depthrimautotest");

        private static readonly Stopwatch clock = new Stopwatch();
        private static readonly object reportLock = new object();
        private static readonly StringBuilder body = new StringBuilder();
        private static readonly List<string> errors = new List<string>();
        private static readonly List<string> warnings = new List<string>();
        private static Timer watchdog;
        private static string reportPath;
        private static string seed;
        private static string only;
        private static string phase = "loading mods";
        private static int passed;
        private static int failed;
        private static int step;
        private static int waitFrames;
        private static int frame;
        private static int quitFrame = -1;
        private static bool finished;

        /// <summary>
        /// 所有步驟：（群組名稱, 動作）。<c>-dronly=群組</c> 只跑那一組（開局步驟一律先跑）。
        /// All steps as (group, action). -dronly=a,b runs only those groups, -dronly=!a runs all but that one (after the start checks).
        /// </summary>
        private static readonly List<(string group, Action run)> Steps = new List<(string, Action)>
        {
            ("start", StartMap),
            ("start", HuntedScenPart),
            // 排在最前面：其他組（netcage、emergence…）都會用 EnsureWreckMap 先把殘骸生成出來，時間一過火也燒完了
            ("wreck", WreckSitePlaced),
            ("wreck", WreckMapGenerate),
            ("wreck", WreckMapChecks),
            ("infostats", InfoStats),
            ("builtin", BuiltinReplacements),
            ("netcage", NetCageTabHealthy),
            ("netcage", NetCageTabShotHealthy),
            ("netcage", NetCageTabTrouble),
            ("netcage", NetCageTabShotTrouble),
            ("netcage", NetCageTabEmpty),
            ("netcage", NetCageTabShotEmpty),
            ("netcage", NetCageRestock),
            ("netcage", NetCageRestockShot),
            ("netcage", NetCageTabCleanup),
            ("divegear", DiveGearRules),
            ("divegear", DiveGearShotDry),
            ("divegear", DiveGearLower),
            ("divegear", DiveGearShotWater),
            ("divegear", DiveGearCleanup),
            ("craftart", CraftArtPlace),
            ("craftart", CraftArtShot),
            ("turbineart", TurbineArtPlace),
            ("turbineart", TurbineArtShot),
            ("turbineart", TurbineWreckPlace),
            ("turbineart", TurbineWreckShot),
            ("ruins", () => RuinsPlace(0)),
            ("ruins", () => RuinsShot(0)),
            ("ruins", () => RuinsPlace(1)),
            ("ruins", () => RuinsShot(1)),
            ("ruins", () => RuinsPlace(2)),
            ("ruins", () => RuinsShot(2)),
            ("flora", FloraPlace),
            ("flora", FloraShot),
            ("flora", ReefPlace),
            ("flora", ReefShot),
            ("flora", FloraWild),
            ("flora", FloraWildView),
            ("flora", FloraWildShot),
            ("flora", FloraWildView),
            ("flora", FloraWildShot),
            ("flora", FloraWildView),
            ("flora", FloraWildShot),
            ("flora", FloraWildView),
            ("flora", FloraWildShot),
            ("flora", FloraCleanup),
            ("emergence", EmergenceGear),
            ("emergence", EmergenceGearShot),
            ("emergence", EmergenceStart),
            ("emergence", EmergenceShotWarning),
            ("emergence", EmergenceSave),
            ("emergence", EmergenceLoaded),
            ("emergence", EmergenceShotLeap),
            ("emergence", EmergenceLanded),
            ("emergence", EmergenceRetreat),
            ("emergence", EmergencePlatformLevel),
            ("abyss", AbyssDefs),
            ("abyss", AbyssTorque),
            ("abyss", AbyssPriority),
            ("abyss", AbyssDrilling),
            ("abyss", AbyssSilentRunning),
            ("abyss", AbyssBlackBox),
            ("abyss", AbyssDrillRepair),
            ("abyss", AbyssShotSite),
            ("abyss", AbyssCleanup),
            ("visitors", VisitorGear),
            ("transport", TransportorDefs),
            ("transport", TransportorDeliver),
            ("transport", TransportorLanded),
            ("seaanimals", SeaAnimalDefs),
            ("seaanimals", SeaAnimalLive),
            ("fishmeat", FishMeat),
            ("gangway", GangwaySetup),
            ("gangway", GangwaySave),
            ("gangway", GangwayLoaded),
            ("level", LevelStart),
            ("level", LevelClassification),
            ("level", LevelRise),
            ("level", LevelWarning),
            ("level", LevelMaxed),
            ("level", LevelFall),
            ("level", LevelSave),
            ("level", LevelLoaded),
            ("lock", LockSurface),
            ("lock", LockSurfaceRaid),
            ("lock", LockShallow),
            ("lock", LockRelease),
            ("gun", GunNeverUnderwater),
            ("gun", GunSurfaceStrike),
            ("gun", GunMissWhenLeaving),
            ("gun", GunSave),
            ("gun", GunLoaded),
            ("caravan", CaravanLock),
            ("caravan", CaravanStrike),
            ("caravan", CaravanAmbush),
            ("caravan", CaravanAmbushed),
            ("caravan", CaravanRefuge),
            ("caravan", CaravanRefuged),
            ("caravan", CaravanRefugeLoaded),
            ("caravan", CaravanCleanup),
            ("ruin", RuinResearchGate),
            ("ruin", RuinDiscover),
            ("ruin", RuinMap),
            ("ruin", RuinDecode),
            ("ruin", RuinLoaded),
            ("pursuit", VanillaPursuitDisabled),
            ("starship", StarshipQuestGiven),
            ("starship", StarshipHangarMap),
            ("starship", StarshipNavCore),
            ("starship", StarshipStartup),
            ("starship", StarshipFacility),
            ("mechhive", MechhiveCrashSite),
            ("mechhive", MechhiveCrashMap),
            ("mechhive", MechhiveSubstructure),
            ("mechhive", MechhiveHuntEnd),
            ("mechhive", MechhiveLoaded),
        };

        /// <summary><c>-dronly</c>：一個群組、逗號分隔的多個群組，或 <c>!群組</c>（除了它以外全部）。</summary>
        private static bool Selected(string group)
        {
            string[] parts = only.Split(',');
            return parts.All(p => p.StartsWith("!")) ? !parts.Contains("!" + group) : parts.Contains(group);
        }

        public static void Init()
        {
            clock.Start();
            reportPath = GenCommandLine.TryGetCommandLineArg("drreport", out string path) && !path.NullOrEmpty()
                ? path
                : Path.Combine(GenFilePaths.SaveDataFolderPath, "DepthRim_AutoTest_Report.txt");
            seed = GenCommandLine.TryGetCommandLineArg("drseed", out string s) && !s.NullOrEmpty() ? s : "depthrimautotest";
            only = GenCommandLine.TryGetCommandLineArg("dronly", out string o) && !o.NullOrEmpty() ? o.ToLowerInvariant() : null;
            int minutes = GenCommandLine.TryGetCommandLineArg("drtimeout", out string m) && int.TryParse(m, out int parsed) ? parsed : DefaultTimeoutMinutes;
            watchdog = new Timer(_ =>
            {
                Info("Timed out after " + minutes + " minutes in phase \"" + phase + "\".");
                failed++;
                WriteReport();
                Environment.Exit(2);
            }, null, TimeSpan.FromMinutes(minutes), Timeout.InfiniteTimeSpan);
            WriteReport();
        }

        public static void LogErrorPrefix(string text)
        {
            lock (reportLock)
            {
                errors.Add("[" + phase + "] " + text);
            }
        }

        public static bool SkipPrefix() => false;

        /// <summary>殖民者被換到別的派系時，記下呼叫堆疊（找出是哪個原版事件帶走了人）。</summary>
        public static void SetFactionPrefix(Pawn __instance, Faction newFaction)
        {
            if (__instance.Faction == Faction.OfPlayer && newFaction != Faction.OfPlayer && __instance.RaceProps.Humanlike)
            {
                string trace = string.Join("\n", new StackTrace(1).ToString().Split('\n').Take(14));
                Info("Colonist " + __instance.LabelShort + " changed faction to " + newFaction?.Name + " in phase \"" + phase + "\":\n" + trace);
            }
        }

        public static void LogWarningPrefix(string text)
        {
            lock (reportLock)
            {
                warnings.Add("[" + phase + "] " + text);
            }
        }

        /// <summary>
        /// 取代 <see cref="Root_Play.SetupForQuickTestPlay"/>：用「深淵逃亡」生成世界。隨機開局格由 DepthRim 的
        /// <c>Patch_SubmarineStart_RandomTile</c> 換成淺海正上方的地表格，建立據點前再由潛艇開局換成海洋格。
        /// </summary>
        public static bool SetupPrefix()
        {
            ScenarioDef scenarioDef = DefDatabase<ScenarioDef>.GetNamedSilentFail(ScenarioDefName);
            if (scenarioDef == null)
            {
                Check(false, "Scenario " + ScenarioDefName + " is loaded");
                Finish();
                return true;
            }
            try
            {
                phase = "world generation";
                Current.ProgramState = ProgramState.Entry;
                Game.ClearCaches();
                Current.Game = new Game();
                Current.Game.InitData = new GameInitData();
                Current.Game.Scenario = scenarioDef.scenario.CopyForEditing();
                Find.Scenario.PreConfigure();
                Current.Game.storyteller = new Storyteller(StorytellerDefOf.Cassandra, DifficultyDefOf.Rough);
                Current.Game.World = WorldGenerator.GenerateWorld(0.3f, seed, OverallRainfall.Normal, OverallTemperature.Normal, OverallPopulation.Normal, LandmarkDensity.Normal);
                ChooseStartInOpenSea();
                Find.GameInitData.mapSize = 250;
                Find.GameInitData.startedFromEntry = true;
                phase = "starting pawns";
                Find.Scenario.PostIdeoChosen();
                phase = "map generation";
            }
            catch (Exception ex)
            {
                Check(false, "Game setup in phase \"" + phase + "\"", ex.ToString());
                WriteReport();
                throw;
            }
            return false;
        }

        public static void Update()
        {
            frame++;
            if (quitFrame >= 0)
            {
                if (frame - quitFrame > 240)
                {
                    Environment.Exit(failed == 0 ? 0 : 1);
                }
                return;
            }
            if (finished || Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null || LongEventHandler.AnyEventNowOrWaiting)
            {
                return;
            }
            if (waitFrames > 0)
            {
                waitFrames--;
                // 等畫面的時候不能讓時間前進
                Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
                return;
            }
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            string previous = step > 0 ? Steps[step - 1].group : null;
            while (step < Steps.Count && only != null && Steps[step].group != "start" && !Selected(Steps[step].group))
            {
                step++;
            }
            if (previous != null && (step >= Steps.Count || Steps[step].group != previous))
            {
                RemoveLeftoverColonists(previous);
            }
            if (step >= Steps.Count)
            {
                Finish();
                return;
            }
            try
            {
                Steps[step].run();
            }
            catch (Exception ex)
            {
                Check(false, "Step " + step + " (" + phase + ") ran without an exception", ex.ToString());
                Finish();
                return;
            }
            step++;
            waitFrames = Math.Max(waitFrames, 5);
            WriteReport();
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>開局地圖：海洋層上的玩家家園。</summary>
        private static Map StartMap_ => Find.Maps.FirstOrDefault(m => m.IsPlayerHome && OceanRouting.IsOcean(m.Tile));

        private static void TickFor(int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                Find.TickManager.DoSingleTick();
            }
        }

        // ---------------------------------------------------------------- report

        private static void Check(bool ok, string what, string detail = null)
        {
            lock (reportLock)
            {
                if (ok)
                {
                    passed++;
                }
                else
                {
                    failed++;
                }
                body.AppendLine((ok ? "PASS  " : "FAIL  ") + what + (detail.NullOrEmpty() ? "" : "   [" + detail + "]"));
            }
        }

        private static void Info(string text)
        {
            lock (reportLock)
            {
                body.AppendLine("      " + text);
            }
        }

        private static void Section(string name)
        {
            phase = name;
            lock (reportLock)
            {
                body.AppendLine();
                body.AppendLine("== " + name);
            }
        }

        private static void Finish()
        {
            if (finished)
            {
                return;
            }
            finished = true;
            phase = "finished";
            List<string> ours = errors.Where(IsOurs).ToList();
            Check(ours.Count == 0, "No errors from DepthRim, DMSE or FFF", ours.Count.ToString());
            WriteReport();
            watchdog?.Dispose();
            quitFrame = frame;
            try
            {
                Root.Shutdown();
            }
            catch (Exception)
            {
                Environment.Exit(failed == 0 ? 0 : 1);
            }
        }

        private static bool IsOurs(string error)
        {
            string[] markers = { "DepthRim", "DMSE", "Fortified", "[FFF]", "HuntedCrew", "OrbitalHunters", "WreckedPlatform" };
            return markers.Any(m => error.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static void WriteReport()
        {
            lock (reportLock)
            {
                StringBuilder text = new StringBuilder();
                text.AppendLine("DepthRim auto test - Hunted from Orbit (" + ScenarioDefName + ")");
                text.AppendLine("Written " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ", " + clock.Elapsed.TotalSeconds.ToString("0") + " s after mod load, world seed \"" + seed + "\""
                    + (only != null ? ", only \"" + only + "\"" : ""));
                text.AppendLine((finished ? "FINISHED" : "IN PROGRESS (phase: " + phase + ")") + " - " + passed + " passed, " + failed + " failed, "
                    + errors.Count + " errors and " + warnings.Count + " warnings logged");
                text.Append(body);
                text.AppendLine();
                text.AppendLine("== Errors logged (" + errors.Count + ")");
                foreach (string error in errors)
                {
                    text.AppendLine((IsOurs(error) ? "OURS  " : "      ") + error.Replace("\n", "\n      "));
                }
                text.AppendLine();
                text.AppendLine("== Warnings logged (" + warnings.Count + ")");
                foreach (string warning in warnings)
                {
                    text.AppendLine((IsOurs(warning) ? "OURS  " : "      ") + warning.Replace("\n", "\n      "));
                }
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
                    File.WriteAllText(reportPath, text.ToString(), new UTF8Encoding(false));
                }
                catch (Exception)
                {
                }
            }
        }
    }
}
