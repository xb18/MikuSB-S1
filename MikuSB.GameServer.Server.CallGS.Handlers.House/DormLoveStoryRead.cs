using MikuSB.Database;
using MikuSB.GameServer.Game.Player;
using MikuSB.Util;

namespace MikuSB.GameServer.Server.CallGS.Handlers.House;

/// <summary>
/// 第 629 节：基地少女头顶「!!」气泡（二）—— 好感剧情「未读」永远消不掉。
///
/// 客户端 HouseTalk.HaveLoveStoryUnRead 会遍历该少女已解锁的好感剧情，
/// 只要有一条 CheckGirlLoveStoryHasRead 为假，就给 NPC 挂气泡。已读位存在
/// 属性组 101 的「少女基址 + 2」（GirlId*50+2）里，一位一条剧情（Index 0~30）。
///
/// 官服里这个位只由 House_Request{"FuncName":"ReadGirlLoveStory"} 置上，而服务端
/// 原来的实现是「这次真发了奖励才置位」—— GM 号上这些剧情的奖励早就领过，
/// Claim 返回空数组，于是位永远是 0，玩家把剧情点开再看一遍也消不掉气泡。
///
/// 这里做一次性迁移：把所有「等级已经够了（本来就该看到）」的剧情标成已读。
/// 以后升好感新解锁的剧情不在这次范围内，照样会亮气泡，和官服一致。
/// 用 999/2 做执行标记（999/1 已被 DormSuitViewed 占用，999/100000+StoryId 是领奖标记）。
/// </summary>
internal static class DormLoveStoryRead
{
	private const uint HouseGid = 101u;

	/// <summary>少女属性基址 = GirlId * 50，+2 是剧情已读位图。</summary>
	private const uint StoryBitsOffset = 2u;

	private const uint MarkGid = 999u;

	private const uint MarkSid = 2u;

	/// <summary>已迁移过返回 false；这次真的改了数据返回 true。</summary>
	internal static bool Ensure(PlayerInstance player)
	{
		if (player.GetAttr(MarkGid, MarkSid) == 1u)
		{
			return false;
		}
		int touched = 0;
		foreach ((int girlId, int index, int _) in HouseLoveStoryRewards.ListRows())
		{
			if (!HouseLoveStoryRewards.CanRead(player, girlId, index))
			{
				continue;
			}
			uint sid = (uint)(girlId * 50) + StoryBitsOffset;
			uint bits = player.GetAttr(HouseGid, sid);
			uint mask = (uint)(1 << index);
			if ((bits & mask) == 0u)
			{
				player.SetAttr(HouseGid, sid, bits | mask);
				touched++;
			}
		}
		player.SetAttr(MarkGid, MarkSid, 1u);
		if (touched > 0)
		{
			DatabaseHelper.SaveDatabaseType(player.Data);
		}
		Logger.GetByClassName().Info($"dorm love-story read migration done uid={player.Uid} bits={touched}.");
		return touched > 0;
	}
}
