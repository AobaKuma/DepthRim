# 海底植物、珊瑚與固著生物貼圖

`depthrim_flora.py` 用 Krita 產生全部貼圖。每種一個 `.kra`（變體左右並排、圖層是可編輯的向量），輸出到 `Textures/Things/Plant/DepthRim/<物種>/`，供 `Graphic_Random` 使用。

重畫（不會動到開著的 Krita 視窗）：

```powershell
python $HOME\.claude\skills\rimworld-flora-art\scripts\flora_run.py .source\Art\Flora\depthrim_flora.py --out Textures\Things\Plant\DepthRim --kra .source\Art\Flora
```

只重畫幾種：加 `--only Kelp,SeaFan`。**手動改過 `.kra` 的物種不要重畫**，會被蓋掉；改完用 Krita 從 `.kra` 裁出各變體輸出。

遊戲內檢查：`run_autotest.ps1 -NoModBuild -Only flora`，截圖在 `bin\run\Screenshots\DepthRim_Flora_all.png`。

| 物種（資料夾） | 參考原型 | 建議生態區 | 建議大小（格） | Def |
|---|---|---|---|---|
| Kelp 海藻 | 巨藻 *Macrocystis* | 海藻林、淺珊瑚礁 | 1.3–2.0 | `DepthRim_Kelp` |
| SeaGrapes 海葡萄 | 長莖葡萄蕨藻 *Caulerpa lentillifera* | 種植 | 0.6–0.9 | `DepthRim_Plant_SeaGrapes` |
| Seagrass 海草 | 鰻草 *Zostera* | 海藻林、淺珊瑚礁 | 0.7–1.0 | `DepthRim_Seagrass` |
| RedAlgae 紅藻 | 掌狀紅皮藻 | 海藻林 | 0.7–1.0 | `DepthRim_RedAlgae` |
| StaghornCoral 鹿角珊瑚 | *Acropora cervicornis* | 淺珊瑚礁 | 0.9–1.3 | `DepthRim_StaghornCoral` |
| BrainCoral 腦珊瑚 | *Diploria* | 淺珊瑚礁 | 0.8–1.2 | `DepthRim_BrainCoral` |
| TableCoral 桌形珊瑚 | *Acropora* 桌形種 | 淺珊瑚礁 | 1.4–1.9 | `DepthRim_TableCoral` |
| SeaFan 海扇 | *Gorgonia* | 淺珊瑚礁 | 1.2–1.6 | `DepthRim_SeaFan` |
| TubeSponge 管狀海綿 | *Aplysina* | 淺珊瑚礁 | 0.9–1.3 | `DepthRim_TubeSponge` |
| GiantClam 巨蚌 | 大硨磲 *Tridacna gigas* | 淺珊瑚礁 | 1.1–1.4 | `DepthRim_GiantClam` |
| SeaAnemone 海葵 | 奶嘴海葵 | 淺珊瑚礁 | 0.8–1.1 | `DepthRim_SeaAnemone` |
| BubblegumCoral 泡泡糖珊瑚 | *Paragorgia* | 深珊瑚礁 | 1.4–2.0 | `DepthRim_BubblegumCoral` |
| IvoryCoral 象牙珊瑚 | *Lophelia pertusa* | 深珊瑚礁 | 0.9–1.3 | `DepthRim_IvoryCoral` |
| BambooCoral 竹珊瑚 | Isididae | 深珊瑚礁 | 1.3–1.7 | `DepthRim_BambooCoral` |
| VaseSponge 玻璃海綿 | Rossellidae | 冰下海域 | 1.2–1.8 | `DepthRim_VaseSponge` |
| PolarSoftCoral 極地軟珊瑚 | *Gersemia* | 冰下海域 | 0.8–1.2 | `DepthRim_PolarSoftCoral` |
| SeaPen 傘花海筆 | *Umbellula* | 海床平原、海溝 | 1.2–1.7 | `DepthRim_SeaPen` |
| SeaLily 海百合 | 有柄海百合 | 海床平原、深珊瑚礁 | 1.3–1.8 | `DepthRim_SeaLily` |
| Xenophyophore 異形蟲 | *Xenophyophorea* | 海床平原、海溝 | 0.6–0.9 | `DepthRim_Xenophyophore` |
| TubeWorm 巨型管蟲 | *Riftia pachyptila* | 熱液噴口區、中洋脊 | 1.3–1.9 | `DepthRim_TubeWorm` |
| VentMussels 噴口貽貝 | *Bathymodiolus*（顏色改用較好認的藍灰） | 熱液噴口區、冷泉旁 | 0.7–1.1 | `DepthRim_VentMussels` |
| BacterialMat 菌毯 | *Beggiatoa* | 熱液噴口區、冷泉旁 | 0.8–1.3 | `DepthRim_BacterialMat` |

## 白底珊瑚與複合珊瑚礁

八種珊瑚（鹿角、腦、桌形、海扇、泡泡糖、象牙、竹、極地軟珊瑚）與複合珊瑚礁的珊瑚部分都是**白底**，顏色寫在 Def 的 `CoralColorExtension`，每株挑一組。要換色只改 XML，不必重畫。其他物種的顏色仍畫在圖上。

複合珊瑚礁輸出到另一個資料夾，每張附遮罩 `_m.png`（紅 = `color`、綠 = `colorTwo`、黑 = 礁岩原色）：

```powershell
python $HOME\.claude\skills\rimworld-flora-art\scripts\flora_run.py .source\Art\Flora\depthrim_flora.py --out Textures\Things\Building\Natural\DR_Reef --kra .source\Art\Flora --only ReefStaghorn,ReefBrain,ReefIvory,ReefTable,ReefGarden,ReefMound
```

上面的「全部重畫」指令只會畫植物，不含複合珊瑚礁。礁上的珊瑚是為礁體單獨畫的造型（`thicket`、`knolls`、`terraces`、`fan`、`pillars`、`bush`、`gumtree`、`crust`），不是縮小的單株圖。3×3 的礁另有專屬的大型珊瑚當主體（`great_table`、`great_dome`、`great_rose`、`great_pillars`、`great_tree`、`great_thicket`），每張一株，小珊瑚只在腳邊陪襯。礁岩用 `sink` 淡入地面，單獨輸出到 `DR_Reef/Rock/<名稱>/`，遊戲內用 `Transparent` 畫在珊瑚下面。遮罩由腳本產生，不在 `.kra` 裡。

總覽：`overview.png`（植物，珊瑚為白底）、`overview_reefs.png`（每種礁三個變體，左白底、右上色示意）。

| 圖 | 格數 | 紅區／綠區 | Def |
|---|---|---|---|
| ReefStaghorn | 2×2 | 鹿角／腦 | `DR_ReefStaghorn` |
| ReefBrain | 2×2 | 腦／海扇 | `DR_ReefBrain` |
| ReefIvory | 2×2 | 象牙／泡泡糖 | `DR_ReefIvory` |
| ReefTable | 3×3 | 巨型層板／鹿角、柱狀 | `DR_ReefTable` |
| ReefGarden | 3×3 | A 巨型腦珊瑚、B 玫瑰葉片、C 巨柱群（腦、海扇／其他） | `DR_ReefGarden` |
| ReefMound | 3×3 | A、C 巨型泡泡糖樹，B 象牙巨叢 | `DR_ReefMound` |

水色濾鏡會把紅、橘色壓成紫灰，這是既有的設計決定，所以物種靠**輪廓**區分，不靠顏色。

**無輪廓線的背景物種**：海草、紅藻、管狀海綿、玻璃海綿、極地軟珊瑚、菌毯。要改回有框，刪掉該物種函式開頭的 `a.rimless(…)`；要讓其他物種也退到背景，就加上這一行。
