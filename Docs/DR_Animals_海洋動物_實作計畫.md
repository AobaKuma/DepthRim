# DR_Animals 海洋動物 實作計畫

> 狀態（2026-12-14）：第一期已實作。
> 已有：`Fish/AquaticAnimalExtension.cs`、`FishHabitat.IsAquatic`（依種族快取）、`Defs/Fish/DR_Animals_Races.xml`、`DR_Animals_Bodies.xml`、生態區權重、`CE/Patches/DR_Animals_CE.xml`、繁簡中翻譯、AutoTest `seaanimals` 組（`AutoTest_SeaAnimals.cs`）。
> 與計畫不同：CE 沒有無脊椎體型，章魚、鱟用 `QuadrupedLow`，魷魚、蠕蟲用 `Serpentine`。鱟的攻擊用頭（`Crab` 身體沒有尾巴部位）。
> 來源：新增的 12 張貼圖（四種動物 × 三個方向，全部 256×256）。2026-12-19 起依原版規範放在 `Textures/Things/Pawn/Animal/` 的 `DR_Octopus`、`DR_Squid`、`DR_HorseshoeCrab`、`DR_GiantWorm`；下文的小寫檔名是整理前的舊名。
> 目標：把這四種做成**能在水下生存、由海洋生態區生成的普通動物**（`ThingDef` + `PawnKindDef`）。不加特殊機制，差別只在數值、生態區與屠宰產物。

---

## 1. 現況盤點

### 1.1 貼圖

| 檔案 | 內容 | 問題 |
|---|---|---|
| `Octopus_east/north/south.png` | 紅褐色章魚 | 檔名大寫開頭，texPath 要寫 `Things/Pawn/Animal/DR_Octopus/Octopus` |
| `squid_east/north/south.png` | 紅色魷魚 | 東向圖觸手在右、鰭在左，要在遊戲裡確認移動方向看起來對不對 |
| `horseshoeCrab_east/south.png`、`horseshoeNorth.png` | 鱟 | **北向檔名錯誤**：`Graphic_Multi` 找的是 `horseshoeCrab_north.png`，要改名，否則北向會退回南向圖並在日誌報錯 |
| `giantWorm_east/north/south.png` | 深灰色分節蠕蟲 | 無 |

- 都沒有 `_west`：`Graphic_Multi` 會把東向鏡像，正常。
- 都沒有乾屍貼圖：見 §3.4。
- 貼圖本身有顏色，**不能**用魚的 `PawnRenderNode_FishBody`（那是白色貼圖乘品種色），用原版動物的渲染樹即可。

### 1.2 既有的魚類系統（`1.7/Defs/Fish/Fish_Races.xml`、`.source/DepthRim/Fish/`）

可以直接照抄的部分：
- `DepthRim_FishBase` 的種族設定：`herdMigrationAllowed`、`canBecomeShambler`、`neverIncludeInQuests` 都關掉，只靠海洋生態區的 `wildAnimals` 生成（`Ocean_Biomes.xml`）。
- 游離地圖：`canLeaveMapFlying` / `canFlyIntoMap` / `leaveMapOnFleeChance`，配合 `Patch_FishNoFlight` 不讓牠在地圖上真的起飛。
- CE 相容：`1.7/CE/Patches/DepthRim_Fish_CE.xml`，tools 換成 `ToolCE`、加 `RacePropertiesExtensionCE`。

**要先拆開的部分**：「水生」目前等於「有 `CompProperties_FishCatch`」（`CompFishCatch.IsAquatic`）。這個判斷被用在：

| 位置 | 用途 |
|---|---|
| `Flooding/FloodingPawnEffects.cs:52` | 水生不涉水、不溺水，改走 `FishHabitat.ApplyWater`（離水窒息） |
| `Fish/FishHabitat.cs:70` | 沒水的地圖上，水生生物全部算離水 |
| `Fish/Patch_FishNoFlight.cs` | 水生不在地圖上起飛 |
| `Pressure/Hediff_PressureAdaptation.cs:259` | 水生不受水壓 |
| `Submarine/VoyageOverboard.cs:38` | 水生不算落水者 |
| `Aquaculture/CageEvents.cs:249` | 水生逃逸時直接游走 |

新動物不是「抽品種、死後變漁獲」的通用魚，不能掛 `CompFishCatch`（掛了會死後變魚獲、名稱被品種覆蓋）。所以第一步要把「水生」改成獨立的標記；有了這個標記，上面六項行為新動物就全部自動套用，不用另外寫。

---

## 2. 四種動物設定

### 2.1 總覽

| 貼圖 | 物種 | defName | 生態區 | 體型 | 移動 | 屠宰產物 |
|---|---|---|---|---|---|---|
| Octopus | 北太平洋巨型章魚 *Enteroctopus dofleini* | `DepthRim_GiantOctopus` | 海藻林、極地冰蓋（淺海） | 0.6 | 游（可游離地圖） | 通用魚肉 `DepthRim_MeatFish` |
| squid | 洪堡魷魚（「紅魔鬼」）*Dosidicus gigas* | `DepthRim_HumboldtSquid` | 深珊瑚礁、冰下變溫層、冰下深海 | 0.7 | 游（可游離地圖） | 通用魚肉 `DepthRim_MeatFish` |
| horseshoeCrab | 三棘鱟 *Tachypleus tridentatus* | `DepthRim_HorseshoeCrab` | 淺珊瑚礁、海床平原 | 0.35 | 爬（走邊緣離開） | 昆蟲肉＋中性胺 |
| giantWorm | 深淵熱液蠕蟲（虛構，原型參考龐貝蟲、巨型管蟲） | `DepthRim_AbyssalVentWorm` | 熱液噴口區、中洋脊、深淵海溝 | 0.8 | 爬（走邊緣離開） | 昆蟲肉 |

共同點：
- 全部是水生：不溺水、不涉水、不受水壓；離水用魚的速度窒息（約 1000 ticks）。
- 都只從海洋生態區的 `wildAnimals` 生成，不進獸群遷徙、蹣跚者、任務、商人。
- 都不能馴服（`trainability None`、`Wildness 1`），只是野生動物；要不要讓章魚可馴服，見 §6。
- 中層水域已經有大王魷魚（`Midwater.xml`），所以魷魚這裡做的是體型較小的洪堡魷魚。

### 2.2 巨型章魚 `DepthRim_GiantOctopus`

`Docs/海洋生物候選清單.md` 已有描述，刪掉第二段的馴服內容：

> The largest octopus in the sea, and one of the cleverest invertebrates known. It can squeeze through any gap wider than its beak, open jars, and tell individual humans apart.

> 海洋中最大的章魚，也是已知最聰明的無脊椎動物之一。牠能鑽過任何比牠的喙寬的縫隙、打開罐子，還能分辨不同的人類。

- 數值（參考原版狐狸）：`MoveSpeed 3.2`、`baseHealthScale 0.6`、`foodType CarnivoreAnimal`、`manhunterOnDamageChance 0.1`、`lifeExpectancy 4`。
- 攻擊：觸手（Blunt，power 5）＋喙（Bite，power 7）。
- PawnKind：`wildGroupSize 1`、`combatPower 40`、`ecoSystemWeight 0.3`。

### 2.3 洪堡魷魚 `DepthRim_HumboldtSquid`

> A large, red squid that hunts in packs of dozens. It flashes its skin from red to white as it attacks, which is why fishermen call it the red devil.\n\nA single one is a fair fight. They are rarely single.

> 一種成群狩獵的大型紅色魷魚，一群可達數十隻。牠攻擊時皮膚會在紅白之間閃爍，漁民因此稱牠為「紅魔鬼」。\n\n單挑一隻還算公平。只是牠們很少落單。

- 數值：`MoveSpeed 4.6`、`baseHealthScale 0.7`、`predator true`、`maxPreyBodySize 0.6`、`manhunterOnDamageChance 0.5`、`herdAnimal true`、`foodType CarnivoreAnimal`。
- 攻擊：觸手（Blunt，power 5）＋喙（Bite，power 9）。
- PawnKind：`wildGroupSize 3~6`、`combatPower 55`、`ecoSystemWeight 0.4`、`canArriveManhunter false`（不進獸群暴走事件，只是野生群體）。

### 2.4 鱟 `DepthRim_HorseshoeCrab`

> An ancient, armored creature that looks like a crab but is closer kin to spiders. Its kind has crawled the sea floor nearly unchanged for over four hundred million years.\n\nIts blue blood can be refined into neutroamine.

> 一種外形像螃蟹、實際上跟蜘蛛更親近的古老裝甲生物。牠們在海床上爬行了超過四億年，樣子幾乎沒變。\n\n牠的藍色血液可以提煉出中性胺。

- 數值：`MoveSpeed 2.0`、`baseHealthScale 0.5`、`ArmorRating_Sharp 0.3`、`ArmorRating_Blunt 0.2`、`foodType CarnivoreAnimal`（吃底棲小生物；簡化起見也可以 `OmnivoreAnimal`）、`manhunterOnDamageChance 0`。
- 攻擊：只有一個極弱的尾劍（Stab，power 2）。
- 屠宰：
  - 肉：`useMeatFrom Megaspider`（原版昆蟲肉 `Meat_Megaspider`）。
  - 額外：`butcherProducts` 加 `<Neutroamine>2</Neutroamine>`（原版的中性胺）。數量先給 2，依體型 0.35 算肉量大約 25 份昆蟲肉；之後看經濟再調。
- 體部：原版 `Crab` BodyDef。
- PawnKind：`wildGroupSize 2~4`、`combatPower 15`、`ecoSystemWeight 0.2`。

### 2.5 深淵熱液蠕蟲 `DepthRim_AbyssalVentWorm`

設定：住在深淵海底火山（熱液噴口）附近的巨型海洋蠕蟲，體內共生細菌把噴口的硫化物轉成養分，**不需要進食**。

> A huge segmented worm of the abyssal vents. Bacteria living in its gut turn the poisonous chemicals of the seafloor volcanoes into food, so it never needs to hunt or graze.\n\nIt is slow and usually harmless. It is not harmless when stepped on.

> 一種棲息在深淵熱泉旁的巨大分節蠕蟲。牠腸道裡的細菌會把海底火山噴出的有毒化學物質轉化成養分，所以牠從不需要狩獵或覓食。\n\n牠行動遲緩，通常無害。被踩到的時候就不是了。

- 不進食：`foodType None`（同魚），不會有飢餓，也不會去吃屍體或獵物。
- 數值：`MoveSpeed 1.4`、`baseHealthScale 1.2`、`manhunterOnDamageChance 1`（被打就反擊）、`ComfyTemperatureMax` 拉高到 80（熱泉旁）。
- 攻擊：顎（Bite，power 10，cooldown 2.6）。
- 屠宰：`useMeatFrom Megaspider`（昆蟲肉）。
- 體部：原版 `Snake`（魚也用這個），CE 的 `bodyShape Serpentine` 可直接沿用。
- PawnKind：`wildGroupSize 1~3`、`combatPower 45`、`ecoSystemWeight 0.3`。
- 生成：先只靠生態區權重；噴口位置（熱液泉）附近集中生成是可選的後續，見 §6。

---

## 3. 程式與 Def 變更

### 3.1 水生標記與魚獲分開（必要，第一步）

新增 `.source/DepthRim/Fish/AquaticAnimalExtension.cs`：

```csharp
/// <summary>標記一個種族是水生動物：不溺水、不涉水、不受水壓，離水會窒息。魚獲以外的海洋動物用這個。</summary>
public class AquaticAnimalExtension : DefModExtension
{
}
```

- 判斷搬到 `FishHabitat.IsAquatic(Pawn)`：有 `CompProperties_FishCatch` **或** 有 `AquaticAnimalExtension`，結果依 `ThingDef` 快取（每 250 ticks 會對地圖上所有 Pawn 呼叫）。
- `CompFishCatch.IsAquatic` 留著轉呼叫，§1.2 表中六處不用改呼叫端。
- `DepthRim_FishOutOfWater`（`Fish_Hediffs.xml`）的描述目前寫「A fish stranded...」，改成通用的「A water creature stranded...」，繁簡中同步。

### 3.2 共用抽象 Def

新檔 `1.7/Defs/Fish/DR_Animals_Races.xml`：
- `DepthRim_SeaAnimalBase`（`ParentName="AnimalThingBase"`，Abstract）：從 `DepthRim_FishBase` 抄 `herdMigrationAllowed false`、`canBecomeShambler false`、`neverIncludeInQuests true`、`tradeability None`、`trainability None`、`Wildness 1`、溫度範圍；`modExtensions` 掛 `DepthRim.AquaticAnimalExtension`。不用魚的 `DepthRim_Fish` 渲染樹。
- `DepthRim_SeaSwimmerBase`：加游離地圖（`canLeaveMapFlying`、`canFlyIntoMap`、`leaveMapOnFleeChance 1`、`flightStartChanceOnJobStart 0`、`MaxFlightTime`/`FlightCooldown`）。章魚、魷魚。
- `DepthRim_SeaCrawlerBase`：不游離，走地圖邊緣離開。鱟、蠕蟲。

### 3.3 頭足類身體

原版沒有觸手身體（`Tentacle` BodyPartDef 只在 Anomaly，不是依賴）。新增 `1.7/Defs/Fish/DR_Animals_Bodies.xml`：
- `BodyPartDef DepthRim_Tentacle`（Manipulation、`hitPoints 12`）、`DepthRim_Mantle`（外套膜，包住心臟與呼吸器官）、`DepthRim_Beak`（Eating，部位群 `Mouth`）。
- `BodyDef DepthRim_Cephalopod`：Mantle → Head（Brain、2 Eye、Beak）＋ 8 Tentacle。章魚與魷魚共用，不另做魷魚身體。
- 呼吸器官沿用原版 `Lung`。

### 3.4 乾屍貼圖

四種都留屍體（不像魚變漁獲），PawnKindDef 的 lifeStage 要有 `dessicatedBodyGraphicData`。第一期用同一個 texPath 加灰褐色 `color` 代替（`Graphic_Multi`），之後美術有空再補專屬乾屍圖。

---

## 4. 檔案清單

| 檔案 | 動作 |
|---|---|
| `Textures/Thing/DR_Animals/horseshoeNorth.png` | 改名為 `horseshoeCrab_north.png`（已完成） |
| `.source/DepthRim/Fish/AquaticAnimalExtension.cs` | 新增 |
| `.source/DepthRim/Fish/FishHabitat.cs`、`CompFishCatch.cs` | `IsAquatic` 擴充與快取 |
| `1.7/Defs/Fish/DR_Animals_Races.xml` | 新增：抽象基底、4 個 ThingDef、4 個 PawnKindDef |
| `1.7/Defs/Fish/DR_Animals_Bodies.xml` | 新增：頭足類 BodyPartDef／BodyDef |
| `1.7/Defs/Fish/Fish_Hediffs.xml` | 窒息描述改通用 |
| `1.7/Defs/World/Ocean_Biomes.xml` | 各生態區 `wildAnimals` 加入（§4.1） |
| `1.7/CE/Patches/DR_Animals_CE.xml` | 新增：`ToolCE`、`RacePropertiesExtensionCE`（章魚、魷魚 `Invertebrate`、鱟 `Quadruped`、蠕蟲 `Serpentine`）、近戰閃避 |
| `1.7/Languages/ChineseTraditional (繁體中文)/DefInjected/` 下的 ThingDef、PawnKindDef、BodyDef、BodyPartDef | 新增繁中；寫完後用 `rimworld-translation-sync` 以繁中為準同步英文與簡中 |
| `Docs/海洋生物候選清單.md` | 章魚標成已實作；補上魷魚、鱟、深淵熱液蠕蟲三節 |

### 4.1 生態區權重（`wildAnimals`）

魚的權重是 小 1／中 0.6／大 0.3。新動物要少見，權重壓在 0.05–0.15：

| 生態區 | 加入 |
|---|---|
| `DepthRim_PolarIceCap` | 章魚 0.05 |
| `DepthRim_SubglacialThermocline` | 魷魚 0.08 |
| `DepthRim_SubglacialDeep` | 魷魚 0.05 |
| `DepthRim_KelpForest` | 章魚 0.12 |
| `DepthRim_ShallowReef` | 鱟 0.12 |
| `DepthRim_DeepReef` | 魷魚 0.12 |
| `DepthRim_SeabedPlain` | 鱟 0.08 |
| `DepthRim_HydrothermalField` | 蠕蟲 0.15 |
| `DepthRim_MidOceanRidge` | 蠕蟲 0.1 |
| `DepthRim_AbyssalTrench` | 蠕蟲 0.06 |

冰下海床先不放。

---

## 5. 實作步驟與驗收

1. **改名貼圖**＋**§3.1 水生標記**。建置，確認既有魚類行為不變（AutoTest 現有的魚類／淹水檢查要全過）。
2. **抽象基底、頭足類身體、四個 ThingDef／PawnKindDef**（§3.2–§3.4），先不加生態區。開發模式用「Spawn pawn」在水下地圖逐一生成，檢查：
   - 四個方向貼圖正確（特別是鱟的北向、魷魚的游動方向）、`drawSize`（建議：章魚 1.4、魷魚 1.6、鱟 1.1、蠕蟲 1.8，實際看再調）。
   - 不溺水、不受水壓、不涉水減速；在排乾的艙室裡約 1000 ticks 窒息。
   - 死後留屍體；屠宰鱟得到昆蟲肉＋中性胺，屠宰蠕蟲得到昆蟲肉；乾屍階段有圖。
   - 章魚、魷魚受驚往上游離；鱟、蠕蟲走邊緣離開，不會觸發 `Pawn_FlightTracker` 的例外。
   - 蠕蟲沒有飢餓需求。
3. **生態區權重**（§4.1）。開新的海藻林、深珊瑚礁、熱液噴口區地圖，確認數量合理，不會擠掉魚。
4. **CE 補丁**，開 CE 打一輪近戰確認沒有 `NullReferenceException`。
5. **翻譯**：繁中寫好後跑 `rimworld-translation-sync`。
6. **AutoTest**：在 `.source/DepthRim.AutoTest/` 加一組檢查（命名比照既有）：
   - 四種動物 `IsAquatic` 為真；魚依舊為真；一般動物為假。
   - 水下地圖、水位 1：一段時間後沒有窒息 hediff；水位 0：4 次結算內死亡。
   - 鱟的屠宰產物包含 `Neutroamine`；蠕蟲 `RaceProps.foodType == None`。
   - 跑 `powershell -ExecutionPolicy Bypass -File .source\DepthRim.AutoTest\run_autotest.ps1`。
7. 文件更新（§4 最後一列）。

---

## 6. 待決定

1. 章魚要不要可以馴服（目前四種都不可馴服）。
2. 中性胺每隻鱟掉幾個（目前 2）。
3. 蠕蟲要不要集中生成在熱液泉附近，而不只是看生態區。
