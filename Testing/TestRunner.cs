using System;
using System.Collections.Generic;
using System.Linq;

namespace MDSM.Testing;

internal static class TestRunner
{
    private static readonly Dictionary<string, Func<int>> Suites = new(StringComparer.Ordinal)
    {
        ["--self-test"] = () => PrototypeChecks.Run(),
        ["--fast-test"] = () => PrototypeChecks.Run(fastOnly: true),
        ["--graphics-test"] = () => GraphicsTestSuite.Run(),
        ["--infinite-graphics-test"] = InfiniteGraphicsChecks.Run,
        ["--legacy-smoke-test"] = LegacySmokeChecks.Run,
        // Focused CPU suites
        ["--audio-test"] = AudioChecks.Run,
        ["--architecture-test"] = ArchitectureRefactorChecks.Run,
        ["--advanced-processing-test"] = AdvancedProcessingChecks.Run,
        ["--battery-bank-test"] = Wrap(BatteryBankChecks.Run),
        ["--bed-sleep-test"] = BedSleepChecks.Run,
        ["--biome-blend-test"] = BiomeBlendChecks.Run,
        ["--boat-test"] = Wrap(BoatChecks.Run),
        ["--bobbing-test"] = ClassicBobbingChecks.Run,
        ["--coastal-test"] = Wrap(CoastalChecks.Run),
        ["--collision-test"] = CollisionUpdateChecks.Run,
        ["--collision-repro"] = Wrap(CollisionUpdateChecks.Diagnose),
        ["--command-test"] = CommandChecks.Run,
        ["--completion-test"] = CompletionChecks.Run,
        ["--compression-test"] = CompressionChecks.Run,
        ["--content-registration-test"] = Wrap(ContentRegistrationChecks.Run),
        ["--crafting-test"] = CraftingChecks.Run,
        ["--cubic-test"] = CubicChunkChecks.Run,
        ["--deep-progression-test"] = DeepProgressionChecks.Run,
        ["--depth-heat-test"] = DepthHeatChecks.Run,
        ["--subterranean-bundle-test"] = SubterraneanBundleChecks.Run,
        ["--dev-features-test"] = DevFeaturesChecks.Run,
        ["--cubic-descent-test"] = CubicChunkChecks.RunDescent,
        ["--cubic-descent-graphics-test"] = CubicDescentGraphicsChecks.Run,
        ["--creative-category-test"] = Wrap(() => { CreativeCategoryChecks.Cpu(); Console.WriteLine("PASS: Creative category coverage and layout."); }),
        ["--domestic-cable-test"] = Wrap(DomesticCableChecks.Run),
        ["--door-test"] = DoorChecks.Run,
        ["--drop-control-test"] = DropControlChecks.Run,
        ["--dungeon-test"] = GenerationBalanceChecks.Run,
        ["--electrical-test"] = ElectricalChecks.Run,
        ["--exploration-test"] = ExplorationChecks.Run,
        ["--fluid-test"] = BetaFluidChecks.Run,
        ["--gameplay-refinement-test"] = GameplayRefinementChecks.Run,
        ["--generation-balance-test"] = GenerationBalanceChecks.Run,
        ["--geology-test"] = GeologicalRockChecks.Run,
        ["--glass-construction-test"] = Wrap(GlassConstructionChecks.Run),
        ["--hostile-model-test"] = HostileModelChecks.Run,
        ["--hostile-spawn-test"] = HostileSpawnChecks.Run,
        ["--household-test"] = Wrap(HouseholdChecks.Run),
        ["--household-revision-test"] = Wrap(HouseholdRevisionChecks.Run),
        ["--forest-bench"] = Wrap(WoodFamilyChecks.RunForestBenchmark),
        ["--stream-hitch-bench"] = Wrap(StreamingRegressionChecks.HitchBenchmark),
        ["--ice-test"] = Wrap(IceChecks.Run),
        ["--industrial-test"] = IndustrialChecks.Run,
        ["--industrial-final-test"] = Wrap(IndustrialFinalChecks.Run),
        ["--industrial-repair-test"] = Wrap(IndustrialRepairChecks.Run),
        ["--infinite-integration-test"] = InfiniteIntegrationChecks.Run,
        ["--infinite-water-test"] = InfiniteWaterChecks.Run,
        ["--inventory-icon-test"] = InventoryIconChecks.Run,
        ["--lake-test"] = InfiniteWaterChecks.Run,
        ["--landscape-update-test"] = LandscapeUpdateChecks.Run,
        ["--lighting-test"] = LightingChecks.Run,
        ["--lighting-edit-benchmark"] = OvernightChecks.LightingEdits,
        ["--meat-test"] = Wrap(MeatChecks.Run),
        ["--mob-movement-test"] = MobMovementChecks.Run,
        ["--multiplayer-test"] = MultiplayerChecks.Run,
        ["--multiplayer-graphics-test"] = MultiplayerChecks.RunGraphics,
        ["--network-test"] = NetworkChecks.Run,
        ["--overnight-test"] = OvernightChecks.Run,
        ["--overnight-gameplay-test"] = OvernightGameplayChecks.Run,
        ["--placement-update-test"] = PlacementUpdateChecks.Run,
        ["--playtest-fixes-test"] = Wrap(PlaytestFixesChecks.Run),
        ["--refinement-test"] = RefinementChecks.Run,
        ["--registered-compatibility-test"] = Wrap(() =>
        {
            InventoryChecks.Persistence(); WorldRuleChecks.Migration(); OvernightGameplayChecks.Persistence();
            foreach (var check in CompressionChecks.All) { check.Check(); Console.WriteLine("PASS: " + check.Name); }
            Console.WriteLine("PASS: Registered/legacy save compatibility fixtures.");
        }),
        ["--registered-order-test"] = Wrap(RegisteredOverhaulChecks.DifferentOrder),
        ["--registered-overhaul-test"] = Wrap(RegisteredOverhaulChecks.Run),
        ["--running-boots-test"] = Wrap(() => { RunningBootsChecks.Boots(); Console.WriteLine("PASS: Running Boots recipe, armor, sprint modes and equipment save round-trip."); }),
        ["--sandstone-test"] = SandstoneChecks.Run,
        ["--season-lead-test"] = SeasonLeadChecks.Run,
        ["--shore-crops-test"] = GenerationBalanceChecks.RunShore,
        ["--sign-fire-test"] = SignFireChecks.Run,
        ["--streaming-codec-benchmark"] = Wrap(StreamingRegressionChecks.Benchmark),
        ["--streaming-foundation-test"] = StreamingFoundationChecks.Run,
        ["--streaming-regression-test"] = Wrap(StreamingRegressionChecks.Run),
        ["--structure-test"] = StructureGenerationChecks.Run,
        ["--structure-showcase-test"] = StructureShowcaseChecks.Run,
        ["--surface-lava-test"] = SurfaceLavaPoolChecks.Run,
        ["--support-drops-test"] = SupportDropChecks.Run,
        ["--survival-test"] = ProgressionChecks.Run,
        ["--swimming-test"] = Wrap(() => { WaterChecks.Swimming(); WaterChecks.SurfaceBobbing(); }),
        ["--terrain-balance-test"] = TerrainBalanceChecks.Run,
        ["--torch-test"] = TorchChecks.Run,
        ["--wheat-test"] = WheatFollowChecks.Run,
        ["--wheat-input-test"] = WheatFollowChecks.RunInput,
        ["--wooden-trapdoor-test"] = Wrap(WoodenTrapdoorChecks.Run),
        ["--wool-test"] = Wrap(WoolChecks.Cpu),
        ["--world-rules-test"] = WorldRuleChecks.Run,
        // Focused graphics & audio runtime suites
        ["--audio-graphics-test"] = AudioGraphicsChecks.Run,
        ["--bed-sleep-graphics-test"] = BedSleepGraphicsChecks.Run,
        ["--cactus-fire-test"] = CactusFireChecks.Run,
        ["--capture-menu-panorama"] = MenuPanoramaCapture.Run,
        ["--classic-hud-test"] = ClassicHudChecks.Run,
        ["--coastal-graphics-test"] = CoastalChecks.RunGraphics,
        ["--collision-graphics-test"] = () => CollisionGraphicsChecks.Run(false),
        ["--collision-repro-graphics"] = () => CollisionGraphicsChecks.Run(true),
        ["--command-graphics-test"] = CommandGraphicsChecks.Run,
        ["--door-graphics-test"] = DoorChecks.RunGraphics,
        ["--drop-control-graphics-test"] = DropControlGraphicsChecks.Run,
        ["--held-item-test"] = HeldItemChecks.Run,
        ["--hostile-model-graphics-test"] = HostileModelChecks.RunGraphics,
        ["--industrial-final-graphics-test"] = IndustrialFinalChecks.RunGraphics,
        ["--interface-graphics-test"] = () => InterfaceGraphicsChecks.Run(),
        ["--survival-graphics-test"] = InterfaceGraphicsChecks.RunLegacySuites,
        ["--lighting-graphics-test"] = LightingGraphicsChecks.Run,
        ["--menu-style-test"] = MenuStyleChecks.Run,
        ["--menu-update-test"] = MenuUpdateChecks.Run,
        ["--mob-movement-graphics-test"] = () => GraphicsTestSuite.Run("mobs", "pigs"),
        ["--mob-draw-bench-test"] = MobDrawBenchmark.Run,
        ["--overnight-graphics-test"] = OvernightGraphicsChecks.Run,
        ["--placement-drop-cloud-test"] = PlacementDropCloudChecks.Run,
        ["--registered-benchmark-graphics-test"] = RegisteredBenchmarkChecks.Run,
        ["--registered-overhaul-graphics-test"] = RegisteredGraphicsChecks.Run,
        ["--season-lead-graphics-test"] = SeasonLeadChecks.RunGraphics,
        ["--smooth-lighting-reference"] = () => SmoothLightingChecks.Run(true),
        ["--smooth-lighting-test"] = () => SmoothLightingChecks.Run(),
        ["--streaming-graphics-test"] = StreamingGraphicsChecks.Run,
        ["--visual-polish-graphics-test"] = VisualPolishGraphicsChecks.Run,
        ["--visual-refinement-test"] = VisualRefinementChecks.Run,
        ["--water-graphics-test"] = WaterGraphicsChecks.Run,
        ["--world-rules-graphics-test"] = WorldRuleGraphicsChecks.Run,
        ["--world-soundtrack-test"] = WorldSoundtrackChecks.Run
    };

    private static Func<int> Wrap(Action action) => () => { action(); return 0; };

    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h")
        {
            Console.WriteLine("MDSM Test Runner");
            Console.WriteLine("  --self-test                 Run all CPU regression checks (parallelized)");
            Console.WriteLine("  --fast-test                 Run fast CPU checks (skip slow worldgen/water probes)");
            Console.WriteLine("  --filter <pattern>          Run CPU checks whose name contains <pattern>");
            Console.WriteLine("  --graphics-test [case...]   Run graphics regression suites");
            Console.WriteLine("  --infinite-graphics-test    Run sustained live Infinite profiling");
            Console.WriteLine("  --legacy-smoke-test         Run Legacy (1024x1024) smoke test");
            Console.WriteLine("  --list                      List all registered suite switches");
            return 0;
        }
        if (args[0] == "--list")
        {
            foreach (string key in Suites.Keys.OrderBy(k => k, StringComparer.Ordinal))
                Console.WriteLine(key);
            return 0;
        }
        if (args[0] == "--filter" && args.Length == 2)
            return PrototypeChecks.Run(filter: args[1]);
        if (args[0] == "--graphics-test" && args.Length > 1)
            return GraphicsTestSuite.Run(args[1..]);
        if (args[0] == "--graphics-test-case" && args.Length == 2)
            return GraphicsTestSuite.RunCase(args[1]);
        if (args[0] == "--registered-save-copy-test" && args.Length == 2)
        {
            RegisteredSaveCopyChecks.Run(args[1]);
            return 0;
        }
        if (args[0] is "--finite-world-generation-test" or "--dungeon-generation-probe" or "--overnight-generation-probe"
            or "--traversal-performance-test" or "--lighting-performance-test" or "--compression-benchmark" or "--compression-fixture"
            or "--completion-performance-test" or "--gameplay-performance-test" or "--performance-test")
        {
            Console.Error.WriteLine("Finite-world suites are retired. Use --self-test for Infinite regressions, --infinite-graphics-test for live Infinite profiling, or --legacy-smoke-test to triage Legacy (1024x1024).");
            return 2;
        }
        if (args.Length == 2 && args[1] == "--timings" && args[0] is "--self-test" or "--fast-test")
            return PrototypeChecks.Run(fastOnly: args[0] == "--fast-test", showTimings: true);
        if (args.Length == 1 && Suites.TryGetValue(args[0], out var suite))
        {
            _ = MDSM.ContentModel.RuntimeContent.Catalog.Length;
            return suite();
        }

        Console.Error.WriteLine($"Unknown test switch: {string.Join(' ', args)}. Run with --help or --list.");
        return 2;
    }
}
