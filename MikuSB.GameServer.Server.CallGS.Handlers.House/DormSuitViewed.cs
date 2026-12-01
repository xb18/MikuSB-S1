using MikuSB.Database;
using MikuSB.GameServer.Game.Player;
using MikuSB.Util;

namespace MikuSB.GameServer.Server.CallGS.Handlers.House;

/// <summary>
/// 2026-11-30（修复记录第 628 节）：基地少女头顶一直挂「!!」气泡。
///
/// 客户端的判定链是 HouseTalk.IsNpcShouldShowBubble → 菜单里每个选项的 OptionHasNewStateFunc，
/// 其中「提醒少女回房间 / 换装」这一项用的是 HouseTalk.HasSuitUnViewed：
/// 遍历该 NPC 的时装表，只要有一件「已拥有但没看过」就返回 true。
///
/// 时装查看位存在 HouseStorage 的 ClientInfoStart(60000) 段：
///   IsSuitViewedBegin = 60105 ~ IsSuitViewedEnd = 60115（11 个 32 位槽，按 SuitId 分位）
///   IsRingViewed = 60116、IsGirlRingViewed = 60117（戒指）
/// 属性组都是 101（HouseAttr.Gid），与其它宿舍属性同一条链路，客户端登录时直接读。
///
/// 本机的数据是 GM 直接发全部时装/皮肤来的，从来没走过「打开换装看一眼」的流程，
/// 这些位全是 0，于是每个少女都算「有新时装」，气泡永远消不掉 —— 而实际上没有任何任务可做。
/// 这里做一次性迁移：把所有位标成「已看过」，只在第一次登录时执行（用 999/1 做标记），
/// 以后真发新时装时照样会亮气泡，和官服一致。
/// </summary>
internal static class DormSuitViewed
{
	private const uint HouseGid = 101u;

	private const uint SuitViewedBegin = 60105u;

	private const uint SuitViewedEnd = 60115u;

	private const uint IsRingViewed = 60116u;

	private const uint IsGirlRingViewed = 60117u;

	/// <summary>一次性迁移标记，放在服务器自用的 999 组，客户端没有这个组的映射，不会被界面读到。</summary>
	private const uint MarkGid = 999u;

	private const uint MarkSid = 1u;

	private static readonly uint[] RingViewedSids = new uint[2] { IsRingViewed, IsGirlRingViewed };

	/// <summary>已迁移过返回 false；这次真的改了数据返回 true。</summary>
	internal static bool Ensure(PlayerInstance player)
	{
		if (player.GetAttr(MarkGid, MarkSid) == 1u)
		{
			return false;
		}
		bool changed = false;
		int touched = 0;
		for (uint sid = SuitViewedBegin; sid <= SuitViewedEnd; sid++)
		{
			if (player.GetAttr(HouseGid, sid) != uint.MaxValue)
			{
				player.SetAttr(HouseGid, sid, uint.MaxValue);
				changed = true;
				touched++;
			}
		}
		foreach (uint sid2 in RingViewedSids)
		{
			if (player.GetAttr(HouseGid, sid2) != uint.MaxValue)
			{
				player.SetAttr(HouseGid, sid2, uint.MaxValue);
				changed = true;
				touched++;
			}
		}
		player.SetAttr(MarkGid, MarkSid, 1u);
		if (changed)
		{
			DatabaseHelper.SaveDatabaseType(player.Data);
		}
		Logger.GetByClassName().Info($"dorm suit-viewed migration done uid={player.Uid} slots={touched} (60105-60115 + 60116/60117 -> 0xFFFFFFFF).");
		return changed;
	}
}
