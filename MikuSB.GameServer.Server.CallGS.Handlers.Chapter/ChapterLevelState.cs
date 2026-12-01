using System.Collections.Generic;
using System.Linq;
using MikuSB.Data;
using MikuSB.Data.Excel;
using MikuSB.Database.Player;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Chapter;

/// <summary>
/// 章节关卡「完成状态」（属性组 21）的取值口径与老存档补齐。
///
/// 第 638 节：别人反馈主线「新途征程」8 关全打完，章节进度却只有 94%。
/// 原因不是漏打关卡，而是剧情节点（50171~50174 这类纯剧情关）的完成状态从来没写过：
/// 客户端在这些点只发 StoryFinish，服务端只认 LevelFinish，于是只写了 22（通关时间）。
/// 客户端的完成判定看的是 21 组里的「剧情完成位」= 256，查不到就当这一格没完成。
///
/// 取值口径与 QuestManager.GetCompletedState 保持一致：
///   普通战斗关 = 7（三星满），剧情关 = 256（剧情完成位）。
/// </summary>
public static class ChapterLevelState
{
	public const uint StateGroupId = 21u;

	public const uint PassGroupId = 22u;

	public const uint NormalCompletedState = 7u;

	public const uint PlotCompletedState = 256u;

	/// <summary>按关卡配置给该关的完成状态值（剧情关 256、普通关 7）。</summary>
	public static uint StateOf(uint levelId)
	{
		if (GameData.ChapterLevelData.TryGetValue(levelId, out ChapterLevelExcel config) && config.IsPlot())
		{
			return PlotCompletedState;
		}
		return NormalCompletedState;
	}

	/// <summary>该关是不是纯剧情节点（客户端只发 StoryFinish 的那一类）。</summary>
	public static bool IsPlotLevel(uint levelId)
	{
		return GameData.ChapterLevelData.TryGetValue(levelId, out ChapterLevelExcel config) && config.IsPlot();
	}

	/// <summary>
	/// 老存档自愈：剧情关已经有通关时间（22）但完成状态（21）不是 256 的，补成 256。
	/// 幂等，登录时调一次即可；返回本次改动条数（用于日志）。
	/// </summary>
	public static int RepairPlotStates(PlayerInstance player)
	{
		List<PlayerAttr> attrs = player.Data.Attrs;
		if (attrs == null || attrs.Count == 0)
		{
			return 0;
		}
		HashSet<uint> passed = new HashSet<uint>();
		Dictionary<uint, PlayerAttr> states = new Dictionary<uint, PlayerAttr>();
		foreach (PlayerAttr attr in attrs)
		{
			if (attr.Gid == PassGroupId)
			{
				if (attr.Val != 0)
				{
					passed.Add(attr.Sid);
				}
			}
			else if (attr.Gid == StateGroupId)
			{
				states[attr.Sid] = attr;
			}
		}
		if (passed.Count == 0)
		{
			return 0;
		}
		int changed = 0;
		foreach (KeyValuePair<uint, ChapterLevelExcel> item in GameData.ChapterLevelData)
		{
			uint levelId = item.Key;
			if (!passed.Contains(levelId) || !item.Value.IsPlot())
			{
				continue;
			}
			if (states.TryGetValue(levelId, out PlayerAttr state))
			{
				if (state.Val == PlotCompletedState)
				{
					continue;
				}
				state.Val = PlotCompletedState;
			}
			else
			{
				state = new PlayerAttr
				{
					Gid = StateGroupId,
					Sid = levelId,
					Val = PlotCompletedState
				};
				attrs.Add(state);
				states[levelId] = state;
			}
			changed++;
		}
		return changed;
	}
}
