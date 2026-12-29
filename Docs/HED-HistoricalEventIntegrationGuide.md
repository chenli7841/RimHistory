# 历史事件详情接入指南

RimHistory 的历史事件详情使用 `HistoricalDetailTemplateDef` 配置组合。事件机制、历史记录和任务结算继续由各自业务系统管理，详情模板只读取状态并提供已支持的导航操作。

## 选择模板

- 现场见证事件：沿用 `HED_LishanBattle` 或 `HED_ZhengWuGongAccession` 的组件组合。
- 纯叙事纪事：使用 `HED_NarrativeHistoricalEvent`。
- 会改动历史政治记录的叙事事件：使用 `HED_NarrativeWorldChangeEvent`。
- 无现场演出的历史节点：使用 `HED_HistoricalMilestone`。
- 救援、普通安葬、重要人物礼葬：分别使用 `HED_HistoricalRescueSubQuest`、`HED_HistoricalBurialSubQuest`、`HED_HistoricalPersonSubQuest`。

## 接入步骤

1. 在 `HistoricalEventDef` 或对应子任务 Def 上设置 `detailTemplateId`。
2. 填写历史背景、结果、史料与游戏演绎说明。尚未发生的事件不要提前显示其详细结果。
3. 仅在有真实业务记录时加入现场进度、对白、成就或世界变化组件。
4. 所有实时数据从现有任务、历史报告或世界状态记录读取。详情打开与刷新不得推进事件、结算任务、发放奖励或生成对象。
5. 没有可靠数据时隐藏可选组件或显示记录暂不可用，不根据当前地图内容推断过去结果。
6. 在开发者模式运行 `Validate historical detail templates` 和 `Validate all historical detail bindings`。
7. 在游戏中检查事件发生前、进行中、结束后和旧存档，并切换“可接受、进行中、历史任务、主线”确认顶部页签仍可操作。

## 可复用组件

当前模板可组合 `EventOverview`、`HistoricalDetailLifecycleSummary`、`HistoricalBackground`、`ParticipationGuide`、`TravelPreparation`、`SubQuestSummary`、`OnSitePreparation`、`AchievementSummary`、`HistoricalReport`、`DialogueLog`、`HistoricalSourceNotes`、`HistoricalOutcome` 与 `HistoricalWorldStateChanges`。有真实 HCE 阶段数据的事件可使用 `HistoricalChapterProgress`。

中文文案直接写入 Def XML；项目目前不要求新增 keyed 翻译文件。增加新组件前先检查以上组件及现有数据适配器能否表达需求。
