(function app() {
  "use strict";

  const data = globalThis.MDSM_WIKI;
  const articlePack = globalThis.MDSM_ARTICLES || { NAV_SECTIONS: [], ARTICLES: [] };
  const NAV_SECTIONS = articlePack.NAV_SECTIONS;
  const ARTICLES = articlePack.ARTICLES;
  const articleMap = new Map(ARTICLES.map((a) => [a.slug, a]));

  const blocks = new Map(data.blocks.map((b) => [b.id, b]));
  const items = new Map(data.items.map((i) => [i.id, i]));
  const blockByKey = new Map(data.blocks.map((b) => [b.contentKey, b]));
  const itemByKey = new Map(data.items.map((i) => [i.contentKey, i]));
  const blockItems = new Map(data.items.filter((i) => i.block !== null).map((i) => [i.block, i]));
  const standaloneItems = data.items.filter((i) => i.block === null);
  const oreBandByBlock = new Map((data.oreBands || []).map((b) => [b.blockId, b]));
  const params = new URLSearchParams(location.search);

  const html = (value) => String(value ?? "").replace(/[&<>"']/g, (c) => (
    { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]
  ));
  const num = (n) => new Intl.NumberFormat("en").format(n);
  const power = (w) => (w >= 1000 ? `${num(w / 1000)} kW` : `${num(w)} W`);
  const fmtY = (y) => (y <= -2000000000 ? "&minus;&infin;" : y >= 2000000000 ? "+&infin;" : num(y));
  const normalized = (v) => String(v || "").trim().toLowerCase().replaceAll("_", " ");
  const prettyEnum = (s) => String(s || "").replace(/([a-z])([A-Z])/g, "$1 $2");
  const stationLabel = (r) =>
    r.station === "Mortar" ? "Mortar & Pestle"
    : r.station === "Metalworking" ? "Metalworking Bench"
    : r.width <= 2 && r.height <= 2 ? "Inventory 2×2 / Table"
    : "Crafting Table";

  const blockUrl = (id) => `entry.html?block=${id}`;
  const itemUrl = (item) => (!item ? "catalog.html" : item.block === null ? `entry.html?item=${item.id}` : blockUrl(item.block));
  const blockLink = (id) => {
    const b = blocks.get(id);
    return b ? `<a href="${blockUrl(id)}">${html(b.name)}</a>` : `<span>Block #${id}</span>`;
  };
  const itemLink = (id) => {
    const it = items.get(id);
    return it ? `<a href="${itemUrl(it)}">${html(it.name)}</a>` : `<span>Item #${id}</span>`;
  };

  function sprite(entry, kind = "item", sizePx = 0) {
    if (!entry) return `<span aria-hidden="true" class="sprite placeholder"${sizePx ? ` style="--size:${sizePx}px"` : ""}></span>`;
    const block = kind === "block" ? entry : blocks.get(entry.block);
    const sizeStyle = sizePx ? `--size:${sizePx}px;` : "";
    if (block?.key?.startsWith("Water")) {
      return `<span aria-hidden="true" class="sprite water"${sizeStyle ? ` style="${sizeStyle}"` : ""}></span>`;
    }
    const useItems = kind === "item" && entry.sprite >= 0;
    const tile = useItems ? entry.sprite : (block?.tile ?? entry.tile ?? -1);
    if (tile < 0) return `<span aria-hidden="true" class="sprite placeholder"${sizeStyle ? ` style="${sizeStyle}"` : ""}></span>`;
    const dye = block?.tint ?? entry.tint;
    const page = tile >= 256 ? "-2" : "";
    const local = tile % 256;
    return `<span aria-hidden="true" class="sprite${useItems ? " items" : ""}${dye ? " tint" : ""}" style="${sizeStyle}--atlas:url(assets/${useItems ? "items" : "terrain"}${page}.png);--col:${local % 16};--row:${Math.floor(local / 16)}${dye ? `;--dye:${dye}` : ""}"></span>`;
  }

  function resolveKeyEntry(contentKey) {
    if (itemByKey.has(contentKey)) return { entry: itemByKey.get(contentKey), kind: "item" };
    if (blockByKey.has(contentKey)) {
      const b = blockByKey.get(contentKey);
      const bi = blockItems.get(b.id);
      return bi ? { entry: bi, kind: "item" } : { entry: b, kind: "block" };
    }
    return null;
  }

  function spriteByKey(contentKey, sizePx = 24) {
    const r = resolveKeyEntry(contentKey);
    return r ? sprite(r.entry, r.kind, sizePx) : sprite(null, "item", sizePx);
  }

  function chip(contentKey, customLabel) {
    const r = resolveKeyEntry(contentKey);
    if (!r) return `<span>${html(customLabel || contentKey)}</span>`;
    const url = r.kind === "block" ? blockUrl(r.entry.id) : itemUrl(r.entry);
    const label = customLabel || r.entry.name;
    return `<span class="chip">${sprite(r.entry, r.kind, 18)}<a href="${url}">${html(label)}</a></span>`;
  }

  function blockChip(id) {
    const b = blocks.get(id);
    if (!b) return `<span>#${id}</span>`;
    const bi = blockItems.get(id);
    return `<span class="chip">${sprite(bi || b, bi ? "item" : "block", 18)}<a href="${blockUrl(id)}">${html(b.name)}</a></span>`;
  }

  function itemChip(id) {
    const it = items.get(id);
    if (!it) return `<span>#${id}</span>`;
    return `<span class="chip">${sprite(it, "item", 18)}<a href="${itemUrl(it)}">${html(it.name)}</a></span>`;
  }

  function tagBadge(t) {
    if (t === "AnyPlanks") return '<span class="slot-tag" title="Any wooden planks">Any</span>';
    if (t === "AnyLog") return '<span class="slot-tag" title="Any wood log">Log</span>';
    if (t === "AnyStone") return '<span class="slot-tag" title="Any natural rock or cobblestone">Stn</span>';
    if (t === "AnyFeather") return '<span class="slot-tag" title="Any feather">Fth</span>';
    return "";
  }

  function ingredientSummary(r) {
    const totals = new Map();
    const tags = new Map();
    for (const c of r.cells) {
      if (!c.id || !c.count) continue;
      totals.set(c.id, (totals.get(c.id) || 0) + c.count);
      if (c.tag) tags.set(c.id, c.tag);
    }
    return [...totals].map(([id, count]) => {
      const t = tags.get(id);
      const label = t === "AnyPlanks" ? "Any Planks" : t === "AnyLog" ? "Any Log" : t === "AnyStone" ? "Any Stone" : t === "AnyFeather" ? "Any Feather" : null;
      return `${count}&times; ${label ? `<a href="${itemUrl(items.get(id))}">${label}</a>` : itemLink(id)}`;
    }).join(", ");
  }

  function recipeCard(r, compact = false) {
    const out = items.get(r.output);
    const pattern = r.shapeless ? r.cells.filter((c) => c.id) : r.cells;
    const cols = r.shapeless ? Math.max(1, pattern.length) : r.width;
    const cellsHtml = pattern.map((c) => {
      if (!c.id) return '<span class="slot empty" aria-label="Empty"></span>';
      const ci = items.get(c.id);
      const title = `${ci.name}${c.tag ? ` (${prettyEnum(c.tag)})` : ""} × ${c.count}`;
      return `<a class="slot" href="${itemUrl(ci)}" title="${html(title)}" aria-label="${html(title)}">${sprite(ci, "item", 28)}${tagBadge(c.tag)}${c.count > 1 ? `<b>${c.count}</b>` : ""}</a>`;
    }).join("");
    return `<article class="recipe" id="craft-${r.id}">
      <div class="recipe-title">${sprite(out, "item", 24)}<h3><a href="${itemUrl(out)}">${html(out.name)}</a> &times; ${r.count}</h3></div>
      <div class="recipe-meta"><span class="badge">${html(stationLabel(r))}</span><span class="badge">${r.shapeless ? "Shapeless" : `${r.width}&times;${r.height}`}</span></div>
      <div class="pattern-row">
        <div class="pattern" style="--width:${cols}">${cellsHtml}</div>
        ${compact ? `<span class="pattern-arrow" aria-hidden="true">&rarr;</span><a class="slot slot-out" href="${itemUrl(out)}" title="${html(out.name)} × ${r.count}">${sprite(out, "item", 28)}${r.count > 1 ? `<b>${r.count}</b>` : ""}</a>` : ""}
      </div>
      <p class="ingredients">${ingredientSummary(r)}</p>
    </article>`;
  }

  function recipeByKey(outputKey) {
    const it = itemByKey.get(outputKey);
    if (!it) return "";
    const list = data.recipes.filter((r) => r.output === it.id);
    if (!list.length) return "";
    return `<div class="inline-recipes">${list.map((r) => recipeCard(r, true)).join("")}</div>`;
  }

  function table(headers, rows) {
    return `<div class="table-scroll"><table class="wikitable"><thead><tr>${headers.map((h) => `<th>${h}</th>`).join("")}</tr></thead><tbody>${rows.map((r) => `<tr>${r.map((c) => `<td>${c}</td>`).join("")}</tr>`).join("")}</tbody></table></div>`;
  }

  function callout(kind, label, bodyHtml) {
    return `<div class="callout ${kind}"><strong class="label">${html(label)}</strong> ${bodyHtml}</div>`;
  }

  function renderInfobox(box) {
    const imgHtml = box.imageKey ? `<div class="infobox-image">${spriteByKey(box.imageKey, 56)}</div>` : box.imageHtml ? `<div class="infobox-image">${box.imageHtml}</div>` : "";
    const secs = (box.sections || []).map((s) =>
      `${s.heading ? `<div class="infobox-section">${html(s.heading)}</div>` : ""}<table><tbody>${s.rows.map(([k, v]) => `<tr><th>${html(k)}</th><td>${v}</td></tr>`).join("")}</tbody></table>`
    ).join("");
    return `<aside class="infobox"><div class="infobox-title">${html(box.title)}</div>${imgHtml}${secs}</aside>`;
  }

  const api = {
    data, html, num, power, fmtY, chip, blockChip, itemChip, blockLink, itemLink,
    spriteByKey, recipeByKey, recipeCard, table, callout,
    blockById: (id) => blocks.get(id),
    itemById: (id) => items.get(id),
    blockByKey: (k) => blockByKey.get(k),
    itemByKey: (k) => itemByKey.get(k)
  };

  // --- Descriptions for Entry pages ---
  function describeBlock(block) {
    if (typeof blockNotes !== "undefined" && blockNotes[block.key]) return blockNotes[block.key];
    if (block.glassProduct) {
      const shapes = {
        Slab: "Transparent half-height glass. Place upper or lower; two matching slabs join into a full block. Recover with a Glass Cutter.",
        Stairs: "Transparent glass steps with upright, upside-down, and corner placement. Recover with a Glass Cutter.",
        Vase: "Hollow decorative glass vase. Right-click with any flower to insert; right-click empty-handed to retrieve. Normal mining returns the flower; a Glass Cutter also recovers the vase.",
        DoubleSlab: "Two matching glass slabs joined into a full-height block. A Glass Cutter recovers both slabs."
      };
      return shapes[block.glassProduct] + (block.glassProduct === "DoubleSlab" ? "" : " Shaped in an Electric Glass Kiln or dyed 8 around 1 dye in all 16 colors.");
    }
    if (block.key.startsWith("Water")) return block.key === "WaterSource" ? "Persistent water source block. Scoop with a bucket or place with a Water Bucket. Flows and hydrates farmland." : "Flowing/falling water state. Hydrates farmland and pushes entities.";
    if (block.key.startsWith("Lava")) return block.key === "LavaSource" ? "Persistent lava source block. Water meeting a source forms Obsidian. Heavy drag and burning damage." : "Flowing/falling lava state. Water meeting flowing lava forms Cobblestone.";
    if (block.key.startsWith("Stained")) return block.shape === "Pane" ? "Tinted solid pane connecting to neighboring panes and full blocks. Recover with a Glass Cutter." : "Tinted glass block dyed around clear glass. Recover with a Glass Cutter.";
    if (block.stage) return `Growth stage ${block.stage} of 7 on hydrated farmland. ${block.stage === 7 ? "Mature and ready to harvest." : "Wait for maturity for full yield."}`;
    if (/^(Limestone|Slate|Granite|Basalt|Marble)/.test(block.name)) {
      if (block.name.endsWith("Double Slab")) return "Two joined geological stone slabs. Mining returns both slabs.";
      if (block.name.endsWith("Slab")) return "Half-height geological stone slab. Two matching halves join into a full block.";
      if (block.name.endsWith("Stairs")) return "Geological stone stairs supporting upright, upside-down, and corner placement.";
    }
    if (/^(Maple|Sycamore|Willow|Cherry|Spruce|Fir|Pine|Larch) /.test(block.name)) {
      const sp = block.name.split(" ")[0];
      if (block.name.endsWith("Log")) return `${sp} log aligning upright or sideways on placement. Crafts into 4 planks or smelts into charcoal.`;
      if (block.name.endsWith("Leaves")) return `${sp} foliage decaying when disconnected from logs. Shears collect the block; breaking/decay drops saplings, sticks, or apples.`;
      if (block.name.endsWith("Planks")) return `${sp} building planks. Works in matching ${sp.toLowerCase()} recipes or any shared AnyPlanks recipe.`;
      if (block.name.endsWith("Double Slab") || block.name.startsWith("Double ")) return `Two joined ${sp.toLowerCase()} slabs returning both when broken.`;
      if (block.name.endsWith("Slab")) return `Half-height ${sp.toLowerCase()} slab. Two halves join into a full block.`;
      if (block.name.endsWith("Stairs")) return `${sp} stairs supporting upright, upside-down, and corner placement.`;
      if (block.name.endsWith("Fence Gate")) return `Hinged ${sp.toLowerCase()} fence gate. Right-click to toggle.`;
      if (block.name.endsWith("Fence")) return `${sp} fence forming a 1.5-block barrier and anchoring leads.`;
      if (block.name.endsWith("Door (Upper Half)")) return `Upper half of a placed ${sp.toLowerCase()} door.`;
      if (block.name.endsWith("Door")) return `Two-block hinged ${sp.toLowerCase()} door. Right-click to toggle.`;
      if (block.name.endsWith("Trapdoor")) return `Solid ${sp.toLowerCase()} trapdoor. Place upper/lower and right-click to toggle.`;
      if (block.name.endsWith("Sign")) return `${sp} floor/wall sign. Right-click to edit text.`;
      if (block.name.endsWith("Sapling")) return `Plant on grass or dirt to grow a ${sp.toLowerCase()} tree.`;
    }
    if (/Flower|Cornflower|Peony|Violet|Daisy|Marigold/.test(block.key)) {
      return "Non-solid wildflower that drops itself, replants on grass, displays in Glass Vases, and grinds into dye in a Mortar and Pestle.";
    }
    return `A ${block.solid ? "solid" : "non-solid"} ${block.shape.toLowerCase()} block. See the infobox and linked recipes for full details.`;
  }

  function describeItem(item) {
    if (typeof ordinaryItemNotes !== "undefined" && ordinaryItemNotes[item.name]) return ordinaryItemNotes[item.name];
    if (item.name === "Glass Cutter") return "Craft from 1 iron ingot and 1 copper ingot diagonally (256 uses). Recovers clear and stained glass blocks and shapes intact without shattering.";
    if (item.glassConstruction) return "Shaped in the Electric Glass Kiln from matching clear or stained glass, or dyed 8 around 1 dye. Recover with a Glass Cutter.";
    if (item.material === "Concrete") return "Solid dyed concrete block (8 mixed from 4 sand + 4 gravel in an Electric Furnace). Re-dye batches of up to 64.";
    if (item.material === "Carpet") return "Solid 1/16-block dyed wool carpet. Two matching wool craft 3 carpets; batch-dye up to 64.";
    if (item.material === "Wool") return "Dyed wool block. Batch-dye up to 64 wool with matching dye; two side by side craft 3 carpets.";
    if (item.armor !== "None") {
      const perks = [];
      if (item.heatTierRank > 0) perks.push(`HeatTier: ${prettyEnum(item.heatTier)}`);
      if (item.movementSpeedBonus > 0) perks.push(`+${Math.round(item.movementSpeedBonus * 1000) / 10}% speed bonus`);
      if (item.movementSpeedBonus < 0) perks.push(`${Math.round(item.movementSpeedBonus * 1000) / 10}% heavy speed penalty`);
      if (item.setFallDamageImmune) perks.push("full-set fall damage immunity");
      return `Equip in the ${item.armor} slot (${item.armorPoints} armor points${item.durability ? `, ${num(item.durability)} durability` : ""}).${perks.length ? ` ${perks.join(", ")}.` : ""} Right-click while holding to equip or swap.`;
    }
    const toolUses = {
      Pickaxe: "Mine stone, rocks, ores, and masonry. Tool tier determines harvestable minerals.",
      Axe: "Break wooden blocks faster and deal melee damage.",
      Sword: "Primary melee weapon for combat.",
      Shovel: "Dig soil, sand, gravel, clay, and collect snowballs.",
      Hoe: "Right-click dirt or grass to till farmland."
    };
    if (toolUses[item.tool]) {
      const extra = [];
      if (item.heatTierRank > 0) extra.push(`HeatTier: ${prettyEnum(item.heatTier)}`);
      if (item.igniteSeconds > 0) extra.push(`ignites hit mobs for ${item.igniteSeconds}s`);
      if (item.contentKey === "mdsm:tantalum_hafnium_carbide_pickaxe") extra.push("can slowly break Bedrock (~12s)");
      return `${toolUses[item.tool]}${extra.length ? ` (${extra.join("; ")}.)` : ""}`;
    }
    if (item.name.endsWith(" Dye")) return "Pigment used to color glass, concrete, wool, and carpets. Several colors can be blended in a Mortar and Pestle.";
    return "Inventory item. See properties, obtaining methods, and linked recipes below.";
  }

  // --- Shared Wiki Shell (Header + Omni-search + Sidebar + Theme Toggle) ---
  function initTheme() {
    let saved = null;
    try { saved = localStorage.getItem("mdsm-wiki-theme"); } catch {}
    if (saved === "light") document.documentElement.setAttribute("data-theme", "light");
  }

  function toggleTheme(btn) {
    const isLight = document.documentElement.getAttribute("data-theme") === "light";
    if (isLight) {
      document.documentElement.removeAttribute("data-theme");
      try { localStorage.setItem("mdsm-wiki-theme", "dark"); } catch {}
      btn.textContent = "Light";
    } else {
      document.documentElement.setAttribute("data-theme", "light");
      try { localStorage.setItem("mdsm-wiki-theme", "light"); } catch {}
      btn.textContent = "Dark";
    }
  }

  function buildShell() {
    initTheme();
    const pageType = document.body.dataset.page || "home";
    const activeSlug = params.get("p") || "";
    const isLight = document.documentElement.getAttribute("data-theme") === "light";
    const oldMain = document.querySelector("main") || document.createElement("main");
    oldMain.id = "content";
    oldMain.className = "wiki-main";
    oldMain.tabIndex = -1;

    const header = document.createElement("header");
    header.className = "wiki-header";
    header.innerHTML = `
      <button type="button" class="menu-btn" id="nav-toggle" aria-label="Toggle navigation" aria-expanded="false">&#9776;</button>
      <a class="brand" href="index.html"><span class="brand-mark" aria-hidden="true"></span>MDSM Wiki <small>Encyclopedia</small></a>
      <div class="global-search">
        <input id="site-search" type="search" aria-label="Search the wiki" placeholder="Search articles, blocks, items, IDs..." autocomplete="off">
        <span class="search-hint" aria-hidden="true">/</span>
        <div id="quick-results" class="search-results" role="region" aria-label="Search results" hidden></div>
      </div>
      <button type="button" class="theme-btn" id="theme-toggle" aria-label="Toggle color theme">${isLight ? "Dark" : "Light"}</button>
    `;

    const sidebar = document.createElement("aside");
    sidebar.className = "sidebar";
    sidebar.setAttribute("aria-label", "Wiki navigation");
    sidebar.innerHTML = NAV_SECTIONS.map((sec) => `
      <div class="sidebar-section">
        <div class="sidebar-heading">${html(sec.title)}</div>
        ${sec.items.map((it) => {
          const current = (it.page && it.page === pageType) || (pageType === "article" && it.slug && it.slug === activeSlug) || (it.page === "catalog" && pageType === "entry");
          return `<a href="${it.href}"${current ? ' aria-current="page"' : ""}>${html(it.label)}</a>`;
        }).join("")}
      </div>
    `).join("");

    const backdrop = document.createElement("div");
    backdrop.className = "sidebar-backdrop";
    backdrop.id = "sidebar-backdrop";

    const footer = document.createElement("footer");
    footer.className = "wiki-footer";
    footer.innerHTML = `<span>MDSM Wiki &middot; ${num(data.blocks.length)} blocks &middot; ${num(data.items.length)} items &middot; ${num(data.recipes.length)} recipes</span><span><a href="index.html">Main Page</a> &middot; <a href="catalog.html">Catalog</a> &middot; <a href="recipes.html">Recipes</a></span>`;

    const contentWrap = document.createElement("div");
    contentWrap.className = "wiki-content";
    contentWrap.append(oldMain, footer);

    const shell = document.createElement("div");
    shell.className = "wiki-shell";
    shell.append(sidebar, backdrop, contentWrap);

    const skip = document.createElement("a");
    skip.className = "skip";
    skip.href = "#content";
    skip.textContent = "Skip to content";

    document.body.innerHTML = "";
    document.body.append(skip, header, shell);

    // Theme & mobile drawer handlers
    const themeBtn = document.getElementById("theme-toggle");
    themeBtn.addEventListener("click", () => toggleTheme(themeBtn));

    const navBtn = document.getElementById("nav-toggle");
    const closeNav = () => { document.body.classList.remove("nav-open"); navBtn.setAttribute("aria-expanded", "false"); };
    navBtn.addEventListener("click", () => {
      const open = document.body.classList.toggle("nav-open");
      navBtn.setAttribute("aria-expanded", String(open));
    });
    backdrop.addEventListener("click", closeNav);
    sidebar.addEventListener("click", (e) => { if (e.target.closest("a")) closeNav(); });

    bindSearch();
    return oldMain;
  }

  function bindSearch() {
    const input = document.getElementById("site-search");
    const box = document.getElementById("quick-results");
    let activeIdx = -1;

    function getLinks() { return [...box.querySelectorAll("a.search-item")]; }
    function setActive(idx) {
      const links = getLinks();
      activeIdx = links.length ? (idx + links.length) % links.length : -1;
      links.forEach((el, i) => el.classList.toggle("is-active", i === activeIdx));
      if (activeIdx >= 0) links[activeIdx].scrollIntoView({ block: "nearest" });
    }

    input.addEventListener("input", () => {
      const q = normalized(input.value);
      if (!q) { box.hidden = true; activeIdx = -1; return; }
      const artHits = ARTICLES.filter((a) =>
        normalized(a.title).includes(q) || normalized(a.subtitle).includes(q) || a.categories.some((c) => normalized(c).includes(q)) || a.slug.includes(q)
      ).slice(0, 5);
      const mobHits = data.mobs.filter((m) => normalized(m.name).includes(q) || m.key.toLowerCase().includes(q)).slice(0, 3);
      const blockHits = data.blocks.filter((b) => matchesEntry(b, q));
      const itemHits = standaloneItems.filter((i) => matchesEntry(i, q));
      const entryHits = [...blockHits, ...itemHits]
        .sort((a, b) => Number(normalized(b.name).startsWith(q)) - Number(normalized(a.name).startsWith(q)))
        .slice(0, 7);

      const parts = [];
      if (artHits.length) {
        parts.push('<div class="search-group">Articles</div>' + artHits.map((a) =>
          `<a class="search-item" href="article.html?p=${a.slug}">${spriteByKey(a.icon, 20)}<span>${html(a.title)}</span><span class="meta">${html(a.section)}</span></a>`
        ).join(""));
      }
      if (mobHits.length) {
        parts.push('<div class="search-group">Mobs</div>' + mobHits.map((m) =>
          `<a class="search-item" href="article.html?p=mobs"><span>${html(m.name)}</span><span class="meta">${html(m.faction)}</span></a>`
        ).join(""));
      }
      if (entryHits.length) {
        parts.push('<div class="search-group">Blocks &amp; Items</div>' + entryHits.map((e) => {
          const isBlock = "shape" in e;
          return `<a class="search-item" href="${isBlock ? blockUrl(e.id) : itemUrl(e)}">${sprite(e, isBlock ? "block" : "item", 20)}<span>${html(e.name)}</span><span class="meta">${isBlock ? "Block" : "Item"} #${e.id}</span></a>`;
        }).join(""));
      }
      parts.push(`<div class="search-group">Full Search</div><a class="search-item" href="catalog.html?q=${encodeURIComponent(input.value)}"><span>Search catalog for &ldquo;${html(input.value)}&rdquo;</span></a><a class="search-item" href="recipes.html?q=${encodeURIComponent(input.value)}"><span>Search recipes for &ldquo;${html(input.value)}&rdquo;</span></a>`);
      box.innerHTML = parts.join("");
      box.hidden = false;
      activeIdx = -1;
    });

    input.addEventListener("keydown", (e) => {
      if (box.hidden) return;
      if (e.key === "ArrowDown") { e.preventDefault(); setActive(activeIdx + 1); }
      else if (e.key === "ArrowUp") { e.preventDefault(); setActive(activeIdx - 1); }
      else if (e.key === "Enter" && activeIdx >= 0) {
        e.preventDefault();
        getLinks()[activeIdx].click();
      } else if (e.key === "Escape") {
        box.hidden = true;
      }
    });

    document.addEventListener("keydown", (e) => {
      const tag = document.activeElement?.tagName;
      if ((e.key === "/" && tag !== "INPUT" && tag !== "TEXTAREA" && tag !== "SELECT") || ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k")) {
        e.preventDefault();
        input.focus();
        input.select();
      }
    });
    document.addEventListener("pointerdown", (e) => {
      if (!e.target.closest(".global-search")) box.hidden = true;
    });
  }

  function matchesEntry(info, q) {
    return normalized(info.name).includes(q)
      || String(info.id) === q
      || (!!info.key && info.key.toLowerCase().includes(q))
      || (!!info.contentKey && info.contentKey.toLowerCase().includes(q));
  }

  // --- Pages ---
  function renderHome(main) {
    document.title = "MDSM Wiki";
    const portals = [
      {
        title: "Survival & Subterranean", icon: "mdsm:tantalum_hafnium_carbide_pickaxe",
        links: [
          ["Survival & Core Mechanics", "article.html?p=survival"],
          ["Depth & Heat System", "article.html?p=depth-heat"],
          ["Deep Ores, Alloys & Gear", "article.html?p=deep-gear"],
          ["Obsidian Sacks & Locator Glasses", "article.html?p=subterranean-tools"],
          ["Paired Teleporters & Fairies", "article.html?p=teleporters"]
        ]
      },
      {
        title: "World, Geology & Ecology", icon: "mdsm:marble",
        links: [
          ["Cubic Worlds & Far Lands", "article.html?p=world"],
          ["Biomes, Flora & Structures", "article.html?p=biomes"],
          ["Geology, Strata & Ores", "article.html?p=geology"],
          ["Mobs, Wildlife & Pets", "article.html?p=mobs"]
        ]
      },
      {
        title: "Industry & Crafting", icon: "mdsm:electric_furnace",
        links: [
          ["Electricity, Wiring & Batteries", "article.html?p=electricity"],
          ["Electric Machines & Moonlight Towers", "article.html?p=machines"],
          ["Farming, Food & Cooking", "article.html?p=farming"],
          ["Building, Glass & Decorations", "article.html?p=building"]
        ]
      },
      {
        title: "Indexes & Reference", icon: "mdsm:crafting_table",
        links: [
          ["Blocks & Items Catalog", "catalog.html"],
          ["Crafting & Processing Recipes", "recipes.html"],
          ["Seasons, Weather & Shaders", "article.html?p=seasons"],
          ["Controls & Commands", "article.html?p=commands"],
          ["Creative Mode & Multiplayer", "article.html?p=multiplayer"]
        ]
      }
    ];

    main.innerHTML = `
      <div class="main-banner">
        <div>
          <h1>MDSM Wiki</h1>
          <p>Encyclopedia and recipe reference for Mojang Don&rsquo;t Sue Me, generated directly from the live game registry.</p>
        </div>
      </div>
      <div class="stat-strip">
        <div class="stat-card"><b>${num(data.blocks.length)}</b><span>Block IDs</span></div>
        <div class="stat-card"><b>${num(data.items.length)}</b><span>Items</span></div>
        <div class="stat-card"><b>${num(data.recipes.length)}</b><span>Crafting Recipes</span></div>
        <div class="stat-card"><b>${num(data.processing.length)}</b><span>Electric Recipes</span></div>
        <div class="stat-card"><b>${num(data.mobs.length)}</b><span>Mob Species</span></div>
        <div class="stat-card"><b>${num(ARTICLES.length)}</b><span>Wiki Articles</span></div>
      </div>
      <div class="portal-grid">
        ${portals.map((p) => `
          <section class="portal-box">
            <div class="portal-head">${spriteByKey(p.icon, 22)}<span>${html(p.title)}</span></div>
            <ul>${p.links.map(([label, href]) => `<li><a href="${href}">${html(label)}</a></li>`).join("")}</ul>
          </section>
        `).join("")}
      </div>
      <h2>Quick lookups</h2>
      <div class="quick-links">
        <a class="pill-link" href="recipes.html?station=bench">${spriteByKey("mdsm:metalworking_bench", 18)} Metalworking Bench</a>
        <a class="pill-link" href="recipes.html?station=mortar">${spriteByKey("mdsm:mortar_and_pestle", 18)} Mortar &amp; Pestle</a>
        <a class="pill-link" href="recipes.html?station=efurnace">${spriteByKey("mdsm:electric_furnace", 18)} Electric Furnace Alloys</a>
        <a class="pill-link" href="catalog.html?heat=heatproof">${spriteByKey("mdsm:obsidian_sack", 18)} Heat-Proof Items</a>
        <a class="pill-link" href="article.html?p=depth-heat">${spriteByKey("mdsm:locator_glasses", 18)} Heat Layer Table</a>
        <a class="pill-link" href="article.html?p=teleporters">${spriteByKey("mdsm:teleporter", 18)} Paired Teleporters</a>
        <a class="pill-link" href="article.html?p=mobs">${spriteByKey("mdsm:tungsten_nugget", 18)} Desert Fox Loot</a>
        <a class="pill-link" href="article.html?p=commands">${spriteByKey("mdsm:sign", 18)} Commands</a>
      </div>
      <p class="muted" style="margin-top:12px;font-size:13.5px;">Tip: Press <code>/</code> or <code>Ctrl+K</code> anywhere to jump straight to any article, mob, block, item, or numeric ID.</p>
    `;
  }

  function renderArticle(main) {
    const slug = params.get("p") || "survival";
    const idx = ARTICLES.findIndex((a) => a.slug === slug);
    const article = idx >= 0 ? ARTICLES[idx] : null;
    if (!article) {
      document.title = "Article Not Found · MDSM Wiki";
      main.innerHTML = `<h1>Article not found</h1><p>No article matches <code>${html(slug)}</code>.</p><ul>${ARTICLES.map((a) => `<li><a href="article.html?p=${a.slug}">${html(a.title)}</a></li>`).join("")}</ul>`;
      return;
    }
    document.title = `${article.title} · MDSM Wiki`;
    const bodyHtml = article.body(api);
    const temp = document.createElement("div");
    temp.innerHTML = bodyHtml;

    // Build collapsible TOC from h2 headings
    const headings = [...temp.querySelectorAll("h2")];
    const tocItems = [];
    headings.forEach((h, i) => {
      if (!h.id) {
        h.id = h.textContent.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "") || `section-${i + 1}`;
      }
      tocItems.push({ id: h.id, text: h.textContent });
    });

    const tocHtml = tocItems.length >= 2 ? `
      <nav class="toc-box" id="article-toc" aria-label="Contents">
        <div class="toc-header"><span>Contents</span><button type="button" class="toc-toggle" id="toc-toggle">[hide]</button></div>
        <ol>${tocItems.map((t) => `<li><a href="#${t.id}">${html(t.text)}</a></li>`).join("")}</ol>
      </nav>` : "";

    const infoboxHtml = article.infobox ? renderInfobox(article.infobox(api)) : "";
    const seeAlsoHtml = article.seeAlso?.length
      ? `<h2 id="see-also">See also</h2><ul>${article.seeAlso.map((s) => `<li><a href="${s.href}">${html(s.label)}</a></li>`).join("")}</ul>` : "";
    const catHtml = `<div class="cat-strip"><span class="muted">Categories:</span> ${article.categories.map((c) => `<span class="badge">${html(c)}</span>`).join("")}</div>`;
    const prev = idx > 0 ? ARTICLES[idx - 1] : null;
    const next = idx < ARTICLES.length - 1 ? ARTICLES[idx + 1] : null;
    const pagerHtml = `<nav class="prev-next" aria-label="Article navigation">
      ${prev ? `<a href="article.html?p=${prev.slug}">&larr; ${html(prev.title)}</a>` : "<span></span>"}
      ${next ? `<a href="article.html?p=${next.slug}">${html(next.title)} &rarr;</a>` : "<span></span>"}
    </nav>`;

    main.innerHTML = `
      <p class="breadcrumb"><a href="index.html">Main Page</a> &rsaquo; ${html(article.section)} &rsaquo; ${html(article.title)}</p>
      <h1>${html(article.title)}</h1>
      <p class="subtitle">${html(article.subtitle)}</p>
      ${infoboxHtml}
      ${tocHtml}
      ${temp.innerHTML}
      ${seeAlsoHtml}
      ${catHtml}
      ${pagerHtml}
    `;

    const tocBtn = document.getElementById("toc-toggle");
    const tocBox = document.getElementById("article-toc");
    if (tocBtn && tocBox) {
      tocBtn.addEventListener("click", () => {
        const collapsed = tocBox.classList.toggle("is-collapsed");
        tocBtn.textContent = collapsed ? "[show]" : "[hide]";
      });
    }
    if (location.hash) {
      const target = document.getElementById(location.hash.slice(1));
      if (target) target.scrollIntoView();
    }
  }

  function renderCatalog(main) {
    document.title = "Blocks & Items · MDSM Wiki";
    const categories = [...new Set(data.items.map((i) => i.category))].sort();
    const heatTiers = ["Wood", "Stone", "Iron", "Diamond", "Obsidian", "Titanium", "HardenedSteel", "Tantalum", "TungstenCarbide", "TantalumHafniumCarbide"];

    main.innerHTML = `
      <p class="breadcrumb"><a href="index.html">Main Page</a> &rsaquo; Blocks &amp; Items</p>
      <h1>Blocks &amp; Items</h1>
      <p class="subtitle">Browse all ${num(data.blocks.length)} block IDs and ${num(standaloneItems.length)} standalone items. Filter by category, heat tier, or search by name, <code>mdsm:</code> key, or numeric ID.</p>
      <div class="toolbar">
        <input type="search" id="cat-q" placeholder="Search name, mdsm:key, or ID..." aria-label="Filter catalog">
        <select id="cat-kind" aria-label="Entry type">
          <option value="all">Everything</option>
          <option value="blocks">Blocks</option>
          <option value="items">Standalone Items</option>
        </select>
        <select id="cat-group" aria-label="Creative category">
          <option value="all">All categories</option>
          ${categories.map((c) => `<option value="${html(c)}">${html(prettyEnum(c))}</option>`).join("")}
        </select>
        <select id="cat-heat" aria-label="Heat tier">
          <option value="all">Any heat tier</option>
          <option value="heatproof">Heat-Proof only</option>
          ${heatTiers.map((t) => `<option value="${t}">${html(prettyEnum(t))}</option>`).join("")}
        </select>
        <label><input type="checkbox" id="cat-states"> Technical states</label>
        <button type="button" id="cat-view">Table view</button>
      </div>
      <p class="results-bar" id="cat-count" aria-live="polite"></p>
      <div id="cat-results"></div>
      <nav class="pagination" id="cat-pages" aria-label="Catalog pages"></nav>
    `;

    const qEl = document.getElementById("cat-q");
    const kindEl = document.getElementById("cat-kind");
    const grpEl = document.getElementById("cat-group");
    const heatEl = document.getElementById("cat-heat");
    const statesEl = document.getElementById("cat-states");
    const viewBtn = document.getElementById("cat-view");
    const resEl = document.getElementById("cat-results");
    const countEl = document.getElementById("cat-count");
    const pagesEl = document.getElementById("cat-pages");

    qEl.value = params.get("q") || "";
    if (["blocks", "items"].includes(params.get("kind"))) kindEl.value = params.get("kind");
    if (params.get("heat")) heatEl.value = params.get("heat");
    if (params.get("category")) grpEl.value = params.get("category");

    let page = 1;
    let tableView = false;
    const pageSize = 48;

    function draw() {
      const q = normalized(qEl.value);
      const kind = kindEl.value;
      const grp = grpEl.value;
      const heat = heatEl.value;
      const showStates = statesEl.checked;

      const list = [];
      if (kind !== "items") {
        for (const b of data.blocks) {
          if (!q && !showStates && !b.placeable && !["Air", "WaterSource", "LavaSource", "FarmlandDry", "FarmlandWet", "Snow", "Fire"].includes(b.key) && b.stage !== 7) continue;
          if (q && !matchesEntry(b, q)) continue;
          const bi = blockItems.get(b.id);
          if (grp !== "all" && bi?.category !== grp) continue;
          if (heat === "heatproof" && !bi?.heatProof) continue;
          if (heat !== "all" && heat !== "heatproof" && bi?.heatTier !== heat) continue;
          list.push({ info: b, item: bi, kind: "block" });
        }
      }
      if (kind !== "blocks") {
        for (const it of standaloneItems) {
          if (q && !matchesEntry(it, q)) continue;
          if (grp !== "all" && it.category !== grp) continue;
          if (heat === "heatproof" && !it.heatProof) continue;
          if (heat !== "all" && heat !== "heatproof" && it.heatTier !== heat) continue;
          list.push({ info: it, item: it, kind: "item" });
        }
      }

      list.sort((a, b) => a.info.name.localeCompare(b.info.name));
      const totalPages = Math.max(1, Math.ceil(list.length / pageSize));
      page = Math.max(1, Math.min(page, totalPages));
      const slice = list.slice((page - 1) * pageSize, page * pageSize);

      countEl.textContent = `${num(list.length)} ${list.length === 1 ? "entry" : "entries"}${totalPages > 1 ? ` · Page ${page} of ${totalPages}` : ""}`;

      if (!slice.length) {
        resEl.innerHTML = '<p class="muted">No entries match your filters.</p>';
      } else if (tableView) {
        resEl.innerHTML = table(
          ["Entry", "Key", "ID", "Category", "Heat / Perk"],
          slice.map(({ info, item, kind }) => {
            const url = kind === "block" ? blockUrl(info.id) : itemUrl(info);
            const badges = [];
            if (item?.heatProof) badges.push('<span class="badge safe">Heat-Proof</span>');
            else if (item?.heatTierRank > 0) badges.push(`<span class="badge">${html(prettyEnum(item.heatTier))}</span>`);
            if (item?.foodHealing > 0) badges.push(`<span class="badge accent">+${item.foodHealing} HP</span>`);
            return [
              `<span class="chip">${sprite(info, kind, 20)}<a href="${url}"><strong>${html(info.name)}</strong></a></span>`,
              `<code>${html(info.contentKey || info.key || "")}</code>`,
              `${info.id}`,
              item ? html(prettyEnum(item.category)) : '<span class="muted">State</span>',
              badges.join(" ") || "&mdash;"
            ];
          })
        );
      } else {
        resEl.innerHTML = `<div class="catalog-grid">${slice.map(({ info, item, kind }) => {
          const url = kind === "block" ? blockUrl(info.id) : itemUrl(info);
          const sub = [
            `${kind === "block" ? "Block" : "Item"} #${info.id}`,
            item?.heatProof ? "Heat-Proof" : item?.tool && item.tool !== "None" ? item.tool : item?.foodHealing > 0 ? `+${item.foodHealing} HP` : ""
          ].filter(Boolean).join(" · ");
          return `<a class="cat-card" href="${url}">${sprite(info, kind, 32)}<span><strong>${html(info.name)}</strong><small>${html(sub)}</small></span></a>`;
        }).join("")}</div>`;
      }

      if (totalPages <= 1) { pagesEl.innerHTML = ""; return; }
      const btns = [];
      for (let p = 1; p <= totalPages; p++) {
        if (totalPages > 12 && p > 2 && p < totalPages - 1 && Math.abs(p - page) > 2) {
          if (p === 3 || p === totalPages - 2) btns.push('<span class="muted" style="padding:4px 4px;">&hellip;</span>');
          continue;
        }
        btns.push(`<button type="button" data-page="${p}"${p === page ? ' aria-current="page"' : ""}>${p}</button>`);
      }
      pagesEl.innerHTML = btns.join("");
    }

    [qEl, kindEl, grpEl, heatEl, statesEl].forEach((c) => c.addEventListener("input", () => { page = 1; draw(); }));
    viewBtn.addEventListener("click", () => { tableView = !tableView; viewBtn.textContent = tableView ? "Grid view" : "Table view"; draw(); });
    pagesEl.addEventListener("click", (e) => {
      const btn = e.target.closest("[data-page]");
      if (btn) { page = Number(btn.dataset.page); draw(); window.scrollTo({ top: 0, behavior: "smooth" }); }
    });
    draw();
  }

  function renderRecipes(main) {
    document.title = "Recipes & Processing · MDSM Wiki";
    const stations = [
      ["all", "All"],
      ["inventory", "Inventory 2×2"],
      ["table", "Crafting Table"],
      ["bench", "Metalworking"],
      ["mortar", "Mortar & Pestle"],
      ["smelting", "Smelting"],
      ["efurnace", "Electric Furnace"],
      ["kiln", "Glass Kiln"],
      ["cooker", "Electric Cooker"]
    ];

    main.innerHTML = `
      <p class="breadcrumb"><a href="index.html">Main Page</a> &rsaquo; Recipes &amp; Processing</p>
      <h1>Recipes &amp; Processing</h1>
      <p class="subtitle">Filter ${num(data.recipes.length)} crafting patterns, ${num(data.smelting.length)} smelting recipes, and ${num(data.processing.length)} electric machine processes.</p>
      <div class="toolbar">
        <input type="search" id="rec-q" placeholder="Search ingredient, output, or machine..." aria-label="Search recipes">
      </div>
      <div class="filter-pills" id="rec-pills" role="group" aria-label="Station filter">
        ${stations.map(([v, l]) => `<button type="button" class="filter-pill" data-station="${v}">${html(l)}</button>`).join("")}
      </div>
      <p class="results-bar" id="rec-count" aria-live="polite"></p>
      <div id="rec-smelt"></div>
      <div id="rec-electric"></div>
      <div id="rec-craft"></div>
      <nav class="pagination" id="rec-pages" aria-label="Crafting recipe pages"></nav>
      <p id="rec-none" class="muted" hidden>No recipes match these filters.</p>
      <details style="margin-top:18px;">
        <summary>Batch dyeing &amp; fuel reference</summary>
        <p><strong>Wool, Carpet &amp; Concrete dyeing:</strong> Combine up to 64 wool, 64 carpets, or 64 concrete with an equal count of one dye color. Two matching wool side by side craft 3 carpets.</p>
        <p><strong>Fuels (ordinary furnace duration):</strong> ${data.fuels.map((f) => `${itemLink(f.id)} (${num(f.seconds)}s)`).join(", ")}.</p>
      </details>
    `;

    const qEl = document.getElementById("rec-q");
    const pillsEl = document.getElementById("rec-pills");
    const countEl = document.getElementById("rec-count");
    const smeltEl = document.getElementById("rec-smelt");
    const elecEl = document.getElementById("rec-electric");
    const craftEl = document.getElementById("rec-craft");
    const pagesEl = document.getElementById("rec-pages");
    const noneEl = document.getElementById("rec-none");

    qEl.value = params.get("q") || "";
    let activeStation = params.get("station") || "all";
    if (activeStation === "electric") activeStation = "efurnace";
    if (!stations.some(([v]) => v === activeStation)) activeStation = "all";
    let craftPage = 1;
    const pageSize = 48;

    const hashCraft = location.hash.startsWith("#craft-") ? Number(location.hash.slice(7)) : 0;

    function procTable(rows) {
      const mkTable = (subset) => table(
        ["Ingredients", "Product", "Machine / Time / Power"],
        subset.map((r) => [
          r.ingredients.map((i) => `${i.count}&times; ${itemChip(i.id)}`).join(" + "),
          `${itemChip(r.output)} &times; ${r.count}${r.remainder ? `<br><span class="muted">Returns ${r.remainderCount}&times; ${itemLink(r.remainder)}</span>` : ""}`,
          `${blockLink(r.block)}<br>${r.seconds}s &middot; ${power(r.watts)}`
        ])
      );
      const stained = rows.filter((r) => blocks.get(r.block)?.key === "ElectricGlassKiln" && r.ingredients[0]?.id !== 25);
      const regular = rows.filter((r) => !stained.includes(r));
      return (regular.length ? mkTable(regular) : "") + (stained.length ? `<details${regular.length ? "" : " open"}><summary>Stained-glass kiln recipes (${stained.length})</summary>${mkTable(stained)}</details>` : "");
    }

    function draw() {
      [...pillsEl.querySelectorAll(".filter-pill")].forEach((b) => b.classList.toggle("is-active", b.dataset.station === activeStation));
      const q = normalized(qEl.value);
      const st = activeStation;

      const shownCraft = data.recipes.filter((r) => {
        const matchSt =
          st === "all"
          || (st === "inventory" && r.station === "Standard" && r.width <= 2 && r.height <= 2)
          || (st === "table" && r.station === "Standard")
          || (st === "bench" && r.station === "Metalworking")
          || (st === "mortar" && r.station === "Mortar");
        if (!matchSt) return false;
        if (!q) return true;
        return matchesEntry(items.get(r.output), q) || r.cells.some((c) => c.id && matchesEntry(items.get(c.id), q));
      });

      const shownSmelt = (st === "all" || st === "smelting" || st === "efurnace")
        ? data.smelting.map((r) => ({ ...r, machines: r.machines.filter((m) => st !== "efurnace" || m.watts > 0) }))
          .filter((r) => r.machines.length && (!q || matchesEntry(items.get(r.input), q) || matchesEntry(items.get(r.output), q) || r.machines.some((m) => matchesEntry(blocks.get(m.block), q))))
        : [];

      const shownElec = (st === "all" || st === "smelting" || st === "efurnace" || st === "kiln" || st === "cooker")
        ? data.processing.filter((r) => {
          const bk = blocks.get(r.block)?.key;
          if (st === "efurnace" && bk !== "ElectricFurnace") return false;
          if (st === "kiln" && bk !== "ElectricGlassKiln") return false;
          if (st === "cooker" && bk !== "ElectricCooker") return false;
          return !q || matchesEntry(items.get(r.output), q) || matchesEntry(blocks.get(r.block), q) || r.ingredients.some((i) => matchesEntry(items.get(i.id), q));
        })
        : [];

      if (hashCraft && shownCraft.length && craftPage === 1 && !q) {
        const foundIdx = shownCraft.findIndex((r) => r.id === hashCraft);
        if (foundIdx >= 0) craftPage = Math.floor(foundIdx / pageSize) + 1;
      }

      const totalPages = Math.max(1, Math.ceil(shownCraft.length / pageSize));
      craftPage = Math.max(1, Math.min(craftPage, totalPages));
      const craftSlice = shownCraft.slice((craftPage - 1) * pageSize, craftPage * pageSize);

      countEl.textContent = `${num(shownCraft.length)} crafting · ${num(shownSmelt.length)} smelting · ${num(shownElec.length)} electric recipes`;

      smeltEl.innerHTML = shownSmelt.length
        ? `<h2>Smelting &amp; cooking</h2>` + table(
          ["Input", "Output", "Machines &amp; time"],
          shownSmelt.map((r) => [
            itemChip(r.input),
            itemChip(r.output),
            r.machines.map((m) => `${blockLink(m.block)} &middot; ${m.seconds}s &middot; ${m.watts ? power(m.watts) : "fuel"}`).join("<br>")
          ])
        ) : "";

      elecEl.innerHTML = shownElec.length
        ? `<h2>Electric processing</h2><p class="muted">Times assume full reference power. Powered machines overheat below <code>Y = 0</code>.</p>${procTable(shownElec)}` : "";

      craftEl.innerHTML = craftSlice.length
        ? `<h2>Crafting patterns${totalPages > 1 ? ` (page ${craftPage} of ${totalPages})` : ""}</h2><div class="recipe-grid">${craftSlice.map((r) => recipeCard(r, false)).join("")}</div>` : "";

      if (totalPages <= 1) { pagesEl.innerHTML = ""; }
      else {
        const btns = [];
        for (let p = 1; p <= totalPages; p++) {
          if (totalPages > 12 && p > 2 && p < totalPages - 1 && Math.abs(p - craftPage) > 2) {
            if (p === 3 || p === totalPages - 2) btns.push('<span class="muted" style="padding:4px 4px;">&hellip;</span>');
            continue;
          }
          btns.push(`<button type="button" data-page="${p}"${p === craftPage ? ' aria-current="page"' : ""}>${p}</button>`);
        }
        pagesEl.innerHTML = btns.join("");
      }

      noneEl.hidden = (shownCraft.length + shownSmelt.length + shownElec.length) > 0;
    }

    qEl.addEventListener("input", () => { craftPage = 1; draw(); });
    pillsEl.addEventListener("click", (e) => {
      const btn = e.target.closest("[data-station]");
      if (btn) { activeStation = btn.dataset.station; craftPage = 1; draw(); }
    });
    pagesEl.addEventListener("click", (e) => {
      const btn = e.target.closest("[data-page]");
      if (btn) { craftPage = Number(btn.dataset.page); draw(); craftEl.scrollIntoView({ behavior: "smooth" }); }
    });
    draw();
    if (hashCraft) {
      const el = document.getElementById(`craft-${hashCraft}`);
      if (el) el.scrollIntoView();
    }
  }

  function renderEntry(main) {
    let reqItem = params.has("item") ? items.get(Number(params.get("item"))) : null;
    let block = params.has("block") ? blocks.get(Number(params.get("block"))) : (reqItem ? blocks.get(reqItem.block) : null);
    if (!block && !reqItem && params.has("key")) {
      const k = params.get("key");
      reqItem = itemByKey.get(k) || null;
      block = blockByKey.get(k) || (reqItem ? blocks.get(reqItem.block) : null);
    }
    const item = block ? blockItems.get(block.id) : reqItem;
    const info = block || item;
    if (!info) {
      document.title = "Entry Not Found · MDSM Wiki";
      main.innerHTML = `<h1>Entry not found</h1><p><a href="catalog.html">Return to the catalog</a>.</p>`;
      return;
    }
    document.title = `${info.name} · MDSM Wiki`;

    const sections = [];
    const generalRows = [];
    if (info.contentKey) generalRows.push(["Key", `<code>${html(info.contentKey)}</code>`]);
    generalRows.push([block ? "Block ID" : "Item ID", `${info.id}`]);
    if (block && item && item.id !== block.id) generalRows.push(["Item ID", `${item.id}`]);
    if (item) {
      generalRows.push(["Category", html(prettyEnum(item.category))]);
      generalRows.push(["Max stack", `${item.stackLimit}`]);
      if (item.heatProof) generalRows.push(["Heat immunity", '<span class="badge safe">Heat-Proof</span>']);
      else if (item.lavaResistant) generalRows.push(["Lava immunity", "Yes"]);
      if (item.heatTierRank > 0) generalRows.push(["Heat tier", html(prettyEnum(item.heatTier))]);
    }
    sections.push({ heading: "Details", rows: generalRows });

    if (block) {
      const bRows = [
        ["Shape", html(prettyEnum(block.shape))],
        ["Collision", block.solid ? "Solid" : "Non-solid"],
        ["Opaque", block.opaque ? "Yes" : "No"],
        ["Gravity", block.falls ? "Falls" : "No"]
      ];
      if (block.sound) bRows.push(["Sound", html(block.sound)]);
      if (block.key === "Bedrock") {
        bRows.push(["Preferred tool", "THC Pickaxe only"]);
        bRows.push(["Mining time", "~12 s (no drop)"]);
      } else if (block.breakable) {
        bRows.push(["Preferred tool", html(block.tool || "Any")]);
        if (block.tier !== "None") bRows.push(["Harvest tier", html(prettyEnum(block.tier)) + "+"]);
        if (block.miningSeconds > 0) bRows.push(["Base hardness", `${block.miningSeconds} s`]);
      }
      if (block.stage) bRows.push(["Growth stage", `${block.stage} / 7`]);
      sections.push({ heading: "Block Properties", rows: bRows });

      const band = oreBandByBlock.get(block.id);
      if (band) {
        sections.push({
          heading: "World Generation",
          rows: [
            ["Y range", `<code>${band.minY}</code> .. <code>${band.maxY}</code>`],
            ["Peak Y", `<code>${band.peakY}</code>`],
            ["Vein size", `${band.minVein}&ndash;${band.maxVein}`]
          ]
        });
      }
    }

    if (item && (item.durability > 0 || item.tool !== "None" || item.armor !== "None" || item.attackDamage > 0 || item.foodHealing > 0 || item.movementSpeedBonus !== 0 || item.setFallDamageImmune || item.igniteSeconds > 0)) {
      const sRows = [];
      if (item.durability > 0) sRows.push(["Durability", num(item.durability)]);
      if (item.tool !== "None") {
        sRows.push(["Tool type", html(prettyEnum(item.tool))]);
        if (item.tier !== "None") sRows.push(["Tier", html(prettyEnum(item.tier))]);
        if (item.miningSpeed > 1) sRows.push(["Mining speed", `${item.miningSpeed}`]);
      }
      if (item.attackDamage > 0) sRows.push(["Attack damage", `${item.attackDamage}`]);
      if (item.attackCooldown > 0) sRows.push(["Swing cooldown", `${item.attackCooldown} s`]);
      if (item.armor !== "None") {
        sRows.push(["Equip slot", html(item.armor)]);
        if (item.armorPoints > 0) sRows.push(["Armor points", `${item.armorPoints}`]);
      }
      if (item.foodHealing > 0) sRows.push(["Food healing", `+${item.foodHealing} HP`]);
      if (item.foodContainer) sRows.push(["Returns", itemChip(item.foodContainer)]);
      if (item.movementSpeedBonus !== 0) sRows.push(["Speed perk", `${item.movementSpeedBonus > 0 ? "+" : ""}${Math.round(item.movementSpeedBonus * 1000) / 10}%`]);
      if (item.setFallDamageImmune) sRows.push(["Set bonus", "Fall damage immunity"]);
      if (item.igniteSeconds > 0) sRows.push(["On-hit effect", `Ignites mobs ${item.igniteSeconds} s`]);
      sections.push({ heading: "Stats & Perks", rows: sRows });
    }

    const machine = data.electrical.machines.find((m) => m.block === block?.id);
    if (machine) {
      sections.push({
        heading: "Electrical",
        rows: [
          ["Min / Ref / Cap", `${power(machine.minimumWatts)} / ${power(machine.watts)} / ${power(machine.maximumWatts)}`],
          ["Max speed", `${machine.maximumSpeed}&times; ref`],
          ["Slots", `${machine.inputs} in / ${machine.outputs} out`],
          ["Below Y = 0", '<span class="badge heat">Overheats</span>']
        ]
      });
    } else if (block?.key === "SolarPanel") {
      sections.push({ heading: "Electrical", rows: [["Max output", power(data.electrical.solarWatts)], ["Below Y = 0", '<span class="badge heat">Overheats</span>']] });
    } else if (block?.key === "CoalGenerator") {
      sections.push({ heading: "Electrical", rows: [["Output", power(data.electrical.coalWatts)], ["Coal burn", `${data.electrical.coalBurnSeconds} s`], ["Below Y = 0", '<span class="badge heat">Overheats</span>']] });
    } else if (block?.watts > 0) {
      sections.push({ heading: "Electrical", rows: [["Power draw", power(block.watts)]] });
    }

    const crafted = item ? data.recipes.filter((r) => r.output === item.id) : [];
    const used = item ? data.recipes.filter((r) => r.cells.some((c) => c.id === item.id)) : [];
    const smeltIn = data.smelting.filter((r) => item && r.output === item.id);
    const smeltOut = data.smelting.filter((r) => (item && r.input === item.id) || (block && r.machines.some((m) => m.block === block.id)));
    const procMade = data.processing.filter((r) => item && (r.output === item.id || r.remainder === item.id));
    const procUsed = data.processing.filter((r) => (item && r.ingredients.some((i) => i.id === item.id)) || (block && r.block === block.id));
    const mobDrops = item ? data.mobs.filter((m) => m.drop === item.id || m.meatDrop === item.id) : [];
    const fuel = item ? data.fuels.find((f) => f.id === item.id) : null;
    const isFoxLoot = item && ["mdsm:flint", "mdsm:bone", "mdsm:copper_nugget", "mdsm:iron_nugget", "mdsm:diamond_nugget", "mdsm:tungsten_nugget"].includes(item.contentKey);

    const renderSmelt = (list) => table(
      ["Input", "Output", "Machines"],
      list.map((r) => [itemChip(r.input), itemChip(r.output), r.machines.map((m) => `${blockLink(m.block)} (${m.seconds}s${m.watts ? `, ${power(m.watts)}` : ""})`).join("<br>")])
    );
    const renderProc = (list) => table(
      ["Ingredients", "Product", "Machine / Time / Power"],
      list.map((r) => [r.ingredients.map((i) => `${i.count}&times; ${itemChip(i.id)}`).join(" + "), `${itemChip(r.output)} &times; ${r.count}`, `${blockLink(r.block)} &middot; ${r.seconds}s &middot; ${power(r.watts)}`])
    );

    main.innerHTML = `
      <p class="breadcrumb"><a href="index.html">Main Page</a> &rsaquo; <a href="catalog.html?kind=${block ? "blocks" : "items"}">${block ? "Blocks" : "Items"}</a> &rsaquo; ${html(info.name)}</p>
      <div class="entry-head">${sprite(info, block ? "block" : "item", 44)}<div><h1>${html(info.name)}</h1>${info.contentKey ? `<div class="entry-key">${html(info.contentKey)}</div>` : ""}</div></div>
      ${renderInfobox({ title: info.name, imageHtml: sprite(info, block ? "block" : "item", 64), sections })}
      <h2>Overview</h2>
      <p>${html(block ? describeBlock(block) : describeItem(item))}</p>
      ${mobDrops.length ? `<p><strong>Dropped by:</strong> ${mobDrops.map((m) => `<a href="article.html?p=mobs">${html(m.name)}</a>`).join(", ")}.</p>` : ""}
      ${isFoxLoot ? `<p><strong>Scavenged treasure:</strong> Can be found held visibly in a <a href="article.html?p=mobs">Desert Fox&rsquo;s</a> mouth—right-click the fox to take it peacefully.</p>` : ""}
      ${fuel ? `<p><strong>Fuel value:</strong> Burns for <strong>${num(fuel.seconds)} s</strong> in an ordinary furnace.</p>` : ""}
      ${crafted.length ? `<h2>Crafting</h2><div class="recipe-grid">${crafted.map((r) => recipeCard(r, true)).join("")}</div>` : ""}
      ${smeltIn.length ? `<h2>Smelting output</h2>${renderSmelt(smeltIn)}` : ""}
      ${procMade.length ? `<h2>Electric processing output</h2>${renderProc(procMade)}` : ""}
      ${smeltOut.length ? `<h2>Smelting usage</h2>${renderSmelt(smeltOut)}` : ""}
      ${procUsed.length ? `<h2>Electric processing usage</h2>${renderProc(procUsed)}` : ""}
      ${used.length ? `<h2>Used in crafting (${used.length})</h2><div class="quick-links">${used.slice(0, 60).map((r) => `<a class="pill-link" href="recipes.html#craft-${r.id}">${sprite(items.get(r.output), "item", 18)} ${html(items.get(r.output).name)} &times; ${r.count}</a>`).join("")}</div>${used.length > 60 ? `<p class="muted" style="margin-top:6px;">Showing first 60 of ${used.length} recipes. <a href="recipes.html?q=${encodeURIComponent(info.name)}">View all in Recipes</a>.</p>` : ""}` : ""}
      <div class="cat-strip"><span class="muted">Categories:</span> <span class="badge">${block ? "Blocks" : "Items"}</span>${item ? `<span class="badge">${html(prettyEnum(item.category))}</span>` : ""}${item?.heatProof ? '<span class="badge safe">Heat-Proof</span>' : ""}</div>
    `;
  }

  // Boot
  const page = document.body.dataset.page || "home";
  const main = buildShell();
  if (page === "home") renderHome(main);
  else if (page === "article") renderArticle(main);
  else if (page === "catalog") renderCatalog(main);
  else if (page === "recipes") renderRecipes(main);
  else if (page === "entry") renderEntry(main);
  else renderHome(main);
})();
