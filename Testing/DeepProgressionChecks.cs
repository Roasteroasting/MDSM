using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Worlds.Generation;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class DeepProgressionChecks
{
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static int Run()
    {
        try
        {
            Fast();
            Console.WriteLine("PASS: DeepProgressionChecks (5 deep ores, host-rock variants, tier gating, alloys, 5 gear tiers, armor perks, Bedrock breaking, persistence).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    internal static void Fast()
    {
        OresAndDepthBands();
        OreHostTextureVariants();
        MiningTierGating();
        SmeltingAndElectricAlloying();
        GearStatsCraftingAndHeatTiers();
        ArmorPerksSpeedAndFallImmunity();
        SlowBedrockBreaking();
        ArmorStylesAndPersistence();
        EquipmentTooltips();
        ThcMobIgnition();
    }

    private static void OresAndDepthBands()
    {
        (BlockType Ore, int MinY, int MaxY, string Name)[] bands =
        {
            (DeepContent.TitaniumOre,   -383, -256, "Titanium"),
            (DeepContent.MolybdenumOre, -511, -384, "Molybdenum"),
            (DeepContent.TantalumOre,   -639, -512, "Tantalum"),
            (DeepContent.TungstenOre,   -767, -640, "Tungsten"),
            (DeepContent.HafniumOre,    -895, -768, "Hafnium"),
        };

        var bandLookup = bands.ToDictionary(b => b.Ore, b => (b.MinY, b.MaxY, b.Name));
        var hostRocks = new[] { BlockType.Stone, RockContent.Limestone, RockContent.Slate, RockContent.Granite, RockContent.Basalt, RockContent.Marble };

        // 1. Verify OreDistribution places each deep ore inside ALL 6 natural host rocks strictly within [MinY..MaxY].
        const int seed = 173;
        foreach (var (ore, minY, maxY, name) in bands)
        {
            int midSecY = ((minY + maxY) / 2) >> 4;
            foreach (var host in hostRocks)
            {
                int placed = 0;
                for (long sx = 0; sx < 2; sx++)
                for (long sz = 0; sz < 2; sz++)
                {
                    var coord = new SectionCoord(sx, midSecY, sz);
                    OreDistribution.GenerateSectionOres(
                        seed, coord,
                        (_, _, _) => RockContent.IsNaturalHostRock(host),
                        (lx, ly, lz, generated) =>
                        {
                            if (generated != ore) return;
                            int wy = coord.BlockY + ly;
                            Require(wy >= minY && wy <= maxY, $"{name} Ore generated outside band [{minY}..{maxY}] at Y={wy}.");
                            placed++;
                        });
                }
                Require(placed > 0, $"{name} Ore did not generate inside host rock {host}.");
            }
        }

        // 2. Verify real DeepUndergroundGenerator sections strictly respect every ore depth band.
        var found = new HashSet<BlockType>();
        for (int sy = -64; sy < 0; sy++)
        {
            for (long sx = 0; sx < 2; sx++)
            {
                var coord = new SectionCoord(sx, sy, 0);
                var snap = DeepUndergroundGenerator.GenerateSection(seed, coord, 6);
                for (int ly = 0; ly < 16; ly++)
                {
                    int wy = coord.BlockY + ly;
                    for (int lz = 0; lz < 16; lz++)
                    for (int lx = 0; lx < 16; lx++)
                    {
                        BlockType b = snap.Storage.TypeAt(SectionCoord.LocalIndex(lx, ly, lz));
                        if (bandLookup.TryGetValue(b, out var range))
                        {
                            Require(wy >= range.MinY && wy <= range.MaxY,
                                $"Generated {range.Name} Ore at Y={wy}, outside [{range.MinY}..{range.MaxY}].");
                            found.Add(b);
                        }
                    }
                }
            }
        }
        foreach (var (ore, _, _, name) in bands)
            Require(found.Contains(ore), $"Real DeepUndergroundGenerator scan did not produce {name} Ore.");

        // 3. Bedrock remains solid at y <= -1024.
        for (long x = -128; x <= 128; x += 32)
        for (long z = -128; z <= 128; z += 32)
        {
            Require(DeepUndergroundGenerator.IsBedrock(seed, x, -1024, z), "Bedrock floor missing at Y=-1024.");
            Require(DeepUndergroundGenerator.IsBedrock(seed, x, -1050, z), "Bedrock floor missing below Y=-1024.");
        }
    }

    private static void OreHostTextureVariants()
    {
        (BlockType Ore, int BaseTile, string Slug)[] ores =
        {
            (DeepContent.TitaniumOre,   272, "titanium_ore"),
            (DeepContent.MolybdenumOre, 278, "molybdenum_ore"),
            (DeepContent.TantalumOre,   284, "tantalum_ore"),
            (DeepContent.TungstenOre,   290, "tungsten_ore"),
            (DeepContent.HafniumOre,    296, "hafnium_ore"),
        };
        string[] prefixes = { "", "limestone_", "slate_", "granite_", "basalt_", "marble_" };
        BlockType[] hosts = { BlockType.Stone, RockContent.Limestone, RockContent.Slate, RockContent.Granite, RockContent.Basalt, RockContent.Marble };

        var world = new World(1, WorldSize.Small, false);
        var builder = new ChunkMeshBuilder { SmoothLighting = false };

        for (int oi = 0; oi < ores.Length; oi++)
        {
            var (ore, baseTile, slug) = ores[oi];
            Require(RockContent.IsOre(ore), $"{slug} not registered as ore in RockContent.IsOre.");
            for (int hi = 0; hi < hosts.Length; hi++)
            {
                int expectedTile = baseTile + hi;
                Require(RockContent.OreTileForHost(ore, hosts[hi]) == expectedTile, $"Tile mismatch for {slug} in {hosts[hi]}.");
                Require(TextureRegistries.Terrain.Resolve(new($"mdsm:block/{prefixes[hi]}{slug}/side")) == expectedTile,
                    $"Alias mismatch for mdsm:block/{prefixes[hi]}{slug}/side.");
                Require(TextureRegistries.Terrain.Region(expectedTile).Page == 1, $"Deep ore tile {expectedTile} should live on terrain-2.");
            }

            // Exercise live ChunkMeshBuilder 26-neighbor plurality resolver for Marble variant.
            var center = new Point3(16 + oi * 4, 20, 16);
            world.SetBlock(center.X, center.Y, center.Z, ore);
            for (int dy = -1; dy <= 1; dy++)
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0 && dz == 0) continue;
                world.SetBlock(center.X + dx, center.Y + dy, center.Z + dz,
                    dx == 1 && dy == 0 && dz == 0 ? BlockType.Air : RockContent.Marble);
            }
            builder.BuildBlock(world, center);
            Require(builder.VertexCount >= 6 && builder.TexturePages[0] == 1,
                $"{slug} failed to resolve Marble variant on terrain-2 page.");
            var marbleRegion = TextureRegistries.Terrain.Region(baseTile + 5);
            float uMin = marbleRegion.Pixels.X / 256f, uMax = marbleRegion.Pixels.Right / 256f;
            float vMin = marbleRegion.Pixels.Y / 256f, vMax = marbleRegion.Pixels.Bottom / 256f;
            for (int v = 0; v < builder.VertexCount; v++)
            {
                var uv = builder.Vertices[v].TextureCoordinate;
                Require(uv.X >= uMin && uv.X <= uMax && uv.Y >= vMin && uv.Y <= vMax,
                    $"{slug} Marble UV out of bounds.");
            }
        }
    }

    private static void MiningTierGating()
    {
        (BlockType Ore, ToolTier Required, ToolTier Below)[] gates =
        {
            (DeepContent.TitaniumOre,   ToolTier.Diamond,         ToolTier.Iron),
            (DeepContent.MolybdenumOre, ToolTier.Obsidian,        ToolTier.Diamond),
            (DeepContent.TantalumOre,   ToolTier.Titanium,        ToolTier.Obsidian),
            (DeepContent.TungstenOre,   ToolTier.HardenedSteel,   ToolTier.Titanium),
            (DeepContent.HafniumOre,    ToolTier.TungstenCarbide, ToolTier.HardenedSteel),
        };
        var rng = new Random(42);
        Span<ItemId> loot = stackalloc ItemId[4];
        foreach (var (ore, req, below) in gates)
        {
            var good = new ItemStack(Items.Tool(req, ToolKind.Pickaxe), 1);
            var weak = new ItemStack(Items.Tool(below, ToolKind.Pickaxe), 1);
            Require(MiningRules.Harvests(ore, good), $"{req} Pickaxe must harvest {Items.Name(Items.FromBlock(ore))}.");
            Require(!MiningRules.Harvests(ore, weak), $"{below} Pickaxe must NOT harvest {Items.Name(Items.FromBlock(ore))}.");
            Require(MiningRules.Drops(ore, good, rng, loot) == 1 && loot[0] == Items.FromBlock(ore),
                $"{req} Pickaxe did not drop {Items.Name(Items.FromBlock(ore))}.");
            Require(MiningRules.Drops(ore, weak, rng, loot) == 0,
                $"{below} Pickaxe unexpectedly dropped {Items.Name(Items.FromBlock(ore))}.");
            Require(MiningRules.Harvests(ore, new ItemStack(Items.Tool(ToolTier.TantalumHafniumCarbide, ToolKind.Pickaxe), 1)),
                $"THC Pickaxe must harvest {Items.Name(Items.FromBlock(ore))}.");
        }
    }

    private static void SmeltingAndElectricAlloying()
    {
        // 1. Direct smelting in regular Furnace, Blast Furnace, and Electric Furnace.
        (BlockType Ore, ItemId Ingot)[] direct =
        {
            (DeepContent.TitaniumOre, DeepContent.TitaniumIngot),
            (DeepContent.MolybdenumOre, DeepContent.MolybdenumIngot),
            (DeepContent.TantalumOre, DeepContent.TantalumIngot),
        };
        foreach (var (ore, ingot) in direct)
        {
            ItemId oreItem = Items.FromBlock(ore);
            foreach (var machine in new[] { BlockType.Furnace, BlockType.BlastFurnace })
            {
                var c = new BlockContainer(new Point3(0, 10, 0), machine, null);
                c.SetSlot(0, new ItemStack(oreItem, 1));
                c.SetSlot(1, new ItemStack(Items.Coal, 1));
                c.Update(Smelting.Seconds + 0.1);
                Require(c[0].IsEmpty && c[2].Item == ingot && c[2].Count == 1,
                    $"{machine} failed to smelt {Items.Name(oreItem)} -> {Items.Name(ingot)}.");
            }

            var ef = new BlockContainer(new Point3(0, 10, 0), BlockType.ElectricFurnace, null);
            ef.SetSlot(0, new ItemStack(oreItem, 1));
            ef.ReceivePower(AdvancedProcessing.FurnaceWatts, AdvancedProcessing.FurnaceSeconds);
            Require(ef[0].IsEmpty && ef[4].Item == ingot && ef[4].Count == 1,
                $"ElectricFurnace failed to smelt {Items.Name(oreItem)}.");
        }

        // 2. Hardened Steel (Steel Ingot + Molybdenum Ingot -> Hardened Steel Ingot)
        var hs = new BlockContainer(new Point3(0, 10, 0), BlockType.ElectricFurnace, null);
        hs.SetSlot(0, new ItemStack(IndustrialContent.SteelIngot, 1));
        hs.SetSlot(1, new ItemStack(DeepContent.MolybdenumIngot, 1));
        hs.ReceivePower(AdvancedProcessing.FurnaceWatts, 8.0);
        Require(hs[0].IsEmpty && hs[1].IsEmpty && hs[4].Item == DeepContent.HardenedSteelIngot && hs[4].Count == 1,
            "ElectricFurnace failed Hardened Steel alloy recipe.");

        // 3. Tungsten Carbide (Tungsten Ore + Coal -> Tungsten Carbide Ingot)
        var wc = new BlockContainer(new Point3(0, 10, 0), BlockType.ElectricFurnace, null);
        wc.SetSlot(0, new ItemStack(Items.FromBlock(DeepContent.TungstenOre), 1));
        wc.SetSlot(1, new ItemStack(Items.Coal, 1));
        wc.ReceivePower(AdvancedProcessing.FurnaceWatts, 10.0);
        Require(wc[0].IsEmpty && wc[1].IsEmpty && wc[4].Item == DeepContent.TungstenCarbideIngot && wc[4].Count == 1,
            "ElectricFurnace failed Tungsten Carbide alloy recipe.");

        // 4. Tantalum Hafnium Carbide (3-input alloy) — order independent!
        foreach (bool tantalumFirst in new[] { false, true })
        {
            var thc = new BlockContainer(new Point3(0, 10, 0), BlockType.ElectricFurnace, null);
            if (tantalumFirst)
            {
                thc.SetSlot(0, new ItemStack(Items.FromBlock(DeepContent.TantalumOre), 1));
                thc.SetSlot(1, new ItemStack(Items.FromBlock(DeepContent.HafniumOre), 1));
            }
            else
            {
                thc.SetSlot(0, new ItemStack(Items.FromBlock(DeepContent.HafniumOre), 1));
                thc.SetSlot(1, new ItemStack(Items.FromBlock(DeepContent.TantalumOre), 1));
            }
            thc.SetSlot(2, new ItemStack(Items.Coal, 1));
            Require(thc.PreviewRecipe.Output == DeepContent.TantalumHafniumCarbideIngot,
                $"THC preview wrong when tantalumFirst={tantalumFirst}.");
            thc.ReceivePower(AdvancedProcessing.FurnaceWatts, 6.0);

            // Mid-work JSON roundtrip check.
            var saved = StreamingJson.Decode<BlockEntityState>(StreamingJson.Encode(thc.Capture()));
            var restored = new BlockContainer(new Point3(0, 10, 0), BlockType.ElectricFurnace, null);
            restored.Restore(saved);
            Require(Math.Abs(restored.Progress - 6.0) < 0.001, "THC mid-work progress lost on restore.");
            restored.ReceivePower(AdvancedProcessing.FurnaceWatts, 6.0);
            Require(restored[0].IsEmpty && restored[1].IsEmpty && restored[2].IsEmpty
                && restored[4].Item == DeepContent.TantalumHafniumCarbideIngot && restored[4].Count == 1,
                $"THC alloy failed completion when tantalumFirst={tantalumFirst}.");
        }

        // 5. Electric Furnace alloy cancelled if required 3rd ingredient removed mid-job.
        var cancel = new BlockContainer(new Point3(0, 10, 0), BlockType.ElectricFurnace, null);
        cancel.SetSlot(0, new ItemStack(Items.FromBlock(DeepContent.HafniumOre), 1));
        cancel.SetSlot(1, new ItemStack(Items.FromBlock(DeepContent.TantalumOre), 1));
        cancel.SetSlot(2, new ItemStack(Items.Coal, 1));
        cancel.ReceivePower(AdvancedProcessing.FurnaceWatts, 4.0);
        Require(cancel.Progress > 0, "Expected partial progress before ingredient removal.");
        cancel.SetSlot(2, default);
        Require(cancel.Progress == 0, "Removing Coal mid-THC-alloy must reset progress.");

        // 6. Electric Furnace still overheats below Y = 0 while regular Furnace works.
        var deepEf = new BlockContainer(new Point3(0, -10, 0), BlockType.ElectricFurnace, null);
        deepEf.SetSlot(0, new ItemStack(Items.FromBlock(DeepContent.TitaniumOre), 1));
        deepEf.ReceivePower(AdvancedProcessing.FurnaceWatts, 20.0);
        Require(deepEf.IsOverheated && deepEf[4].IsEmpty, "ElectricFurnace should overheat below Y=0.");
    }

    private static void GearStatsCraftingAndHeatTiers()
    {
        ToolKind[] toolKinds = { ToolKind.Pickaxe, ToolKind.Axe, ToolKind.Sword, ToolKind.Shovel, ToolKind.Hoe };
        ArmorSlot[] armorSlots = { ArmorSlot.Helmet, ArmorSlot.Chestplate, ArmorSlot.Leggings, ArmorSlot.Boots };
        var outputs = new HashSet<ItemId>(CraftingRecipes.All.ToArray().Select(r => r.Output.Item));

        foreach (var spec in DeepContent.TierSpecs)
        {
            foreach (var kind in toolKinds)
            {
                ItemId item = Items.Tool(spec.ToolTier, kind);
                var def = Items.Get(item);
                Require(def.HeatTier == spec.HeatTier, $"{Items.Name(item)} HeatTier mismatch.");
                Require(def.Durability == spec.ToolDurability, $"{Items.Name(item)} durability mismatch.");
                Require(outputs.Contains(item), $"Missing crafting recipe for {Items.Name(item)}.");
                Require(CreativeCatalog.All.Contains(item), $"{Items.Name(item)} missing from CreativeCatalog.");
            }
            foreach (var slot in armorSlots)
            {
                ItemId item = Items.Armor(spec.ArmorMaterial, slot);
                var def = Items.Get(item);
                Require(def.HeatTier == spec.HeatTier, $"{Items.Name(item)} HeatTier mismatch.");
                Require(outputs.Contains(item), $"Missing crafting recipe for {Items.Name(item)}.");
                Require(CreativeCatalog.All.Contains(item), $"{Items.Name(item)} missing from CreativeCatalog.");
            }
        }

        // Verify relative feel/balance stats requested in Phase 2.
        float Eff(ToolTier t) => Items.Get(Items.Tool(t, ToolKind.Pickaxe)).Efficiency;
        int SwordDmg(ToolTier t) => Items.Get(Items.Tool(t, ToolKind.Sword)).AttackDamage;
        int Dur(ToolTier t) => Items.Get(Items.Tool(t, ToolKind.Pickaxe)).Durability;
        float Cd(ToolTier t) => CombatController.CooldownFor(Items.Tool(t, ToolKind.Sword));

        Require(Eff(ToolTier.Titanium) > Eff(ToolTier.Diamond), "Titanium must mine faster than Diamond.");
        Require(SwordDmg(ToolTier.Titanium) < SwordDmg(ToolTier.Diamond), "Titanium sword must be weaker than Diamond.");
        Require(Cd(ToolTier.Titanium) < Cd(ToolTier.Diamond), "Titanium must swing faster than Diamond.");

        Require(Eff(ToolTier.HardenedSteel) < Eff(ToolTier.Diamond), "Hardened Steel must mine slower than Diamond.");
        Require(Cd(ToolTier.HardenedSteel) > CombatController.AttackCooldown, "Hardened Steel must swing somewhat slowly.");
        Require(Dur(ToolTier.HardenedSteel) == Dur(ToolTier.Obsidian), "Hardened Steel durability must match Obsidian.");

        Require(Dur(ToolTier.Tantalum) >= Dur(ToolTier.Diamond) && Eff(ToolTier.Tantalum) >= Eff(ToolTier.Diamond),
            "Tantalum should be roughly Diamond-tier durability and speed.");

        Require(Eff(ToolTier.TungstenCarbide) < Eff(ToolTier.HardenedSteel), "Tungsten Carbide must mine extremely slowly.");
        Require(Cd(ToolTier.TungstenCarbide) > Cd(ToolTier.HardenedSteel), "Tungsten Carbide must swing extremely slowly.");
        Require(Dur(ToolTier.TungstenCarbide) > Dur(ToolTier.Obsidian) && SwordDmg(ToolTier.TungstenCarbide) > SwordDmg(ToolTier.Tantalum),
            "Tungsten Carbide must be extremely strong and durable.");

        Require(Eff(ToolTier.TantalumHafniumCarbide) > Eff(ToolTier.Titanium), "THC must be the fastest tier.");
        Require(Cd(ToolTier.TantalumHafniumCarbide) < Cd(ToolTier.Titanium), "THC must swing the fastest.");
        Require(Dur(ToolTier.TantalumHafniumCarbide) > Dur(ToolTier.TungstenCarbide), "THC must be the most durable tier.");
        Require(SwordDmg(ToolTier.TantalumHafniumCarbide) > SwordDmg(ToolTier.TungstenCarbide), "THC must deal the highest damage.");
        Require(Items.Name(DeepContent.TantalumHafniumCarbideIngot) == "TANTALUM HAFNIUM CARBIDE INGOT",
            "Ingot display name must stay TANTALUM HAFNIUM CARBIDE INGOT.");
        Require(Items.Name(Items.Tool(ToolTier.TantalumHafniumCarbide, ToolKind.Pickaxe)) == "THC PICKAXE",
            "THC Pickaxe display name mismatch.");
        Require(Items.Name(Items.Armor(ArmorMaterial.TantalumHafniumCarbide, ArmorSlot.Chestplate)) == "THC CHESTPLATE",
            "THC Chestplate display name mismatch.");

        // Verify DepthHeatSystem layer protection for each new armor tier.
        (ArmorMaterial Mat, int ProtectedY, int UnprotectedY)[] heatChecks =
        {
            (ArmorMaterial.Titanium,               -400, -520),
            (ArmorMaterial.HardenedSteel,          -520, -650),
            (ArmorMaterial.Tantalum,               -650, -780),
            (ArmorMaterial.TungstenCarbide,        -780, -900),
            (ArmorMaterial.TantalumHafniumCarbide, -1000, -1000),
        };
        foreach (var (mat, okY, badY) in heatChecks)
        {
            var inv = new Inventory();
            for (int s = 0; s < 4; s++) inv.SetEquipment(s, new ItemStack(Items.Armor(mat, (ArmorSlot)s), 1));
            var p = new Player(new Vector3(0.5f, okY, 0.5f), 20, inv);
            Require(DepthHeatSystem.IsPlayerProtectedAtY(p, okY), $"{mat} armor must protect at Y={okY}.");
            if (okY != badY)
                Require(!DepthHeatSystem.IsPlayerProtectedAtY(p, badY), $"{mat} armor must NOT fully protect at Y={badY}.");
        }

        // Verify damage reduction scales cleanly above 26 armor points.
        var obsInv = new Inventory();
        var thcInv = new Inventory();
        for (int s = 0; s < 4; s++)
        {
            obsInv.SetEquipment(s, new ItemStack(Items.Armor(ArmorMaterial.Obsidian, (ArmorSlot)s), 1));
            thcInv.SetEquipment(s, new ItemStack(Items.Armor(ArmorMaterial.TantalumHafniumCarbide, (ArmorSlot)s), 1));
        }
        var obsPlayer = new Player(new Vector3(0, 10, 0), 20, obsInv);
        var thcPlayer = new Player(new Vector3(0, 10, 0), 20, thcInv);
        obsPlayer.TakeDamage(10, false);
        thcPlayer.TakeDamage(10, false);
        Require(thcPlayer.HealthValue > obsPlayer.HealthValue,
            $"THC armor ({thcPlayer.HealthValue:F2}) should mitigate more damage than Obsidian ({obsPlayer.HealthValue:F2}).");
    }

    private static void ArmorPerksSpeedAndFallImmunity()
    {
        var world = PigChecks.Flat();

        // 1. Titanium armor speed boost (scales per piece up to full set).
        float RunDistance(ArmorMaterial? mat, int pieces)
        {
            var inv = new Inventory();
            if (mat.HasValue)
                for (int s = 0; s < pieces; s++) inv.SetEquipment(s, new ItemStack(Items.Armor(mat.Value, (ArmorSlot)s), 1));
            var p = new Player(new Vector3(40.5f, 1f, 40.5f), 20, inv);
            for (int i = 0; i < 120; i++) p.Update(world, Vector3.Forward, false, 1f / 60f);
            return 40.5f - p.Position.Z;
        }
        float bare = RunDistance(null, 0);
        float twoTi = RunDistance(ArmorMaterial.Titanium, 2);
        float fullTi = RunDistance(ArmorMaterial.Titanium, 4);
        float fullWc = RunDistance(ArmorMaterial.TungstenCarbide, 4);
        Require(twoTi > bare * 1.10f && fullTi > twoTi * 1.08f,
            $"Titanium speed boost did not scale cleanly (bare={bare:F2}, 2pc={twoTi:F2}, 4pc={fullTi:F2}).");
        Require(fullWc < bare, $"Tungsten Carbide armor should feel slightly heavier (wc={fullWc:F2} vs bare={bare:F2}).");

        // 2. Full THC armor grants complete fall damage immunity (0 damage, 0 wear).
        var fullThcInv = new Inventory();
        for (int s = 0; s < 4; s++) fullThcInv.SetEquipment(s, new ItemStack(Items.Armor(ArmorMaterial.TantalumHafniumCarbide, (ArmorSlot)s), 1));
        var thcFaller = new Player(new Vector3(40.5f, 41f, 40.5f), 20, fullThcInv);
        int durBefore = fullThcInv.Equipped(3).Durability;
        for (int i = 0; i < 300; i++) thcFaller.Update(world, Vector3.Zero, false, 1f / 60f);
        Require(thcFaller.Grounded && thcFaller.Health == 20 && fullThcInv.Equipped(3).Durability == durBefore,
            $"Full THC armor must prevent all fall damage and wear (hp={thcFaller.Health}, dur={fullThcInv.Equipped(3).Durability}/{durBefore}).");

        // 3. Only 3 pieces of THC armor still take fall damage.
        var partialThcInv = new Inventory();
        for (int s = 0; s < 3; s++) partialThcInv.SetEquipment(s, new ItemStack(Items.Armor(ArmorMaterial.TantalumHafniumCarbide, (ArmorSlot)s), 1));
        var partialFaller = new Player(new Vector3(40.5f, 41f, 40.5f), 20, partialThcInv);
        for (int i = 0; i < 300; i++) partialFaller.Update(world, Vector3.Zero, false, 1f / 60f);
        Require(partialFaller.Grounded && partialFaller.HealthValue < 20.0,
            "3-piece THC armor must NOT grant full-set fall damage immunity.");
    }

    private static void SlowBedrockBreaking()
    {
        var world = PigChecks.Flat();
        var cell = new Point3(20, 1, 20);
        world.SetBlock(cell.X, cell.Y, cell.Z, BlockType.Bedrock);
        var hit = new BlockHit(cell, new Point3(0, 1, 0), 2f);
        var drops = new DroppedItems(world);

        // Lower pickaxes & non-pickaxe THC tools cannot break Bedrock.
        ItemId[] rejected =
        {
            Items.Tool(ToolTier.Diamond, ToolKind.Pickaxe),
            Items.Tool(ToolTier.Obsidian, ToolKind.Pickaxe),
            Items.Tool(ToolTier.Titanium, ToolKind.Pickaxe),
            Items.Tool(ToolTier.HardenedSteel, ToolKind.Pickaxe),
            Items.Tool(ToolTier.Tantalum, ToolKind.Pickaxe),
            Items.Tool(ToolTier.TungstenCarbide, ToolKind.Pickaxe),
            Items.Tool(ToolTier.TantalumHafniumCarbide, ToolKind.Sword),
            Items.Tool(ToolTier.TantalumHafniumCarbide, ToolKind.Shovel),
        };
        foreach (var item in rejected)
        {
            var stack = new ItemStack(item, 1);
            Require(MiningRules.Seconds(BlockType.Bedrock, stack) < 0, $"{Items.Name(item)} must NOT break Bedrock.");
        }

        // THC Pickaxe breaks Bedrock slowly (12s), drops nothing, wears durability.
        var thcPick = Items.Tool(ToolTier.TantalumHafniumCarbide, ToolKind.Pickaxe);
        var inv = new Inventory();
        inv.SetSlot(0, new ItemStack(thcPick, 1));
        int durBefore = inv[0].Durability;
        float secs = MiningRules.Seconds(BlockType.Bedrock, inv.Selected);
        Require(secs >= 10f && secs <= 15f, $"Bedrock break time out of expected 10-15s range: {secs:F2}s.");

        var mining = new MiningController(1);
        Require(!mining.Update(world, drops, hit, true, secs - 0.5f, inv) && world.GetBlock(cell.X, cell.Y, cell.Z) == BlockType.Bedrock,
            "Bedrock broke too early.");
        Require(mining.Update(world, drops, hit, true, 0.6f, inv) && world.GetBlock(cell.X, cell.Y, cell.Z) == BlockType.Air,
            "THC Pickaxe failed to break Bedrock at completion.");
        Require(drops.Entities.Count == 0, "Bedrock should break cleanly with 0 drops.");
        Require(inv[0].Durability < durBefore, "Breaking Bedrock must wear the THC Pickaxe.");
    }

    private static void ArmorStylesAndPersistence()
    {
        for (int i = 0; i < DeepContent.TierSpecs.Length; i++)
        {
            var spec = DeepContent.TierSpecs[i];
            foreach (var slot in new[] { ArmorSlot.Helmet, ArmorSlot.Chestplate, ArmorSlot.Leggings, ArmorSlot.Boots })
            {
                Require(PlayerModels.TryGetArmorStyleIndex(Items.Armor(spec.ArmorMaterial, slot), out int style) && style == spec.ArmorStyleIndex,
                    $"Armor style index mismatch for {spec.DisplayName} {slot}.");
            }
        }

        var world = PigChecks.Flat();
        world.SetBlock(10, 5, 10, DeepContent.TitaniumOre);
        world.SetBlock(11, 5, 10, DeepContent.HafniumOre);
        var inv = new Inventory();
        inv.SetSlot(0, new ItemStack(DeepContent.TantalumHafniumCarbideIngot, 16));
        inv.SetSlot(1, new ItemStack(Items.Tool(ToolTier.TantalumHafniumCarbide, ToolKind.Pickaxe), 1, 29500));
        inv.SetEquipment(0, new ItemStack(Items.Armor(ArmorMaterial.Titanium, ArmorSlot.Helmet), 1));
        inv.SetEquipment(3, new ItemStack(Items.Armor(ArmorMaterial.TantalumHafniumCarbide, ArmorSlot.Boots), 1));

        using var ms = new MemoryStream();
        WorldSerializer.Write(ms, new WorldSave(world, "Deep Phase 2", new Vector3(10.5f, 6, 10.5f), 0, 0, inv));
        ms.Position = 0;
        var loaded = WorldSerializer.Read(ms);
        Require(loaded.World.GetBlock(10, 5, 10) == DeepContent.TitaniumOre, "Titanium Ore did not persist.");
        Require(loaded.World.GetBlock(11, 5, 10) == DeepContent.HafniumOre, "Hafnium Ore did not persist.");
        Require(loaded.Inventory[0].Item == DeepContent.TantalumHafniumCarbideIngot && loaded.Inventory[0].Count == 16, "THC Ingot did not persist.");
        Require(loaded.Inventory[1].Item == Items.Tool(ToolTier.TantalumHafniumCarbide, ToolKind.Pickaxe) && loaded.Inventory[1].Durability == 29500, "THC Pickaxe durability did not persist.");
        Require(loaded.Inventory.Equipped(0).Item == Items.Armor(ArmorMaterial.Titanium, ArmorSlot.Helmet), "Titanium Helmet did not persist.");
        Require(loaded.Inventory.Equipped(3).Item == Items.Armor(ArmorMaterial.TantalumHafniumCarbide, ArmorSlot.Boots), "THC Boots did not persist.");
    }

    private static void EquipmentTooltips()
    {
        static bool Has(ItemTooltips.TooltipContent t, string line) => t.Details.Contains(line, StringComparer.Ordinal);

        var dirt = ItemTooltips.Build(new ItemStack(Items.FromBlock(BlockType.Dirt), 1));
        Require(dirt.Title == "DIRT" && dirt.Details.Length == 0, "Ordinary block tooltip should be 1 line.");

        var ingot = ItemTooltips.Build(new ItemStack(DeepContent.TitaniumIngot, 1));
        Require(ingot.Title == "TITANIUM INGOT" && ingot.Details.Length == 0, "Ingot tooltip should be 1 line.");

        var ironSword = ItemTooltips.Build(new ItemStack(Items.Tool(ToolTier.Iron, ToolKind.Sword), 1));
        Require(ironSword.Title == "IRON SWORD" && Has(ironSword, "+6 DP") && Has(ironSword, "DURABILITY 250/250"),
            $"Iron sword tooltip wrong: title='{ironSword.Title}', details=[{string.Join(", ", ironSword.Details)}].");

        var diamondChest = ItemTooltips.Build(new ItemStack(Items.Armor(ArmorMaterial.Diamond, ArmorSlot.Chestplate), 1));
        Require(diamondChest.Title == "DIAMOND CHESTPLATE" && Has(diamondChest, "+8 AP") && Has(diamondChest, "DURABILITY 550/550"),
            "Diamond chestplate tooltip wrong.");

        var tiChest = ItemTooltips.Build(new ItemStack(Items.Armor(ArmorMaterial.Titanium, ArmorSlot.Chestplate), 1));
        Require(tiChest.Title == "TITANIUM CHESTPLATE" && Has(tiChest, "+7 AP") && Has(tiChest, "+7.5% SPEED") && Has(tiChest, "DURABILITY 480/480"),
            "Titanium chestplate tooltip wrong.");

        var wcPick = ItemTooltips.Build(new ItemStack(Items.Tool(ToolTier.TungstenCarbide, ToolKind.Pickaxe), 1));
        Require(wcPick.Title == "TUNGSTEN CARBIDE PICKAXE" && Has(wcPick, "+7 DP") && Has(wcPick, "VERY SLOW SWING") && Has(wcPick, "DURABILITY 18000/18000"),
            "Tungsten Carbide pickaxe tooltip wrong.");

        var thcPick = ItemTooltips.Build(new ItemStack(Items.Tool(ToolTier.TantalumHafniumCarbide, ToolKind.Pickaxe), 1, 12345));
        Require(thcPick.Title == "THC PICKAXE"
            && Has(thcPick, "+9 DP")
            && Has(thcPick, "ULTRA FAST SWING")
            && Has(thcPick, "IGNITES MOBS (6S)")
            && Has(thcPick, "BREAKS BEDROCK")
            && Has(thcPick, "DURABILITY 12345/30000"),
            $"THC pickaxe tooltip wrong: title='{thcPick.Title}', details=[{string.Join(", ", thcPick.Details)}].");

        var thcChest = ItemTooltips.Build(new ItemStack(Items.Armor(ArmorMaterial.TantalumHafniumCarbide, ArmorSlot.Chestplate), 1));
        Require(thcChest.Title == "THC CHESTPLATE"
            && Has(thcChest, "+15 AP")
            && Has(thcChest, "FULL SET: NO FALL DMG")
            && Has(thcChest, "DURABILITY 12000/12000"),
            "THC chestplate tooltip wrong.");

        Require(Has(ItemTooltips.Build(new ItemStack(Items.RunningBoots, 1)), "SPRINT SPEED BOOST"), "Running boots effect missing.");
        Require(Has(ItemTooltips.Build(new ItemStack(WildlifeContent.DesertBoots, 1)), "FAST ON SAND"), "Desert boots effect missing.");
        Require(Has(ItemTooltips.Build(new ItemStack(WildlifeContent.FurBoots, 1)), "ICE TRACTION"), "Fur boots effect missing.");

        Require(InventoryLayout.TooltipScale(1) == 1 && InventoryLayout.TooltipScale(2) == 1
            && InventoryLayout.TooltipScale(3) == 2 && InventoryLayout.TooltipScale(4) == 2
            && InventoryLayout.TooltipScale(5) == 3,
            "Unexpected TooltipScale progression.");
        foreach (var size in new[] { new Point(320, 240), new Point(1280, 720) })
        {
            var v = new Viewport(0, 0, size.X, size.Y);
            int scale = InventoryLayout.TooltipScale(Math.Max(1, Math.Min(size.X / 320, size.Y / 240)));
            Rectangle box = InventoryLayout.Tooltip(v, new Point(size.X - 4, size.Y - 4), thcPick.MaxCharacters, 1 + thcPick.Details.Length, scale, out Point origin, out int tipScale);
            Require(tipScale >= 1 && box.Left >= 0 && box.Right <= size.X && box.Top >= 0 && box.Bottom <= size.Y
                && origin.X > box.X && origin.Y > box.Y,
                $"Multi-line tooltip escaped viewport {size.X}x{size.Y}: {box}.");
        }
    }

    private static void ThcMobIgnition()
    {
        static PassiveMob HitMobWith(ItemId weapon, MobSpecies species = MobSpecies.GrizzlyBear, bool testFireDamage = false)
        {
            int maxHealth = MobDefinitions.Get(species).MaximumHealth;
            var world = PigChecks.Flat();
            var mobs = new PassiveMobPopulation(world, new[] { new MobState(species, new Vector3(40.5f, 1f, 38f), 0f, maxHealth) });
            var inv = new Inventory();
            inv.SetSlot(0, new ItemStack(weapon, 1));
            var items = new DroppedItems(world);
            var combat = new CombatController();
            var mining = new MiningController(1);
            var player = new Player(new Vector3(40.5f, 1f, 40.5f), 20, inv);
            var session = new GameSession("ignite", new WorldSave(world, "Ignite", player.Position, 0, 0, inv));
            Vector3 origin = player.EyePosition;
            Vector3 target = mobs.Entities[0].Position + Vector3.Up * (mobs.Entities[0].Definition.Height * 0.5f);
            combat.Update(world, mobs, items, mining, origin, target - origin, null, true, 1f, inv, session.Hostiles, false, null, player);
            Require(mobs.Entities.Count == 1, $"Mob died unexpectedly during ignition test with {Items.Name(weapon)}.");
            var mob = mobs.Entities[0];
            if (testFireDamage)
            {
                Require(mob.Burning.Remaining > 5.0 && mob.Burning.Remaining <= BurningStatus.Duration,
                    $"{Items.Name(weapon)} did not ignite mob for ~6s (remaining={mob.Burning.Remaining:F2}).");
                int hpAfterHit = mob.Health;
                int fireDmg = 0;
                for (int i = 0; i < 12; i++) fireDmg += mob.Burning.Update(world, mob.Bounds, 0.25);
                Require(fireDmg >= 2 && hpAfterHit > 0, $"THC fire did not tick damage over time (fireDmg={fireDmg}).");
            }
            return mob;
        }

        foreach (var kind in new[] { ToolKind.Sword, ToolKind.Pickaxe, ToolKind.Axe, ToolKind.Shovel, ToolKind.Hoe })
        {
            ItemId thcTool = Items.Tool(ToolTier.TantalumHafniumCarbide, kind);
            var mob = HitMobWith(thcTool, testFireDamage: kind == ToolKind.Sword);
            if (kind != ToolKind.Sword)
                Require(mob.Burning.Remaining > 5.0 && mob.Burning.Remaining <= BurningStatus.Duration,
                    $"{Items.Name(thcTool)} failed to ignite mob (remaining={mob.Burning.Remaining:F2}).");
            else
                Require(mob.Burning.Remaining > 2.5 && mob.Burning.Remaining <= BurningStatus.Duration,
                    $"{Items.Name(thcTool)} burn expired too fast (remaining={mob.Burning.Remaining:F2}).");
        }

        foreach (var nonThc in new[] { Items.Tool(ToolTier.Diamond, ToolKind.Sword), Items.Tool(ToolTier.TungstenCarbide, ToolKind.Sword) })
        {
            var mob = HitMobWith(nonThc);
            Require(mob.Burning.Remaining == 0, $"{Items.Name(nonThc)} unexpectedly ignited mob.");
        }

        // Fire-immune Slime must not ignite when hit by a THC tool (Pickaxe deals 9 < 10 HP).
        var slime = HitMobWith(Items.Tool(ToolTier.TantalumHafniumCarbide, ToolKind.Pickaxe), MobSpecies.Slime);
        Require(slime.HasImmunity(MobImmunities.Fire) && slime.Burning.Remaining == 0,
            "Fire-immune Slime ignited when hit by THC Pickaxe.");
    }
}
