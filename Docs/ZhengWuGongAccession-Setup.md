# 郑武公即位场景配置

## 时间与地点

事件 ID 为 `HE_ZhengWuGongAccession`。当前剧本把游戏调度时间设为公元前770年、第2日14时，早于郑武公统治时间起点，并晚于郑桓公于骊山之变中的死亡节点。这个具体日时是可调整的游戏配置，不是史料确证的即位日期。提醒沿用事件系统的15日、5日和1日预告。

世界地图位置 `HR_Landmark_ZhengOldTown` 使用华州一带的近似坐标。坐标只用于本剧本定位，不主张古城遗址的精确位置已经得到史料确认。

## 地形编辑器标记

在郑国旧邑对应的 tile 地图模板上增加下列 Marker。Marker 的形状只使用编辑器支持的 `Point` 或 `Zone`。ID 必须完全一致。

| Marker ID | 建议形状 | 用途 |
| --- | --- | --- |
| `zw_accession_event_area` | Zone | 仪式场地及无标记时的备用站位范围 |
| `zw_accession_main_position` | Point | 公子掘突主位 |
| `zw_accession_host_position` | Point | 主持臣属位置 |
| `zw_accession_official_positions` | Zone | 其他臣属候选站位 |
| `zw_accession_guard_positions` | Zone | 护卫候选站位 |
| `zw_accession_crowd_area` | Zone | 临时群众候选区域 |
| `zw_accession_observation_area` | Zone | 推荐观察区，也是主要亲历范围 |
| `zw_accession_entrance_position` | Point | 公子掘突入场位置 |
| `zw_accession_exit_position` | Zone | 散场方向，留出多个可走地格 |
| `zw_accession_assembly_position` | Point | 参与者初始集结位置 |

可额外绘制 `zw_accession_reserved_passage` Zone 作为路线参考。首版场景直接使用原版寻路，不会修改或拆除玩家建筑。Marker 坐标由当前 tile 地图模板的既有坐标转换读取，不写死地图格数。

场地缺少单个专用站位标记时会尝试使用现场范围；关键人物或阵营不可用、或找不到安全出生格时，场景会降级并按时结算历史结果。不会为了演出腾挪玩家建筑或单位。

## 当前场景行为

- 事件开始时只在目标 tile 地图已加载且至少有一名活着的玩家殖民者在场时现场生成人物。
- 生成1名正式身份的姬掘突、1名临时主持臣属、3名临时臣属、3名临时护卫和5名临时群众。首版不借用村庄居民，村庄建设和村民 AI 不参与事件条件。
- 掘突以持久身份 `historical.zheng.wu` 记录，并成为 `Faction_Zheng` 的领袖。普通参与者不写入历史人物名册。
- 现场通知和两句演绎台词均为游戏表现，不冒充史书原话。
- 在“郑人共立”节点记录亲历者，判定范围为观察区或主位周围35格以内。不会检查镜头或精确视线。
- 临时参与者与掘突散场离图。事件完成后回访 tile 不会重演。
- 地图未加载、人物设置失败或现场失效时，历史里程碑仍按时结算。玩家不会因此获得第一手见证。

## 开发模式测试

在该事件目标 tile 的局部地图中打开开发模式，使用 Debug Actions 搜索 `Start Zheng Wugong accession on this tile`。此操作要求事件仍处于 Scheduled 状态，并且当前地图必须是配置的郑国旧邑 tile。场景运行时可保存读档，已生成角色引用、阶段、见证者和结算标记都会保存。

当前时间配置以及场景时长位于 `Defs/HistoricalEvents/EasternZhouHistoricalEvents.xml`。演出阶段时长以游戏 tick 计，默认总等待时长约12,300 tick，另加角色移动时间。

## 历史说明

依据《史记·郑世家》关于郑桓公死后郑人共立掘突的记载。旧邑的游戏落点、具体日期、角色数量、入场散场动作及对白均为场景设计。
