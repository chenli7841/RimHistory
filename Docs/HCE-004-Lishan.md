# HCE-004 骊山之变剧本说明

## 正式剧本

正式演出由 `HCE_Lishan_PreBattle` 和 `HCE_Lishan_Epilogue` 两个 `HistoricalCinematicDef` 构成。前者在既有历史军队生成完成后开始，最后通过 `ReleaseAI` 交还给 HE-001-06。后者只在 HE-001-07 已完成正式结果处理、目标死亡且玩家仍在骊山地图并有存活殖民者时启动。两段分别保存运行进度，旧存档中已经完成的战前演出不会再播。

战前顺序为标题和史料说明、西周末年旁白、两军入场和对峙、使者交涉、使者归队、战前宣告、归还镜头并释放战斗 AI。战后顺序为战场远景、历史旁白、落幕标题、观察区视角及见证旁白。历史结果始终由既有历史事件管理器记录，预览和跳过演出不会改写历史结果。

## 实际地图标记与运行时位置

地图编辑器导出的骊山模板是 64×64 格。当前 XML 只有以下骊山标记，没有独立的 `DialogueArea`、交涉点或落幕中心：

| Marker ID | 类型 | 导出格范围或点 | 用途 |
|---|---|---:|---|
| `lishan_army_init_quanrong` | ArmySpawnZone | x 0–12，z 11–35，325 格 | 联军入场及集结 |
| `lishan_army_init_zhou` | ArmySpawnZone | x 47–63，z 11–37，405 格 | 周军入场及集结 |
| `lishan_army_leave_quanrong` | ArmyExitZone | x 0–14，z 16–35，262 格 | 联军撤离 |
| `lishan_army_leave_zhou` | ArmyExitZone | x 54–63，z 13–42，192 格 | 周军撤离 |
| `lishan_army_rein_quanrong` | ReinforcementSpawnZone | x 5–14，z 11–25，150 格 | 联军增援 |
| `lishan_king_zhou` | HistoricalCharacterSpawn | (50, 20) | 周幽王生成点 |
| `lishan_beacon_1` | ObservationBeacon | (29, 54) | 观察信标 |
| `lishan_ob_1` | ObservationZone | x 0–63，z 47–63，907 格 | 玩家观察区 |

实际地图比模板大时，旧标记通过现有模板映射器转换到局部地图格坐标。使者从双方现有集结区中各选一名非历史人物、非阵营领袖的普通军队成员。两人的交涉点根据双方集结区中心的中点计算，再从中点周围 10 格内可通行、无建筑且可寻路到达的格子中选取；若中心点不可抵达，则退回到己方集结区靠近中点的一侧。程序会在日志记录最后选中的局部地图坐标。

目前没有独立入场区，所以两军仍从原有生成区开始集结。也没有独立镜头地标，远景依据当前军队位置计算，观察视角使用 `lishan_ob_1`。没有改写地图模板或覆盖玩家建筑。

## 战前使者

新增的 `cinematicEnvoyActorId` 在 `HistoricalArmyDef` 中指定为 `RoyalEnvoy` 和 `CoalitionEnvoy`。注册时会确定性地选取该军队中 thing ID 最小的普通 Pawn，排除阵营领袖和历史人物。它不增加军队人数，也不改姓名。UI 显示的使者称谓属于演出角色说明。周幽王保留为 `RoyalLeader` 历史人物，且不会被集结阶段移动到随机格。

## 音频

本次没有添加引用不存在资源的 `SoundDef` 或音乐定义。HCE-004 建议的五个资源 `Historical_SolemnPrologue`、`Historical_WarDrumSlow`、`Historical_WarDrumFast`、`Historical_WarHorn` 和 `Historical_TragicEpilogue` 目前均未提供，因此正式演出无新增音乐、鼓声或号角。其余标题、淡入淡出、镜头和对白可独立运行。

## Dev Mode 预览

在 Dev Mode 的 `HCE` 分类中可运行 `Preview Lishan Prologue`、`Preview Lishan Army Entrance`、`Preview Lishan Dialogue`、`Preview Lishan Battle Start` 和 `Preview Lishan Epilogue`。前奏、入场、开战和落幕预览会使用现有地图标记移动镜头并播放对应旁白。对白预览只播放交涉台词。它们不会生成军队，也不会记录正式见证或结果。若当前地图保留了正式运行时的使者 Pawn，对话预览可以复用其身份，但不会接管移动。

完整事件预览暂不提供入口。代码库没有可靠的隔离测试地图，完整预览若在正式殖民地上运行会生成 120 名敌对士兵，因此本阶段仅提供不生成军队的分幕预览。

演出期间右上方的“跳过演出”会停止对白和音频、清理覆盖层并归还剧情 Pawn。跳过战前演出后，既有事件管理器会在后续更新中启动原战斗；跳过战后演出不会改变已经提交的历史结果。

## 兼容与降级

- 旧的正式事件实例 ID 仍使用 `HE_LishanBattle`，战后实例另存为 `HE_LishanBattle:epilogue`。
- 既有稳定 stage ID 保留在战前剧本中。旧存档若缺少使者角色引用，交涉相关移动会在超时或缺失发言人检查后继续，不会重新生成军队。
- 不能找到镜头目标时只跳过该镜头；找不到使者时跳过需要该 Pawn 的对白；战后演出启动失败不影响已经完成的历史结果。
- 过场仍随游戏内时间推进，游戏暂停时不会自行播放完成。

## 后续事件配置模板

```xml
<RimHistory.Core.HistoricalCinematicDef>
  <defName>HCE_Example_PreBattle</defName>
  <label>历史事件：战前演出</label>
  <eventId>HE_ExampleEvent</eventId>
  <phase>PreBattle</phase>
  <stages>
    <li><stageId>register-actors</stageId><type>RegisterActors</type></li>
    <li><stageId>history-title</stageId><type>ShowTitle</type>
      <dateText>历史日期</dateText><title>事件名称</title><subtitle>副标题</subtitle>
      <locationText>地点</locationText><durationSeconds>6</durationSeconds>
    </li>
    <li><stageId>background</stageId><type>Dialogue</type><dialogueDef>HCE_Example_Narration</dialogueDef></li>
    <li><stageId>begin-battle</stageId><type>ReleaseAI</type><releaseAll>true</releaseAll></li>
  </stages>
</RimHistory.Core.HistoricalCinematicDef>
```

旁白和对话使用 `HistoricalDialogueDef`，并为每个 `HistoricalDialogueLine` 提供唯一 `lineId` 与 `text`。缺少音频资源时不要添加音频阶段。正式战斗结束后的表现使用同一事件 ID、`<phase>Epilogue</phase>` 的另一条定义。
