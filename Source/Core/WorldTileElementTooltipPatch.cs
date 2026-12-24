using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace RimHistory.Core
{
    internal static class WorldTileElementTooltipUtility
    {
        private const string ElementLinePrefix = "特殊地图元素：";

        private static readonly Dictionary<string, string> Descriptions = new Dictionary<string, string>
        {
            { "心灵抚慰", "殖民者固定获得 +6 心情。" },
            { "安眠之地", "睡眠恢复速度提高 50%，可与殖民者特性叠加。" },
            { "动物圣地", "野生动物数量及迁入频率大幅增加。" },
            { "矿化森林", "砍伐成熟树木时，除木材外还会随机获得一种矿产。" },
            { "珍兽栖息地", "地图会定期出现稀有动物。" },
            { "永久护盾", "地热蒸汽口周围形成半径 20 格的天然护盾，可拦截迫击炮和普通远程攻击，内部仍可向外射击。" },
            { "永恒龙卷风", "地图边缘持续生成缓慢移动的龙卷风，离开地图后会从另一处边缘再次出现。" },
            { "陨石汇聚", "陨石坠落事件更加频繁。" },
            { "心灵庇护", "抵消负面心灵波动，同时保留正面心灵效果。" },
            { "异常月食", "天黑后常出现异常黑暗，殖民者不会因此受伤，并会在当天早晨收到预告。" },
            { "启慧之地", "儿童成长点数获取速度翻倍。" },
            { "周期狂暴", "每隔几天会有部分野生动物进入狂暴状态，每只狂暴动物成功击杀一只野生动物后恢复正常。" },
            { "长情之地", "提高现有伴侣好感度，并显著降低伴侣间主动追求第三者、分手和离婚的倾向。" },
            { "智识长存", "殖民者技能遗忘速度降低至四分之一，可与过目不忘等特性叠加。" },
            { "风干之地", "尸体进入腐烂状态的速度减半，进入腐烂后立即风干且不散发腐烂气体。" },
            { "爆裂之地", "高爆炮弹、库存高爆炮弹、高爆地雷和自爆无人机的爆炸威力提高至机械族能量电池爆炸水平。" },
            { "电荷共振之地", "电荷步枪、电荷标枪和狙击步枪命中机械族单位或炮塔时会附加 EMP，机械族的 EMP 适应时间缩短 80%。" },
            { "万兽响应之地", "使用动物狂暴脉冲器时额外召唤成年狂暴猛兽。数量为 5 加驯兽技能等级的两倍，最多 45 只。" },
            { "疫变之地", "迫击炮炮弹伤害到流血目标时，有 80% 概率立即造成伤口感染。" },
            { "机械遗存之地", "每 8—12 天额外生成机械集群，采用 Storyteller 威胁点数并保持初始休眠。自动倒计时唤醒关闭，近距感应和受击唤醒保留。额外集群最多存在 2 个，90% 概率带有 1—4 个不稳定能量电池。" }
        };

        public static void AddTooltip(Rect labelRect, string label)
        {
            if (string.IsNullOrEmpty(label)) return;
            int lineStart = label.IndexOf(ElementLinePrefix, StringComparison.Ordinal);
            if (lineStart < 0) return;

            int lineEnd = label.IndexOf('\n', lineStart);
            if (lineEnd < 0) lineEnd = label.Length;
            string elementLine = label.Substring(lineStart + ElementLinePrefix.Length,
                lineEnd - lineStart - ElementLinePrefix.Length);

            string precedingText = label.Substring(0, lineStart);
            float topOffset = Text.CalcHeight(precedingText, labelRect.width);
            string measuredLine = label.Substring(lineStart, lineEnd - lineStart);
            float lineHeight = Mathf.Max(Text.LineHeight, Text.CalcHeight(measuredLine, labelRect.width));
            int searchStart = lineStart + ElementLinePrefix.Length;
            while (searchStart < lineEnd)
            {
                int nameEnd = label.IndexOf('、', searchStart);
                if (nameEnd < 0 || nameEnd > lineEnd) nameEnd = lineEnd;
                string name = label.Substring(searchStart, nameEnd - searchStart).Trim();
                if (Descriptions.TryGetValue(name, out string description))
                {
                    string textBeforeName = label.Substring(lineStart, searchStart - lineStart);
                    float leftOffset = Text.CalcSize(textBeforeName).x;
                    float nameWidth = Mathf.Max(Text.CalcSize(name).x, 1f);
                    Rect tooltipRect = new Rect(labelRect.x + leftOffset, labelRect.y + topOffset,
                        nameWidth, lineHeight);
                    TooltipHandler.TipRegion(tooltipRect, new TipSignal(name + "\n" + description));
                }
                searchStart = nameEnd + 1;
            }
        }
    }

    /// <summary>Shows descriptions when hovering over the special-element line in the world tile pane.</summary>
    [HarmonyPatch(typeof(Widgets), nameof(Widgets.Label), new[] { typeof(Rect), typeof(string) })]
    internal static class WorldTileElementTooltipPatch
    {
        private static void Postfix(Rect rect, string label)
        {
            WorldTileElementTooltipUtility.AddTooltip(rect, label);
        }
    }
}
