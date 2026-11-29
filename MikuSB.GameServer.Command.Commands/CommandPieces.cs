using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.Enums.Player;
using MikuSB.GameServer.Game.Player;
using MikuSB.GameServer.Server;
using MikuSB.GameServer.Server.CallGS;
using MikuSB.GameServer.Server.CallGS.Handlers.Shop;
using MikuSB.Proto;

namespace MikuSB.GameServer.Command.Commands;

/// <summary>
/// 天启碎片分解物两种，默认各 10000 个（2026-11-29 新增，修复记录第 620 节）。
///
/// 这两个就是「循环中心 → 分解交易」把提取物分解出来的产物，
/// 也是抽到重复/满命角色后用来兑换提取物的材料：
///   原初思念片段  supplies.cut1  [5, 19, 1, 1]  Color 4（紫）
///   新选思念片段  supplies.cut2  [5, 19, 1, 2]  Color 5（橙）
///
/// 注意档位在 **Level** 段，Particular 恒为 1 —— 这点和第 619 节踩过的坑是同一个：
/// 分解产物只有 5-19-1-1 / 5-19-1-2 两条，没有 5-19-2-x。
/// 发奖走 GrantRewardAsync，和 /citem 同一条路径（直接进背包，不是邮件）。
/// </summary>
[CommandInfo("pieces", "Give character thought-piece supplies (original + modified, 2 kinds) to target.", "Usage: /pieces [count=10000]  (append @uid)", new string[]
{
	"girlpieces",
	"cutpiece",
	"thoughtpiece",
	"piecesall"
}, new PermEnum[]
{
	PermEnum.Admin,
	PermEnum.Support
})]
public class CommandPieces : ICommands
{
	private static readonly uint[][] Items = new uint[2][]
	{
		new uint[4] { 5u, 19u, 1u, 1u },
		new uint[4] { 5u, 19u, 1u, 2u }
	};

	[CommandDefault]
	public async ValueTask Run(CommandArg arg)
	{
		if (!(await arg.CheckOnlineTarget()))
		{
			return;
		}
		int count = arg.GetInt(0);
		if (count <= 0)
		{
			count = 10000;
		}
		if (count > 999999)
		{
			count = 999999;
		}
		PlayerInstance player = arg.Target.Player;
		NtfSyncPlayer sync = new NtfSyncPlayer();
		foreach (uint[] item in Items)
		{
			List<uint> reward = new List<uint>
			{
				item[0],
				item[1],
				item[2],
				item[3],
				(uint)count
			};
			await IBLogic_BuyGoods.GrantRewardAsync(player, sync, reward);
		}
		await player.SendPacket(1004, sync);
		await CallGSRouter.SendScript(arg.Target, "", "{}", sync);
		DatabaseHelper.SaveDatabaseType(player.Data);
		DatabaseHelper.SaveDatabaseType(player.InventoryManager.InventoryData);
		await arg.SendMsg($"pieces: 已发放原初思念片段 / 新选思念片段 各 {count} 个（uid {player.Uid}）。");
	}
}
