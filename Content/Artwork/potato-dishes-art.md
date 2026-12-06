# Bowl & Potato Dish Artwork

- `bowl-item-source.png` → `Content/Items/items.png` slot **135** (`112,128`), alias `mdsm:item/bowl`.
- `mashed-potatoes-item-source.png` → `Content/Items/items.png` slot **136** (`128,128`), alias `mdsm:item/mashed_potatoes`.
- `potato-knish-item-source.png` → `Content/Items/items.png` slot **137** (`144,128`), alias `mdsm:item/potato_knish`.
- `cooked-mashed-potatoes-item-source.png` → `Content/Items/items.png` slot **138** (`160,128`), alias `mdsm:item/cooked_mashed_potatoes`.

Re-import command:

```powershell
powershell -ExecutionPolicy Bypass -File Tools/ImportAtlasTiles.ps1 -Atlas Content/Items/items.png -Source Content/Artwork/bowl-item-source.png -Slots 135 -AlphaCutout 128
powershell -ExecutionPolicy Bypass -File Tools/ImportAtlasTiles.ps1 -Atlas Content/Items/items.png -Source Content/Artwork/mashed-potatoes-item-source.png -Slots 136 -AlphaCutout 128
powershell -ExecutionPolicy Bypass -File Tools/ImportAtlasTiles.ps1 -Atlas Content/Items/items.png -Source Content/Artwork/potato-knish-item-source.png -Slots 137 -AlphaCutout 128
powershell -ExecutionPolicy Bypass -File Tools/ImportAtlasTiles.ps1 -Atlas Content/Items/items.png -Source Content/Artwork/cooked-mashed-potatoes-item-source.png -Slots 138 -AlphaCutout 128
```
