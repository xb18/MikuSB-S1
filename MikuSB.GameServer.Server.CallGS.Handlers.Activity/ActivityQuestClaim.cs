using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.Data;
using MikuSB.Data.Excel;
using MikuSB.GameServer.Game.Achievement;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Activity;

/// <summary>
/// 第 632 节：活动任务领奖。
///
/// 客户端发来的 tbIdList 是**二维**的（一层是「本次领取的批次」）：
///   单击某一条   {"tbIdList":[[20202]]}
///   一键领取三条 {"tbIdList":[[20202,20204,20223]]}
/// 以前这里直接 foreach 外层，把每个元素当数字读，item 是 JsonArray 时
/// ReadUint 拿到 0，于是整批被 continue 掉，接口返回空 tbAwards、一条都发不出去，
/// 表现就是「进度早就 6/6、按钮亮了，点了一键领取没反应」。
/// 现在先递归展平成纯 id 列表再逐条领；一维老格式（[1,2,3]）同样走得通。
/// </summary>
internal static class ActivityQuestClaim
{
	public static async Task<(JsonArray Flat, JsonArray Groups)> ClaimAsync(PlayerInstance player, JsonArray? idList, NtfSyncPlayer sync)
	{
		JsonArray flat = new JsonArray();
		JsonArray groups = new JsonArray();
		if (idList == null)
		{
			return (Flat: flat, Groups: groups);
		}
		List<uint> ids = new List<uint>();
		CollectIds(idList, ids);
		foreach (uint questId in ids)
		{
			if (questId == 0 || !GameData.ActivityQuestData.TryGetValue(questId, out ActivityQuestExcel quest))
			{
				continue;
			}
			JsonArray reward = await AchievementClaimService.TryClaimAsync(rewardRows: AchievementClaimService.ReadRewardRows(quest.Rewards), player: player, groupId: 7u, id: questId, checkValue: quest.CheckValue, sync: sync);
			if (reward == null || reward.Count == 0)
			{
				continue;
			}
			JsonArray group = new JsonArray();
			foreach (JsonNode item in reward)
			{
				JsonNode clone = item?.DeepClone();
				flat.Add(clone?.DeepClone());
				group.Add(clone);
			}
			groups.Add(group);
			quest = null;
		}
		return (Flat: flat, Groups: groups);
	}

	/// <summary>把任意层数的 id 数组展平成 id 列表（保序、去重）。</summary>
	private static void CollectIds(JsonNode? node, List<uint> into)
	{
		if (node is JsonArray arr)
		{
			foreach (JsonNode? item in arr)
			{
				CollectIds(item, into);
			}
			return;
		}
		uint id = ReadUint(node);
		if (id != 0 && !into.Contains(id))
		{
			into.Add(id);
		}
	}

	public static uint ReadUint(JsonNode? node)
	{
		if (node is JsonValue jsonValue && jsonValue.TryGetValue<uint>(out var value))
		{
			return value;
		}
		uint result;
		return uint.TryParse(node?.ToString(), out result) ? result : 0u;
	}
}

