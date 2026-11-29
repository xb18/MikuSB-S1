using System.Threading.Tasks;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;

namespace MikuSB.GameServer.Server.CallGS.Handlers.House;

/// <summary>
/// 第 610 节：活动「闲情逸致」四条小游戏预览任务的历史补记。
/// 20703~20706 过去从来没人写（客户端 CompleteAchievement 的 AchType 被按
/// 20100~20199 过滤掉），所以即便玩家早就玩过，进度也停在 0/1。
/// 这里在登录时按已有数据判断「玩过没有」，玩过就补上，不用再打一局。
///   20703 心动水弹：15016 无尽最高回合 &gt; 0 或 15019 教学完成标记 = 1
///   20705 猜心对局：16001 酒吧游戏经验 &gt; 0
///   20706 冰趣蜜弹：17002 最高分 &gt; 0 或 17003 等级 &gt; 1
/// 20704 契影定格没有落库字段（拍照 handler 原来是个空实现），只能靠再拍一张。
/// 幂等：已完成的再写一遍也不会变（已领位保留）。
/// </summary>
internal static class PreviewQuestBackfill
{
	private const uint HouseGid = 101u;

	private const uint WaterGunEndlessRoundSid = 15016u;

	private const uint WaterGunGuideSid = 15019u;

	private const uint PubGameExpSid = 16001u;

	private const uint ThrowMaxScoreSid = 17002u;

	private const uint ThrowLevelSid = 17003u;

	public static async Task ApplyAsync(Connection connection)
	{
		PlayerInstance player = connection.Player;
		if (player == null)
		{
			return;
		}
		NtfSyncPlayer sync = new NtfSyncPlayer();
		if (player.GetAttr(HouseGid, WaterGunEndlessRoundSid) > 0 || player.GetAttr(HouseGid, WaterGunGuideSid) > 0)
		{
			await HouseAchievementClaim.MarkCompleteAsync(connection, 20703, sync);
		}
		if (player.GetAttr(HouseGid, PubGameExpSid) > 0)
		{
			await HouseAchievementClaim.MarkCompleteAsync(connection, 20705, sync);
		}
		if (player.GetAttr(HouseGid, ThrowMaxScoreSid) > 0 || player.GetAttr(HouseGid, ThrowLevelSid) > 1)
		{
			await HouseAchievementClaim.MarkCompleteAsync(connection, 20706, sync);
		}
	}
}
