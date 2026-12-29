(function () {
  "use strict";

  const NAV_SECTIONS = [
    {
      title: "Wiki",
      items: [
        { label: "Main Page", href: "index.html", page: "home" },
        { label: "Blocks & Items", href: "catalog.html", page: "catalog" },
        { label: "Recipes & Processing", href: "recipes.html", page: "recipes" }
      ]
    },
    {
      title: "Survival & Progression",
      items: [
        { label: "Survival & Core Mechanics", href: "article.html?p=survival", slug: "survival" },
        { label: "Depth & Heat System", href: "article.html?p=depth-heat", slug: "depth-heat" },
        { label: "Deep Ores, Alloys & Gear", href: "article.html?p=deep-gear", slug: "deep-gear" },
        { label: "Obsidian Sacks & Locator", href: "article.html?p=subterranean-tools", slug: "subterranean-tools" },
        { label: "Teleporters & Fairies", href: "article.html?p=teleporters", slug: "teleporters" }
      ]
    },
    {
      title: "World & Ecology",
      items: [
        { label: "Cubic Worlds & Far Lands", href: "article.html?p=world", slug: "world" },
        { label: "Biomes, Flora & Structures", href: "article.html?p=biomes", slug: "biomes" },
        { label: "Geology, Strata & Ores", href: "article.html?p=geology", slug: "geology" },
        { label: "Mobs, Wildlife & Pets", href: "article.html?p=mobs", slug: "mobs" }
      ]
    },
    {
      title: "Industry & Crafting",
      items: [
        { label: "Electricity & Batteries", href: "article.html?p=electricity", slug: "electricity" },
        { label: "Machines & Towers", href: "article.html?p=machines", slug: "machines" },
        { label: "Farming, Food & Cooking", href: "article.html?p=farming", slug: "farming" },
        { label: "Building, Glass & Decor", href: "article.html?p=building", slug: "building" }
      ]
    },
    {
      title: "Systems & Reference",
      items: [
        { label: "Seasons, Weather & Shaders", href: "article.html?p=seasons", slug: "seasons" },
        { label: "Controls & Commands", href: "article.html?p=commands", slug: "commands" },
        { label: "Creative & Multiplayer", href: "article.html?p=multiplayer", slug: "multiplayer" }
      ]
    }
  ];

  const ARTICLES = [
    {
      slug: "survival",
      title: "Survival & Core Mechanics",
      subtitle: "First-day essentials, mining tiers, live interfaces, swimming, boats, and explosives",
      section: "Survival & Progression",
      categories: ["Basics", "Survival", "Gameplay"],
      icon: "mdsm:crafting_table",
      infobox: (a) => ({
        title: "Survival Overview",
        imageKey: "mdsm:crafting_table",
        sections: [
          {
            heading: "Core Numbers",
            rows: [
              ["Simulation rate", "120 Hz fixed step"],
              ["Day length", "~20 min active"],
              ["Max health", "20 HP"],
              ["Breath meter", "15 s (head submerged)"],
              ["Break cooldown", "150 ms"]
            ]
          },
          {
            heading: "Key Shortcuts",
            rows: [
              ["Inventory", "<code>E</code>"],
              ["Camera views", "<code>F5</code>"],
              ["Drop 1 / stack", "<code>Q</code> / <code>Shift+Q</code>"],
              ["Chat / command", "<code>T</code>"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Depth & Heat System", href: "article.html?p=depth-heat" },
        { label: "Controls & Commands", href: "article.html?p=commands" },
        { label: "Recipes & Processing", href: "recipes.html" }
      ],
      body: (a) => `
<p>New Survival worlds start with an empty inventory. Punch any tree log (Oak, Maple, Sycamore, Weeping Willow, Cherry, Spruce, Fir, Pine, or Larch), press <code>E</code>, craft planks in your 2&times;2 grid, and arrange four planks into a ${a.chip("mdsm:crafting_table")}. Logs orient upright or sideways depending on which block face you click.</p>

<h2>Mining &amp; harvest tiers</h2>
<p>Every block except ${a.chip("mdsm:bedrock")} can be mined by hand or with the wrong tool, though doing so is much slower and yields <strong>no drops</strong>. Progress from wood &rarr; stone &rarr; iron &rarr; diamond &rarr; obsidian, then descend below Y = 0 for the five subterranean tiers.</p>
<ul>
  <li><strong>Pickaxe:</strong> Stone, rocks, ores, bricks, obsidian, concrete, and metal machines.</li>
  <li><strong>Axe:</strong> Logs, planks, fences, doors, trapdoors, and wooden furniture.</li>
  <li><strong>Shovel:</strong> Dirt, grass, sand, gravel, clay, and snow layers (snowballs).</li>
  <li><strong>Shears:</strong> Collect leaves and dead bushes intact; shear wool from live sheep.</li>
  <li><strong>Glass Cutter:</strong> Recovers clear and stained glass shapes intact without shattering.</li>
  <li><strong>Bedrock:</strong> Slowly breakable (~12 s, no drop) <em>only</em> with a ${a.chip("mdsm:tantalum_hafnium_carbide_pickaxe")}.</li>
</ul>

<h2>Live interfaces &amp; inventory controls</h2>
<p>Inventory, crafting tables, chests, furnaces, electrical panels, and machine menus keep the world <strong>running live</strong>—time, weather, power, fuel, and hazards do not pause. Press <code>Esc</code> to pause gameplay (or close an open UI).</p>
<ul>
  <li><code>Shift + Right-Click</code>: Place a held block directly against a chest, furnace, or functional block.</li>
  <li><code>Shift + Left-Click</code>: Transfer stacks between backpack, hotbar, armor/face slots, and open containers.</li>
  <li><code>Right-Click Drag</code>: Spread one item from the cursor stack into each hovered slot.</li>
  <li><code>Double Left-Click</code>: Gather matching stacks across open inventory regions into the cursor.</li>
</ul>

<h2>Health, armor, breath &amp; sleep</h2>
<p>Food restores health immediately on use. Armor equips across four defensive slots (Helmet, Chestplate, Leggings, Boots) plus a fifth <strong>Face</strong> slot for ${a.chip("mdsm:locator_glasses")}. Tooltips display durability, armor points, attack damage, swing speed, and perks in blue below the item name. Underwater breath appears only when your head is submerged and lasts 15 seconds. Beds skip to morning when sunlight is 11 or lower and no hostile mobs are within 10 blocks. Fired arrows in Survival have a 33% chance to drop back as collectible items on solid impact.</p>

<h2>Swimming &amp; wooden boats</h2>
<p>Fluids follow classic Beta 1.7.3 drag and buoyancy. Entering water cancels fall damage, slows movement to 2 blocks/s, and pushes entities along flowing currents. Hold <code>Space</code> to swim upward and auto-hop onto flush banks. Lava applies heavy 0.8 blocks/s drag and ignites players and mobs.</p>
<p>Craft a ${a.chip("mdsm:wooden_boat")} from 5 planks in a U-shape at a crafting table. Right-click water or a block top to place, right-click to board, steer with <code>WASD</code> relative to your look direction, and press <code>Shift</code> or right-click to dismount. Crashing headfirst at cruising speed shatters it into 3 planks and 2 sticks.</p>

<h2>Explosives (TNT &amp; powders)</h2>
<p>Grind ${a.chip("mdsm:flint")} in a ${a.chip("mdsm:mortar_and_pestle")} for 3 ${a.chip("mdsm:flint_dust")}, mix with ${a.chip("mdsm:charcoal")} (not mined coal) in the mortar for 3 ${a.chip("mdsm:gunpowder")}, and craft 4 ${a.chip("mdsm:tnt")} at the ${a.chip("mdsm:metalworking_bench")} with gravel and sand. Right-click placed TNT with ${a.chip("mdsm:flint_and_steel")} for a 4-second fuse. TNT chain-ignites neighbors, spares bedrock, and drops <strong>100%</strong> of blown-up blocks.</p>
${a.recipeByKey("mdsm:tnt")}

<h2>Camera views</h2>
<p>Press <code>F5</code> to cycle first-person, third-person back, and third-person front views. Third-person and multiplayer show your full Blockbench <code>.bbmodel</code> player rig with equipped armor, ${a.chip("mdsm:locator_glasses")}, and held items.</p>`
    },

    {
      slug: "depth-heat",
      title: "Depth & Heat System",
      subtitle: "Subterranean heat layers from Y = 0 down to the Inner Core, gear rules, burning, and overheating",
      section: "Survival & Progression",
      categories: ["Subterranean", "Progression", "Hazards"],
      icon: "mdsm:lava_bucket",
      infobox: (a) => ({
        title: "Subterranean Heat",
        imageKey: "mdsm:obsidian",
        sections: [
          {
            heading: "Thresholds",
            rows: [
              ["Heat starts", "<code>Y &lt; 0</code>"],
              ["Layer span", "128 blocks each"],
              ["Total layers", `${a.data.depthLayers.length} (Surface + 8)`],
              ["Instant burn", "<code>Y &le; -768</code>"],
              ["Visual tint", "Progresses to Y = -1024"]
            ]
          },
          {
            heading: "Exemptions",
            rows: [
              ["Heat-proof item", a.chip("mdsm:obsidian_sack")],
              ["Immune pet", "Slime pets"],
              ["Working stations", "Regular furnaces, kilns, smokers, benches"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Deep Ores, Alloys & Gear", href: "article.html?p=deep-gear" },
        { label: "Obsidian Sacks & Locator", href: "article.html?p=subterranean-tools" },
        { label: "Cubic Worlds & Far Lands", href: "article.html?p=world" }
      ],
      body: (a) => {
        const layerRows = a.data.depthLayers.map((l) => [
          `<strong>${a.html(l.name)}</strong>`,
          `<code>${a.fmtY(l.minY)}</code> .. <code>${a.fmtY(l.maxY)}</code>`,
          l.hasHeat ? a.html(l.minArmor) : '<span class="badge safe">No heat</span>',
          l.hasHeat ? a.html(l.minTool) : "Any",
          l.hasHeat
            ? (l.itemBurnSeconds <= 0
              ? '<span class="badge heat">Instant (0s)</span>'
              : `${l.itemBurnSeconds}s`)
            : "Never",
          l.hasHeat ? `${l.baseHeatDamage} HP / ${l.heatTickInterval}s` : "&mdash;"
        ]);
        return `
<p>Everything below <strong>Y = 0</strong> enters progressively hotter subterranean layers. A subtle orange-red post-process vignette fades in smoothly beneath Y = 0 and intensifies down to Y = -1024. The central data-driven <code>DepthHeatSystem</code> drives survival hazards, tool wear, dropped-item burning, pet AI, machine overheating, and the ${a.chip("mdsm:locator_glasses")} HUD.</p>

<h2>Depth layers &amp; requirements</h2>
${a.table(["Layer", "Y Range (incl.)", "Min Armor Tier", "Min Tool Tier", "Dropped Item Burn", "Base Heat DoT"], layerRows)}

<h2>Wood penalties &amp; flammable blocks</h2>
<ul>
  <li><strong>Wood tools:</strong> Using any Wood tool below Y = 0 <strong>breaks it instantly</strong>.</li>
  <li><strong>Wood armor:</strong> Wearing any piece of Wood armor below Y = 0 <strong>sets the player on fire</strong>.</li>
  <li><strong>Flammable blocks:</strong> Planks, logs, leaves, wool, and similar flammable blocks placed below Y = 0 ignite automatically via lightweight ticks (no laggy full-chunk scans).</li>
</ul>

<h2>Armor protection, partial mitigation &amp; tool wear</h2>
<p>If your equipped armor sits below the current layer's <strong>Min Armor Tier</strong> (or you are missing armor pieces), you take periodic heat damage and your armor gradually loses durability. However, equipped armor always grants <strong>partial mitigation</strong> proportional to its tier relative to the requirement—wearing Iron in Mantle Layer 2 hurts far less than going unarmored. Creative and invulnerable players are unaffected.</p>
<p>Using a tool whose <code>HeatTier</code> is below the layer's <strong>Min Tool Tier</strong> multiplies its durability loss per use by <code>2 &times; tierDeficit</code>:</p>
<ul>
  <li>1 tier below = <strong>2&times;</strong> wear</li>
  <li>2 tiers below = <strong>4&times;</strong> wear</li>
  <li>3 tiers below = <strong>6&times;</strong> wear</li>
</ul>

<h2>Dropped item burning</h2>
<p>Normal items dropped below Y = 0 accumulate a heat-burn timer and vanish in a brief fire/smoke puff once the layer's <strong>Item Burn</strong> duration elapses. At Outer Core Layer 2 (<code>Y &le; -768</code>) and Inner Core, unprotected dropped items burn <strong>instantly</strong>.</p>
${a.callout("tip", "Safe Storage", `<p>${a.chip("mdsm:obsidian_sack")} is marked <code>HeatProof</code>—a dropped Obsidian Sack never burns at any depth, keeping everything stored inside safe even in the Inner Core.</p>`)}

<h2>Slime pets &amp; machine overheating</h2>
${a.callout("warn", "Overheated - Too Deep", `<p>All powered electrical machines and generators lock out below Y = 0 and display <code>OVERHEATED - TOO DEEP</code>. You must haul deep ores back above Y = 0 to alloy them in an ${a.chip("mdsm:electric_furnace")}. Non-powered stations (regular ${a.chip("mdsm:furnace")}, ${a.chip("mdsm:blast_furnace")}, ${a.chip("mdsm:smoker")}, ${a.chip("mdsm:brick_kiln")}, ${a.chip("mdsm:crafting_table")}, and ${a.chip("mdsm:metalworking_bench")}) keep working normally underground.</p>`)}
<p>Tamed <strong>Slime pets</strong> refuse to pathfind or teleport below Y = 0; they wait safely above ground until you return. If a slime accidentally falls below Y = 0, it remains immune to heat damage.</p>`;
      }
    },

    {
      slug: "deep-gear",
      title: "Deep Ores, Alloys & Gear Tiers",
      subtitle: "Five subterranean progression tiers from Titanium to Tantalum Hafnium Carbide (THC) and slow Bedrock breaking",
      section: "Survival & Progression",
      categories: ["Subterranean", "Progression", "Equipment", "Ores"],
      icon: "mdsm:tantalum_hafnium_carbide_pickaxe",
      infobox: (a) => ({
        title: "Deep Progression",
        imageKey: "mdsm:tantalum_hafnium_carbide_ingot",
        sections: [
          {
            heading: "Summary",
            rows: [
              ["New deep ores", "5 (Y -256 .. -895)"],
              ["New alloys/ingots", "6"],
              ["Gear tiers", "5 full tool &amp; armor sets"],
              ["Bedrock breaker", a.chip("mdsm:tantalum_hafnium_carbide_pickaxe")]
            ]
          },
          {
            heading: "Notable Perks",
            rows: [
              ["Titanium armor", "+7.5% speed/set bonus"],
              ["THC full set", "Fall damage immunity"],
              ["THC tools/sword", "Ignites mobs (6 s)"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Depth & Heat System", href: "article.html?p=depth-heat" },
        { label: "Geology, Strata & Ores", href: "article.html?p=geology" },
        { label: "Machines & Towers", href: "article.html?p=machines" }
      ],
      body: (a) => {
        const deepOres = a.data.oreBands.filter((b) => {
          const blk = a.blockById(b.blockId);
          return blk && blk.isDeepOre;
        }).map((b) => {
          const blk = a.blockById(b.blockId);
          return [
            a.blockChip(blk.id),
            `<code>${b.minY}</code> .. <code>${b.maxY}</code> (peak <code>${b.peakY}</code>)`,
            `${b.minVein}&ndash;${b.maxVein}`,
            a.html(b.requiredTier.replace(/([a-z])([A-Z])/g, "$1 $2"))
          ];
        });

        const efId = a.blockByKey("mdsm:electric_furnace")?.id;
        const alloyRows = a.data.processing
          .filter((r) => r.block === efId && /Hardened Steel|Tungsten Carbide|Tantalum Hafnium/.test(r.name))
          .map((r) => [
            r.ingredients.map((i) => `${i.count}&times; ${a.itemChip(i.id)}`).join(" + "),
            `${r.count}&times; ${a.itemChip(r.output)}`,
            `${r.seconds}s · ${a.power(r.watts)}`
          ]);

        const tierRows = a.data.deepTiers.map((t) => {
          const perks = [];
          if (t.movementSpeedBonus > 0) perks.push(`+${Math.round(t.movementSpeedBonus * 1000) / 10}% speed (per-piece bonus)`);
          if (t.movementSpeedBonus < 0) perks.push(`${Math.round(t.movementSpeedBonus * 1000) / 10}% speed (heavy)`);
          if (t.setFallDamageImmune) perks.push("Full-set fall immunity");
          if (t.igniteSeconds > 0) perks.push(`Ignites mobs ${t.igniteSeconds}s`);
          if (t.prefix === "tantalum_hafnium_carbide") perks.push("Breaks Bedrock (~12s)");
          return [
            `<strong>${a.html(t.displayName)}</strong><br><span class="muted">${a.html(t.heatTier)}</span>`,
            a.itemChip(t.ingotId),
            `${a.num(t.toolDurability)}`,
            `${t.miningSpeed} / ${t.attackCooldown}s`,
            `${t.swordDamage} / ${t.toolDamage}`,
            `${t.helmetPoints}/${t.chestplatePoints}/${t.leggingsPoints}/${t.bootsPoints} (${t.helmetPoints + t.chestplatePoints + t.leggingsPoints + t.bootsPoints})`,
            perks.length ? perks.join("<br>") : "&mdash;"
          ];
        });

        return `
<p>Deep subterranean progression unlocks five ore bands strictly aligned with the heat layers below Y = -256. Each ore adapts its background rock texture dynamically to all six natural host rocks (Stone, Limestone, Slate, Granite, Basalt, and Marble). Because ${a.chip("mdsm:electric_furnace")} units overheat below Y = 0, you mine raw ores in the depths and haul them up to the surface to alloy them.</p>

<h2>Deep ore bands &amp; pickaxe gating</h2>
${a.table(["Ore", "Y Band", "Vein Size", "Required Pickaxe"], deepOres)}

<h2>Smelting &amp; Electric Furnace alloying</h2>
<p><strong>${a.chip("mdsm:titanium_ingot")}</strong>, <strong>${a.chip("mdsm:molybdenum_ingot")}</strong>, and <strong>${a.chip("mdsm:tantalum_ingot")}</strong> smelt directly from their ores in any furnace (regular, blast, or electric). The three endgame carbides/alloys require multi-ingredient alloying in an ${a.chip("mdsm:electric_furnace")} on the surface:</p>
${a.table(["Ingredients", "Output", "Reference Time / Power"], alloyRows)}
<p class="muted">Note: ${a.chip("mdsm:tungsten_nugget")} (found in Desert Fox mouths) can also be packed 9:1 into ${a.chip("mdsm:tungsten_carbide_ingot")}.</p>

<h2>The five deep gear tiers</h2>
<p>Every deep tier includes a full tool set (Pickaxe, Axe, Sword, Shovel, Hoe) and a 4-piece armor set (Helmet, Chestplate, Leggings, Boots) with its own <code>64&times;64</code> Box UV armor rig texture. In-game, Tantalum Hafnium Carbide equipment uses the short name prefix <strong>THC</strong> (e.g., <em>THC Pickaxe</em>, <em>THC Chestplate</em>) while the ingot keeps its full name.</p>
${a.table(["Tier / HeatTier", "Ingot", "Tool Uses", "Speed / Cooldown", "Sword / Tool DMG", "Armor Pts (H/C/L/B)", "Special Perks"], tierRows)}

<h2>Slow Bedrock breaking</h2>
<p>All pickaxes below THC still cannot break ${a.chip("mdsm:bedrock")}. Only a <strong>${a.chip("mdsm:tantalum_hafnium_carbide_pickaxe")}</strong> can mine Bedrock, taking roughly <strong>12 seconds</strong> per block and dropping nothing—allowing deliberate passages through the floor ramp down into the pure Bedrock below Y = -1024.</p>`;
      }
    },

    {
      slug: "subterranean-tools",
      title: "Obsidian Sacks & Locator Glasses",
      subtitle: "Heat-proof bundle storage, the 5th Face equipment slot, live 3D preview, and visor HUD",
      section: "Survival & Progression",
      categories: ["Subterranean", "Tools", "Equipment"],
      icon: "mdsm:obsidian_sack",
      infobox: (a) => ({
        title: "Subterranean Gear",
        imageKey: "mdsm:locator_glasses",
        sections: [
          {
            heading: "Obsidian Sack",
            rows: [
              ["Capacity", `${a.data.meta.obsidianSackMaxWeight} weight`],
              ["Heat-proof", '<span class="badge safe">Yes (never burns)</span>'],
              ["Nesting", "Disallowed"],
              ["Stack size", "1"]
            ]
          },
          {
            heading: "Locator Glasses",
            rows: [
              ["Slot", "Face (5th slot)"],
              ["HUD theme", "Green on black"],
              ["Below Y = 0", "Recommended gear + warning"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Depth & Heat System", href: "article.html?p=depth-heat" },
        { label: "Teleporters & Fairies", href: "article.html?p=teleporters" }
      ],
      body: (a) => `
<h2>Obsidian Sacks (heat-proof bundles)</h2>
<p>The ${a.chip("mdsm:obsidian_sack")} works like a bundle designed for deep mining expeditions. It stores mixed items up to a shared capacity of <strong>${a.data.meta.obsidianSackMaxWeight} item-weight</strong>:</p>
<ul>
  <li><strong>64-stack items</strong> (ores, ingots, stone): <strong>1 weight</strong> each.</li>
  <li><strong>16-stack items</strong> (snowballs): <strong>4 weight</strong> each.</li>
  <li><strong>Unstackable items</strong> (tools, armor, full buckets): <strong>64 weight</strong> each.</li>
</ul>
<p>In your inventory, <strong>right-click an item onto the sack</strong> (or pick up the sack and right-click an item) to insert items up to capacity. <strong>Right-click with an empty cursor/target</strong> to extract the top item (LIFO). Obsidian Sacks cannot be placed inside other Obsidian Sacks. Tooltips show current weight fill and contents. Because they carry <code>HeatProof = true</code>, dropped Obsidian Sacks <strong>never burn at any depth</strong>—even below Y = -768—and their contents persist in player inventories, chests, and dropped entities.</p>
${a.recipeByKey("mdsm:obsidian_sack")}

<h2>Face equipment slot &amp; live 3D player preview</h2>
<p>The inventory screen includes a <strong>5th equipment slot (Face)</strong> alongside Helmet, Chestplate, Leggings, and Boots, plus a live <strong>3D player model preview</strong> that tracks your cursor and displays all equipped armor and face gear in real time. Face gear persists across saves and syncs in multiplayer.</p>

<h2>Locator Glasses</h2>
<p>Equip ${a.chip("mdsm:locator_glasses")} in the Face slot to display a sleek green-and-black bordered HUD visor showing:</p>
<ul>
  <li>Current <strong>Biome</strong> name</li>
  <li>Exact <strong>Coordinates</strong> (<code>X, Y, Z</code>)</li>
  <li><strong>12-hour AM/PM Clock</strong> derived from in-game world time</li>
  <li>Current <strong>Depth Layer</strong> directly from <code>DepthHeatSystem</code> (e.g., <em>Surface</em>, <em>Mantle 1</em>, <em>Outer Core 2</em>, <em>Inner Core</em>)</li>
  <li><strong>Below Y = 0 only:</strong> The layer's <strong>Recommended Gear</strong> plus a clear warning indicator whenever your equipped armor does not meet the required heat tier.</li>
</ul>
${a.recipeByKey("mdsm:locator_glasses")}`
    },

    {
      slug: "teleporters",
      title: "Paired Teleporters & Fairies",
      subtitle: "Willow Fen Fairies, Fairy Dust, and zero-wiring bound teleporter pads",
      section: "Survival & Progression",
      categories: ["Subterranean", "Mobs", "Functional Blocks"],
      icon: "mdsm:teleporter",
      infobox: (a) => ({
        title: "Paired Teleporters",
        imageKey: "mdsm:teleporter",
        sections: [
          {
            heading: "Pad Specs",
            rows: [
              ["Height", `${a.data.meta.teleporterPadTexels}/16 block (trapdoor-height)`],
              ["Crafting station", a.chip("mdsm:metalworking_bench")],
              ["Yield", "2 bound pads / craft"],
              ["Max stack", "2 (same PairId only)"],
              ["Harvesting", "Fast by bare hand"]
            ]
          },
          {
            heading: "Teleportation",
            rows: [
              ["Cooldown", "1.5 s arrival"],
              ["Anti-ping-pong", "Step-off latch"],
              ["Deep cubic sync", "Loads floor &amp; headroom"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Mobs, Wildlife & Pets", href: "article.html?p=mobs" },
        { label: "Obsidian Sacks & Locator", href: "article.html?p=subterranean-tools" },
        { label: "Biomes, Flora & Structures", href: "article.html?p=biomes" }
      ],
      body: (a) => `
<h2>Willow Fen Fairies &amp; Fairy Dust</h2>
<p><strong>Willow Fen Fairies</strong> are rare, peaceful, flying mobs that spawn exclusively in <strong>Willow Fen</strong> biomes. They feature animated butterfly wings, crystalline chime audio, and gentle pastel sparkle particles while hovering. Killing a Fairy guarantees a drop of <strong>2&ndash;4 ${a.chip("mdsm:fairy_dust")}</strong>.</p>

<h2>Crafting a bound pair</h2>
<p>Craft ${a.chip("mdsm:teleporter")} at the ${a.chip("mdsm:metalworking_bench")} using 4&times; ${a.chip("mdsm:copper_wire")} in the corners, 4&times; ${a.chip("mdsm:steel_ingot")} on the edges, and 1&times; ${a.chip("mdsm:fairy_dust")} in the center. Each craft yields <strong>2 permanently bound pads</strong> sharing a unique <code>PairId</code> (displayed in tooltips as a short tag like <code>#A1B2C3</code>).</p>
${a.recipeByKey("mdsm:teleporter")}

<h2>Exact pair binding &amp; relocation</h2>
<ul>
  <li><strong>No cross-stacking:</strong> Teleporters from different pairs never stack together and never link to each other.</li>
  <li><strong>Trapdoor-height pad:</strong> Placed teleporters are solid, non-opaque <strong>${a.data.meta.teleporterPadTexels}/16-block</strong> pads, making them easy to step onto inside standard 2-block-tall rooms.</li>
  <li><strong>Bare-hand pickup:</strong> Break any placed pad quickly with your bare hand—it always drops itself while preserving its exact <code>PairId</code> so you can relocate pairs freely.</li>
</ul>

<h2>Step-to-teleport &amp; deep vertical safety</h2>
<p>Once both pads of a pair are placed and registered in the world's persistent <code>TeleporterRegistry</code>, simply walk onto either pad to teleport safely onto its partner. A <strong>1.5-second arrival cooldown</strong> and <strong>step-off latch</strong> prevent ping-pong loops until you step off the destination pad. Long-distance and deep vertical cubic-chunk teleports automatically stream both the destination floor and headroom sections before moving you so you never fall through unloaded terrain.</p>`
    },

    {
      slug: "world",
      title: "Cubic Worlds, Terrain & Far Lands",
      subtitle: "Infinite unified 16x16x16 cubic chunks, caves, subterranean lava, surface lava pools, and Far Lands",
      section: "World & Ecology",
      categories: ["World Generation", "Terrain"],
      icon: "mdsm:bedrock",
      infobox: (a) => ({
        title: "Overworld Bounds",
        imageKey: "mdsm:grass",
        sections: [
          {
            heading: "Infinite Mode",
            rows: [
              ["Section size", "16 &times; 16 &times; 16"],
              ["Y Range", `<code>${a.num(a.data.meta.minY)}</code> .. <code>${a.num(a.data.meta.maxY)}</code>`],
              ["Bedrock ramp", `<code>${a.data.meta.bedrockRampTopY}</code> .. <code>${a.data.meta.bedrockFloorY}</code>`],
              ["Below -1024", "Pure solid Bedrock"],
              ["Sea level", "Y = 63"]
            ]
          },
          {
            heading: "Far Lands",
            rows: [
              ["Starts around", "X or Z <code>&plusmn;12,550,824</code>"],
              ["Legacy option", "1024 &times; 128 &times; 1024"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Biomes, Flora & Structures", href: "article.html?p=biomes" },
        { label: "Geology, Strata & Ores", href: "article.html?p=geology" },
        { label: "Depth & Heat System", href: "article.html?p=depth-heat" }
      ],
      body: (a) => `
<h2>World types &amp; unified cubic chunks</h2>
<p><strong>Infinite</strong> is the primary development target and default world type. Terrain, caves, lighting, fluids, and persistence run on unified <strong>16&times;16&times;16 cubic sections</strong> from <code>Y = ${a.num(a.data.meta.minY)}</code> up to <code>Y = ${a.num(a.data.meta.maxY)}</code>, stored in compressed Zstd region files (<code>s.rx.ry.rz.mdr</code>). Surface columns unload cleanly when you descend deep underground so memory stays bounded. <strong>Legacy</strong> remains as a finite 1024&times;128&times;1024 option.</p>
<p>Bedrock transitions through a smooth density ramp from <code>Y = ${a.data.meta.bedrockRampTopY}</code> to <code>Y = ${a.data.meta.bedrockFloorY}</code>, then generates <strong>pure solid ${a.chip("mdsm:bedrock")} downward below -1024</strong> instead of dropping into void (reserved as a clean seam for future subterranean content).</p>

<h2>Surface, rivers &amp; coasts</h2>
<p>A 3D density field builds rolling land, hills, and occasional overhangs. Sea water fills basins near <code>Y = 63</code>. Separate lake, pond, and river stages shape beds and shores, alternating open coasts between sandy beaches, grassy banks, and gravel/stone shores. Natural sand grades through a thin sandstone band above rock. Clay forms near shallow sandy water, in riverbed sediment, and along Willow Fen marsh banks.</p>

<h2>Caves, subterranean lava &amp; surface lava pools</h2>
<p>A unified 3D tunnel carver cuts winding cave systems from the surface down through the deep mantle. Deep lava pools and wall springs spawn inside solid rock containment pockets (with 2&ndash;4 block warped ${a.chip("mdsm:basalt")} contact shells), waking naturally when players approach. On the surface, rare Beta-style lava pools (~1 in 159 land chunks) form recessed stone/basalt-rimmed basins on dry land.</p>

<h2>The Far Lands</h2>
<p>Around X or Z <code>&plusmn;12,550,824</code>, the terrain noise's saturating lattice conversion extrapolates outside its normal range, producing dramatic towering walls (edges) and chaotic lattices (corners). Use <code>/tp 12550824 128 0</code> in a cheats-enabled Infinite world to inspect them. Far Lands terrain is independent of the optional <code>/precision</code> visual camera setting.</p>`
    },

    {
      slug: "biomes",
      title: "Biomes, Flora & Structures",
      subtitle: "All eight overworld biomes, nine wood families, wildflowers, desert flora, dungeons, and five overworld structures",
      section: "World & Ecology",
      categories: ["World Generation", "Biomes", "Structures"],
      icon: "mdsm:sapling",
      infobox: (a) => ({
        title: "Ecology & Structures",
        imageKey: "mdsm:lavender",
        sections: [
          {
            heading: "Counts",
            rows: [
              ["Overworld biomes", "8"],
              ["Wood families", "9"],
              ["Structures", `${a.data.structures.length} + Dungeons`],
              ["Locator cmd", "<code>/locate biome</code><br><code>/locate structure</code>"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Cubic Worlds & Far Lands", href: "article.html?p=world" },
        { label: "Mobs, Wildlife & Pets", href: "article.html?p=mobs" },
        { label: "Controls & Commands", href: "article.html?p=commands" }
      ],
      body: (a) => {
        const structRows = a.data.structures.map((s) => [
          `<strong>${a.html(s.name)}</strong><br><code>${a.html(s.key)}</code>`,
          s.biomes.map((b) => a.html(b)).join(", "),
          `<code>/locate structure ${a.html(s.key)}</code>`
        ]);
        return `
<p>Infinite generation samples smooth multi-octave temperature, moisture, and elevation fields to blend <strong>eight overworld biomes</strong> at ~2.75&times; classic scale.</p>

<h2>Overworld biomes</h2>
${a.table(["Biome", "Climate", "Signature Terrain, Flora &amp; Wildlife"], [
  ["<strong>Temperate</strong>", "Moderate", "Oak, maple, sycamore, willow (plus rare spring cherry blossoms), mixed flower patches, uncommon lavender, shoreline crops. Deer, wolves, tigers, rabbits, birds."],
  ["<strong>Wildflower Meadows</strong>", "Temperate, open hills", "Rolling sunlit hills, sparse trees, dense roses/dandelions/meadow flowers, uncommon lavender, shoreline crops. Deer, rabbits, pheasants, turkeys, songbirds."],
  ["<strong>Willow Fen</strong>", "Cool/temperate wetland", "Marsh pools, clay banks, abundant sugarcane, weeping willows, glowing dusk/night fireflies. Marsh frogs, rare Slime pets, and exclusive Willow Fen Fairies."],
  ["<strong>Alpine Highlands</strong>", "High elevation", "Folded slate/stone crags, granite intrusions, volcanic basalt dikes (zero limestone), sparse pine/larch below snowline, year-round snow caps &amp; sparkles. Mountain goats, grizzly bears, wolves."],
  ["<strong>Snowy Forest</strong>", "Cold, moist", "Frosted spruce, fir, pine, and larch conifers, snow ground, ice floes, year-round snowfall &amp; sparkles. Grizzly bears, wolves, snow rabbits, ravens, snowy owls."],
  ["<strong>Ice Flats</strong>", "Cold, dry, flat", "Windswept snowy plains, frozen lakes, sparse stunted spruces, year-round snowfall. Snow rabbits, ravens."],
  ["<strong>Dry Scrublands</strong>", "Warm, semi-arid", "Golden-olive dry grass with matching side overlays, patchy dirt/sand/sandstone, scrub oaks, dead bushes, brittlebush, desert marigolds, prickly pear. Desert foxes, coyotes, tigers, rabbits."],
  ["<strong>Desert</strong>", "Hot, dry", "Sand, sandstone layers, tall cacti, dead bushes, brittlebush, desert marigolds, fruiting prickly pear cacti. Little water, no rain. Desert foxes, coyotes."]
])}

<h2>Nine wood families</h2>
<p><strong>Deciduous (5):</strong> Oak, Maple (common in autumn), Sycamore, Weeping Willow, and Cherry (rare spring blossom trees emitting falling pink petals). <strong>Conifers (4):</strong> Spruce, Fir, Pine, and Larch (golden needles in autumn). Every wood family has directional logs, planks, stairs, slabs, double slabs, fences, fence gates, doors, trapdoors, signs, and saplings. Shared recipes accept any wood species via the <code>AnyPlanks</code> and <code>AnyLog</code> tags.</p>

<h2>Flora highlights</h2>
<ul>
  <li><strong>Wildflowers &amp; Lavender:</strong> Roses, dandelions, cornflowers, daisies, marigolds, spring peonies/violets, and uncommon ${a.chip("mdsm:lavender")} (drops 1&ndash;4; calms tamed Slime pets).</li>
  <li><strong>Desert flora:</strong> ${a.chip("mdsm:brittlebush")} and ${a.chip("mdsm:desert_marigold")} (yellow dye), plus fruiting ${a.chip("mdsm:prickly_pear")} (right-click for 1&ndash;2 ${a.chip("mdsm:tuna")} healing 3 HP; regrows in 5&ndash;10 min; grinds into green/magenta dye).</li>
  <li><strong>Shorelines:</strong> ${a.chip("mdsm:sugarcane")} patches (abundant in Willow Fen) and wild carrot/potato patches along temperate, meadow, and fen coasts.</li>
</ul>

<h2>Overworld structures &amp; dungeons</h2>
<p>Five deterministic, chunk-safe biome structures spawn on 16&times;16-chunk regions with curated loot chests, alongside classic cave-connected cobblestone/mossy cobblestone <strong>dungeons</strong> (1&ndash;3 chests). Locate any structure or dungeon with <code>/locate structure</code>.</p>
${a.table(["Structure / Key", "Biomes", "Locate Command"], structRows)}
<p class="muted">Dungeons can also be found directly with <code>/locate structure dungeon</code>.</p>`;
      }
    },

    {
      slug: "geology",
      title: "Geology, Strata & Ores",
      subtitle: "Six natural host rocks, macro provinces, lava-contact basalt, dynamic ore variants, and ore depth bands",
      section: "World & Ecology",
      categories: ["World Generation", "Ores", "Building"],
      icon: "mdsm:granite",
      infobox: (a) => ({
        title: "Geological System",
        imageKey: "mdsm:marble",
        sections: [
          {
            heading: "Host Rocks (6)",
            rows: [
              ["Standard", a.chip("mdsm:stone")],
              ["Sedimentary", a.chip("mdsm:limestone")],
              ["Metamorphic", a.chip("mdsm:slate")],
              ["Igneous", a.chip("mdsm:granite")],
              ["Volcanic", a.chip("mdsm:basalt")],
              ["Rare lens", a.chip("mdsm:marble")]
            ]
          },
          {
            heading: "Ore Features",
            rows: [
              ["Ore bands", `${a.data.oreBands.length}`],
              ["Host texture", "26-neighbor plurality"],
              ["Crafting tag", "<code>AnyStone</code>"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Deep Ores, Alloys & Gear", href: "article.html?p=deep-gear" },
        { label: "Cubic Worlds & Far Lands", href: "article.html?p=world" },
        { label: "Building, Glass & Decor", href: "article.html?p=building" }
      ],
      body: (a) => {
        const rockRows = a.data.rockFamilies.map((f) => [
          a.blockChip(f.raw),
          a.blockChip(f.crafted),
          a.blockChip(f.slab),
          a.blockChip(f.stairs)
        ]);
        const oreRows = a.data.oreBands.map((b) => [
          a.blockChip(b.blockId),
          `<code>${b.minY}</code> .. <code>${b.maxY}</code>`,
          `<code>${b.peakY}</code>`,
          `${b.minVein}&ndash;${b.maxVein}`,
          a.html(b.requiredTier.replace(/([a-z])([A-Z])/g, "$1 $2"))
        ]);
        return `
<p>Beneath the surface, MDSM generates <strong>six natural host rock types</strong> arranged across smooth macro geological provinces rather than random noise speckles. Every raw rock drops itself when mined and satisfies the shared <code>AnyStone</code> crafting tag (furnaces, blast furnaces, stone tools, and stone armor).</p>

<h2>Rock distribution &amp; formations</h2>
<ul>
  <li><strong>Macro provinces (~960-block scale):</strong> Folded strata alternate between ${a.chip("mdsm:stone")}, ${a.chip("mdsm:limestone")}, and ${a.chip("mdsm:slate")}.</li>
  <li><strong>Granite plutons:</strong> Cohesive 56&ndash;90-wide ${a.chip("mdsm:granite")} intrusions spaced on ~260-block cells.</li>
  <li><strong>Abyssal &amp; lava-contact Basalt:</strong> Deep depths (<code>foldY &le; -768</code>) transition into columnar ${a.chip("mdsm:basalt")}. Subterranean lava pools bake warped 2&ndash;4-block Basalt contact shells seamlessly across section boundaries.</li>
  <li><strong>Marble lenses:</strong> Rare luminous ivory ${a.chip("mdsm:marble")} lenses ringed by Limestone contact aureoles.</li>
  <li><strong>Alpine Highlands geology:</strong> Features <strong>zero Limestone</strong>—instead exposing folded Slate/Stone cliffs, Granite intrusions, and volcanic Basalt dikes.</li>
</ul>

<h2>Crafted geological stone families</h2>
${a.table(["Raw Rock", "Crafted (2&times;2)", "Slab", "Stairs"], rockRows)}

<h2>Dynamic host-rock ore textures</h2>
<p>All 9 ores (Coal, Copper, Iron, Diamond, Titanium, Molybdenum, Tantalum, Tungsten, and Hafnium) automatically adopt the texture of their surrounding host rock at mesh time using a <strong>26-neighbor natural-rock plurality</strong> resolver (breaking ties by 6 cardinal faces, falling back to classic Stone when exposed in air). No duplicate ore block IDs are needed.</p>

<h2>Complete ore depth bands</h2>
${a.table(["Ore", "Y Range", "Peak Y", "Vein Size", "Min Pickaxe"], oreRows)}`;
      }
    },

    {
      slug: "mobs",
      title: "Mobs, Wildlife & Pets",
      subtitle: "All 27 species: farm animals, hostiles, biome wildlife, birds, Slime pets, Willow Fen Fairies, and Desert Fox mouth loot",
      section: "World & Ecology",
      categories: ["Mobs", "Wildlife", "Pets"],
      icon: "mdsm:fairy_dust",
      infobox: (a) => ({
        title: "Mobs Overview",
        imageKey: "mdsm:copper_nugget",
        sections: [
          {
            heading: "Species Breakdown",
            rows: [
              ["Total species", `${a.data.mobs.length}`],
              ["Classic farm", "4"],
              ["Hostile cave", "3"],
              ["Wildlife &amp; birds", "18"],
              ["Special / pets", "Slime Pet, Fairy"]
            ]
          },
          {
            heading: "Desert Fox Mouth",
            rows: [
              ["Take item", "Right-click"],
              ["Aggro", "None (grumbles + &#x1F4A2;)"],
              ["Spawn chance", "75% holding item"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Teleporters & Fairies", href: "article.html?p=teleporters" },
        { label: "Biomes, Flora & Structures", href: "article.html?p=biomes" },
        { label: "Depth & Heat System", href: "article.html?p=depth-heat" }
      ],
      body: (a) => {
        const mobRows = a.data.mobs.map((m) => {
          const drops = [];
          if (m.drop) drops.push(`${a.itemLink(m.drop)} (1&ndash;${m.maximumDrop})`);
          if (m.meatDrop) drops.push(`${a.itemLink(m.meatDrop)} (1&ndash;${m.maximumMeatDrop})`);
          if (m.key === "mdsm:fairy") drops.length = 0, drops.push(`${a.chip("mdsm:fairy_dust")} (2&ndash;4)`);
          if (m.key === "mdsm:tiger") drops.push(`${a.chip("mdsm:tiger_fang")} (1&ndash;2)`);
          if (m.key === "mdsm:desert_fox") drops.push("Held mouth item");
          const badge = m.faction === "Hostile" ? "heat" : m.faction === "Neutral" ? "accent" : "safe";
          return [
            `<strong>${a.html(m.name)}</strong><br><span class="muted"><code>${a.html(m.key)}</code></span>`,
            `<span class="badge ${badge}">${a.html(m.faction)}</span>`,
            a.html(m.locomotion),
            `${m.health}`,
            `${m.speed.toFixed(2)}`,
            drops.length ? drops.join("<br>") : "&mdash;",
            m.immunities.length ? m.immunities.join(", ") : "&mdash;"
          ];
        });
        return `
<p>Every mob uses a custom Blockbench <code>.bbmodel</code> rig with exact-fit Box UV textures, smooth head tracking, walk-cycle calibration, breathing, cold-weather breath puffs in snowy biomes, local A* obstacle pathfinding, hazard/cliff avoidance, and mob-to-mob separation. All mobs strictly ignore Creative players.</p>

<h2>Desert Fox mouth-held treasures</h2>
<p>Adult <strong>Desert Foxes</strong> roam Deserts and Dry Scrublands carrying scavenged treasures visibly in their mouths (75% spawn chance, and empty-mouth foxes forage a new item every 3&ndash;6 minutes). <strong>Right-click a Desert Fox</strong> holding an item to take it peacefully without harming the fox—it plays a grumpy huff/grumble, flattens its ears, shakes its head, and gives off red <strong>&#x1F4A2;</strong> anger-vein marks, but <strong>never aggros</strong>.</p>
${a.table(["Item", "Chance", "Notes"], [
  [a.chip("mdsm:flint"), "30.0%", "Arrows, Flint &amp; Steel, Flint Dust"],
  [a.chip("mdsm:bone"), "26.0%", "Bone Meal"],
  [a.chip("mdsm:copper_nugget"), "24.0%", "9&times; &harr; 1&times; Copper Ingot"],
  [a.chip("mdsm:iron_nugget"), "13.0%", "9&times; &harr; 1&times; Iron Ingot"],
  [a.chip("mdsm:diamond_nugget"), "5.5%", "9&times; &harr; 1&times; Diamond"],
  [a.chip("mdsm:tungsten_nugget"), "1.5%", "9&times; &harr; 1&times; Tungsten Carbide Ingot"]
])}
<p class="muted">Killing an empty-mouth Desert Fox drops no bonus treasures; killing one holding an item drops that exact item.</p>

<h2>Slime pets &amp; Willow Fen Fairies</h2>
<ul>
  <li><strong>Slime Pets (Willow Fen):</strong> Rare colorful translucent slimes that are immune to Fire, Lava, Fall, Drowning, and <strong>Heat</strong>. Striking them causes a harmless split animation. Feed ${a.chip("mdsm:sugar")} to tame and have them follow you, feed ${a.chip("mdsm:lavender")} to put them into a sleepy nap, or apply a locked ${a.chip("mdsm:nametag")}. They refuse to follow or teleport below <code>Y = 0</code>.</li>
  <li><strong>Willow Fen Fairies (Willow Fen):</strong> Rare peaceful flying mobs with animated butterfly wings, chime audio, and sparkling pastel motes. Drop <strong>2&ndash;4 ${a.chip("mdsm:fairy_dust")}</strong> for crafting ${a.chip("mdsm:teleporter")}.</li>
</ul>

<h2>Breeding, shearing, milking &amp; leashes</h2>
<p>Breed Cows, Sheep, and Mountain Goats with Wheat; Deer with Wheat or Apples; Pigs with Carrots or Potatoes; Rabbits with Carrots; and Chickens with Wheat Seeds. Shear Sheep with ${a.chip("mdsm:shears")} for 1&ndash;4 wool, milk Cows or Mountain Goats with a ${a.chip("mdsm:bucket")}, and use ${a.chip("mdsm:lead")} to leash passive mobs or tie them to fences. Enclosed fence pens prevent passive despawning. Mountain Goats also drop ${a.chip("mdsm:goat_horn")} when charging into solid rock or logs.</p>

<h2>Complete species directory (${a.data.mobs.length})</h2>
${a.table(["Species", "Faction", "Movement", "HP", "Speed", "Drops", "Immunities"], mobRows)}`;
      }
    },

    {
      slug: "electricity",
      title: "Electricity, Wiring & Batteries",
      subtitle: "Solar panels, coal generators, water wheels, polarized battery banks, and residential lighting circuits",
      section: "Industry & Crafting",
      categories: ["Electricity", "Industry", "Lighting"],
      icon: "mdsm:solar_panel",
      infobox: (a) => ({
        title: "Power System",
        imageKey: "mdsm:copper_wire",
        sections: [
          {
            heading: "Generation",
            rows: [
              ["Solar Panel", `Up to ${a.power(a.data.electrical.solarWatts)}`],
              ["Coal Generator", a.power(a.data.electrical.coalWatts)],
              ["Water Wheel", a.power(a.data.electrical.wheelWatts)],
              ["Update cadence", `${a.data.electrical.updateSeconds} s`]
            ]
          },
          {
            heading: "Storage & Limits",
            rows: [
              ["Battery cell", `${a.data.electrical.batteryCapacityWh / 1000} kWh`],
              ["Switch cap", `${a.data.electrical.switchMachineLimit} devices`],
              ["Below Y = 0", '<span class="badge heat">Overheats</span>']
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Machines & Towers", href: "article.html?p=machines" },
        { label: "Depth & Heat System", href: "article.html?p=depth-heat" },
        { label: "Recipes & Processing", href: "recipes.html?station=bench" }
      ],
      body: (a) => `
<p>Power is measured in watts (W) and kilowatts (kW, 1,000 W). There are no voltage settings, wire capacity caps, or transmission losses. Smelt copper ore and craft ${a.chip("mdsm:copper_wire")} and electrical infrastructure at the ${a.chip("mdsm:metalworking_bench")}. Powered blocks overheat below <code>Y = 0</code> (<code>OVERHEATED - TOO DEEP</code>).</p>

<h2>Power sources</h2>
${a.table(["Source", "Output", "Requirements"], [
  [a.chip("mdsm:solar_panel"), `Up to ${a.power(a.data.electrical.solarWatts)}`, "Needs an Access Panel + Output Panel, daylight, and open sky. Rain/snow lowers output to 30%; night outputs 0 W."],
  [a.chip("mdsm:coal_generator"), a.power(a.data.electrical.coalWatts), `Coal/charcoal burns ${a.data.electrical.coalBurnSeconds}s; coal blocks burn 720s. Connects straight to an Output Panel rear. Burns while idle.`],
  [a.chip("mdsm:water_wheel_axle"), `Up to ${a.power(a.data.electrical.wheelWatts)}`, "3&times;3 plank wheel with water along both lower faces. Connects directly to one electric machine (no panels/switches/batteries)."]
])}

<h3>Water wheel frame</h3>
<pre>PPP   P = any wooden planks (mixed allowed)
PAP   A = Water Wheel Axle (auto-aligns to frame)
PPP   Water along both bottom faces (12/14 source cells, or 4+ flowing)</pre>

<h2>Distribution &amp; switches</h2>
<p>Connect sources into the <strong>rear</strong> of an ${a.chip("mdsm:output_panel")} and draw power out its marked <strong>front</strong> (sides never connect). A downstream ${a.chip("mdsm:power_switch")} toggles up to <strong>${a.data.electrical.switchMachineLimit}</strong> reachable devices.</p>
<pre>Solar + Access Panel &rarr; Output Rear &rarr; Output Front &rarr; Copper Wire &rarr; Switch Rear &rarr; Switch Front &rarr; Machines</pre>
<p>When demand exceeds supply, working consumers share available watts proportionally (or pause if below the 400 W machine threshold).</p>

<h2>Polarized battery banks</h2>
<p>Each ${a.chip("mdsm:electrical_battery")} stores <strong>2 kWh</strong> with a red <strong>positive (+)</strong> face, opposite blue <strong>negative (&minus;)</strong> face, and four insulated sides. Wire separate positive and negative leads into a ${a.chip("mdsm:battery_output_panel")} (up to 256 batteries). Charge persists through saving and rewiring; mining yields an empty cell.</p>
${a.table(["Configuration", "Max Output", "Capacity"], [
  ["1 battery", "4 kW", "2 kWh"],
  ["4 in parallel", "4 kW", "8 kWh"],
  ["4 in series", "16 kW", "2 kWh"],
  ["2 parallel strings of 2 in series", "8 kW", "4 kWh"]
])}

<h2>Residential lighting circuits</h2>
<p>Feed a wall-mounted ${a.chip("mdsm:electrical_outlet")} with copper wire (beside or behind its supporting block), then run slim ${a.chip("mdsm:household_cable")} to ${a.chip("mdsm:light_switch")} rockers and fixtures. Household switches have no 5-device cap; all switches on a shared circuit must be ON. Cable cannot attach directly to copper wire or heavy machines.</p>
${a.table(["Fixture", "Demand", "Mount"], [
  [a.chip("mdsm:incandescent_bulb"), "40 W", "Ceiling, wall, or top surface (light 14)"],
  [a.chip("mdsm:wall_lamp"), "50 W", "Side of full block (light 14)"],
  [a.chip("mdsm:ceiling_lamp"), "60 W", "Underside of full block (light 14)"],
  [a.chip("mdsm:electric_lantern"), "40 W", "Underside of full block (light 14)"]
])}`
    },

    {
      slug: "machines",
      title: "Electric Machines & Moonlight Towers",
      subtitle: "Batch smelting, multi-ingredient alloying, glass shaping, electric cooking, and 160-block lighting towers",
      section: "Industry & Crafting",
      categories: ["Electricity", "Industry", "Machines"],
      icon: "mdsm:electric_furnace",
      infobox: (a) => ({
        title: "Heavy Machines",
        imageKey: "mdsm:electric_furnace",
        sections: [
          {
            heading: "Moonlight Tower",
            rows: [
              ["Power draw", a.power(a.data.electrical.towerWatts)],
              ["Light radius", `${a.data.electrical.towerRadius} blocks (~10 chunks)`],
              ["Steel supports", "57 total"],
              ["Height", "14 blocks above base"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Electricity, Wiring & Batteries", href: "article.html?p=electricity" },
        { label: "Deep Ores, Alloys & Gear", href: "article.html?p=deep-gear" },
        { label: "Recipes & Processing", href: "recipes.html?station=electric" }
      ],
      body: (a) => {
        const machineRows = a.data.electrical.machines.map((m) => [
          a.blockChip(m.block),
          `${a.power(m.minimumWatts)} &ndash; ${a.power(m.maximumWatts)}`,
          `${a.power(m.watts)}`,
          `${m.maximumSpeed}&times; ref`,
          `${m.inputs} in / ${m.outputs} out`
        ]);
        return `
<p>Build all three electric processing machines at the ${a.chip("mdsm:metalworking_bench")}. Each machine requires at least <strong>400 W</strong> to operate; above that, speed scales linearly with allocated power up to <strong>4&times; reference speed</strong>. Idle or output-blocked machines draw zero power while still showing <code>HAVE</code> (available supply). All powered machines overheat below <code>Y = 0</code>.</p>

<h2>Machine power ratings</h2>
${a.table(["Machine", "Operating Range", "Ref Power", "Max Speed", "Slots"], machineRows)}

<h2>Machine roles</h2>
<ul>
  <li><strong>${a.chip("mdsm:electric_furnace")}:</strong> Smelts ordinary recipes in 2.5 s ref (4&times; faster at 8 kW) and auto-matches batches for <strong>Steel Ingots</strong> (2 Iron + 1 Coal), <strong>Concrete</strong> (4 Sand + 4 Gravel), <strong>Hardened Steel</strong>, <strong>Tungsten Carbide</strong>, and <strong>THC Ingots</strong>.</li>
  <li><strong>${a.chip("mdsm:electric_glass_kiln")}:</strong> Shapes clear or stained glass into slabs, stairs, panes, flower vases, glass doors, trapdoors, and railings while preserving color.</li>
  <li><strong>${a.chip("mdsm:electric_cooker")}:</strong> Cooks meats, baked potatoes, roasted carrots, fried eggs, butter, Scottish shortbread, potato knishes, cooked mashed potatoes, and vegetable stew (returning reusable pots/bowls/buckets).</li>
</ul>

<h2>Moonlight towers (160-block light)</h2>
<p>Build a ${a.chip("mdsm:moonlight_tower_base")} centered in a 3&times;3 footprint with 4 solid corner foundations, <strong>four 12-block legs</strong> of ${a.chip("mdsm:steel_support")} above the corners, a full <strong>3&times;3 platform at +13</strong> (57 supports total), and one ${a.chip("mdsm:tower_arc_lamp")} at the center (<strong>+14</strong>).</p>
<pre>Corner legs (top view):   Platform at +13:
S.S                       SSS
.B.                       SSS
S.S                       SSS   (Arc lamp at center +14)</pre>
<p>Supply <strong>3 kW</strong> (starts at &ge;99%) to project real block light up to <strong>160 blocks (~10 chunks)</strong> along open paths (level 14 at lamp, stepping down 1 level every 11&ndash;12 blocks, stopping at opaque walls). Suppresses hostile spawns and lights crops across loaded chunks.</p>`
      }
    },

    {
      slug: "farming",
      title: "Farming, Food & Cooking",
      subtitle: "Hydration, crops, coastal sugarcane, dairy, wildlife meats, and full healing table",
      section: "Industry & Crafting",
      categories: ["Farming", "Food", "Cooking"],
      icon: "mdsm:wheat",
      infobox: (a) => ({
        title: "Farming & Food",
        imageKey: "mdsm:vegetable_stew",
        sections: [
          {
            heading: "Hydration",
            rows: [
              ["Horizontal radius", "4 blocks from water"],
              ["Vertical range", "&plusmn;1 block"],
              ["Tall grass seeds", "10% (20% double)"]
            ]
          },
          {
            heading: "Containers Returned",
            rows: [
              ["Vegetable Stew", a.chip("mdsm:ceramic_pot")],
              ["Cooked Mashed", a.chip("mdsm:bowl")],
              ["Milk / Butter", a.chip("mdsm:bucket")]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Machines & Towers", href: "article.html?p=machines" },
        { label: "Seasons, Weather & Shaders", href: "article.html?p=seasons" },
        { label: "Recipes & Processing", href: "recipes.html?station=cooker" }
      ],
      body: (a) => {
        const foods = a.data.items
          .filter((i) => i.foodHealing > 0)
          .sort((x, y) => y.foodHealing - x.foodHealing || x.name.localeCompare(y.name))
          .map((i) => [
            a.itemChip(i.id),
            `<strong>+${i.foodHealing} HP</strong>`,
            i.foodContainer ? a.itemChip(i.foodContainer) : "&mdash;",
            `${i.stackLimit}`
          ]);
        return `
<h2>Farmland, crops &amp; sugarcane</h2>
<p>Till grass or dirt with a hoe and plant ${a.chip("mdsm:wheat_seeds")}, ${a.chip("mdsm:carrot")}, or ${a.chip("mdsm:potato")}. Water hydrates farmland <strong>4 blocks horizontally</strong> (&plusmn;1 vertically). Wild carrots and potatoes spawn along temperate, meadow, and fen coasts. Plant ${a.chip("mdsm:sugarcane")} directly beside water on grass or sand (no tilling); it grows up to 3 blocks tall (9&ndash;27 min per segment).</p>

<h2>Dairy, desert fruit &amp; electric cooking</h2>
<p>Right-click a Cow or Mountain Goat with a ${a.chip("mdsm:bucket")} for ${a.chip("mdsm:milk_bucket")} (drink for 4 HP or churn into 3 ${a.chip("mdsm:butter")} in the ${a.chip("mdsm:electric_cooker")}). Grind potatoes in a mortar for ${a.chip("mdsm:mashed_potatoes")} (inedible raw), then cook into ${a.chip("mdsm:potato_knish")} or ${a.chip("mdsm:cooked_mashed_potatoes")}. Harvest fruiting ${a.chip("mdsm:prickly_pear")} cacti in deserts for 1&ndash;2 ${a.chip("mdsm:tuna")}.</p>

<h2>All edible items (${foods.length})</h2>
${a.table(["Food Item", "Healing", "Returned Vessel", "Max Stack"], foods)}
<p class="muted">Note: ${a.chip("mdsm:rotten_flesh")} deals 1 armor-bypassing damage instead of healing.</p>`
      }
    },

    {
      slug: "building",
      title: "Building, Glass & Decorations",
      subtitle: "Concrete, glass shapes & vases, wool/carpet batch dyeing, multi-block pelt rugs, storage blocks, and nuggets",
      section: "Industry & Crafting",
      categories: ["Building", "Decoration", "Crafting"],
      icon: "mdsm:glass_vase",
      infobox: (a) => ({
        title: "Decor & Materials",
        imageKey: "mdsm:bearskin_rug",
        sections: [
          {
            heading: "Quick Facts",
            rows: [
              ["Dye colors", "16"],
              ["Wood families", "9"],
              ["Rock families", "6 (5 crafted)"],
              ["Nugget types", "Copper, Iron, Diamond, Tungsten"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Geology, Strata & Ores", href: "article.html?p=geology" },
        { label: "Biomes, Flora & Structures", href: "article.html?p=biomes" },
        { label: "Recipes & Processing", href: "recipes.html" }
      ],
      body: (a) => `
<h2>Concrete, smooth stone &amp; storage blocks</h2>
<p>Mix 4 sand + 4 gravel in an ${a.chip("mdsm:electric_furnace")} for 8 concrete, then dye or re-dye up to 64 concrete at once with an equal amount of one dye. Smelt cobblestone &rarr; stone &rarr; smooth stone for matching slabs and stairs. Compress 9 matching ingots, coal, or diamonds into ${a.chip("mdsm:copper_block")}, ${a.chip("mdsm:iron_block")}, ${a.chip("mdsm:coal_block")} (720 s fuel!), or ${a.chip("mdsm:diamond_block")}. Four nugget types pack/unpack 9:1: ${a.chip("mdsm:copper_nugget")}, ${a.chip("mdsm:iron_nugget")}, ${a.chip("mdsm:diamond_nugget")}, and ${a.chip("mdsm:tungsten_nugget")} (packs into ${a.chip("mdsm:tungsten_carbide_ingot")}).</p>

<h2>Glass shapes, vases &amp; Glass Cutter</h2>
<p>Process clear or stained glass in the ${a.chip("mdsm:electric_glass_kiln")} to produce <strong>slabs</strong>, <strong>stairs</strong>, <strong>panes</strong>, <strong>flower vases</strong>, <strong>doors</strong>, <strong>trapdoors</strong>, and <strong>railings</strong> (all 16 colors). Right-click a vase with any flower to display it; right-click empty-handed to retrieve it. Ordinary mining shatters glass—craft a ${a.chip("mdsm:glass_cutter")} (1 iron + 1 copper diagonally, 256 uses) to recover glass intact.</p>

<h2>Wool &amp; carpet batch dyeing</h2>
<p>Two matching wool blocks side by side craft 3 matching carpets. Dye or re-dye up to <strong>64 wool</strong> or <strong>64 carpets</strong> in one batch using an equal quantity of one dye color in any slots (wool and carpet cannot share a batch).</p>

<h2>Multi-block pelt rugs &amp; trophies</h2>
${a.table(["Decoration", "Footprint / Mount", "Crafted From"], [
  [a.chip("mdsm:bearskin_rug"), "2&times;3 flat rug", `2&times; ${a.chip("mdsm:bear_pelt")}`],
  [a.chip("mdsm:tigerskin_rug"), "2&times;3 flat rug", `2&times; ${a.chip("mdsm:tiger_pelt")}`],
  [a.chip("mdsm:wolfskin_rug"), "2&times;2 flat rug", `2&times; ${a.chip("mdsm:wolf_pelt")}`],
  [a.chip("mdsm:coyoteskin_rug"), "1&times;2 flat rug", `2&times; ${a.chip("mdsm:coyote_pelt")}`],
  [a.chip("mdsm:foxskin_rug"), "1&times;2 flat rug", `2&times; ${a.chip("mdsm:fox_pelt")}`],
  [a.chip("mdsm:antler_trophy"), "Wall mount", `2&times; ${a.chip("mdsm:deer_antler")} + planks`],
  [a.chip("mdsm:marsh_lantern"), "Light level 14", `${a.chip("mdsm:marsh_slime")} + torch + 2 sticks`]
])}`
    },

    {
      slug: "seasons",
      title: "Seasons, Weather, Ice & Shaders",
      subtitle: "Calendar/override seasons, organic freezing ice, rain puddles, SSR water, sun shadows, and visual settings",
      section: "Systems & Reference",
      categories: ["Atmosphere", "Graphics", "Settings"],
      icon: "mdsm:ice",
      infobox: (a) => ({
        title: "Atmosphere & Graphics",
        imageKey: "mdsm:ice",
        sections: [
          {
            heading: "Seasons Mode",
            rows: [
              ["Off", "Always Summer"],
              ["On", "Follows local calendar"],
              ["Nuclear Winter", "Ash-grey winter"],
              ["Override cmd", "<code>/season &lt;name|auto&gt;</code>"]
            ]
          },
          {
            heading: "Shader Highlights",
            rows: [
              ["Water", "Pixel SSR + foam rings"],
              ["Shadows", "PCF sun shadow map"],
              ["Post-process", "ACES / Bloom / Heat tint"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Controls & Commands", href: "article.html?p=commands" },
        { label: "Depth & Heat System", href: "article.html?p=depth-heat" }
      ],
      body: (a) => `
<h2>Seasons</h2>
<p>Choose <strong>Off</strong>, <strong>On</strong>, or <strong>Nuclear Winter</strong> at world creation. With <em>On</em>, dates follow your system calendar (Spring Mar 20, Summer Jun 20, Autumn Sep 20, Winter Dec 20). Cheats-enabled worlds can persist an override via <code>/season &lt;spring|summer|autumn|winter|auto&gt;</code>.</p>
<p>Seasons adjust sun arcs, sky palettes, water tint, foliage colors, and ambient particles (pollen, autumn leaves with per-leaf variation, spring cherry petals, winter spindrift, and nuclear ash). Winter slows outdoor crop growth and breeding unless protected inside a lit greenhouse.</p>

<h2>Weather &amp; organic freezing ice</h2>
<p>Overcast rain pulls fog inward for terrain and entities, drawing 2-octave hash-noise pixel puddles and splashes on flat open-sky ground (never on leaves, crops, or sheltered floors). In cold biomes and winter, precipitation becomes snowfall and freezes open-sky water organically into translucent ${a.chip("mdsm:ice")}. Sunlit edges thaw gently on clear days, and heat sources (block light &ge; 11) melt snow and ice in all weather.</p>

<h2>Video &amp; Shader settings</h2>
<p>Display options live in <strong>Video Settings</strong> (VSync, FPS caps, smooth lighting, render distance). Visual effects live in <strong>Shader Settings</strong>:</p>
<ul>
  <li><strong>Sun Shadows:</strong> Camera-centered directional PCF shadow maps (<code>2048&sup2;</code> Fancy / <code>1024&sup2;</code> Fast).</li>
  <li><strong>Enhanced Water:</strong> Real pixel-art Screen-Space Reflections (SSR), crisp shoreline foam, depth gradient, micro-glint twinkles, and expanding splash foam rings.</li>
  <li><strong>Post-Processing:</strong> ACES tonemapping, bloom, subtle subterranean heat vignette below Y = 0, and optional PSX retro filter.</li>
</ul>`
    },

    {
      slug: "commands",
      title: "Controls & Commands",
      subtitle: "Keyboard shortcuts and complete syntax reference for all 18 chat and console commands",
      section: "Systems & Reference",
      categories: ["Reference", "Commands", "Controls"],
      icon: "mdsm:nametag",
      infobox: (a) => ({
        title: "Quick Reference",
        imageKey: "mdsm:sign",
        sections: [
          {
            heading: "Essential Keys",
            rows: [
              ["Move / Jump", "<code>WASD</code> / <code>Space</code>"],
              ["Inventory", "<code>E</code>"],
              ["Chat / Cmd", "<code>T</code> (<code>Tab</code> complete)"],
              ["HUD / Shot / Debug", "<code>F1</code> / <code>F2</code> / <code>F3</code>"],
              ["3rd Person", "<code>F5</code>"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Creative & Multiplayer", href: "article.html?p=multiplayer" },
        { label: "Survival & Core Mechanics", href: "article.html?p=survival" }
      ],
      body: (a) => `
<h2>Keybindings</h2>
${a.table(["Key", "Action"], [
  ["<code>WASD</code> / <code>Space</code> / <code>Shift</code>", "Move, jump/swim up, crouch/descend in flight or dismount boats."],
  ["<code>Left Alt</code>", "Toggle Running Boots 1.3&times; sprint boost."],
  ["<code>E</code> / <code>Esc</code>", "Open/close inventory; close UI or pause game."],
  ["<code>Q</code> / <code>Shift+Q</code>", "Drop 1 item / drop entire stack."],
  ["<code>Shift+X</code>", "Quick-delete hovered slot or cursor stack (Creative only)."],
  ["<code>Double Space</code> / <code>Ctrl</code>", "Toggle Creative/noclip flight / toggle fast flight."],
  ["<code>Middle-Click</code>", "Pick block (passes through fluids in Creative)."],
  ["<code>F1</code> / <code>F2</code> / <code>F3</code> / <code>F5</code>", "Hide HUD / screenshot / debug &amp; CPU Draw breakdown / cycle camera view."],
  ["<code>T</code> / <code>Tab</code>", "Open chat &amp; commands / autocomplete or list online players."]
])}

<h2>Commands</h2>
<p>Commands require a living player and a cheats-enabled world (plus host or operator status in multiplayer). Wrap player names containing spaces in quotes, e.g. <code>/op "wd gaster"</code>.</p>
${a.table(["Command Syntax", "Description"], [
  ["<code>/help [topic|items [page]|mobs]</code>", "Show command syntax, item pages, or mob names."],
  ["<code>/give &lt;@p|@a|player&gt; &lt;item&gt; [qty]</code>", "Give items by name or ID (up to 2,304)."],
  ["<code>/spawn &lt;mob&gt; [qty]</code>", "Summon up to 32 mobs near the player."],
  ["<code>/kill &lt;@p|@a|player&gt;</code><br><code>/kill @e [type=&lt;entity&gt;]</code>", "Kill players or clear entities by type/species."],
  ["<code>/time query</code><br><code>/time set &lt;0-23999|preset&gt;</code>", "Query or set time (<code>sunrise</code>, <code>day</code>, <code>noon</code>, <code>sunset</code>, <code>night</code>, <code>midnight</code>)."],
  ["<code>/weather [clear|rain]</code>", "Query weather, clear rain/snow, or start precipitation."],
  ["<code>/season &lt;spring|summer|autumn|winter|auto&gt;</code>", "Override the season (persisted) or return to calendar dates."],
  ["<code>/gamemode &lt;survival|creative&gt; [player|@a]</code>", "Switch between Survival and Creative mode."],
  ["<code>/tp [src] &lt;player|x y z&gt;</code>", "Teleport to a player or coordinates (supports <code>~</code> relative offsets)."],
  ["<code>/locate biome &lt;name&gt;</code>", "Find nearest coordinates for any of the 8 overworld biomes."],
  ["<code>/locate structure [name]</code>", "Find nearest dungeon or any of the 5 overworld structures."],
  ["<code>/fill &lt;x1&gt; &lt;y1&gt; &lt;z1&gt; &lt;x2&gt; &lt;y2&gt; &lt;z2&gt; &lt;block&gt;</code>", "Batch-fill a box (supports commas, spaces, and <code>~</code>)."],
  ["<code>/fullbright [on|off]</code>", "Visual-only full brightness toggle for building/inspecting caves."],
  ["<code>/gottadigfast [on|off]</code>", "Creative-only zero mining cooldown."],
  ["<code>/noclip [on|off]</code>", "Toggle flight through solid terrain."],
  ["<code>/gottagofast &lt;multiplier|default&gt;</code>", "Set custom movement/flight speed multiplier."],
  ["<code>/chunkborders [on|off]</code>", "Toggle 3D chunk/section border wireframe."],
  ["<code>/op &lt;player&gt;</code> / <code>/deop &lt;player&gt;</code>", "Grant or revoke multiplayer operator permissions."],
  ["<code>/precision &lt;modern|legacy&gt;</code>", "Toggle local visual precision snapping (host only in MP)."]
])}`
    },

    {
      slug: "multiplayer",
      title: "Creative Mode & Multiplayer",
      subtitle: "Creative building tools, LAN & direct UDP hosting for 2-8 players, syncing, chat, and permissions",
      section: "Systems & Reference",
      categories: ["Creative", "Multiplayer", "Networking"],
      icon: "mdsm:chest",
      infobox: (a) => ({
        title: "Multiplayer",
        imageKey: "mdsm:chest",
        sections: [
          {
            heading: "Hosting Specs",
            rows: [
              ["Protocol", "LiteNetLib UDP"],
              ["Default port", "<code>26950</code>"],
              ["Player count", "2&ndash;8 players"],
              ["LAN discovery", "Built-in broadcast"]
            ]
          }
        ]
      }),
      seeAlso: [
        { label: "Controls & Commands", href: "article.html?p=commands" },
        { label: "Survival & Core Mechanics", href: "article.html?p=survival" }
      ],
      body: (a) => `
<h2>Creative mode</h2>
<p>Creative mode provides uncapped flight, instant block breaking, unlimited placement, and fluid-passthrough middle-click pick-block. Use the icon-only tabs to browse every obtainable item by category or search by name/ID. Click for one item, <code>Shift+Click</code> for a full stack, and hover + press <code>Shift+X</code> to delete quickly. Items can be kept when switching back to Survival.</p>

<h2>Hosting &amp; joining a multiplayer world</h2>
<ol>
  <li>Load any Infinite world from <strong>Singleplayer</strong>.</li>
  <li>Open the pause menu and choose <strong>Open to Network</strong>, pick an avatar color, and start hosting on UDP port <code>26950</code> (with optional LAN discovery).</li>
  <li>Remote players open <strong>Multiplayer</strong>, set their player name and avatar color, and join via LAN discovery or direct <code>IP:port</code>.</li>
</ol>

<h2>Authoritative sync &amp; persistence</h2>
<p>The host runs the authoritative world simulation—streaming cubic chunks around all online players, syncing block edits, containers, electric machines, moonlight towers, boats, TNT, fluids, weather, mobs (including Desert Fox mouth items &amp; anger-vein marks, Slime pets, and Fairies), Paired Teleporters, PvP (with bows, snowballs, and invulnerability frames), and subterranean heat hazards. Each remote player's full inventory (including Obsidian Sack contents and the Face slot), position, game mode, and operator status persist inside the host's world folder. Sleeping skips to morning once all online players are in bed.</p>`
    }
  ];

  // Fallback icon check if a key like mdsm:compass isn't registered -> handled gracefully in app.js
  globalThis.MDSM_ARTICLES = { NAV_SECTIONS, ARTICLES };
})();
